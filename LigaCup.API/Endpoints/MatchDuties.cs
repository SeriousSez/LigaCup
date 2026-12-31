using System.Security.Cryptography;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal static class MatchDuties
{
    internal record Edit(string Action, int Id, int Version, string? Email, string? Language,
        bool Entire, string[]? Pitches, int[]? Matches);
    internal record Proof(string Token, PersonalInfo? Person, string? Password, string? Confirmation)
    {
        public override string ToString() => "Helper invitation";
    }

    internal static IQueryable<MatchDuty> WithTargets(this IQueryable<MatchDuty> source) =>
        source.Include(d => d.Pitches).Include(d => d.Fixtures).AsSplitQuery();

    internal static IQueryable<MatchDuty> ActiveDuties(this LigaCupContext db) =>
        db.Duties.Where(d => d.AcceptedUtc != null && d.RevokedUtc == null && db.AvailableUsers.Any(u => u.Id == d.UserId) &&
            d.Tournament.Status != TournamentStatus.Archived && d.Tournament.Status != TournamentStatus.Completed &&
            db.Organizations.Any(o => o.Id == d.Tournament.OrganizationId && o.IsActive));

    internal static void MapDuties(this WebApplication app)
    {
        var admin = app.MapGroup("/api/admin/helpers/{id:int}").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Edit), new RequestSizeLimitAttribute(32768));
        admin.MapGet("/", List);
        admin.MapPost("/", Change).RequireRateLimiting("account");
        if (app.Services.GetRequiredService<AccountLaunch>().Staging)
            admin.MapPost("/staging-mail", app.Services.GetRequiredService<StagingCapture>().TakeHelper)
                .RequireRateLimiting("account").ExcludeFromDescription();
        app.MapMatchDay();
    }

    private static async Task<IResult> List(int id, LigaCupContext db, CancellationToken ct)
    {
        if (!await db.Tournaments.AnyAsync(t => t.Id == id, ct)) return Results.NotFound();
        var rows = await db.Duties.Where(d => d.TournamentId == id).WithTargets().Include(d => d.User)
            .AsNoTracking().OrderBy(d => d.Id).ToListAsync(ct);
        var recent = await (from a in db.SportingEntries
            where a.OrganizationId == db.OrganizationScope && a.TournamentId == id
            join u in db.Users on a.ActorId equals u.Id
            orderby a.Id descending
            select new { a.MatchId, a.AtUtc, a.Operation, a.DutyId, a.Before, a.After,
                name = u.FirstName == null ? u.Username : u.FirstName + " " + u.LastName }).Take(30).ToArrayAsync(ct);
        return Results.Ok(new { recent, duties = rows.Select(d => new {
            d.Id, d.Email, d.Version, d.Entire, d.ExpiresUtc, d.Language,
            name = d.User == null ? null : $"{d.User.FirstName} {d.User.LastName}".Trim(),
            status = d.State(db.Now()), pitches = d.Pitches.Select(p => p.Code), matches = d.Fixtures.Select(f => f.MatchId)
        }) });
    }

    private static async Task<IResult> Change(int id, Edit input, HttpContext h, LigaCupContext db,
        AccountLaunch launch, MailEvents mail, PendingNotifications pending, CancellationToken ct)
    {
        var cup = await db.Tournaments.SingleOrDefaultAsync(t => t.Id == id, ct);
        if (cup == null) return Results.NotFound();
        var invite = input.Action == "invite";
        if (!invite && input.Action is not ("resend" or "edit" or "revoke")) return Results.BadRequest();
        if (input.Action != "revoke" && cup.Status is TournamentStatus.Archived or TournamentStatus.Completed)
            return Results.Conflict();
        var email = invite ? AccountEndpoints.Email(input.Email) : "";
        var query = db.Duties.Where(d => d.TournamentId == id).WithTargets();
        var d = await (invite ? query.Where(d => d.Email == email) : query.Where(d => d.Id == input.Id))
            .SingleOrDefaultAsync(ct);
        if (invite)
        {
            if (d != null && d.RevokedUtc == null) return Results.Conflict();
            if (d == null)
            {
                d = new MatchDuty { TournamentId = id, Email = email };
                db.Add(d);
            }
            d.RevokedUtc = null;
            d.Language = input.Language == "en" ? "en" : "da";
        }
        else if (d == null || d.Version != input.Version || d.RevokedUtc != null) return Results.Conflict();
        if (d.UserId is int actor) pending.Users.Add(actor);
        if (input.Action == "revoke")
        {
            d.RevokedUtc = db.Now();
            d.UserId = null;
        }
        else if (input.Action == "resend" && d.AcceptedUtc != null) return Results.Conflict();

        if (invite || input.Action == "edit")
        {
            var pitches = input.Pitches ?? [];
            var matches = input.Matches ?? [];
            if (pitches.Length + matches.Length > 500 || input.Entire != (pitches.Length + matches.Length == 0) ||
                pitches.Distinct().Count() != pitches.Length || matches.Distinct().Count() != matches.Length)
                return Results.BadRequest();
            var fixtures = await db.Matches.Where(m => m.TournamentId == id).AsNoTracking().ToListAsync(ct);
            if (matches.Except(fixtures.Select(m => m.Id)).Any() || pitches.Any(p => p == null) ||
                pitches.Except(fixtures.Select(MatchDuty.Pitch)).Any()) return Results.BadRequest();
            d.Entire = input.Entire;
            d.Pitches.RemoveAll(p => !pitches.Contains(p.Code));
            d.Fixtures.RemoveAll(f => !matches.Contains(f.MatchId));
            foreach (var p in pitches.Except(d.Pitches.Select(p => p.Code)).ToArray()) d.Pitches.Add(new() { Code = p });
            foreach (var m in matches.Except(d.Fixtures.Select(f => f.MatchId)).ToArray())
                d.Fixtures.Add(new() { MatchId = m, TournamentId = id });
        }
        if (d.Digest != null)
            await MailEvents.CancelProofs(db, db.Set<Notification>().Where(n => n.Kind == MailKind.HelperInvitation &&
                n.ProofDigest == d.Digest), ct);
        d.Digest = null;
        if (d.RevokedUtc == null && (invite || d.AcceptedUtc == null))
        {
            if (!launch.Allows(h) || !AccountAddress.Synthetic(d.Email) ||
                !launch.Local && (!launch.Staging || !StagingCapture.CanInvite(h))) return Results.Forbid();
            d.AcceptedUtc = null;
            d.ExpiresUtc = db.Now().AddDays(2);
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            d.Digest = Digest(token);
            h.Items[typeof(Notification)] = mail.Helper(db, d, token, cup.OrganizationId);
        }
        d.Version++;
        return Results.NoContent();
    }

    private static string Digest(string token) => RefreshTokenGenerator.Hash("LigaCup/duty/v1/" + token);

    internal static async Task<IResult> Invitation(Proof input, HttpContext h, LigaCupContext db, AuthService auth,
        AccountLaunch launch, CancellationToken ct)
    {
        if (!launch.Local && (!launch.Staging || h.Items[StagingAccess.SessionClaim] is not string) ||
            input.Token is not { Length: 64 }) return Results.NotFound();
        var digest = Digest(input.Token);
        var d = await db.Duties.WithTargets().Include(d => d.Tournament).SingleOrDefaultAsync(d => d.Digest == digest &&
            d.AcceptedUtc == null && d.RevokedUtc == null && d.Tournament.Status != TournamentStatus.Archived &&
            d.Tournament.Status != TournamentStatus.Completed &&
            db.Organizations.Any(o => o.Id == d.Tournament.OrganizationId && o.IsActive), ct);
        if (d == null || d.ExpiresUtc <= db.Now() || !AccountAddress.Synthetic(d.Email)) return Results.NotFound();
        var existing = await AccountEndpoints.Taken(db, d.Email);
        if (h.Request.Path.Value!.TrimEnd('/').EndsWith("/inspect", StringComparison.OrdinalIgnoreCase))
            return Results.Ok(new { existing, tournament = d.Tournament.Name, d.ExpiresUtc, d.Entire,
                organization = await db.Organizations.Where(o => o.Id == d.Tournament.OrganizationId).Select(o => o.Name).SingleAsync(ct),
                pitches = d.Pitches.Select(p => p.Code), matches = d.Fixtures.Select(f => f.MatchId) });
        User user;
        if (existing)
        {
            if (!await auth.IsSessionValidAsync(h.User, ct)) return Results.Forbid();
            var signed = await db.Users.SingleAsync(u => u.Id == h.AccountId(), ct);
            if (signed.VerifiedUtc == null || signed.Email?.ToLowerInvariant() != d.Email ||
                await AccountEndpoints.Taken(db, d.Email, signed.Id)) return Results.Forbid();
            if (await db.Duties.AnyAsync(x => x.TournamentId == d.TournamentId && x.UserId == signed.Id, ct))
                return Results.Conflict();
            user = signed;
        }
        else
        {
            if (h.User.Identity?.IsAuthenticated == true) return Results.Forbid();
            user = new User { Username = "lc-" + Guid.NewGuid().ToString("N"), Email = d.Email, EmailKey = d.Email,
                VerifiedUtc = db.Now(), PasswordHash = AccountEndpoints.Password(input.Password, input.Confirmation) };
            AccountEndpoints.SetPerson(user, input.Person);
            db.Users.Add(user);
        }
        d.User = user;
        d.AcceptedUtc = db.Now();
        d.Digest = null;
        d.Version++;
        await MailEvents.CancelProofs(db, db.Set<Notification>().Where(n => n.Kind == MailKind.HelperInvitation &&
            n.ProofDigest == digest), ct);
        return Results.Ok(new { user.Username });
    }
}
