using System.Text.Json;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static LigaCup.API.Endpoints.RegistrationEndpoints;

namespace LigaCup.API.Endpoints;

public record ClubLocation(string DisplayName, string? Locality, string Country, double? Latitude, double? Longitude, string? PlaceId);
public record TeamProfile(string Club, string Name, string? TeamType, string Country, string? PlayingFormat,
    string? Level, int? SquadSize, int Version = 0, string? AgeGroup = null, ClubLocation? Location = null);
public record TeamVersion(int Version);
public record ParticipantDecision(string Action, AllocationStatus Expected);

internal static class ManagedTeams
{
    internal static void MapManagedTeams(this RouteGroupBuilder mine)
    {
        var group = mine.MapGroup("");
        group.AddEndpointFilter((context, next) => context.HttpContext.Account().VerifiedUtc == null
            ? ValueTask.FromResult<object?>(Results.Forbid()) : next(context));
        group.MapGet("/teams", Teams);
        group.MapPost("/teams", Create);
        group.MapPut("/teams/{id:int}", Update);
        group.MapPost("/teams/{id:int}/archive", Archive);
        group.MapPost("/teams/{id:int}/members/{memberId:int}/remove", RemoveManager);
        group.MapGet("/entries", Entries);
        group.MapPost("/entries/{id:int}", Decide);
    }

    internal static ManagedTeam Build(TeamProfile? input, string key, DateTime now)
    {
        var team = new ManagedTeam { CreationKey = key, CreatedUtc = now };
        Apply(team, input);
        return team;
    }

    private static readonly Dictionary<string, string[]> Options = LoadOptions();

    private static Dictionary<string, string[]> LoadOptions()
    {
        using var stream = typeof(ManagedTeams).Assembly.GetManifestResourceStream("LigaCup.PlayingOptions")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    }

    private static string? Option(string? input, string? original, string field, int length, string catalogue)
    {
        // Pre-catalogue values may survive an unrelated edit, but cannot be introduced anew.
        if (input == original) return original;
        var value = Text(input, field, length, false);
        if (value != null && !Options[catalogue].Contains(value))
            throw new RequestValidationException(field, "invalid");
        return value;
    }

    internal static bool IsYouthGroup(string? value) => value != null && Options["ageGroups"].Contains(value);

    private static void Apply(ManagedTeam team, TeamProfile? input)
    {
        if (input == null) throw new RequestValidationException("team", "required");
        team.Club = Text(input.Club, "club", 120)!;
        team.Name = Text(input.Name, "teamName", 120)!;
        team.Country = Country(input.Country);
        if (input.SquadSize is <= 0) throw new RequestValidationException("squadSize", "invalid");
        // Only a previously unclassified profile may remain unclassified.
        var valid = input.TeamType switch
        {
            "Youth" => IsYouthGroup(input.AgeGroup),
            "Senior" => input.AgeGroup == null,
            null => team.Version > 0 && team.TeamType == null && input.AgeGroup == null,
            _ => false
        };
        if (!valid) throw new RequestValidationException("teamType", "invalid");
        team.TeamType = input.TeamType;
        team.AgeGroup = input.AgeGroup;

        var place = input.Location;
        if (place != null && (Country(place.Country) != team.Country ||
            !Discovery.ValidPoint(place.Latitude, place.Longitude) ||
            (place.PlaceId != null && (place.Latitude != null || string.IsNullOrWhiteSpace(place.PlaceId)))))
            throw new RequestValidationException("location", "invalid");
        team.LocationName = Text(place?.DisplayName, "location", 120, place != null);
        team.Locality = Text(place?.Locality, "locality", 120, false);
        team.PlaceId = Text(place?.PlaceId, "placeId", 512, false);
        team.Latitude = place?.Latitude;
        team.Longitude = place?.Longitude;
        team.SquadSize = input.SquadSize;
        team.Level = Option(input.Level, team.Level, "level", 60, "playingLevels");
        team.PlayingFormat = Option(input.PlayingFormat, team.PlayingFormat, "playingFormat", 40, "playingFormats");
    }

    internal static string Snapshot(ManagedTeam t) => JsonSerializer.Serialize(new
    {
        t.Club, t.Name, t.Country, t.BirthYear, t.TeamType, t.AgeGroup, t.PlayingFormat, t.Level, t.SquadSize, t.Version, t.ArchivedUtc
    });

    internal static void Record(ManagedTeam team, int actor, DateTime now, string? change = null)
    {
        team.ModifiedUtc = now;
        team.Version++;
        team.History.Add(new ProfileRevision { Version = team.Version, AtUtc = now, ActorId = actor,
            Snapshot = change ?? Snapshot(team) });
    }

    internal static void Add(LigaCupContext db, ManagedTeam team, int creator)
    {
        team.Members.Add(new() { UserId = creator, JoinedUtc = team.CreatedUtc, Role = TeamRole.Owner });
        Record(team, creator, team.CreatedUtc);
        db.ManagedTeams.Add(team);
    }

    internal static IQueryable<TeamMembership> Memberships(LigaCupContext db, int userId) =>
        db.TeamMemberships.Where(m => m.UserId == userId && m.User.IsActive &&
            (m.Role == TeamRole.Owner || m.Role == TeamRole.Manager));

    private static async Task<IResult> Teams(HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        var teams = await Memberships(db, h.AccountId()).Include(m => m.Team).ThenInclude(t => t.Members)
            .ThenInclude(m => m.User).AsNoTrackingWithIdentityResolution().OrderBy(m => m.Team.ArchivedUtc != null).ThenBy(m => m.Team.Name).ToListAsync(ct);
        return Results.Ok(teams.Select(m =>
        {
            var t = m.Team;
            return new { t.Id, t.Club, t.Name, t.Country, t.BirthYear, t.TeamType, t.AgeGroup, t.Level, t.PlayingFormat, t.SquadSize,
                location = t.LocationName == null ? null : new ClubLocation(t.LocationName, t.Locality, t.Country, t.Latitude, t.Longitude, t.PlaceId),
                t.Version, t.ArchivedUtc, t.CreatedUtc, t.ModifiedUtc, m.Role,
                members = t.Members.Select(member => new { member.UserId, member.Role, member.JoinedUtc,
                    name = member.User.FirstName == null ? member.User.Username : member.User.FirstName + " " + member.User.LastName }) };
        }));
    }

    private static async Task<IResult> Create(TeamProfile input, HttpContext h, LigaCupContext db, CancellationToken ct)
    {
        if (!Guid.TryParseExact(h.Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            throw new RequestValidationException("operation", "invalid");
        var operation = RefreshTokenGenerator.Hash($"team/{h.AccountId()}/{key:D}");
        var saved = await Memberships(db, h.AccountId()).Where(m => m.Team.CreationKey == operation)
            .Select(m => (int?)m.ManagedTeamId).SingleOrDefaultAsync(ct);
        if (saved != null) return Results.Ok(new { id = saved });
        var team = Build(input, operation, db.Now());
        Add(db, team, h.AccountId());
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { team.Id });
    }

    private static async Task<ManagedTeam> Load(LigaCupContext db, int actor, int id, int version, bool owner = false)
    {
        var team = await Memberships(db, actor).Where(m => m.ManagedTeamId == id && (!owner || m.Role == TeamRole.Owner))
            .Select(m => m.Team).SingleOrDefaultAsync() ?? throw new KeyNotFoundException();
        if (team.ArchivedUtc != null || team.Version != version) throw new RequestConflictException("revision");
        return team;
    }

    private static async Task<IResult> Update(int id, TeamProfile input, HttpContext h, LigaCupContext db)
    {
        var team = await Load(db, h.AccountId(), id, input.Version);
        Apply(team, input);
        Record(team, h.AccountId(), db.Now());
        return Results.NoContent();
    }

    private static async Task<IResult> Archive(int id, TeamVersion input, HttpContext h, LigaCupContext db)
    {
        var team = await Load(db, h.AccountId(), id, input.Version, true);
        team.ArchivedUtc = db.Now();
        Record(team, h.AccountId(), db.Now());
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveManager(int id, int memberId, TeamVersion input, HttpContext h, LigaCupContext db)
    {
        var team = await Load(db, h.AccountId(), id, input.Version, true);
        var member = await db.TeamMemberships.SingleOrDefaultAsync(m =>
            m.ManagedTeamId == id && m.UserId == memberId && m.Role == TeamRole.Manager) ?? throw new KeyNotFoundException();
        db.TeamMemberships.Remove(member);
        Record(team, h.AccountId(), db.Now(), JsonSerializer.Serialize(new { removedManager = memberId }));
        return Results.NoContent();
    }

    private static IQueryable<RegisteredTeam> Mine(LigaCupContext db, int actor)
    {
        var memberships = Memberships(db, actor);
        return db.RegisteredTeams.Where(e => e.ManagedTeamId != null && memberships.Any(m => m.ManagedTeamId == e.ManagedTeamId));
    }

    private static async Task<IResult> Entries(HttpContext h, LigaCupContext db, PaymentPolicy policy, RegistrationLaunch launch, CancellationToken ct)
    {
        var now = db.Now();
        var actor = h.AccountId();
        var memberships = Memberships(db, actor);
        var authorized = Mine(db, actor).Where(e => e.Registration.Source == RegistrationSource.Online &&
            db.Organizations.Any(o => o.Id == e.Registration.OrganizationId && o.IsActive) &&
            e.Registration.Entries.All(t => t.SubmittedById == actor && memberships.Any(m => m.ManagedTeamId == t.ManagedTeamId)));
        var payments = await EntryPayments.Read(db, policy, authorized, now, ct);
        var rows = await (from e in Mine(db, h.AccountId()).AsNoTracking()
            orderby e.Registration.CreatedUtc descending, e.Id
            select new { entry = e, e.Registration.Reference, e.Registration.CreatedUtc, e.Registration.TournamentId,
                paymentEnabled = e.SubmittedById == h.AccountId() && db.Set<RegistrationFinance>().Any(f => f.RegistrationId == e.RegistrationId),
                e.Registration.EventSnapshot,
                slug = db.PublishedTournaments.Where(t => t.Id == e.Registration.TournamentId).Select(t => t.Slug).FirstOrDefault(),
                schedule = db.PublishedTournaments.Where(t => t.Matches.Any() &&
                    (t.Teams.Any(team => team.Id == e.SportingTeamId) || db.Set<ParticipationOffering>()
                        .Any(o => o.Id == e.OfferingId && o.CompetitionId == t.Id) || t.Id == e.Registration.TournamentId))
                    .OrderBy(t => t.Id == e.Registration.TournamentId).ThenBy(t => t.Id)
                    .Select(t => t.Slug).FirstOrDefault(),
                competition = db.PublishedTournaments.Where(t => t.Teams.Any(team => team.Id == e.SportingTeamId))
                    .Select(t => t.Slug).FirstOrDefault() }).ToListAsync(ct);
        var positions = await db.RegisteredTeams.WaitingPositions(rows.Where(r => r.entry.Allocation == AllocationStatus.Waiting)
            .Select(r => (r.entry.Id, r.entry.OfferingId)), ct);
        return Results.Ok(rows.Select(r =>
        {
            var e = r.entry;
            var info = JsonSerializer.Deserialize<RegistrationEvent>(r.EventSnapshot)!;
            var status = e.Allocation is AllocationStatus.Offered or AllocationStatus.CheckoutReserved && e.ExpiresUtc <= now
                ? AllocationStatus.Expired : e.Allocation;
            var allowed = launch.PublicEnabled;
            return new { e.Id, e.ManagedTeamId, e.Name, e.Category, e.Currency, feeMinor = e.CurrentFeeMinor, paymentEnabled = r.paymentEnabled && payments.ContainsKey(e.Id), payment = payments.GetValueOrDefault(e.Id),
                e.CurrentPlayers, status, e.ExpiresUtc, r.Reference, r.CreatedUtc, info.Title, info.TournamentDateUtc, info.EndsUtc,
                r.TournamentId, r.slug, r.competition, r.schedule,
                waitingPosition = positions.TryGetValue(e.Id, out var position) ? position : (int?)null,
                canCancel = allowed && e.SportingTeamId == null && status is AllocationStatus.Submitted or AllocationStatus.Waiting or AllocationStatus.Accepted,
                canDecide = allowed && launch.OffersEnabled && r.slug != null && status == AllocationStatus.Offered };
        }));
    }

    private static async Task<IResult> Decide(int id, ParticipantDecision input, HttpContext h, LigaCupContext db,
        RegistrationLaunch launch, CancellationToken ct)
    {
        var entry = await Mine(db, h.AccountId()).Include(e => e.Registration).ThenInclude(r => r.Entries)
            .SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException();
        if (!launch.PublicEnabled) return Results.NotFound();
        if (entry.Allocation != input.Expected || entry.SportingTeamId != null) throw new RequestConflictException("revision");
        if (input.Action is "accept" or "decline" && launch.OffersEnabled && entry.Allocation == AllocationStatus.Offered)
            return await CapacityEndpoints.ResolveOffer(entry, input.Action, db, db.Now(), h.AccountId(), ct);
        if (input.Action != "cancel" || entry.Allocation is not (AllocationStatus.Submitted or AllocationStatus.Waiting or AllocationStatus.Accepted))
            return Results.Conflict();
        var listing = await CommercialEndpoints.Listings(db).SingleAsync(l => l.TournamentId == entry.Registration.TournamentId, ct);
        await CapacityEndpoints.CancelEntries(listing, entry.Registration, id, db, h.AccountId(), ct);
        return Results.NoContent();
    }
}
