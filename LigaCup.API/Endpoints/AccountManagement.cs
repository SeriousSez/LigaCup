using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal static class AccountManagement
{
    internal sealed record Command(string Action, string Revision, bool Confirmed, string? Reason,
        DateTimeOffset? UntilUtc, string? Language, int? ConfirmId);

    internal static void Map(WebApplication app, string root, Permission permission)
    {
        // EditingCommands checks the persisted session, scope and revision under the writer lock.
        var group = app.MapGroup(root + "/{id:int}/management").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(permission, UseEditingContract: true), new RequestSizeLimitAttribute(4096));
        group.MapGet("/", Read);
        group.MapPost("/", Change).RequireRateLimiting("account");
    }

    private static async Task<User?> Target(int id, HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        var site = h.GetEndpoint()!.Metadata.GetMetadata<OrganizationPolicy>()!.Permission == Permission.WebsiteUsers;
        if (site && !await WebsiteUsers.Signups(db).AnyAsync(u => u.Id == id, ct)) return null;
        return await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
    }

    private static async Task<bool> Allowed(User u, HttpContext h, LigaCupContext db, CancellationToken ct) =>
        await AuthorizationPolicies.AuthorizeAsync(h, db, Permission.Platform) ||
        u.Role == UserRole.Viewer &&
        !await db.OrganizationMemberships.AnyAsync(m => m.UserId == u.Id, ct) &&
        !await db.Duties.IgnoreQueryFilters().AnyAsync(d => d.UserId == u.Id && d.RevokedUtc == null &&
            d.Tournament.OrganizationId != db.OrganizationScope, ct);

    private static IQueryable<ManagedTeam> SoleTeams(LigaCupContext db, int id) =>
        db.ManagedTeams.Where(t => t.ArchivedUtc == null && t.Members.Any(m => m.UserId == id && m.Role == TeamRole.Owner)
            && !t.Members.Any(m => m.UserId != id && m.Role == TeamRole.Owner && m.User.ClosedUtc == null));

    // Bind the confirmation to the team profiles that would be archived, including their versions.
    private static async Task<(string Revision, int Count)> Snapshot(LigaCupContext db, User user, CancellationToken ct)
    {
        var teams = await SoleTeams(db, user.Id).OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.Version }).ToListAsync(ct);
        return (ApplicationService.Payments.PaymentLedger.Digest(new { user.Revision, teams }), teams.Count);
    }

    private static bool CanMail(User u, HttpContext h, AccountLaunch launch) =>
        launch.Allows(h) && u.Email != null && AccountAddress.Valid(u.Email.ToLowerInvariant()) &&
        // Synthetic pickup belongs to the requesting tester. Never bind another person's link to an admin.
        (!launch.Staging || AccountAddress.External(u.Email) && h.Items[StagingAccess.SessionClaim] is string { Length: > 0 });

    private static async Task<IResult> Read(int id, long? before, HttpContext h, LigaCupContext db,
        UserService users, AccountLaunch launch, CancellationToken ct)
    {
        var u = await Target(id, h, db, ct);
        if (u == null) return Results.NotFound();
        if (!await Allowed(u, h, db, ct)) return Results.Forbid();
        var history = await db.AccountActions.Where(a => a.UserId == id && (before == null || a.Id < before))
            .OrderByDescending(a => a.Id).Take(21).ToListAsync(ct);
        var now = db.Now();
        var status = u.ClosedUtc != null ? "closed" : u.BannedUtc != null ? "banned" : !u.IsActive ? "inactive" :
            u.SuspendedUntilUtc > now ? "suspended" : "active";
        var snapshot = await Snapshot(db, u, ct);
        return Results.Ok(new { u.Id, snapshot.Revision, status, u.SuspendedUntilUtc, verified = u.VerifiedUtc != null,
            mail = CanMail(u, h, launch), self = id == h.AccountId(), requiredOwner = await users.IsRequiredOwnerAsync(u, ct),
            archiveCount = snapshot.Count, history = history.Take(20), more = history.Count > 20 });
    }

    private static async Task<IResult> Change(int id, Command input, HttpContext h, LigaCupContext db,
        UserService users, AccountLaunch launch, PendingNotifications pending, CancellationToken ct)
    {
        var u = await Target(id, h, db, ct);
        if (u == null) return Results.NotFound();
        if (id == h.AccountId() || !await Allowed(u, h, db, ct)) return Results.Forbid();
        EditingCommands.RequireRevision(input.Revision, (await Snapshot(db, u, ct)).Revision);
        if (u.ClosedUtc != null) return Results.Conflict();
        var now = db.Now();
        var action = input.Action;
        var until = input.UntilUtc?.UtcDateTime;
        var reason = input.Reason?.Trim();
        var disciplinary = action is "suspend" or "ban" or "close";
        if (!input.Confirmed || action is not ("suspend" or "ban" or "close" or "reactivate" or "revoke" or "verify" or "reset") ||
            disciplinary && (string.IsNullOrWhiteSpace(reason) || reason.Length > 400 || reason.Any(char.IsControl)) ||
            (action == "suspend" ? until == null || until <= now : until != null) ||
            action == "close" && input.ConfirmId != id)
            return Results.BadRequest();

        if (action is "verify" or "reset")
        {
            if (!u.CanSignIn(now) || !CanMail(u, h, launch) || (action == "verify") != (u.VerifiedUtc == null))
                return Results.Conflict();
            var email = u.Email!.ToLowerInvariant();
            if (await AccountEndpoints.Taken(db, email, id)) return Results.Conflict();
            await AccountEndpoints.Issue(u, email, action == "verify" ? AccountPurpose.Verify : AccountPurpose.Reset,
                input.Language == "en" ? "en" : "da", h, db);
            if (h.Items[typeof(Notification)] == null) return Results.StatusCode(429);
        }
        else
        {
            if (disciplinary && await users.IsRequiredOwnerAsync(u, ct))
                return Results.Conflict(new { code = "requiredOwner" });
            switch (action)
            {
                case "suspend":
                    if (!u.CanSignIn(now)) return Results.Conflict();
                    u.SuspendedUntilUtc = until;
                    break;
                case "ban":
                    if (u.BannedUtc != null) return Results.Conflict();
                    u.SuspendedUntilUtc = null;
                    u.BannedUtc = now;
                    u.IsActive = false;
                    break;
                case "reactivate":
                    if (u.CanSignIn(now)) return Results.Conflict();
                    u.IsActive = true;
                    u.SuspendedUntilUtc = u.BannedUtc = null;
                    break;
                case "close":
                    if (!await Close(db, u, now, h.AccountId(), ct)) return Results.Conflict(new { code = "sending" });
                    break;
            }
            await MailEvents.CancelProofs(db, db.Set<Notification>().Where(n => n.UserId == id), ct);
            // Preserve the first-sign-in hold across reversible actions. Clearing it would enable a
            // pre-verification password without the verifier's second proof.
            await users.RevokeSessionsAsync(id, ct, passwordReset: action == "close");
            pending.Disconnect.Add(id);
        }
        users.Record(u, h.AccountId(), action, disciplinary ? reason : null, until);
        return Results.NoContent();
    }

    private static async Task<bool> Close(LigaCupContext db, User u, DateTime now, int actor, CancellationToken ct)
    {
        // Preserve the surrogate key, sporting attribution, participant decisions and financial snapshots.
        var address = u.VerifiedUtc != null ? u.EmailKey : null;
        var mail = db.Set<Notification>().Where(n => n.UserId == u.Id ||
            (address != null && n.Kind == MailKind.HelperInvitation && n.Recipient == address));
        if (await mail.AnyAsync(n => n.Submitting, ct)) return false;
        var alias = Guid.NewGuid().ToString("N");
        await mail.ExecuteUpdateAsync(s => s.SetProperty(n => n.Recipient, alias + "@deleted.invalid")
            .SetProperty(n => n.SealedProof, (string?)null).SetProperty(n => n.ProofDigest, (string?)null)
            .SetProperty(n => n.ClientTag, (string?)null).SetProperty(n => n.Lease, (string?)null)
            .SetProperty(n => n.LeaseUntilUtc, (DateTime?)null)
            .SetProperty(n => n.State, n => n.State == MailState.Queued || n.State == MailState.Scheduled ||
                n.State == MailState.Processing || n.State == MailState.RetryScheduled ? MailState.Cancelled : n.State), ct);

        foreach (var t in await SoleTeams(db, u.Id).ToListAsync(ct))
        {
            t.ArchivedUtc = now;
            ManagedTeams.Record(t, actor, now);
        }
        foreach (var d in await db.Duties.Where(d => d.UserId == u.Id ||
            (address != null && d.UserId == null && d.Email == address)).ToListAsync(ct))
        {
            d.Email = $"{alias}-{d.Id}@deleted.invalid";
            d.RevokedUtc ??= now;
            d.Digest = null;
            d.Version++;
        }
        await db.OrganizationMemberships.Where(m => m.UserId == u.Id).ExecuteUpdateAsync(s =>
            s.SetProperty(m => m.IsActive, false).SetProperty(m => m.UpdatedAtUtc, now), ct);
        u.Username = "lc-" + alias;
        u.Email = u.EmailKey = u.FirstName = u.LastName = u.Phone = null;
        u.PasswordHash = "";
        u.VerifiedUtc = u.LastLoginUtc = u.SuspendedUntilUtc = u.BannedUtc = null;
        u.IsActive = false;
        u.Role = UserRole.Viewer;
        u.ClosedUtc = now;
        u.AppearanceMode = u.ColourTheme = null;
        return true;
    }
}
