using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

internal static class NotificationEndpoints
{
    internal sealed record PreferenceInput(int Version, bool Inherit, string Language, RouteChoice[] Routes);

    internal static void MapNotifications(this WebApplication app)
    {
        if (app.Environment.IsProduction()) return;
        app.MapGet("/api/notifications/availability", () => new { version = 1, guestRecovery = app.Services.GetRequiredService<AccountLaunch>().Local &&
            app.Services.GetRequiredService<RegistrationLaunch>().PublicEnabled });
        app.MapPost("/api/internal/jobs/{job}", async (string job, HttpContext h, NotificationJobs jobs, TimeProvider time, CancellationToken ct) =>
        {
            h.Response.Headers.CacheControl = "private, no-store";
            var key = app.Services.GetRequiredService<StagingMailPolicy>().Settings.TriggerKey ?? app.Configuration["Notifications:TriggerKey"];
            if (!NotificationJobs.Signed(h.Request, job, time.GetUtcNow(), key, out var stamp))
                return Results.StatusCode(403);
            return await jobs.Run(job, stamp, ct) ? Results.NoContent() : Results.Conflict();
        }).WithMetadata(new RequestSizeLimitAttribute(0)).RequireRateLimiting("jobs").ExcludeFromDescription();

        var owner = app.MapGroup("/api/admin/organization/notifications").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Settings), new RequestSizeLimitAttribute(8192));
        owner.MapGet("/", async (LigaCupContext db, CancellationToken ct) =>
        {
            var org = db.OrganizationScope!.Value;
            var eligible = await MailRoutes.Eligible(db, org).ToListAsync(ct);
            var preferences = await db.Set<MailPreference>().Where(p => p.OrganizationId == org).ToListAsync(ct);
            var history = await db.Set<Notification>().Where(n => n.OrganizationId == org && n.Kind != MailKind.GuestRecovery)
                .OrderByDescending(n => n.CreatedUtc).Take(100).ToListAsync(ct);
            return Results.Ok(new
            {
                contacts = eligible.Select(c => new { c.Id, c.Email, c.Purpose }),
                tournaments = await db.Tournaments.Where(t => t.OrganizationId == org).OrderBy(t => t.Name)
                    .Select(t => new { t.Id, t.Name }).ToListAsync(ct),
                preferences = preferences.Select(p => new { p.TournamentId, p.Version, p.Inherit, p.Language,
                    routes = JsonSerializer.Deserialize<BoundRoute[]>(p.Routes)!
                        .Where(r => eligible.Any(c => c.Id == r.Choice.ContactId && MailRoutes.Allows(c, r.Choice) &&
                            MailRoutes.Address(c.Email) == r.AddressDigest)).Select(r => r.Choice) }),
                history = history.Select(n => new { n.Id, n.Kind, n.TournamentId, n.RegistrationId, n.EnquiryReference, n.CreatedUtc,
                    recipient = Mask(n.Recipient), n.State, n.Attempts, n.LastUtc, n.Failure,
                    retryUtc = n.State == MailState.RetryScheduled ? n.NextUtc : (DateTime?)null, retry = Retryable(n, db.Now()) })
            });
        });
        owner.MapPost("/preferences/{tournament:int}", async (int tournament, PreferenceInput input, LigaCupContext db, CancellationToken ct) =>
        {
            var org = db.OrganizationScope!.Value;
            if (tournament != 0 && !await db.Tournaments.AnyAsync(t => t.Id == tournament && t.OrganizationId == org, ct))
                return Results.NotFound();
            if (input.Routes == null || input.Routes.Length > 10 || input.Language is not ("da" or "en") ||
                input.Inherit && tournament == 0 || input.Routes.Any(r => r == null) ||
                input.Routes.Select(r => r.ContactId).Distinct().Count() != input.Routes.Length) return Results.BadRequest();
            var routes = new List<BoundRoute>();
            foreach (var r in input.Routes)
            {
                var contact = await MailRoutes.Eligible(db, org).SingleOrDefaultAsync(c => c.Id == r.ContactId, ct);
                if (contact == null || r.Enquiries && tournament != 0 || !MailRoutes.Allows(contact, r) || !AccountAddress.Valid(contact.Email))
                    return Results.BadRequest();
                routes.Add(new(r, MailRoutes.Address(contact.Email)));
            }
            var p = await db.Set<MailPreference>().FindAsync([org, tournament], ct);
            if ((p?.Version ?? 0) != input.Version) return Results.Conflict();
            if (p == null) db.Add(p = new MailPreference { OrganizationId = org, TournamentId = tournament, Language = "da", Routes = "[]" });
            p.Language = input.Language;
            p.Inherit = input.Inherit;
            p.Routes = input.Inherit ? "[]" : JsonSerializer.Serialize(routes);
            p.Version++;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        owner.MapPost("/{id}/retry", async (string id, LigaCupContext db, MailRenderer renderer, CancellationToken ct) =>
        {
            var n = await db.Set<Notification>().SingleOrDefaultAsync(n => n.Id == id && n.OrganizationId == db.OrganizationScope, ct);
            if (n == null) return Results.NotFound();
            if (!Retryable(n, db.Now()) || await renderer.Render(n, ct) == null) return Results.Conflict();
            n.State = MailState.Queued;
            n.Retried = true;
            n.NextUtc = db.Now();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        app.MapGet("/api/admin/platform/notifications", async (LigaCupContext db, CancellationToken ct) =>
            Results.Ok(new
            {
                jobs = await db.Set<JobLease>().Select(j => new { j.Job, j.StartedUtc, j.FinishedUtc, j.Failures, j.UntilUtc }).ToListAsync(ct),
                mail = await db.Set<Notification>().GroupBy(n => new { n.State, n.Failure }).Select(g =>
                    new { g.Key.State, g.Key.Failure, count = g.Count(), oldest = g.Min(n => n.CreatedUtc) }).ToListAsync(ct),
                unresolved = await db.Set<PaymentOperation>().CountAsync(o => o.CompletedUtc == null, ct),
                discrepancies = await db.Set<PaymentAttempt>().CountAsync(a => a.ReviewReason != null, ct),
                deferred = await db.Set<ReconciliationCheck>().CountAsync(c =>
                    db.Set<PaymentOperation>().Any(o => o.AttemptId == c.AttemptId && o.CompletedUtc == null), ct)
            })).RequireAuthorization().WithMetadata(new OrganizationPolicy(Permission.Platform, ReadOnly: true));
    }

    private static bool Retryable(Notification n, DateTime now) => n.State == MailState.Failed && !n.Retried &&
        n.ExpiresUtc > now && n.ProofDigest == null && n.RegistrationId != null &&
        n.Failure is "ConnectionFailed" or "TemporaryRejection" or "Timeout" or "AuthenticationFailed";

    private static string Mask(string address) => address.IndexOf('@') is int i && i > 0 && i < address.Length - 1
        ? $"{address[0]}•••@{address[i + 1]}•••" : "•••";
}
