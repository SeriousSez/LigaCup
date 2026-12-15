using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;

namespace LigaCup.Domain.Scheduling;

public static class FixtureSchedule
{
    public static int Occupancy(Tournament cup) => cup.ScheduledMatchDurationMinutes + (cup.MatchIntervalMinutes ?? 0);

    public static bool Conflict(Match a, Match b) =>
        (a.PitchLabel != null && b.PitchLabel != null
            ? string.Equals(a.PitchLabel, b.PitchLabel, StringComparison.OrdinalIgnoreCase)
            : a.PitchNumber != null && a.PitchNumber == b.PitchNumber)
        || a.HomeTeamId.HasValue && (a.HomeTeamId == b.HomeTeamId || a.HomeTeamId == b.AwayTeamId)
        || a.AwayTeamId.HasValue && (a.AwayTeamId == b.HomeTeamId || a.AwayTeamId == b.AwayTeamId);

    public static void Assign(Tournament cup, IEnumerable<Match> matches, IReadOnlyList<string> labels,
        IEnumerable<(Match Match, int Minutes)> existing, IReadOnlyList<int>? suitable = null)
    {
        if (cup.TournamentDateUtc is not DateTime start) return;
        var interval = Occupancy(cup);
        var capacity = Math.Max(1, cup.MatchesPerTimeSlot);
        var pitches = labels.Count > 0 && suitable != null ? suitable :
            Enumerable.Range(1, labels.Count == 0 ? capacity : labels.Count).ToArray();
        if (pitches.Count == 0) throw new ArgumentException("No suitable pitch.", nameof(suitable));
        var reserved = existing.Where(r => r.Match.KickoffUtc.HasValue).ToList();
        // Each knockout stage starts after the preceding stage has cleared the pitches.
        foreach (var round in matches.GroupBy(m => (m.Stage, Round: m.Stage == MatchStage.Group ? m.Round : 0))
            .OrderBy(g => g.Key.Stage).ThenBy(g => g.Key.Round))
        {
            var remaining = round.ToList();
            while (remaining.Count > 0)
            {
                var end = start.AddMinutes(interval);
                var busy = reserved.Where(r => r.Match.KickoffUtc < end && r.Match.KickoffUtc!.Value.AddMinutes(r.Minutes) > start)
                    .Select(r => r.Match).ToList();
                var placed = busy.Count(m => m.TournamentId == cup.Id && m.KickoffUtc == start);
                foreach (var pitch in pitches)
                {
                    if (placed >= capacity) break;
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
                    reserved.Add((match, interval));
                    placed++;
                }
                start = start.AddMinutes(interval);
            }
        }
    }
}
