using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Mapping;
using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Domain.Scheduling;
using LigaCup.Domain.Standings;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Services;

public class TournamentService(LigaCupContext dbContext)
{
    public async Task<IReadOnlyList<TournamentSummaryDto>> GetAllAsync(CancellationToken cancellationToken = default, bool publishedOnly = false)
    {
        var tournaments = await (publishedOnly ? dbContext.PublishedTournaments : dbContext.Tournaments)
            .AsNoTracking()
            .OrderByDescending(tournament => tournament.Season)
            .ThenByDescending(tournament => tournament.CreatedUtc)
            .Select(tournament => new
            {
                Tournament = tournament,
                HasCategories = !publishedOnly && dbContext.Listings.Any(l => l.TournamentId == tournament.Id && l.Offerings.Any()),
                ParentSlug = publishedOnly ? null : dbContext.Listings.Where(l => l.Tournament.OrganizationId == tournament.OrganizationId &&
                    l.Offerings.Any(o => o.PreparedCompetition && o.CompetitionId == tournament.Id)).Select(l => l.Tournament.Slug).FirstOrDefault(),
                Publication = dbContext.Listings.Where(l => l.TournamentId == tournament.Id).Select(l => l.Publication).FirstOrDefault(),
                TeamCount = tournament.Teams.Count,
                MatchCount = tournament.Matches.Count
            })
            .ToListAsync(cancellationToken);

        return tournaments
            .Select(item => DtoMapper.ToSummary(item.Tournament, item.TeamCount, item.MatchCount) with { Publication = item.Publication, PlanningEventSlug = item.ParentSlug, HasParticipationCategories = item.HasCategories })
            .ToList();
    }

    public Task<Tournament?> LoadPublishedGraphAsync(string slug, CancellationToken ct) =>
        BuildGraphQuery(includeRoster: false).Where(t => dbContext.PublishedTournaments.Any(p => p.Id == t.Id)).FirstOrDefaultAsync(t => t.Slug == slug, ct);

    public Task<Tournament?> LoadGraphAsync(string slug, CancellationToken cancellationToken = default) =>
        BuildGraphQuery().FirstOrDefaultAsync(tournament => tournament.Slug == slug, cancellationToken);

    public Task<Tournament?> LoadGraphAsync(int id, CancellationToken cancellationToken = default) =>
        BuildGraphQuery().FirstOrDefaultAsync(tournament => tournament.Id == id, cancellationToken);

    private IQueryable<Tournament> BuildGraphQuery(bool includeRoster = true)
    {
        IQueryable<Tournament> query = dbContext.Tournaments;
        if (includeRoster) query = query.Include(t => t.Teams).ThenInclude(team => team.Players);
        // The roster include orders teams by key for the organizer and seeding queries.
        // Keep that input order for unresolved ties without loading private players.
        else query = query.Include(t => t.Teams.OrderBy(team => team.Id));
        return query
        .AsNoTracking()
        .AsSplitQuery()
        .Include(tournament => tournament.Groups)
        .Include(tournament => tournament.Teams).ThenInclude(team => team.Group)
        .Include(tournament => tournament.Matches).ThenInclude(match => match.Group)
        .Include(tournament => tournament.Matches).ThenInclude(match => match.HomeTeam)
        .Include(tournament => tournament.Matches).ThenInclude(match => match.AwayTeam)
        .Include(tournament => tournament.Matches).ThenInclude(match => match.Events).ThenInclude(matchEvent => matchEvent.Team)
        .Include(tournament => tournament.Matches).ThenInclude(match => match.Events).ThenInclude(matchEvent => matchEvent.Player);
    }

    public TournamentDetailDto BuildDetail(Tournament tournament, DateTime? atUtc = null)
    {
        var teams = tournament.Teams.OrderBy(team => team.SortOrder).ThenBy(team => team.Name).ToList();
        var matches = tournament.Matches
            .OrderBy(match => match.Stage)
            .ThenBy(match => match.KickoffUtc ?? DateTime.MaxValue)
            .ThenBy(match => match.Round)
            .ThenBy(match => match.SortOrder)
            .ThenBy(match => match.Id)
            .ToList();

        return new TournamentDetailDto(
            DtoMapper.ToSummary(tournament, teams.Count, matches.Count),
            tournament.Groups.OrderBy(group => group.SortOrder).ThenBy(group => group.Name).Select(DtoMapper.ToDto).ToList(),
            teams.Select(DtoMapper.ToDto).ToList(),
            matches.Select(match => DtoMapper.ToDto(match, tournament, atUtc)).ToList(),
            BuildTables(tournament),
            BuildBracket(tournament, atUtc),
            BuildTopScorers(tournament),
            RichHtml.Sanitize(tournament.Rules));
    }

    public IReadOnlyList<GroupTableDto> BuildTables(Tournament tournament)
    {
        var teams = tournament.Teams.ToList();
        var matches = tournament.Matches.ToList();
        var tables = new List<GroupTableDto>();

        if (tournament.Format == TournamentFormat.League || tournament.Groups.Count == 0)
        {
            // Ungrouped tournaments still get a single combined table.
            if (tournament.Format != TournamentFormat.KnockoutOnly && teams.Count > 0)
            {
                var rows = StandingsCalculator.Calculate(tournament, teams, matches);
                tables.Add(new GroupTableDto(null, "League table", rows.Select(DtoMapper.ToDto).ToList()));
            }

            return tables;
        }

        foreach (var group in tournament.Groups.OrderBy(group => group.SortOrder).ThenBy(group => group.Name))
        {
            var rows = StandingsCalculator.Calculate(tournament, teams, matches, group.Id);
            tables.Add(new GroupTableDto(group.Id, group.Name, rows.Select(DtoMapper.ToDto).ToList()));
        }

        return tables;
    }

    public IReadOnlyList<BracketMatchDto> BuildBracket(Tournament tournament, DateTime? atUtc = null) => tournament.Matches
        .Where(match => match.Stage != MatchStage.Group)
        .OrderBy(match => match.Stage)
        .ThenBy(match => match.Round)
        .Select(match => new BracketMatchDto(
            match.Stage,
            DtoMapper.ToStageName(match.Stage),
            DtoMapper.ToDto(match, tournament, atUtc)))
        .ToList();

    public IReadOnlyList<ScorerDto> BuildTopScorers(Tournament tournament)
    {
        if (!tournament.TrackPlayers)
        {
            return [];
        }

        var teamNames = tournament.Teams.ToDictionary(team => team.Id, team => team.Name);

        return tournament.Matches
            .SelectMany(match => match.Events)
            .Where(matchEvent => matchEvent.PlayerId is not null)
            .Where(matchEvent => matchEvent.Type is MatchEventType.Goal or MatchEventType.PenaltyGoal or MatchEventType.Assist)
            .GroupBy(matchEvent => matchEvent.PlayerId!.Value)
            .Select(group =>
            {
                var first = group.First();
                return new ScorerDto(
                    group.Key,
                    first.Player?.Name ?? "Unknown",
                    first.TeamId,
                    teamNames.TryGetValue(first.TeamId, out var name) ? name : string.Empty,
                    group.Count(matchEvent => matchEvent.Type is MatchEventType.Goal or MatchEventType.PenaltyGoal),
                    group.Count(matchEvent => matchEvent.Type == MatchEventType.Assist));
            })
            .Where(scorer => scorer.Goals > 0 || scorer.Assists > 0)
            .OrderByDescending(scorer => scorer.Goals)
            .ThenByDescending(scorer => scorer.Assists)
            .ThenBy(scorer => scorer.PlayerName)
            .ToList();
    }

    public async Task<Tournament> SaveTournamentAsync(int? id, SaveTournamentRequest request, CancellationToken cancellationToken = default)
    {
        RequestValidation.Text(request.Name, "name", 120, required: true);
        RequestValidation.EnumValue(request.Format, "format");
        RequestValidation.EnumValue(request.Status, "status");
        RequestValidation.EnumValue(request.PlayerRegistrationMode, "playerRegistrationMode");
        foreach (var rule in request.Tiebreakers ?? []) RequestValidation.EnumValue(rule, "tiebreakers");
        RequestValidation.Text(request.Location, "location", 160);
        RequestValidation.Text(request.Description, "description", 2000);
        RequestValidation.Text(request.Rules, "rules", 20000);
        RequestValidation.Text(request.Parking, "parking", 20000);
        var tournament = id is null
            ? new Tournament { OrganizationId = dbContext.OrganizationScope ?? throw new InvalidOperationException("Select an organization.") }
            : await dbContext.Tournaments.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
              ?? throw new KeyNotFoundException($"Tournament {id} was not found.");

        var priorOccupancy = FixtureSchedule.Occupancy(tournament);
        tournament.Name = request.Name.Trim();
        var slug = Slugify(string.IsNullOrWhiteSpace(request.Slug) ? request.Name : request.Slug);
        if (id.HasValue && IsEditorialSlug(slug) && tournament.Slug != slug)
            throw new RequestValidationException("slug", "This address belongs to a website page. Choose another tournament address.");
        tournament.Slug = slug;
        tournament.Description = request.Description;
        tournament.Rules = RichHtml.Sanitize(request.Rules);
        tournament.Parking = RichHtml.Sanitize(request.Parking);
        tournament.Location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
        tournament.TournamentDateUtc = request.TournamentDateUtc;
        if (id.HasValue && await dbContext.Listings.AnyAsync(l => l.TournamentId == id && !l.ResultsOnly
            && l.Publication == PublicationState.Published && (request.TournamentDateUtc == null || request.TournamentDateUtc > l.EndsUtc), cancellationToken))
            throw new RequestValidationException("tournamentDateUtc", "The published event requires a valid start and end date.");
        tournament.Season = request.Season;
        tournament.Format = request.Format;
        tournament.Status = request.Status;
        tournament.PointsForWin = request.PointsForWin;
        tournament.PointsForDraw = request.PointsForDraw;
        tournament.PointsForLoss = request.PointsForLoss;
        tournament.GroupRounds = Math.Clamp(request.GroupRounds, 1, 4);
        tournament.TeamsAdvancingPerGroup = Math.Max(0, request.TeamsAdvancingPerGroup);
        tournament.IncludeBestThirdPlaced = request.IncludeBestThirdPlaced;
        tournament.HasThirdPlacePlayOff = request.HasThirdPlacePlayOff;
        tournament.TrackPlayers = request.TrackPlayers;
        tournament.PlayerRegistrationMode = request.PlayerRegistrationMode;
        tournament.TrackCards = request.TrackCards;
        tournament.PeriodCount = Math.Clamp(request.PeriodCount, 1, 4);
        tournament.PeriodDurationMinutes = Math.Clamp(request.PeriodDurationMinutes, 1, 90);
        tournament.BreakDurationMinutes = Math.Clamp(request.BreakDurationMinutes, 0, 60);
        tournament.MatchIntervalMinutes = request.MatchIntervalMinutes is null
            ? null
            : Math.Clamp(request.MatchIntervalMinutes.Value, 0, 180);
        tournament.MatchesPerTimeSlot = Math.Clamp(request.MatchesPerTimeSlot, 1, 16);
        tournament.ShowMatchTimesOnly = request.ShowMatchTimesOnly ?? tournament.ShowMatchTimesOnly;
        tournament.HideMatchAddresses = request.HideMatchAddresses ?? tournament.HideMatchAddresses;
        tournament.TrackMatchClock = request.TrackMatchClock;
        tournament.AllowTimeouts = request.AllowTimeouts;
        tournament.UseStoppageTime = request.UseStoppageTime;
        tournament.UpdatedUtc = DateTime.UtcNow;

        if (request.Tiebreakers is { Count: > 0 })
        {
            tournament.TiebreakerOrder = string.Join(',', request.Tiebreakers);
        }

        if (id is null)
        {
            tournament.Slug = await EnsureUniqueSlugAsync(tournament.Slug, cancellationToken);
            dbContext.Tournaments.Add(tournament);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        if (id.HasValue && FixtureSchedule.Occupancy(tournament) > priorOccupancy)
            await ValidateScheduleAsync(tournament.Id, null, cancellationToken);
        return tournament;
    }

    public async Task<bool> DeleteTournamentAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.BeginWriteAsync(cancellationToken);
        var tournament = await dbContext.Tournaments.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (tournament is null)
        {
            return false;
        }

        if (await dbContext.Registrations.AnyAsync(r => r.TournamentId == id, cancellationToken))
            throw new RequestConflictException("registrationHistory");

        if (await dbContext.RegisteredTeams.AnyAsync(e => dbContext.Teams.Any(t => t.Id == e.SportingTeamId && t.TournamentId == id), cancellationToken))
            throw new RequestConflictException("withdrawFirst");

        if (tournament.FirstHomeTeamId != null)
        {
            tournament.FirstHomeTeamId = null;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        // Categories retain their prices and capacity when their optional sporting competition is removed.
        await dbContext.Set<ParticipationOffering>().Where(o => o.CompetitionId == tournament.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(o => o.CompetitionId, (int?)null), cancellationToken);
        // Scope was resolved above under the writer lock. Use the exact parent key for this set-based delete.
        await dbContext.Set<RegistrationConfirmation>().Where(p => p.TournamentId == tournament.Id).ExecuteDeleteAsync(cancellationToken);
        await dbContext.Matches.IgnoreQueryFilters().Where(m => m.TournamentId == tournament.Id).ExecuteDeleteAsync(cancellationToken);
        dbContext.Tournaments.Remove(tournament);
        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitOwnedAsync(cancellationToken);
        return true;
    }

    public async Task<TournamentGroup> SaveGroupAsync(int tournamentId, int? groupId, SaveGroupRequest request, CancellationToken cancellationToken = default)
    {
        await RequestValidation.Tournament(dbContext, tournamentId, cancellationToken);
        RequestValidation.Text(request.Name, "name", 60, required: true);
        var group = groupId is null
            ? new TournamentGroup { TournamentId = tournamentId }
            : await dbContext.Groups.FirstOrDefaultAsync(candidate => candidate.Id == groupId && candidate.TournamentId == tournamentId, cancellationToken)
              ?? throw new KeyNotFoundException($"Group {groupId} was not found.");

        group.Name = request.Name.Trim();
        group.SortOrder = request.SortOrder;

        if (groupId is null)
        {
            dbContext.Groups.Add(group);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return group;
    }

    public async Task<bool> DeleteGroupAsync(int tournamentId, int groupId, CancellationToken cancellationToken = default)
    {
        var group = await dbContext.Groups
            .FirstOrDefaultAsync(candidate => candidate.Id == groupId && candidate.TournamentId == tournamentId, cancellationToken);

        if (group is null)
        {
            return false;
        }

        dbContext.Groups.Remove(group);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<RosterCapacityDto> GetRosterCapacityAsync(Tournament tournament, CancellationToken ct)
    {
        // Use the same category as RequirePlaces, even when several categories link to this competition.
        var category = await (from o in CategoryCapacity.RosterCategories(dbContext)
                              join l in dbContext.Listings on o.ListingId equals l.Id
                              where o.CompetitionId == tournament.Id && l.Tournament.OrganizationId == tournament.OrganizationId
                              select new { o.Id, Limit = o.InheritCapacity ? l.DefaultCapacity : o.Capacity })
            .SingleOrDefaultAsync(ct);
        if (category == null) return new(tournament.Teams.Count, 0, null, null);

        var counts = await CategoryCapacity.Read(dbContext, [category.Id], dbContext.CapacityClock.GetUtcNow().UtcDateTime, ct);
        var places = counts.GetValueOrDefault(category.Id);
        return new(places.Occupied, places.Reserved, category.Limit, places.AvailableToNewTeams(category.Limit));
    }

    private async Task RequirePlaces(int tournamentId, int adding, CancellationToken ct)
    {
        var plans = await CompetitionListings(tournamentId, ct);
        foreach (var listing in plans)
            await CategoryCapacity.Reconcile(dbContext, listing, dbContext.CapacityClock.GetUtcNow().UtcDateTime, ct);
        var ids = await CategoryCapacity.RosterCategories(dbContext).Where(o => o.CompetitionId == tournamentId)
            .Select(o => o.Id).ToArrayAsync(ct);
        var counts = await CategoryCapacity.Read(dbContext, ids, dbContext.CapacityClock.GetUtcNow().UtcDateTime, ct);
        foreach (var listing in plans)
        foreach (var o in listing.Offerings.Where(o => ids.Contains(o.Id)))
        {
            var c = counts.GetValueOrDefault(o.Id);
            if (o.Limit(listing) is int max && adding > max - c.Used - c.Waiting)
                throw new RequestConflictException("Full");
        }
    }

    private async Task<int?> SquadLimit(int tournamentId, int? teamId, CancellationToken ct)
    {
        var linked = teamId == null ? null : await dbContext.RegisteredTeams
            .Where(e => e.SportingTeamId == teamId).Select(e => e.OfferingId).SingleOrDefaultAsync(ct);
        var owner = linked ?? await CategoryCapacity.RosterCategories(dbContext)
            .Where(o => o.CompetitionId == tournamentId).Select(o => (int?)o.Id).SingleOrDefaultAsync(ct);
        if (!owner.HasValue) return null;
        return await dbContext.Listings.SelectMany(l => l.Offerings.Where(o => o.Id == owner),
            (l, o) => o.InheritSquadLimit ? l.DefaultSquadLimit : o.SquadLimit).SingleOrDefaultAsync(ct);
    }

    public async Task<int> AddTeamsAsync(int id, BulkTeamsRequest request, CancellationToken ct)
    {
        await using var tx = await dbContext.BeginWriteAsync(ct);
        await RequestValidation.Tournament(dbContext, id, ct);
        if (request.Names is not { Length: > 0 and <= 100 } || request.Names.Any(n =>
            string.IsNullOrWhiteSpace(n) || n.Trim().Length > 120 || n.Trim().Any(char.IsControl)))
            throw new RequestValidationException("names", "invalid");
        var existing = await dbContext.Teams.Where(t => t.TournamentId == id).Select(t => new { t.Id, t.Name }).ToListAsync(ct);
        if (!existing.Select(t => t.Id).Order().SequenceEqual((request.ExistingTeamIds ?? []).Order()))
            throw new RequestConflictException("rosterChanged");
        var seen = existing.Select(t => t.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = request.Names.Select(n => n.Trim()).ToArray();
        if (names.Any(n => !seen.Add(n))) throw new RequestConflictException("nameConflict");
        await RequirePlaces(id, names.Length, ct);
        dbContext.Teams.AddRange(names.Select((name, i) => new Team { TournamentId = id, Name = name, SortOrder = existing.Count + i }));
        await dbContext.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return names.Length;
    }

    public async Task AllocateGroupsAsync(int id, AllocateGroupsRequest request, CancellationToken ct)
    {
        await using var tx = await dbContext.BeginWriteAsync(ct);
        var cup = await dbContext.Tournaments.Include(t => t.Teams).SingleOrDefaultAsync(t => t.Id == id, ct)
            ?? throw new KeyNotFoundException();
        if (cup.Revision != request.Revision || !cup.Teams.Select(t => t.Id).Order().SequenceEqual((request.TeamIds ?? []).Order())
            || await dbContext.Groups.AnyAsync(g => g.TournamentId == id, ct)
            || await dbContext.Matches.AnyAsync(m => m.TournamentId == id, ct) || cup.Status != TournamentStatus.Draft)
            throw new RequestConflictException("rosterChanged");
        RequestValidation.Require(cup.Format is TournamentFormat.GroupsOnly or TournamentFormat.GroupsThenKnockout
            && request.Count >= 1 && request.Count <= cup.Teams.Count / 2, "groups", "invalid");
        var groups = Enumerable.Range(1, request.Count).Select(n => new TournamentGroup
            { TournamentId = id, Name = n <= 26 ? ((char)('A' + n - 1)).ToString() : n.ToString(), SortOrder = n }).ToArray();
        dbContext.Groups.AddRange(groups);
        foreach (var (i, team) in cup.Teams.OrderBy(t => t.SortOrder).ThenBy(t => t.Id).Index())
            team.Group = groups[i % groups.Length];
        await dbContext.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
    }

    public async Task<Team> SaveTeamAsync(int tournamentId, int? teamId, SaveTeamRequest request, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.BeginWriteAsync(cancellationToken);
        await RequestValidation.Tournament(dbContext, tournamentId, cancellationToken);
        await RequestValidation.Group(dbContext, tournamentId, request.GroupId, cancellationToken);
        RequestValidation.Text(request.Name, "name", 120, required: true);
        RequestValidation.Text(request.ShortName, "shortName", 10);
        RequestValidation.Text(request.Manager, "manager", 120);
        RequestValidation.Text(request.ColorHex, "colorHex", 9);
        RequestValidation.Text(request.LogoUrl, "logoUrl", 500);
        var team = teamId is null
            ? new Team { TournamentId = tournamentId }
            : await dbContext.Teams.FirstOrDefaultAsync(candidate => candidate.Id == teamId && candidate.TournamentId == tournamentId, cancellationToken)
              ?? throw new KeyNotFoundException($"Team {teamId} was not found.");

        if (request.SquadSize != team.SquadSize)
        {
            if (teamId != null && await dbContext.RegisteredTeams.AnyAsync(e => e.SportingTeamId == teamId, cancellationToken))
                throw new RequestConflictException("correctRegistration");
            if (request.SquadSize is int size)
            {
                var limit = await SquadLimit(tournamentId, teamId, cancellationToken);
                RequestValidation.Require(size > 0 && !(size > limit) && (teamId == null ||
                    await dbContext.Players.CountAsync(p => p.TeamId == teamId, cancellationToken) <= size), "squadSize", "invalid");
            }
            team.SquadSize = request.SquadSize;
        }
        team.Name = request.Name.Trim();
        team.ShortName = request.ShortName?.Trim();
        team.ColorHex = request.ColorHex;
        team.LogoUrl = request.LogoUrl;
        team.Manager = request.Manager;
        team.GroupId = request.GroupId;
        team.PointsAdjustment = request.PointsAdjustment;

        if (teamId is null)
        {
            await RequirePlaces(tournamentId, 1, cancellationToken);
            dbContext.Teams.Add(team);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitOwnedAsync(cancellationToken);
        return team;
    }

    private Task<List<CommercialListing>> CompetitionListings(int id, CancellationToken ct) => dbContext.Listings
        .Include(l => l.Offerings).Where(l => l.Offerings.Any(o => o.CompetitionId == id)).ToListAsync(ct);

    public async Task AssignTeamGroupAsync(int tournamentId, int teamId, int? groupId, CancellationToken cancellationToken = default)
    {
        var team = await dbContext.Teams.FirstOrDefaultAsync(t => t.Id == teamId && t.TournamentId == tournamentId, cancellationToken)
            ?? throw new KeyNotFoundException($"Team {teamId} was not found in this tournament.");
        await RequestValidation.Group(dbContext, tournamentId, groupId, cancellationToken);
        // Deliberately update only membership, never client-supplied copies of team metadata.
        team.GroupId = groupId;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteTeamAsync(int tournamentId, int teamId, CancellationToken cancellationToken = default)
    {
        await using var tx = await dbContext.BeginWriteAsync(cancellationToken);
        var team = await dbContext.Teams
            .FirstOrDefaultAsync(candidate => candidate.Id == teamId && candidate.TournamentId == tournamentId, cancellationToken);

        if (team is null)
        {
            return false;
        }

        if (team.GroupId.HasValue) throw new RequestConflictException("sportGroup");
        if (await dbContext.RegisteredTeams.AnyAsync(e => e.SportingTeamId == teamId, cancellationToken))
            throw new RequestConflictException("withdrawFirst");
        var hasMatches = await dbContext.Matches
            .AnyAsync(match => match.HomeTeamId == teamId || match.AwayTeamId == teamId, cancellationToken);

        if (hasMatches)
        {
            throw new InvalidOperationException("Remove the team's fixtures before deleting the team.");
        }

        await dbContext.Tournaments.Where(t => t.Id == tournamentId && t.FirstHomeTeamId == teamId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FirstHomeTeamId, (int?)null), cancellationToken);
        dbContext.Teams.Remove(team);
        await dbContext.SaveChangesAsync(cancellationToken);
        foreach (var listing in await CompetitionListings(tournamentId, cancellationToken))
            await CategoryCapacity.Reconcile(dbContext, listing, dbContext.CapacityClock.GetUtcNow().UtcDateTime, cancellationToken);
        await tx.CommitOwnedAsync(cancellationToken);
        return true;
    }

    public async Task<Player> SavePlayerAsync(int? playerId, SavePlayerRequest request, CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        var targetTeam = await dbContext.Teams.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TeamId, cancellationToken);
        RequestValidation.Require(targetTeam is not null, "teamId", "The team does not exist.");
        RequestValidation.Text(request.Name, "name", 120, required: true);
        RequestValidation.Text(request.Position, "position", 40);
        RequestValidation.Require(request.ShirtNumber is null or >= 0, "shirtNumber", "Shirt number cannot be negative.");
        var player = playerId is null
            ? new Player()
            : await dbContext.Players.FirstOrDefaultAsync(candidate => candidate.Id == playerId, cancellationToken)
              ?? throw new KeyNotFoundException($"Player {playerId} was not found.");

        if (playerId == null || player.TeamId != request.TeamId)
        {
            var limit = await SquadLimit(targetTeam!.TournamentId, request.TeamId, cancellationToken);
            var count = await dbContext.Players.CountAsync(p => p.TeamId == request.TeamId, cancellationToken);
            RequestValidation.Require(!(count >= limit) && !(count >= targetTeam.SquadSize), "squadSize", "invalid");
        }
        if (playerId is not null && player.TeamId != request.TeamId)
        {
            var originalTournamentId = await dbContext.Teams.Where(t => t.Id == player.TeamId).Select(t => t.TournamentId).SingleAsync(cancellationToken);
            RequestValidation.Require(originalTournamentId == targetTeam!.TournamentId, "teamId", "A player cannot be moved to another tournament.");
            if (await dbContext.MatchEvents.AnyAsync(e => e.PlayerId == player.Id, cancellationToken))
                throw new RequestConflictException("A player with recorded match events cannot be moved to another team.");
            // TeamId participates in the event attribution key. EF tracks alternate keys as immutable.
            await dbContext.Players.IgnoreQueryFilters().Where(p => p.Id == player.Id && p.TeamId == player.TeamId).ExecuteUpdateAsync(
                setters => setters.SetProperty(p => p.TeamId, request.TeamId), cancellationToken);
            dbContext.Entry(player).State = EntityState.Detached;
            player = await dbContext.Players.SingleAsync(p => p.Id == playerId, cancellationToken);
        }

        player.TeamId = request.TeamId;
        player.Name = request.Name.Trim();
        player.ShirtNumber = request.ShirtNumber;
        player.Position = request.Position;
        player.IsActive = request.IsActive;

        if (playerId is null)
        {
            dbContext.Players.Add(player);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);
        return player;
    }

    public async Task<bool> DeletePlayerAsync(int playerId, CancellationToken cancellationToken = default)
    {
        var player = await dbContext.Players.FirstOrDefaultAsync(candidate => candidate.Id == playerId, cancellationToken);
        if (player is null)
        {
            return false;
        }

        dbContext.Players.Remove(player);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<CommercialListing?> PlanningFor(int tournamentId, CancellationToken ct) =>
        dbContext.Listings.Include(l => l.Offerings).Include(l => l.VenueVersion)
            .Where(l => (dbContext.OrganizationScope == null || l.Tournament.OrganizationId == dbContext.OrganizationScope)
                && (l.TournamentId == tournamentId || l.Offerings.Any(o => o.CompetitionId == tournamentId
                    && (o.PreparedCompetition || l.WizardStep > 0))))
            .OrderByDescending(l => l.Offerings.Any(o => o.PreparedCompetition && o.CompetitionId == tournamentId))
            .ThenByDescending(l => l.WizardStep > 0).ThenByDescending(l => l.TournamentId == tournamentId)
            .ThenBy(l => l.Id).FirstOrDefaultAsync(ct);

    public static string[] SelectedPitches(CommercialListing? plan) => plan?.SelectedPitches == null
        ? [] : System.Text.Json.JsonSerializer.Deserialize<string[]>(plan.SelectedPitches)!;

    // Check the final state inside the editing transaction, so a bulk swap can move both matches.
    internal async Task ValidateScheduleAsync(int id, HashSet<int>? changed, CancellationToken ct)
    {
        var plan = await PlanningFor(id, ct);
        if (plan == null) return;
        var pitches = new TournamentPitches(plan, id);
        if (plan.WizardStep == 0 && !pitches.RequiresSelection) return;
        var ids = plan.Offerings.Select(o => o.CompetitionId).Append(id).Append(plan.TournamentId).ToArray();
        var rows = await dbContext.Matches.AsNoTracking().Include(m => m.Tournament)
            .Where(m => ids.Contains(m.TournamentId) && m.KickoffUtc.HasValue).OrderBy(m => m.KickoffUtc).ToArrayAsync(ct);
        bool Check(Match m) => m.TournamentId == id && (changed == null || changed.Contains(m.Id));
        for (var i = 0; i < rows.Length; i++)
        {
            var a = rows[i];
            if (Check(a)) pitches.Validate(a.PitchLabel, a.PitchNumber);
            if (Check(a) && a.KickoffUtc!.Value.AddMinutes(a.Tournament!.ScheduledMatchDurationMinutes) > plan.EndsUtc)
                throw new RequestValidationException("endsUtc", "Extend the event or move the match.");
            var until = a.KickoffUtc!.Value.AddMinutes(FixtureSchedule.Occupancy(a.Tournament!));
            for (var j = i + 1; j < rows.Length && rows[j].KickoffUtc < until; j++)
                if ((Check(a) || Check(rows[j])) && FixtureSchedule.Conflict(a, rows[j]))
                    throw new RequestConflictException("scheduleOverlap");
        }
    }

    public async Task<int> GenerateFixturesAsync(int tournamentId, GenerateFixturesRequest request, CancellationToken cancellationToken = default)
    {
        var tournament = await dbContext.Tournaments
            .Include(candidate => candidate.Groups)
            .Include(candidate => candidate.Teams)
            .Include(candidate => candidate.Matches)
            .FirstOrDefaultAsync(candidate => candidate.Id == tournamentId, cancellationToken)
            ?? throw new KeyNotFoundException($"Tournament {tournamentId} was not found.");

        RequestValidation.Require(request.FirstHomeTeamId is null || tournament.Teams.Any(t => t.Id == request.FirstHomeTeamId),
            "firstHomeTeamId", "The first home team must belong to this tournament.");
        RequestValidation.Require(request.ByeTeamIds is null || request.ByeTeamIds.All(id => id is null || tournament.Teams.Any(t => t.Id == id)),
            "byeTeamIds", "Bye teams must belong to this tournament.");

        var firstHomeTeamId = request.FirstHomeTeamId is not null && tournament.Teams.Any(team => team.Id == request.FirstHomeTeamId)
            ? request.FirstHomeTeamId
            : null;
        tournament.FirstHomeTeamId = firstHomeTeamId;

        var plan = await PlanningFor(tournamentId, cancellationToken);
        var pitches = new TournamentPitches(plan, tournamentId);
        pitches.RequireAvailable();
        if (plan is { WizardStep: > 0 })
        {
            RequestValidation.Require(tournament.Teams.Count >= 2 && tournament.TournamentDateUtc.HasValue, "scheduleTeams", "Set a start and add at least two teams.");
            if (request.IncludeGroupStage && tournament.Groups.Count > 0 &&
                tournament.Format is TournamentFormat.GroupsOnly or TournamentFormat.GroupsThenKnockout)
                RequestValidation.Require(tournament.Teams.All(t => t.GroupId.HasValue)
                    && tournament.Groups.All(g => tournament.Teams.Count(t => t.GroupId == g.Id) >= 2),
                    "scheduleGroups", "Assign all teams and add at least two per group.");
        }
        var generated = new List<Match>();

        List<Match> GenerateGroup(TournamentGroup group, IReadOnlyList<Team> teams)
        {
            try
            {
                return FixtureGenerator.GenerateGroupFixtures(tournament, group, teams, request.ByeTeamIds, firstHomeTeamId, request.TeamsSittingOut);
            }
            catch (ArgumentException error) when (error.ParamName is "byeTeamIds" or "firstHomeTeamId")
            {
                throw new RequestValidationException(error.ParamName, error.Message);
            }
        }

        if (request.IncludeGroupStage && tournament.Format != TournamentFormat.KnockoutOnly)
        {
            if (tournament.Format == TournamentFormat.League || tournament.Groups.Count == 0)
            {
                // No groups configured, so treat the whole field as one league.
                var placeholder = new TournamentGroup { Id = 0, TournamentId = tournament.Id, Name = "League" };
                generated.AddRange(GenerateGroup(placeholder, tournament.Teams.OrderBy(team => team.SortOrder).ToList())
                    .Select(match =>
                    {
                        match.GroupId = null;
                        return match;
                    }));
            }
            else
            {
                foreach (var group in tournament.Groups.OrderBy(group => group.SortOrder))
                {
                    var groupTeams = tournament.Teams
                        .Where(team => team.GroupId == group.Id)
                        .OrderBy(team => team.SortOrder)
                        .ThenBy(team => team.Name)
                        .ToList();

                    generated.AddRange(GenerateGroup(group, groupTeams));
                }
            }
        }

        if (request.IncludeKnockoutStage
            && tournament.Format is TournamentFormat.GroupsThenKnockout or TournamentFormat.KnockoutOnly)
        {
            var slots = tournament.Format == TournamentFormat.KnockoutOnly
                ? tournament.Teams.Count
                : Math.Max(tournament.Groups.Count, 1) * tournament.TeamsAdvancingPerGroup;

            generated.AddRange(FixtureGenerator.GenerateKnockoutBracket(tournament, slots));
        }

        if (plan is { WizardStep: > 0 } && generated.Count == 0)
            throw new RequestValidationException("scheduleFormat", "Select stages compatible with the competition format.");
        if (request.ReplaceExisting)
        {
            var supportsKnockoutStage = tournament.Format is TournamentFormat.GroupsThenKnockout or TournamentFormat.KnockoutOnly;
            var doomed = tournament.Matches
                .Where(match => (request.IncludeGroupStage && match.Stage == MatchStage.Group)
                    || ((request.IncludeKnockoutStage || !supportsKnockoutStage) && match.Stage != MatchStage.Group))
                .ToList();

            if (doomed.Any(m => m.Status != MatchStatus.Scheduled || m.StartedUtc != null || m.HomeScore != 0
                || m.AwayScore != 0 || m.HomePenalties != null || m.AwayPenalties != null)
                || await dbContext.MatchEvents.AnyAsync(e => doomed.Select(m => m.Id).Contains(e.MatchId), cancellationToken))
                throw new RequestConflictException("sportResults");
            dbContext.Matches.RemoveRange(doomed);
        }

        var completedExisting = 0;
        var removedPartialFixtures = new List<Match>();
        if (!request.ReplaceExisting)
        {
            (generated, completedExisting, removedPartialFixtures) = MergeExistingGroupFixtures(tournament.Matches, generated);
        }

        var changed = tournament.Matches.Where(m => dbContext.Entry(m).State == EntityState.Modified || removedPartialFixtures.Contains(m)).ToList();
        if (changed.Any(m => m.Status != MatchStatus.Scheduled || m.StartedUtc != null || m.HomeScore != 0
            || m.AwayScore != 0 || m.HomePenalties != null || m.AwayPenalties != null)
            || changed.Count > 0 && await dbContext.MatchEvents.AnyAsync(e => changed.Select(m => m.Id).Contains(e.MatchId), cancellationToken))
            throw new RequestConflictException("sportResults");
        var selected = pitches.Labels;
        var reserved = tournament.Matches.Where(m => !removedPartialFixtures.Contains(m)
            && dbContext.Entry(m).State != EntityState.Deleted).Select(m => (m, FixtureSchedule.Occupancy(tournament))).ToList();
        if (plan != null && (selected.Length > 0 || plan.WizardStep > 0))
        {
            var siblings = plan.Offerings.Select(o => o.CompetitionId).Append(plan.TournamentId).ToArray();
            var other = await dbContext.Matches.Include(m => m.Tournament).Where(m => m.TournamentId != tournamentId
                && siblings.Contains(m.TournamentId) && m.KickoffUtc != null).ToListAsync(cancellationToken);
            reserved.AddRange(other.Select(m => (m, FixtureSchedule.Occupancy(m.Tournament!))));
        }
        foreach (var (match, _) in reserved.Where(r => r.m.TournamentId == tournamentId && r.m.KickoffUtc.HasValue))
            pitches.Validate(match.PitchLabel, match.PitchNumber);
        FixtureSchedule.Assign(tournament, generated, selected, reserved, pitches.Suitable);

        if (plan?.EndsUtc is DateTime end && generated.Any(m => m.KickoffUtc?.AddMinutes(tournament.ScheduledMatchDurationMinutes) > end))
            throw new RequestValidationException("endsUtc", "The matches exceed the event time. Add pitches or extend the event.");
        dbContext.Matches.RemoveRange(removedPartialFixtures);
        dbContext.Matches.AddRange(generated);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (completedExisting > 0) await ValidateScheduleAsync(tournamentId, changed.Select(m => m.Id).ToHashSet(), cancellationToken);
        return generated.Count + completedExisting;
    }

    private static (List<Match> Remaining, int Completed, List<Match> RemovedPartials) MergeExistingGroupFixtures(
        IEnumerable<Match> existing,
        IEnumerable<Match> generated)
    {
        var partialFixtures = existing
            .Where(match => match.Stage == MatchStage.Group && (match.HomeTeamId is null || match.AwayTeamId is null))
            .ToList();
        var existingPairCounts = existing
            .Where(match => match.Stage == MatchStage.Group && match.HomeTeamId is not null && match.AwayTeamId is not null)
            .GroupBy(match => PairKey(match.HomeTeamId!.Value, match.AwayTeamId!.Value))
            .ToDictionary(group => group.Key, group => group.Count());
        var existingKnockoutKeys = existing
            .Where(match => match.Stage != MatchStage.Group)
            .Select(match => (match.Stage, match.Round))
            .ToHashSet();
        var occupiedTeamIdsByRound = existing
            .Where(match => match.Stage == MatchStage.Group)
            .GroupBy(match => (match.GroupId, match.Round))
            .ToDictionary(
                group => group.Key,
                group => group.SelectMany(match => new[] { match.HomeTeamId, match.AwayTeamId })
                    .Where(teamId => teamId.HasValue)
                    .Select(teamId => teamId!.Value)
                    .ToHashSet());

        var remaining = new List<Match>();
        var removedPartials = new List<Match>();
        var completed = 0;
        foreach (var match in generated)
        {
            if (match.Stage != MatchStage.Group || match.HomeTeamId is null || match.AwayTeamId is null)
            {
                if (match.Stage != MatchStage.Group && !existingKnockoutKeys.Add((match.Stage, match.Round)))
                {
                    continue;
                }

                remaining.Add(match);
                continue;
            }

            var key = PairKey(match.HomeTeamId.Value, match.AwayTeamId.Value);
            if (existingPairCounts.TryGetValue(key, out var count) && count > 0)
            {
                existingPairCounts[key] = count - 1;
                var redundantPartial = partialFixtures.FirstOrDefault(candidate =>
                    candidate.GroupId == match.GroupId &&
                    candidate.Round == match.Round &&
                    (candidate.HomeTeamId is null || candidate.HomeTeamId == match.HomeTeamId) &&
                    (candidate.AwayTeamId is null || candidate.AwayTeamId == match.AwayTeamId));
                if (redundantPartial is not null)
                {
                    partialFixtures.Remove(redundantPartial);
                    removedPartials.Add(redundantPartial);
                }

                continue;
            }

            var roundKey = (match.GroupId, match.Round);
            var occupiedTeamIds = occupiedTeamIdsByRound.GetValueOrDefault(roundKey) ?? [];
            var partialFixture = partialFixtures.FirstOrDefault(candidate =>
                candidate.GroupId == match.GroupId &&
                candidate.Round == match.Round &&
                (candidate.HomeTeamId is null || candidate.HomeTeamId == match.HomeTeamId) &&
                (candidate.AwayTeamId is null || candidate.AwayTeamId == match.AwayTeamId));
            if (partialFixture is not null)
            {
                partialFixtures.Remove(partialFixture);
                partialFixture.HomeTeamId = match.HomeTeamId;
                partialFixture.AwayTeamId = match.AwayTeamId;
                occupiedTeamIds.Add(match.HomeTeamId.Value);
                occupiedTeamIds.Add(match.AwayTeamId.Value);
                occupiedTeamIdsByRound[roundKey] = occupiedTeamIds;
                completed++;
            }
            else if (occupiedTeamIds.Contains(match.HomeTeamId.Value) || occupiedTeamIds.Contains(match.AwayTeamId.Value))
            {
                continue;
            }
            else
            {
                remaining.Add(match);
                occupiedTeamIds.Add(match.HomeTeamId.Value);
                occupiedTeamIds.Add(match.AwayTeamId.Value);
                occupiedTeamIdsByRound[roundKey] = occupiedTeamIds;
            }
        }

        return (remaining, completed, removedPartials);
    }

    private static (int Low, int High) PairKey(int firstTeamId, int secondTeamId) =>
        firstTeamId < secondTeamId ? (firstTeamId, secondTeamId) : (secondTeamId, firstTeamId);

    private static bool IsEditorialSlug(string slug) => slug is "about" or "om-liga-cup" or "contact" or "kontakt";

    private async Task<string> EnsureUniqueSlugAsync(string slug, CancellationToken cancellationToken)
    {
        var candidate = slug;
        var suffix = 2;

        while (IsEditorialSlug(candidate) || await dbContext.Tournaments.IgnoreQueryFilters().AnyAsync(tournament => tournament.Slug == candidate, cancellationToken))
        {
            candidate = $"{slug}-{suffix++}";
        }

        return candidate;
    }

    public static string Slugify(string value)
    {
        var builder = new System.Text.StringBuilder();
        var previousWasDash = false;

        foreach (var character in value.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(character);
                previousWasDash = false;
            }
            else if (!previousWasDash && builder.Length > 0)
            {
                builder.Append('-');
                previousWasDash = true;
            }
        }

        return builder.ToString().Trim('-') is { Length: > 0 } slug ? slug : "tournament";
    }
}
