using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Domain.Standings;
using LigaCup.Domain.Timing;
using LigaCup.ApplicationService.Security;

namespace LigaCup.ApplicationService.Mapping;

public static class DtoMapper
{
    public static TournamentSummaryDto ToSummary(Tournament tournament, int teamCount, int matchCount) => new(
        tournament.Id,
        tournament.Name,
        tournament.Slug,
        tournament.Description,
        RichHtml.Sanitize(tournament.Rules),
        RichHtml.Sanitize(tournament.Parking),
        tournament.Location,
        tournament.TournamentDateUtc,
        tournament.Season,
        tournament.Format,
        tournament.Status,
        tournament.TrackPlayers,
        tournament.PlayerRegistrationMode,
        tournament.TrackCards,
        tournament.PeriodCount,
        tournament.PeriodDurationMinutes,
        tournament.BreakDurationMinutes,
        tournament.MatchIntervalMinutes,
        tournament.MatchesPerTimeSlot,
        tournament.ShowMatchTimesOnly,
        tournament.HideMatchAddresses,
        tournament.FirstHomeTeamId,
        tournament.TrackMatchClock,
        tournament.AllowTimeouts,
        tournament.UseStoppageTime,
        tournament.PointsForWin,
        tournament.PointsForDraw,
        tournament.PointsForLoss,
        tournament.GroupRounds,
        tournament.TeamsAdvancingPerGroup,
        tournament.IncludeBestThirdPlaced,
        tournament.HasThirdPlacePlayOff,
        tournament.GetTiebreakers(),
        teamCount,
        matchCount) { Revision = tournament.Revision };

    public static GroupDto ToDto(TournamentGroup group) => new(group.Id, group.Name, group.SortOrder);

    public static PlayerDto ToDto(Player player) =>
        new(player.Id, player.TeamId, player.Name, player.ShirtNumber, player.Position, player.IsActive) { Revision = player.Revision };

    public static TeamDto ToDto(Team team) => new(
        team.Id,
        team.Name,
        team.ShortName,
        team.ColorHex,
        team.LogoUrl,
        team.Manager,
        team.GroupId,
        team.Group?.Name,
        team.PointsAdjustment,
        team.Players.OrderBy(player => player.ShirtNumber ?? int.MaxValue).ThenBy(player => player.Name).Select(ToDto).ToList()) { SquadSize = team.SquadSize, Revision = team.Revision };

    public static MatchDto ToDto(Match match, Tournament tournament, DateTime? atUtc = null)
    {
        var events = match.Events
            .OrderBy(matchEvent => matchEvent.Minute)
            .ThenBy(matchEvent => matchEvent.Id)
            .Select(matchEvent => new MatchEventDto(
                matchEvent.Id,
                matchEvent.MatchId,
                matchEvent.TeamId,
                matchEvent.Team?.Name ?? string.Empty,
                matchEvent.PlayerId,
                matchEvent.Player?.Name,
                matchEvent.Type,
                matchEvent.Minute,
                matchEvent.Note))
            .ToList();

        return new MatchDto(
            match.Id,
            match.TournamentId,
            match.GroupId,
            match.Group?.Name,
            match.Stage,
            match.Round,
            match.SortOrder,
            match.HomeTeamId,
            match.HomeTeam?.Name ?? match.HomePlaceholder ?? "TBD",
            match.HomeTeam?.ShortName,
            match.HomeTeam?.LogoUrl,
            match.AwayTeamId,
            match.AwayTeam?.Name ?? match.AwayPlaceholder ?? "TBD",
            match.AwayTeam?.ShortName,
            match.AwayTeam?.LogoUrl,
            match.KickoffUtc,
            match.KickoffUtc?.AddMinutes(tournament.ScheduledMatchDurationMinutes),
            match.PitchNumber,
            match.Venue,
            match.Status,
            match.HomeScore,
            match.AwayScore,
            match.HomePenalties,
            match.AwayPenalties,
            ToClockDto(tournament, match, atUtc ?? DateTime.UtcNow),
            match.Notes,
            events)
        {
            PitchLabel = match.PitchLabel,
            Revision = match.Revision,
            LiveRevision = EditRevision.For(match, true),
            WinnerTeamId = match.GetWinnerTeamId(),
            Tie = match.Stage == MatchStage.Group ? null : LigaCup.Domain.Scheduling.FixtureGenerator.TieLabel(match.Stage, match.Round),
            HomeSource = match.HomePlaceholder,
            AwaySource = match.AwayPlaceholder
        };
    }

    private static MatchClockDto ToClockDto(Tournament tournament, Match match, DateTime atUtc)
    {
        var state = MatchClock.Calculate(tournament, match, atUtc);

        return new MatchClockDto(
            state.Period,
            match.PeriodElapsedSeconds,
            match.ClockStartedUtc,
            state.IsRunning,
            match.StoppageMinutes,
            state.DisplayMinute,
            state.StoppageShown);
    }

    public static StandingRowDto ToDto(StandingRow row) => new(
        row.Position,
        row.TeamId,
        row.TeamName,
        row.ShortName,
        row.LogoUrl,
        row.Played,
        row.Won,
        row.Drawn,
        row.Lost,
        row.GoalsFor,
        row.GoalsAgainst,
        row.GoalDifference,
        row.Points,
        row.YellowCards,
        row.RedCards,
        row.Form,
        row.IsQualifying);

    public static string ToStageName(MatchStage stage) => stage switch
    {
        MatchStage.Group => "Group stage",
        MatchStage.RoundOf32 => "Round of 32",
        MatchStage.RoundOf16 => "Round of 16",
        MatchStage.QuarterFinal => "Quarter-final",
        MatchStage.SemiFinal => "Semi-final",
        MatchStage.ThirdPlacePlayOff => "Third place play-off",
        MatchStage.Final => "Final",
        _ => stage.ToString()
    };
}
