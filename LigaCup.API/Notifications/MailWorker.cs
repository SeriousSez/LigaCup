using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

internal sealed class MailWorker(LigaCupContext db, AccountLaunch accounts, IHostEnvironment host, StagingMailPolicy policy,
    MailRenderer renderer, IAccountSmtp smtp, IEnumerable<IAccountMail> captures, ILogger<MailWorker> log, IConfiguration config)
{
    internal const int MaximumAttempts = 5;
    internal static bool Frozen => File.Exists(Path.Combine(AppContext.BaseDirectory, "release-readonly.flag"));

    // Deterministic WebApplicationFactory transport. Hosted requests never await a transport.
    internal static async Task TestCapture(HttpContext h, Notification mail)
    {
        if (!h.RequestServices.GetRequiredService<IHostEnvironment>().IsEnvironment("Testing") || mail.State != MailState.Queued) return;
        await using var scope = h.RequestServices.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MailWorker>().One(CancellationToken.None, mail.Id);
    }

    private static void Stop(Notification n, MailState state, string? failure = null)
    {
        n.State = state;
        n.Failure = failure;
        n.Lease = null;
        n.LeaseUntilUtc = null;
        n.Submitting = false;
        if (state != MailState.RetryScheduled) n.SealedProof = null;
    }

    internal static void Result(Notification n, Submission outcome, DateTime now)
    {
        switch (outcome)
        {
            case Submission.Capture:
                Stop(n, MailState.Captured);
                break;
            case Submission.Accepted:
                Stop(n, MailState.Accepted);
                n.AcceptedUtc = now;
                break;
            case Submission.Uncertain:
                Stop(n, MailState.Uncertain, "SubmissionInterrupted");
                break;
            case Submission.ConnectionFailed or Submission.TemporaryRejection or Submission.Timeout or Submission.Limited
                when n.Attempts < MaximumAttempts + (n.Retried ? 1 : 0):
                var seconds = outcome == Submission.Limited ? 300 : 30 * (1 << Math.Clamp(n.Attempts - 1, 0, 5));
                n.NextUtc = now.AddSeconds(seconds + RandomNumberGenerator.GetInt32(1, seconds / 4 + 2));
                Stop(n, n.ExpiresUtc <= n.NextUtc ? MailState.Expired : MailState.RetryScheduled, outcome.ToString());
                break;
            default:
                Stop(n, MailState.Failed, outcome.ToString());
                break;
        }
    }

    internal async Task<bool> One(CancellationToken ct, string? id = null)
    {
        if (Frozen || host.IsProduction()) return false;
        db.ChangeTracker.Clear();
        var lease = Guid.NewGuid().ToString("N");
        Notification n;
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            var now = db.Now();
            var row = await db.Set<Notification>().Where(x => (id == null || x.Id == id) &&
                (x.State == MailState.Processing && x.LeaseUntilUtc <= now ||
                (x.State == MailState.Queued || x.State == MailState.RetryScheduled || x.State == MailState.Scheduled) &&
                    (x.NextUtc <= now || x.ExpiresUtc <= now)))
                .OrderBy(x => x.SealedProof == null).ThenBy(x => x.NextUtc).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
            if (row == null) return false;
            n = row;
            if (n.Submitting)
            {
                var old = await db.Set<DeliveryAttempt>().FindAsync([n.Lease], ct);
                if (old != null) { old.Outcome = "SubmissionInterrupted"; old.EndedUtc = now; }
                Result(n, Submission.Uncertain, now);
            }
            else if (n.ExpiresUtc <= now) Stop(n, MailState.Expired);
            else
            {
                n.State = MailState.Processing;
                n.Lease = lease;
                n.LeaseUntilUtc = now.AddMinutes(2);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
        if (n.State != MailState.Processing || Frozen) return true;
        db.ChangeTracker.Clear();
        AccountMessage? message = null;
        var external = accounts.Staging && AccountAddress.External(n.Recipient);
        var audit = n.Attempts == 0 ? n.Id : lease;
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            n = await db.Set<Notification>().SingleAsync(x => x.Id == n.Id, ct);
            if (n.Lease != lease || n.LeaseUntilUtc <= db.Now()) return true;
            try
            {
                if (accounts.Staging && !external) Stop(n, MailState.Cancelled, "SyntheticOnly");
                else if (external && (n.Kind is MailKind.ClubEnquiry or MailKind.EnquiryAcknowledgement or MailKind.HelperInvitation ||
                    policy.Settings.Mode != "StagingSmtp" ||
                    n.RegistrationId != null && !config.GetValue<bool>("Notifications:StagingTransactions")))
                    Stop(n, MailState.Failed, "PolicyBlocked");
                else if ((message = await renderer.Render(n, ct)) == null) Stop(n, MailState.Cancelled, "Superseded");
                else if (n.ExpiresUtc <= db.Now().AddSeconds(external ? policy.Settings.TimeoutSeconds : 0))
                    Stop(n, MailState.Expired);
                else if (external && !policy.Budget(n, audit)) Result(n, Submission.Limited, db.Now());
                else
                {
                    n.Attempts++;
                    n.Submitting = true;
                    n.LastUtc = db.Now();
                    n.LeaseUntilUtc = db.Now().AddMinutes(2);
                    db.Add(new DeliveryAttempt { Id = lease, NotificationId = n.Id, StartedUtc = n.LastUtc.Value });
                }
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException or IOException)
            {
                Stop(n, MailState.Failed, ex is CryptographicException ? "KeyUnavailable" : "PreparationFailed");
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
        if (!n.Submitting) return true;
        // A crash from here until the outcome commit is ambiguous, even after a successful SMTP response.
        Submission outcome;
        try
        {
            if (Frozen || ct.IsCancellationRequested) outcome = Submission.ConnectionFailed;
            else if (external)
                outcome = await smtp.Submit(policy.Settings, message!, n.Id, ct);
            else if (host.IsEnvironment("Testing"))
            {
                foreach (var sink in captures) sink.Enqueue(message!);
                outcome = Submission.Capture;
            }
            else if (host.IsDevelopment() && accounts.Local && accounts.Capture != null)
            {
                Directory.CreateDirectory(accounts.Capture);
                var path = Path.Combine(accounts.Capture, n.Id);
                await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(message), ct);
                File.Move(path + ".tmp", path + ".json", true);
                outcome = Submission.Capture;
            }
            else outcome = Submission.PolicyBlocked;
        }
        catch (Exception) { outcome = Submission.Uncertain; }
        if (external)
        {
            try { policy.Complete(audit, outcome); }
            catch (Exception) { log.LogWarning("SMTP budget audit unavailable."); }
        }
        db.ChangeTracker.Clear();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using (var tx = await db.BeginWriteAsync(limit.Token))
        {
            var row = await db.Set<Notification>().SingleAsync(x => x.Id == n.Id, limit.Token);
            if (row.Lease != lease) return true;
            var attempt = await db.Set<DeliveryAttempt>().SingleAsync(a => a.Id == lease, limit.Token);
            attempt.EndedUtc = db.Now();
            attempt.Outcome = outcome.ToString();
            Result(row, outcome, attempt.EndedUtc.Value);
            if (row.State == MailState.RetryScheduled && row.ProofDigest != null && row.SealedProof == null)
                Stop(row, MailState.Cancelled, "Superseded");
            await db.SaveChangesAsync(limit.Token);
            await tx.CommitOwnedAsync(limit.Token);
        }
        return true;
    }

    internal async Task Clean(CancellationToken ct)
    {
        if (Frozen) return;
        // Owner opt-in for deletion of audit history. Proof destruction never needs a retention setting.
        var cutoff = db.Now();
        var expired = await db.Set<Notification>().Where(n => n.ExpiresUtc <= cutoff && !n.Submitting &&
            n.SealedProof != null).OrderBy(n => n.ExpiresUtc).Select(n => n.Id).Take(100).ToArrayAsync(ct);
        if (expired.Length != 0)
            await db.Set<Notification>().Where(n => expired.Contains(n.Id) && !n.Submitting && n.SealedProof != null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.SealedProof, (string?)null)
                    .SetProperty(n => n.State, MailState.Expired).SetProperty(n => n.Lease, (string?)null)
                    .SetProperty(n => n.LeaseUntilUtc, (DateTime?)null), ct);
        if (host.IsDevelopment() && accounts.Capture != null && Directory.Exists(accounts.Capture))
        {
            foreach (var path in Directory.EnumerateFiles(accounts.Capture, "*.json").Where(p =>
                Guid.TryParseExact(Path.GetFileNameWithoutExtension(p), "N", out _) &&
                File.GetLastWriteTimeUtc(p) < cutoff.AddMinutes(-30)).Take(50))
                File.Delete(path);
        }
        var days = config.GetValue<int>("Notifications:HistoryDays");
        if (days is < 30 or > 730 || Frozen) return;
        var before = db.Now().AddDays(-days);
        await using var tx = await db.BeginWriteAsync(ct);
        var ids = await db.Set<Notification>().Where(n => n.CreatedUtc < before &&
            (n.State == MailState.Expired || n.State == MailState.Cancelled || n.State == MailState.Accepted ||
             n.State == MailState.Captured || n.State == MailState.Failed)).OrderBy(n => n.CreatedUtc)
            .Select(n => n.Id).Take(50).ToArrayAsync(ct);
        if (ids.Length > 0) await db.Set<Notification>().Where(n => ids.Contains(n.Id)).ExecuteDeleteAsync(ct);
        await tx.CommitOwnedAsync(ct);
    }
}
