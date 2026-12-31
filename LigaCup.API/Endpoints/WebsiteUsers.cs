using LigaCup.API.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal static class WebsiteUsers
{
    private const int PageSize = 20;
    internal sealed record Search(string? Query = null, string Filter = "all", int Page = 1);

    internal static void MapWebsiteUsers(this WebApplication app)
    {
        // Keep personal search terms out of URLs, history and request-path logs.
        var users = app.MapGroup("/api/admin/website-users").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.WebsiteUsers, ReadOnly: true));
        users.MapPost("/search", List).WithMetadata(new RequestSizeLimitAttribute(2048));
        users.MapGet("/{id:int}", Detail);
        AccountManagement.Map(app, "/api/admin/website-users", Permission.WebsiteUsers);
        AccountManagement.Map(app, "/api/admin/users", Permission.Platform);
    }

    // Public signup atomically creates the first team with a random N-format GUID.
    // Later team commands use a 64-character operation digest. Require the original
    // creator as well, so adding a manager or accepting a duty never implies signup.
    internal static IQueryable<User> Signups(LigaCupContext db) =>
        db.Users.AsNoTracking().Where(u => u.Username.StartsWith("lc-") && u.Username.Length == 35 &&
            db.ManagedTeams.Any(t => t.CreationKey.Length == 32 &&
                t.History.Any(r => r.Version == 1 && r.ActorId == u.Id)));

    private static IQueryable<RegisteredTeam> Entries(LigaCupContext db) =>
        db.RegisteredTeams.AsNoTracking().Where(e => e.Registration.OrganizationId == db.OrganizationScope &&
            db.Tournaments.Any(t => t.OrganizationId == db.OrganizationScope && t.Id == e.Registration.TournamentId));

    private static async Task<IResult> List(Search input, HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        if (input.Page is < 1 or > 1000000 || input.Query?.Length > 200 ||
            input.Filter is not ("all" or "verified" or "unverified" or "active" or "inactive" or "suspended" or "banned" or "closed"))
            return Results.BadRequest();

        var now = db.Now();
        var users = Signups(db);
        var summary = await users.GroupBy(u => 1).Select(g => new
        {
            total = g.Count(), verified = g.Count(u => u.VerifiedUtc != null), active = g.Count(u => u.IsActive && (u.SuspendedUntilUtc == null || u.SuspendedUntilUtc <= now))
        }).SingleOrDefaultAsync(ct) ?? new { total = 0, verified = 0, active = 0 };

        if (!string.IsNullOrWhiteSpace(input.Query))
        {
            var term = input.Query.Trim().ToLowerInvariant();
            users = users.Where(u => ((u.FirstName ?? "") + " " + (u.LastName ?? "")).ToLower().Contains(term)
                || (u.Email != null && u.Email.ToLower().Contains(term)) || u.Username.ToLower().Contains(term));
        }
        users = input.Filter switch
        {
            "verified" => users.Where(u => u.VerifiedUtc != null),
            "unverified" => users.Where(u => u.VerifiedUtc == null),
            "active" => users.Where(u => u.IsActive && (u.SuspendedUntilUtc == null || u.SuspendedUntilUtc <= now)),
            "inactive" => users.Where(u => !u.IsActive || u.SuspendedUntilUtc > now),
            "suspended" => users.Where(u => u.SuspendedUntilUtc > now),
            "banned" => users.Where(u => u.BannedUtc != null),
            "closed" => users.Where(u => u.ClosedUtc != null),
            _ => users
        };
        var count = await users.CountAsync(ct);
        var owner = h.Items[typeof(OrganizationRole)] is OrganizationRole.Owner;
        var entries = Entries(db);
        var rows = await users.OrderByDescending(u => u.CreatedUtc).ThenByDescending(u => u.Id)
            .Skip((input.Page - 1) * PageSize).Take(PageSize)
            .Select(u => new
            {
                u.Id, u.FirstName, u.LastName, u.Email, u.CreatedUtc, u.IsActive, u.BannedUtc, u.ClosedUtc, suspended = u.SuspendedUntilUtc > now, verified = u.VerifiedUtc != null,
                teams = db.TeamMemberships.Count(m => m.UserId == u.Id && m.Team.ArchivedUtc == null),
                registrations = owner ? (int?)entries.Count(e => e.SubmittedById == u.Id) : null
            }).ToArrayAsync(ct);
        return Results.Ok(new { summary, count, pageSize = PageSize, rows, owner });
    }

    private static async Task<IResult> Detail(int id, int? page, HttpContext h, LigaCupContext db,
        PaymentPolicy policy, CancellationToken ct)
    {
        if (page is < 1 or > 1000000) return Results.BadRequest();
        var offset = ((page ?? 1) - 1) * PageSize;
        var now = db.Now();
        var user = await Signups(db).Where(u => u.Id == id).Select(u => new
        {
            u.Id, u.FirstName, u.LastName, u.Email, u.CreatedUtc, u.IsActive, u.BannedUtc, u.ClosedUtc, suspended = u.SuspendedUntilUtc > now, verified = u.VerifiedUtc != null
        }).SingleOrDefaultAsync(ct);
        if (user == null) return Results.NotFound();

        var teams = await db.TeamMemberships.Where(m => m.UserId == id && m.Team.ArchivedUtc == null)
            .OrderBy(m => m.ManagedTeamId).Skip(offset).Take(PageSize + 1)
            .Select(m => new { m.Team.Name, m.Team.Club, m.Team.AgeGroup, m.Team.TeamType, m.Team.PlayingFormat })
            .ToArrayAsync(ct);
        var profiles = teams.Take(PageSize);
        // Platform account authority does not confer access to sporting or payment records.
        if (h.Items[typeof(OrganizationRole)] is not OrganizationRole.Owner)
            return Results.Ok(new { user, teams = profiles, more = teams.Length > PageSize });

        var duties = await db.Duties.Where(d => d.UserId == id && d.Tournament.OrganizationId == db.OrganizationScope &&
                d.AcceptedUtc != null && d.RevokedUtc == null)
            .OrderByDescending(d => d.Id).Skip(offset).Take(PageSize + 1)
            .Select(d => new { d.Tournament.Name, d.Entire, pitches = d.Pitches.Count, matches = d.Fixtures.Count })
            .ToArrayAsync(ct);
        var entries = Entries(db).Where(e => e.SubmittedById == id);
        var lines = await (from e in entries
                           join t in db.Tournaments on e.Registration.TournamentId equals t.Id
                           orderby t.TournamentDateUtc descending, e.Id descending
                           select new
                           {
                               e.Id, e.Name, e.Category, e.Currency, tournament = t.Name, t.Slug, t.TournamentDateUtc,
                               e.Registration.Reference, e.Registration.Status,
                               allocation = (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved)
                                    && e.ExpiresUtc <= now ? AllocationStatus.Expired : e.Allocation,
                               receipt = db.Set<PaymentReceipt>().Where(r => r.RegistrationId == e.RegistrationId)
                                   .Select(r => r.Reference).FirstOrDefault()
                           }).Skip(offset).Take(PageSize + 1).ToArrayAsync(ct);
        var ids = lines.Take(PageSize).Select(e => e.Id).ToArray();
        var balances = await EntryPayments.Read(db, policy, entries.Where(e => ids.Contains(e.Id)), now, ct);
        var registrations = lines.Take(PageSize).Select(e =>
        {
            var balance = balances.GetValueOrDefault(e.Id);
            return new
            {
                e.Name, e.Category, e.tournament, e.Slug, e.TournamentDateUtc, e.Reference, e.Status, e.allocation,
                payment = balance == null ? null : new { balance.State, e.Currency, balance.CapturedMinor,
                    balance.RefundedMinor, balance.DueMinor, e.receipt }
            };
        });
        return Results.Ok(new { user, teams = profiles, registrations, duties = duties.Take(PageSize),
            more = teams.Length > PageSize || lines.Length > PageSize || duties.Length > PageSize });
    }
}
