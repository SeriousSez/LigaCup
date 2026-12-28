using System.Security.Cryptography;
using System.Text;
using LigaCup.API.Endpoints;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

internal sealed class NotificationJobs(IServiceScopeFactory factory, IHostEnvironment host, ILogger<NotificationJobs> log)
{
    internal static bool Signed(HttpRequest request, string job, DateTimeOffset now, string? key, out long stamp)
    {
        stamp = 0;
        var time = request.Headers["X-Job-Time"].ToString();
        var signature = request.Headers["X-Job-Signature"].ToString();
        if (key is not { Length: >= 32 } || job is not ("mail" or "finance") || request.QueryString.HasValue ||
            request.Method != "POST" || request.PathBase.HasValue ||
            request.ContentLength is not 0 || request.Headers.ContainsKey("Transfer-Encoding") ||
            request.Path.Value != "/api/internal/jobs/" + job || time.Length != 10 || !time.All(char.IsAsciiDigit) ||
            !long.TryParse(time, out stamp) || Math.Abs(now.ToUnixTimeSeconds() - stamp) > 60 ||
            signature.Length != 64 || !signature.All(char.IsAsciiHexDigit)) return false;
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),
            Encoding.ASCII.GetBytes($"LigaCup/jobs/v1\nPOST\n{request.Path}\n{time}"));
        return CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(signature));
    }

    internal async Task<bool> Run(string job, long trigger, CancellationToken stopping)
    {
        if (MailWorker.Frozen || host.IsProduction() || job is not ("mail" or "finance")) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        var ct = limit.Token;
        await using var scope = factory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<LigaCupContext>();
        if (!(await db.Database.GetAppliedMigrationsAsync(ct)).SequenceEqual(db.Database.GetMigrations())) return false;
        var owner = Guid.NewGuid().ToString("N");
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            var now = db.Now();
            var row = await db.Set<JobLease>().FindAsync([job], ct);
            if (row == null) db.Add(row = new JobLease { Job = job });
            if (row.UntilUtc > now || trigger != 0 && trigger <= row.LastTrigger || MailWorker.Frozen) return false;
            if (trigger != 0) row.LastTrigger = trigger;
            row.StartedUtc = now;
            row.Owner = owner;
            row.UntilUtc = now.AddMinutes(2);
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
        var success = false;
        try
        {
            if (job == "mail")
            {
                var worker = sp.GetRequiredService<MailWorker>();
                for (var i = 0; i < 10 && !ct.IsCancellationRequested; i++)
                    if (!await worker.One(ct)) break;
                await worker.Clean(ct);
            }
            else await Finance(sp, db, ct);
            success = true;
        }
        catch (Exception e) { log.LogWarning("Scheduled {Job} interrupted ({Category})", job, e.GetType().Name); }
        finally
        {
            db.ChangeTracker.Clear();
            using var finish = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var tx = await db.BeginWriteAsync(finish.Token);
            var row = await db.Set<JobLease>().SingleAsync(j => j.Job == job, finish.Token);
            if (row.Owner == owner)
            {
                row.Owner = null;
                row.UntilUtc = null;
                row.Failures = success ? 0 : row.Failures + 1;
                if (success) row.FinishedUtc = db.Now();
                await db.SaveChangesAsync(finish.Token);
                await tx.CommitOwnedAsync(finish.Token);
            }
        }
        return success;
    }

    private static async Task Finance(IServiceProvider sp, LigaCupContext db, CancellationToken ct)
    {
        var policy = sp.GetRequiredService<PaymentPolicy>();
        var now = db.Now();
        // Expire offers even on tournaments without payment enrollment.
        var events = await db.RegisteredTeams.Where(e => e.ExpiresUtc <= now &&
            (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved) &&
            db.Organizations.Any(o => o.IsActive && o.Id == e.Registration.OrganizationId))
            .Select(e => new { e.Registration.TournamentId, e.Registration.OrganizationId }).Distinct()
            .OrderBy(x => x.TournamentId).Take(4).ToListAsync(ct);
        foreach (var e in events)
        {
            if (MailWorker.Frozen) return;
            db.ChangeTracker.Clear();
            await using var tx = await db.BeginWriteAsync(ct);
            var listing = await CommercialEndpoints.Listings(db).SingleOrDefaultAsync(l =>
                l.TournamentId == e.TournamentId && l.Tournament.OrganizationId == e.OrganizationId, ct);
            if (listing != null) await CategoryCapacity.Reconcile(db, listing, db.Now(), ct);
            await tx.CommitOwnedAsync(ct);
        }
        var grace = now.AddSeconds(-30);
        var due = await (from a in db.Set<PaymentAttempt>()
                         join check in db.Set<ReconciliationCheck>() on a.Id equals check.AttemptId into checks
                         from check in checks.DefaultIfEmpty()
                         where a.Configuration.Realm == policy.Realm &&
                            (a.OpenRegistrationId != null && a.ExpiresUtc <= now ||
                             a.Operations.Any(o => o.CompletedUtc == null && o.CreatedUtc <= grace)) &&
                            (check == null || check.NextUtc <= now)
                         orderby check.NextUtc, a.Id
                         select a.Id).Take(5).ToListAsync(ct);
        var workflow = sp.GetRequiredService<PaymentWorkflow>();
        foreach (var id in due)
        {
            if (MailWorker.Frozen) return;
            var done = false;
            try { done = await workflow.Reconcile(id, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { /* persist backoff, no provider detail */ }
            db.ChangeTracker.Clear();
            await using var tx = await db.BeginWriteAsync(ct);
            var check = await db.Set<ReconciliationCheck>().FindAsync([id], ct);
            if (done)
            {
                if (check != null) db.Remove(check);
            }
            else
            {
                if (check == null) db.Add(check = new ReconciliationCheck { AttemptId = id });
                check.Failures++;
                check.NextUtc = db.Now().AddSeconds(30 * (1 << Math.Min(7, check.Failures)) + RandomNumberGenerator.GetInt32(20));
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
    }
}

internal sealed class NotificationPump(NotificationJobs jobs, IHostEnvironment host, IConfiguration settings, StagingMailPolicy policy,
    ILogger<NotificationPump> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        host.IsProduction() || host.IsEnvironment("Testing") || policy.Settings.ExternalOnly || settings.GetValue<bool>("Notifications:ExternalOnly")
            ? Task.CompletedTask : Task.WhenAll(Loop("mail", host.IsDevelopment() ? 1 : 10, stoppingToken),
                Loop("finance", 60, stoppingToken));

    private async Task Loop(string job, int seconds, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try { await jobs.Run(job, 0, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { log.LogWarning("Scheduled {Job} unavailable", job); }
        }
    }
}
