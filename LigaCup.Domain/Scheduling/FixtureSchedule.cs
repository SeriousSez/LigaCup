using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;

namespace LigaCup.Domain.Scheduling;

public static class FixtureSchedule
{
    public static void Assign(Tournament cup, IEnumerable<Match> matches, IReadOnlyList<string> labels,
        IEnumerable<(Match Match, int Minutes)> existing)
    {
        if (cup.TournamentDateUtc is not DateTime start) return;
        var minutes = cup.ScheduledMatchDurationMinutes;
        var interval = minutes + (cup.MatchIntervalMinutes ?? 0);
        var capacity = labels.Count == 0 ? Math.Max(1, cup.MatchesPerTimeSlot) : Math.Min(labels.Count, Math.Max(1, cup.MatchesPerTimeSlot));
        var reserved = existing.Where(r => r.Match.KickoffUtc.HasValue).ToList();
        foreach (var round in matches.Where(m => m.Stage == MatchStage.Group).GroupBy(m => m.Round).OrderBy(g => g.Key))
        {
            var remaining = round.ToList();
            while (remaining.Count > 0)
            {
                var end = start.AddMinutes(minutes);
                var busy = reserved.Where(r => r.Match.KickoffUtc < end && r.Match.KickoffUtc!.Value.AddMinutes(r.Minutes) > start)
                    .Select(r => r.Match).ToList();
                foreach (var pitch in Enumerable.Range(1, capacity))
                {
                    var label = labels.Count == 0 ? null : labels[pitch - 1];
                    if (busy.Any(m => m.PitchLabel != null && label != null
                            ? string.Equals(m.PitchLabel, label, StringComparison.OrdinalIgnoreCase) : m.PitchNumber == pitch)) continue;
                    var match = remaining.FirstOrDefault(m => !busy.Any(b => b.HomeTeamId.HasValue &&
                        (b.HomeTeamId == m.HomeTeamId || b.HomeTeamId == m.AwayTeamId) || b.AwayTeamId.HasValue &&
                        (b.AwayTeamId == m.HomeTeamId || b.AwayTeamId == m.AwayTeamId)));
                    if (match == null) break;
                    match.PitchNumber = pitch;
                    match.PitchLabel = label;
                    match.KickoffUtc = start;
                    remaining.Remove(match);
                    busy.Add(match);
                    reserved.Add((match, minutes));
                }
                start = start.AddMinutes(interval);
            }
        }
    }
}
