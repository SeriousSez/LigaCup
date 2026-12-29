using System.Text.Json;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Domain.Scheduling;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal static class SportingLog
{
    internal static async Task<Match?> Before(HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        if (!int.TryParse(h.Request.RouteValues["matchId"]?.ToString(), out var id)) return null;
        var match = await db.Matches.AsNoTracking().Include(m => m.Events).SingleOrDefaultAsync(m => m.Id == id, ct);
        if (match != null && h.Request.Headers.TryGetValue("If-Match", out var revision))
            EditingCommands.RequireRevision(revision, $"\"{EditRevision.For(match, true)}\"");
        return match;
    }

    private static string Snapshot(Match m) => JsonSerializer.Serialize(new {
        status = m.Status.ToString(), home = m.HomeScore, away = m.AwayScore,
        m.HomePenalties, m.AwayPenalties, m.CurrentPeriod, m.ClockStartedUtc, m.PeriodElapsedSeconds, m.StoppageMinutes,
        events = m.Events.Select(e => new { e.Id, e.TeamId, e.Minute, type = e.Type.ToString() })
    });

    internal static async Task Record(HttpContext h, LigaCupContext db, Match before, string key, CancellationToken ct)
    {
        var after = await db.Matches.AsNoTracking().Include(m => m.Events).SingleAsync(m => m.Id == before.Id, ct);
        if (before.Status == MatchStatus.Finished)
        {
            // Do not silently invalidate seeded tables or an already advanced bracket.
            if (before.Stage == MatchStage.Group)
            {
                if (await db.Matches.AnyAsync(m => m.TournamentId == before.TournamentId &&
                    m.Stage != MatchStage.Group && (m.HomeTeamId != null || m.AwayTeamId != null), ct))
                    throw new RequestConflictException("progressionLocked");
            }
            else if (before.GetWinnerTeamId() != after.GetWinnerTeamId())
            {
                var tie = FixtureGenerator.TieLabel(before.Stage, before.Round);
                var tokens = new[] { "Winner " + tie, "Loser " + tie };
                if (after.GetWinnerTeamId() == null || await db.Matches.AnyAsync(m =>
                    m.TournamentId == before.TournamentId && m.Id != before.Id &&
                    (tokens.Contains(m.HomePlaceholder) || tokens.Contains(m.AwayPlaceholder)), ct))
                    throw new RequestConflictException("progressionLocked");
            }
        }
        var duty = h.Items[typeof(MatchDuty)] as MatchDuty;
        var input = h.Items[typeof(MatchDay.Command)] as MatchDay.Command;
        var path = h.Request.Path.Value!.ToLowerInvariant();
        var operation = input?.Action == "event" ? input.Event!.Value.ToString() : input?.Action ??
            (path.Contains("/events") ? HttpMethods.IsDelete(h.Request.Method) ? "undo" : "event" :
            path.Contains("/stoppage") ? "stoppage" : path.Contains("/status") ? "status" : "correct");
        db.Add(new SportingEntry { OrganizationId = db.OrganizationScope!.Value, TournamentId = before.TournamentId,
            ActorId = db.ActorId!.Value, MatchId = before.Id, DutyId = duty?.Id, DutyVersion = duty?.Version,
            Command = key.Length == 0 ? Guid.NewGuid().ToString("D") : key, Operation = operation, AtUtc = db.Now(),
            Before = Snapshot(before), After = Snapshot(after) });
    }
}
