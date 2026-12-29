using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;

namespace LigaCup.API.Endpoints;

// Shared by snapshots and pushes, including the second copy of knockout matches.
internal static class PublicSport
{
    internal static TournamentSummaryDto Summary(TournamentSummaryDto cup) => cup with
    {
        Publication = PublicationState.Published,
        Location = cup.HideMatchAddresses ? null : cup.Location
    };

    private static MatchDto Match(MatchDto match, bool hide, bool players) => match with
    {
        Notes = null,
        Venue = hide ? null : match.Venue,
        Events = match.Events.Select(e => e with
        {
            Note = null,
            PlayerName = players ? e.PlayerName : null,
            PlayerId = players ? e.PlayerId : null
        }).ToArray()
    };

    internal static TournamentDetailDto Detail(TournamentDetailDto detail)
    {
        var cup = detail.Tournament;
        var matches = detail.Matches.ToDictionary(m => m.Id, m => Match(m, cup.HideMatchAddresses, cup.TrackPlayers));
        return detail with
        {
            Tournament = Summary(cup),
            Teams = detail.Teams.Select(team => team with { Manager = null, Players = [], SquadSize = null }).ToArray(),
            Matches = detail.Matches.Select(m => matches[m.Id]).ToArray(),
            Bracket = detail.Bracket.Select(b => b with { Match = matches[b.Match.Id] }).ToArray(),
            RosterCapacity = null
        };
    }

    internal static LiveUpdateDto Update(LiveUpdateDto update, bool hide, bool players) => update with
    {
        Match = Match(update.Match, hide, players),
        Bracket = update.Bracket.Select(b => b with { Match = Match(b.Match, hide, players) }).ToArray(),
        TopScorers = players ? update.TopScorers : []
    };
}
