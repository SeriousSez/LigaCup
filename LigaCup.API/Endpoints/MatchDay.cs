using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Domain.Timing;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal static class MatchDay
{
    internal record Command(string Revision, string Action, bool? Home, int? HomeScore, int? AwayScore,
        int? EventId, MatchEventType? Event, int? HomePenalties, int? AwayPenalties);

    internal static void MapMatchDay(this WebApplication app)
    {
        var day = app.MapGroup("/api/match-day").RequireAuthorization();
        day.MapGet("/", Choices).WithMetadata(new OrganizationPolicy(Permission.Context));
        day.MapGet("/{id:int}", Fixtures).WithMetadata(new OrganizationPolicy(Permission.Duty));
        day.MapPost("/{id:int}/matches/{matchId:int}", Play)
            .WithMetadata(new OrganizationPolicy(Permission.Duty, UseEditingContract: true), new RequestSizeLimitAttribute(2048));
    }

    private static IQueryable<OrganizationMembership> Editors(LigaCupContext db, int actor) =>
        db.OrganizationMemberships.Where(m => m.UserId == actor && m.IsActive && m.User.IsActive && m.Organization.IsActive &&
            (m.Role == OrganizationRole.Owner || m.Role == OrganizationRole.Administrator || m.Role == OrganizationRole.TournamentManager));

    private static async Task<IResult> Choices(HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        var actor = h.AccountId();
        var editors = Editors(db, actor);
        var duties = db.ActiveDuties().Where(d => d.UserId == actor);
        var cups = await db.Tournaments.AsNoTracking().Where(t =>
            t.Status != TournamentStatus.Archived && t.Status != TournamentStatus.Completed &&
            (duties.Any(d => d.TournamentId == t.Id) || editors.Any(m => m.OrganizationId == t.OrganizationId)))
            .OrderBy(t => t.TournamentDateUtc).ThenBy(t => t.Id)
            .Select(t => new { t.Id, t.Name, t.TournamentDateUtc, assigned = duties.Any(d => d.TournamentId == t.Id) })
            .ToArrayAsync(ct);
        return Results.Ok(new { cups, participant = await db.TeamMemberships.AnyAsync(m => m.UserId == actor, ct) });
    }

    // Runs inside EditingCommands before looking up receipts, including on retries.
    internal static async Task<bool> Authorize(HttpContext h, LigaCupContext db, int actor, CancellationToken ct)
    {
        if (!int.TryParse(h.Request.RouteValues["id"]?.ToString(), out var id)) return false;
        var cup = await db.Tournaments.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id &&
            t.Status != TournamentStatus.Archived && t.Status != TournamentStatus.Completed, ct);
        if (cup == null) return false;
        var editor = await Editors(db, actor).AnyAsync(m => m.OrganizationId == cup.OrganizationId, ct);
        var duty = editor ? null : await db.ActiveDuties().WithTargets().AsNoTracking()
            .SingleOrDefaultAsync(d => d.UserId == actor && d.TournamentId == id, ct);
        if (!editor && duty == null) return false;
        db.OrganizationScope = cup.OrganizationId;
        h.Items[typeof(Tournament)] = cup;
        h.Items[typeof(MatchDuty)] = duty;
        if (HttpMethods.IsGet(h.Request.Method)) return true;
        if (!int.TryParse(h.Request.RouteValues["matchId"]?.ToString(), out var matchId)) return false;
        var match = await db.Matches.SingleOrDefaultAsync(m => m.Id == matchId && m.TournamentId == id, ct);
        if (match == null || duty != null && !duty.Covers(match)) return false;
        h.Items[typeof(Match)] = match;
        return true;
    }

    private static async Task<IResult> Fixtures(int id, HttpContext h, LigaCupContext db, TournamentService service, CancellationToken ct)
    {
        var cup = (Tournament)h.Items[typeof(Tournament)]!;
        var duty = h.Items[typeof(MatchDuty)] as MatchDuty;
        var plan = await service.PlanningFor(id, ct);
        var categories = plan?.Offerings.Where(o => o.CompetitionId == id && o.Active).Select(o => o.Name).Distinct().ToArray();
        var category = categories is { Length: 1 } ? categories[0] : cup.Name;
        var fixtures = db.Matches.AsNoTracking().Where(m => m.TournamentId == id);
        if (duty != null)
        {
            // Only hydrate participants and events for the current grant. A concurrent
            // scope change also invalidates the previously loaded grant version.
            var grants = db.ActiveDuties().Where(d => d.Id == duty.Id && d.Version == duty.Version && d.UserId == duty.UserId);
            fixtures = fixtures.Where(m => grants.Any(d => d.TournamentId == m.TournamentId));
            if (!duty.Entire)
            {
                var ids = duty.Fixtures.Select(f => f.MatchId).ToArray();
                var labels = duty.Pitches.Where(p => p.Code.StartsWith("L:")).Select(p => p.Code[2..]).ToArray();
                var numbers = duty.Pitches.Where(p => p.Code.StartsWith("N:")).Select(p => int.Parse(p.Code[2..])).ToArray();
                fixtures = fixtures.Where(m => ids.Contains(m.Id) || (m.PitchLabel != null
                    ? labels.Contains(m.PitchLabel) : m.PitchNumber.HasValue && numbers.Contains(m.PitchNumber.Value)));
            }
        }
        var matches = await fixtures
            .Include(m => m.HomeTeam).Include(m => m.AwayTeam).Include(m => m.Events).OrderBy(m => m.Id).ToArrayAsync(ct);
        var now = db.Now();
        return Results.Ok(new { cup.Id, cup.Name, category, cup.PeriodCount, cup.PeriodDurationMinutes, cup.TrackMatchClock,
            cup.AllowTimeouts, cup.TrackCards, now, pitches = duty?.Pitches.Select(p => p.Code),
            matches = matches.Where(m => duty == null || duty.Covers(m)).Select(m => new {
                m.Id, m.Stage, m.Round, m.KickoffUtc, pitch = MatchDuty.Pitch(m), m.Status,
                home = m.HomeTeam?.Name, away = m.AwayTeam?.Name, m.HomeScore, m.AwayScore,
                m.HomePenalties, m.AwayPenalties, m.FinishedUtc,
                clock = MatchClock.Calculate(cup, m, now), revision = EditRevision.For(m, true),
                events = m.Events.Where(e => e.PlayerId == null && string.IsNullOrEmpty(e.Note))
                    .OrderByDescending(e => e.Id).Select(e => new { e.Id, e.Minute, e.Type, home = e.TeamId == m.HomeTeamId })
            }) });
    }

    private static async Task<IResult> Play(Command input, HttpContext h, LigaCupContext db, MatchService service, CancellationToken ct)
    {
        var cup = (Tournament)h.Items[typeof(Tournament)]!;
        var m = (Match)h.Items[typeof(Match)]!;
        EditingCommands.RequireRevision(input.Revision, EditRevision.For(m, true));
        if (m.Status is MatchStatus.Finished or MatchStatus.Postponed or MatchStatus.Abandoned) return Results.Forbid();
        if (m.HomeTeamId == null || m.AwayTeamId == null) return Results.BadRequest();
        var active = m.Status is MatchStatus.Live or MatchStatus.Paused or MatchStatus.HalfTime;
        var clock = MatchClock.Calculate(cup, m, db.Now());
        h.Items[typeof(Command)] = input;
        switch (input.Action)
        {
            case "start" when m.Status == MatchStatus.Scheduled:
            case "resume" when m.Status is MatchStatus.Paused or MatchStatus.HalfTime:
                await service.UpdateStatusAsync(m.Id, MatchStatus.Live, ct);
                break;
            case "pause" when m.Status == MatchStatus.Live && cup.AllowTimeouts:
                await service.UpdateStatusAsync(m.Id, MatchStatus.Paused, ct);
                break;
            case "interval" when m.Status == MatchStatus.Live && m.CurrentPeriod < cup.PeriodCount:
                await service.UpdateStatusAsync(m.Id, MatchStatus.HalfTime, ct);
                break;
            case "event" when active && input.Home is bool home && input.Event is MatchEventType type:
                if (type is not (MatchEventType.Goal or MatchEventType.PenaltyGoal or MatchEventType.OwnGoal or MatchEventType.PenaltyMissed)
                    && !(cup.TrackCards && type is MatchEventType.YellowCard or MatchEventType.RedCard)) return Results.BadRequest();
                if (m.HomeScore == int.MaxValue || m.AwayScore == int.MaxValue) return Results.BadRequest();
                await service.AddEventAsync(m.Id, new((home ? m.HomeTeamId : m.AwayTeamId).Value, null, type, clock.DisplayMinute, null), ct);
                break;
            case "undo" when active && input.EventId is int eventId:
                if (!await db.MatchEvents.AnyAsync(e => e.MatchId == m.Id && e.Id == eventId && e.PlayerId == null &&
                    (e.Note == null || e.Note == ""), ct)) return Results.BadRequest();
                await service.DeleteEventAsync(m.Id, eventId, ct);
                break;
            case "correct" when active && input.HomeScore is int a && input.AwayScore is int b:
                await service.UpdateScoreAsync(m.Id, new(a, b, null, null), ct);
                break;
            case "finish" when active:
                if (m.Stage != MatchStage.Group && m.HomeScore == m.AwayScore)
                {
                    if (input.HomePenalties is not >= 0 || input.AwayPenalties is not >= 0 ||
                        input.HomePenalties == input.AwayPenalties) return Results.BadRequest();
                    // One status change, one derived snapshot and one publication in the editing transaction.
                    m.HomePenalties = input.HomePenalties;
                    m.AwayPenalties = input.AwayPenalties;
                }
                else if (input.HomePenalties != null || input.AwayPenalties != null) return Results.BadRequest();
                await service.UpdateStatusAsync(m.Id, MatchStatus.Finished, ct);
                break;
            default: return Results.BadRequest();
        }
        // Never return the organizer's rich MatchDto or the full tournament graph.
        return Results.Ok(new { m.Id, revision = EditRevision.For(m, true) });
    }
}
