using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record ConversionRequest(int Category, int? EntryId, string? Preview);
internal static partial class RegistrationManagement
{
    private sealed record SportingLink(int Id, string Name, string Competition, string Slug, string? Blocked);

    private static async Task<SportingLink?> Sporting(LigaCupContext db, RegisteredTeam entry, CancellationToken ct)
    {
        if (entry.SportingTeamId is not int id) return null;
        var team = await db.Teams.Include(t => t.Tournament).SingleOrDefaultAsync(t => t.Id == id
            && t.Tournament!.OrganizationId == db.OrganizationScope, ct) ?? throw new RequestConflictException("invalidLink");
        var matches = db.Matches.Where(m => m.HomeTeamId == id || m.AwayTeamId == id);
        var results = await matches.AnyAsync(m => m.Status != MatchStatus.Scheduled || m.HomeScore != 0 || m.AwayScore != 0
            || m.StartedUtc != null || m.HomePenalties != null || m.AwayPenalties != null, ct)
            || await db.MatchEvents.AnyAsync(ev => ev.TeamId == id, ct);
        string? blocked = results ? "sportResults" : await matches.AnyAsync(ct) ? "sportFixtures"
            : team.Tournament!.Status != TournamentStatus.Draft ? "sportActive" : team.GroupId != null ? "sportGroup"
            : team.Tournament.FirstHomeTeamId == id || team.PointsAdjustment != 0 || await db.Players.AnyAsync(p => p.TeamId == id, ct) ? "sportRoster" : null;
        return new(team.Id, team.Name, team.Tournament!.Name, team.Tournament.Slug, blocked);
    }

    private static async Task<IResult> Withdraw(string slug, int id, EntryDecision input, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var e = await Entry(db, l.TournamentId, id, ct);
        Check(e, input.Revision);
        var link = await Sporting(db, e, ct) ?? throw new RequestConflictException("notLinked");
        if (link.Blocked != null) throw new RequestConflictException(link.Blocked);
        e.SportingTeamId = null;
        CategoryCapacity.Record(e, db.CapacityClock.GetUtcNow().UtcDateTime, "withdraw", db.ActorId, $"{link.Name} · {link.Competition} (#{link.Id})");
        await db.SaveChangesAsync(ct);
        db.Teams.Remove(await db.Teams.SingleAsync(t => t.Id == link.Id, ct));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ConvertTeams(string slug, ConversionRequest input, HttpContext http, LigaCupContext db, [Microsoft.AspNetCore.Mvc.FromServices] TournamentService service, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var o = l.Offerings.SingleOrDefault(o => o.Id == input.Category) ?? throw new KeyNotFoundException();
        var query = Entries(db, l.TournamentId).Include(e => e.Registration).Where(e => e.OfferingId == o.Id);
        if (input.EntryId is int selected) query = query.Where(e => e.Id == selected);
        else query = query.Where(e => e.Allocation == AllocationStatus.Submitted || e.Allocation == AllocationStatus.Accepted);
        var entries = await query.OrderBy(e => e.Id).ToArrayAsync(ct);
        if (input.EntryId != null && entries.Length == 0) throw new KeyNotFoundException();
        var cup = o.CompetitionId == null ? null : await db.Tournaments.SingleAsync(t => t.Id == o.CompetitionId && t.OrganizationId == db.OrganizationScope, ct);
        var names = cup == null ? [] : await db.Teams.Where(t => t.TournamentId == cup.Id).Select(t => t.Name).ToArrayAsync(ct);
        var existing = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var duplicates = entries.Where(e => !e.SportingTeamId.HasValue).GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var competitionBlock = cup != null && cup.Status != TournamentStatus.Draft ? "sportActive" :
            cup != null && await db.Matches.AnyAsync(m => m.TournamentId == cup.Id, ct) ? "sportFixtures" : null;
        var lines = entries.Select(e => new
        {
            e.Id,
            e.Name,
            e.SportingTeamId, e.CurrentPlayers,
            blocked = !Allocated(e) ? "ineligible" :
            e.SportingTeamId != null ? null : e.CurrentPlayers > o.MaxPlayers(l) ? "squadLimit" : competitionBlock ?? (existing.Contains(e.Name) || duplicates.Contains(e.Name) ? "nameConflict" : null)
        }).ToArray();
        var preview = new { category = o.Name, competition = cup?.Name ?? l.Tournament.Name + " · " + o.Name, create = cup == null, lines };
        var token = Fingerprint(new { listingId = l.Id, offeringId = o.Id, o.CompetitionId, preview });
        if (input.Preview == null) return Results.Ok(new { preview, token });
        if (entries.Length > 0 && entries.All(e => Allocated(e) && e.SportingTeamId.HasValue)) return Results.Ok(new { added = 0 });
        if (token != input.Preview) throw new RequestConflictException("conversionChanged");
        var conflict = lines.FirstOrDefault(e => e.blocked != null);
        if (conflict != null || entries.Length == 0) throw new RequestConflictException(conflict?.blocked ?? "ineligible");
        cup ??= await OrganizerEndpoints.EnsureCompetition(l, o, http, db, service, ct);
        if (cup == null) return Results.Forbid();
        var pending = entries.Where(e => e.SportingTeamId == null).Select(e => (Entry: e, Team: new Team { TournamentId = cup.Id, Name = e.Name, SquadSize = e.CurrentPlayers })).ToArray();
        db.Teams.AddRange(pending.Select(p => p.Team));
        await db.SaveChangesAsync(ct);
        foreach (var p in pending)
        {
            p.Entry.SportingTeamId = p.Team.Id;
            CategoryCapacity.Record(p.Entry, db.CapacityClock.GetUtcNow().UtcDateTime, "convert", db.ActorId, $"{cup.Name} (#{p.Team.Id})");
        }
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { added = pending.Length });
    }
}
