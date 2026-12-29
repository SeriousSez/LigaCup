using System.Text.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record VenueEdit(int Version, bool Archived, VenueDetails Details);
public record EventPlan(string Name, DateTime? TournamentDateUtc, string? Revision, int? VenueVersionId,
    string[] Pitches, int WizardStep, int DefaultFeeMinor, string DefaultCurrency, int? DefaultCapacity,
    string? Rules, string? Parking, ListingInput Listing, PricingModel? DefaultPricingModel = null, int? DefaultSquadLimit = null);

public static class OrganizerEndpoints
{
    public static void MapOrganizerEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/admin/organizer").RequireAuthorization().WithMetadata(new OrganizationPolicy(Permission.Edit, true));
        group.MapGet("/venues", async (LigaCupContext db, CancellationToken ct) =>
        {
            var versions = await db.VenueVersions.AsNoTracking().Include(v => v.Venue)
                .Where(v => v.Venue.OrganizationId == db.OrganizationScope && v.Version == v.Venue.Version).ToArrayAsync(ct);
            var events = await db.Listings.Where(l => l.Tournament.OrganizationId == db.OrganizationScope && l.VenueVersionId != null)
                .Select(l => new { l.VenueVersion!.VenueId, l.Tournament.Name, l.Tournament.Slug }).ToArrayAsync(ct);
            return versions.Select(v => new { id = v.VenueId, versionId = v.Id, v.Version, v.Venue.Archived, details = v.Read(),
                tournaments = events.Where(t => t.VenueId == v.VenueId).Select(t => new { t.Name, t.Slug }) });
        });
        group.MapPost("/venues/{id:int}", SaveVenue);
        group.MapPost("/venues/images", (IFormFile file, LigaCupContext db, HttpRequest request, IWebHostEnvironment env, CancellationToken ct) =>
            TournamentEndpoints.StoreImage(file, db.OrganizationScope!.Value, "venues", request, env, ct))
            .DisableAntiforgery().WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(TournamentEndpoints.MaximumRuleImageSize + 64 * 1024));
        group.MapGet("/contact-options", async (LigaCupContext db, CancellationToken ct) =>
            (await CommercialEndpoints.ContactsFor(db, ct)).Select(c => new { c.Id, c.Email, c.Label, c.TournamentDefault }));
        group.MapGet("/competitions/{id:int}/pitches", async (int id, TournamentService service, LigaCupContext db, CancellationToken ct) =>
        {
            await RequestValidation.Tournament(db, id, ct);
            var plan = await service.PlanningFor(id, ct);
            var relatedIds = plan?.Offerings.Where(o => o.CompetitionId.HasValue)
                .Select(o => o.CompetitionId!.Value).Append(plan.TournamentId).Distinct().ToArray() ?? [];
            var bookings = await db.Matches.AsNoTracking()
                .Where(m => m.Tournament!.OrganizationId == db.OrganizationScope && m.TournamentId != id
                    && relatedIds.Contains(m.TournamentId) && m.KickoffUtc.HasValue)
                .Select(m => new { m.Id, category = m.Tournament!.Name, m.KickoffUtc, m.PitchLabel, m.PitchNumber, m.Venue,
                    m.HomeTeamId, m.AwayTeamId, homeTeamName = m.HomeTeam == null ? null : m.HomeTeam.Name,
                    awayTeamName = m.AwayTeam == null ? null : m.AwayTeam.Name,
                    minutes = m.Tournament.PeriodCount * m.Tournament.PeriodDurationMinutes
                        + (m.Tournament.PeriodCount - 1) * m.Tournament.BreakDurationMinutes + (m.Tournament.MatchIntervalMinutes ?? 0) })
                .ToArrayAsync(ct);
            var selection = new TournamentPitches(plan, id);
            return Results.Ok(new { pitches = selection.Labels, selection.Suitable, selection.RequiresSelection, bookings,
                facilities = selection.Facilities.Select(p => p == null ? null : new { p.Name, p.Environment, p.Surface }),
                conditions = selection.Conditions.Select(c => ConditionsInput.From(c.Environment, c.Surfaces, c.RequireSurface)),
                eventSlug = plan == null ? null : await db.Tournaments.Where(t => t.Id == plan.TournamentId)
                    .Select(t => t.Slug).SingleAsync(ct) });
        });
        group.MapPost("/events/{id:int}", SaveEvent).WithMetadata(new OrganizationPolicy(Permission.SaveEvent, true));
        group.MapPost("/events/{id:int}/categories/{category:int}/prepare", Prepare);
    }

    private static async Task<IResult> SaveVenue(int id, VenueEdit input, LigaCupContext db, CancellationToken ct)
    {
        var venue = id == 0 ? new OrganizationVenue { OrganizationId = db.OrganizationScope!.Value }
            : await db.Venues.SingleOrDefaultAsync(v => v.Id == id && v.OrganizationId == db.OrganizationScope, ct) ?? throw new KeyNotFoundException();
        if (venue.Version != input.Version) throw new RequestConflictException("revision");
        var d = input.Details ?? throw new RequestValidationException("venue", "required");
        RequestValidation.Text(d.Name, "name", 160);
        d = d with { Name = d.Name?.Trim() ?? "" };
        RequestValidation.Require(d.Name.Length > 0 || !string.IsNullOrWhiteSpace(d.Street), "address", "required");
        RequestValidation.Text(d.PlaceId, "placeId", 255);
        foreach (var value in new[] { d.Street, d.PostalCode, d.City, d.Country }) RequestValidation.Text(value, "address", 200);
        foreach (var value in new[] { d.Parking, d.Practical }) RequestValidation.Text(value, "practical", 4000);
        foreach (var url in new[] { d.Directions, TournamentMedia.OwnedVenuePath(d.ParkingMap, db.OrganizationScope!.Value) ? null : d.ParkingMap }.Where(s => !string.IsNullOrWhiteSpace(s)))
            RequestValidation.Require(url!.Length <= 500 && Uri.TryCreate(url, UriKind.Absolute, out var u)
                && u.Scheme == "https" && u.UserInfo.Length == 0, "link", "invalid");
        RequestValidation.Require(d.Latitude is not (< -90 or > 90) && d.Longitude is not (< -180 or > 180)
            && d.Latitude.HasValue == d.Longitude.HasValue, "coordinates", "invalid");
        var pitches = d.Pitches ?? throw new RequestValidationException("pitches", "required");
        RequestValidation.Require(Enum.IsDefined(d.Environment), "environment", "invalid");
        RequestValidation.Require(pitches.Length <= 100 && pitches.All(p => p != null && !string.IsNullOrWhiteSpace(p.Identifier)
            && Enum.IsDefined(p.Environment) && p.Environment != PlayingEnvironment.Mixed && Enum.IsDefined(p.Surface)
            && p.Identifier == p.Identifier.Trim() && p.Identifier.Length <= 60 && !string.IsNullOrWhiteSpace(p.Name)
            && p.Name.Length <= 100 && (p.Description?.Length ?? 0) <= 500 && (p.Format?.Length ?? 0) <= 40)
            && pitches.Select(p => p.Identifier).Distinct(StringComparer.OrdinalIgnoreCase).Count() == pitches.Length, "pitches", "invalid");
        venue.Archived = input.Archived;
        var version = new VenueVersion { Venue = venue, Version = ++venue.Version, Content = JsonSerializer.Serialize(d) };
        db.VenueVersions.Add(version);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { venue.Id, venue.Version, versionId = version.Id, venue.Archived, details = d });
    }

    private static SaveTournamentRequest NewTournament(string name, DateTime? starts, string? location) =>
        new(name, null, null, null, null, location, starts, starts?.Year ?? DateTime.UtcNow.Year,
            TournamentFormat.GroupsThenKnockout, TournamentStatus.Draft, 3, 1, 0, 1, 2, false, false, false,
            PlayerRegistrationMode.NamesAndNumbers, false, 1, 10, 0, 5, 4, true, false, true, null);

    private static string? Location(CommercialListing l)
    {
        var label = l.Venue ?? l.VenueVersion?.Read().Label();
        return label?.Length > 160 ? label[..160] : label;
    }

    private static async Task<IResult> SaveEvent(int id, EventPlan input, LigaCupContext db, TournamentService service, RegistrationLaunch launch, CancellationToken ct)
    {
        RequestValidation.Text(input.Name, "name", 120, required: true);
        RequestValidation.Text(input.Rules, "rules", 20000);
        RequestValidation.Text(input.Parking, "parking", 20000);
        RequestValidation.Require(input.WizardStep is >= 1 and <= 5 && input.DefaultCurrency is "DKK" or "SEK" or "EUR"
            && input.DefaultFeeMinor >= 0 && input.DefaultCapacity is not < 0 && input.Listing != null, "planning", "invalid");
        var tournament = id == 0 ? await service.SaveTournamentAsync(null, NewTournament(input.Name, input.TournamentDateUtc, null), ct)
            : await db.Tournaments.SingleOrDefaultAsync(t => t.Id == id, ct) ?? throw new KeyNotFoundException();
        if (id != 0) EditingCommands.RequireRevision(input.Revision, tournament.Revision);
        var l = await CommercialEndpoints.Load(db, tournament.Id, ct);
        if (input.VenueVersionId != l.VenueVersionId)
        {
            var priorVenueName = l.VenueVersion?.Read().Label();
            l.VenueVersion = input.VenueVersionId == null ? null :
                await db.VenueVersions.SingleOrDefaultAsync(v => v.Id == input.VenueVersionId
                    && v.Venue.OrganizationId == db.OrganizationScope && !v.Venue.Archived && v.Version == v.Venue.Version, ct)
                ?? throw new RequestValidationException("venue", "unavailable");
            l.VenueVersionId = input.VenueVersionId;
            if (tournament.Location == null || tournament.Location == priorVenueName)
                tournament.Location = Location(l);
        }
        var available = l.VenueVersion?.Read().Pitches.Where(p => p.Active).Select(p => p.Identifier) ?? [];
        RequestValidation.Require(input.Pitches != null && input.Pitches.Distinct().Count() == input.Pitches.Length
            && !input.Pitches.Except(available).Any(), "pitches", "invalid");
        l.SelectedPitches = JsonSerializer.Serialize(input.Pitches);
        l.DefaultPricingModel = ParticipationPricing.Validate(input.DefaultPricingModel, input.DefaultFeeMinor);
        RequestValidation.Require(input.DefaultSquadLimit is null or > 0, "squadLimit", "invalid");
        l.DefaultSquadLimit = input.DefaultSquadLimit;
        l.DefaultFeeMinor = input.DefaultFeeMinor;
        l.DefaultCurrency = input.DefaultCurrency;
        l.DefaultCapacity = input.DefaultCapacity;
        l.WizardStep = input.WizardStep;
        tournament.Name = input.Name.Trim();
        tournament.TournamentDateUtc = input.TournamentDateUtc;
        tournament.Season = input.TournamentDateUtc?.Year ?? tournament.Season;
        tournament.Rules = RichHtml.Sanitize(input.Rules);
        tournament.Parking = RichHtml.Sanitize(input.Parking);
        tournament.UpdatedUtc = DateTime.UtcNow;
        return await CommercialEndpoints.Apply(l, input.Listing!, db, launch, ct);
    }

    private static async Task<IResult> Prepare(int id, int category, int version, HttpContext http, LigaCupContext db, TournamentService service, CancellationToken ct)
    {
        var l = await CommercialEndpoints.Load(db, id, ct);
        var o = l.Offerings.SingleOrDefault(o => o.Id == category) ?? throw new KeyNotFoundException();
        if (l.Version != version) throw new RequestConflictException("revision");
        var cup = await EnsureCompetition(l, o, http, db, service, ct);
        if (cup == null) return Results.Forbid();
        return Results.Ok(new { cup.Slug });
    }

    internal static async Task<Tournament?> EnsureCompetition(CommercialListing l, ParticipationOffering o, HttpContext http,
        LigaCupContext db, TournamentService service, CancellationToken ct)
    {
        if (o.CompetitionId is int existing)
            return await db.Tournaments.SingleAsync(t => t.Id == existing && t.OrganizationId == db.OrganizationScope, ct);
        if (http.Items[Permission.CreateTournament] is not true) return null;
        var name = l.Tournament.Name + " · " + o.Name;
        var cup = await service.SaveTournamentAsync(null, NewTournament(name[..Math.Min(120, name.Length)], l.Tournament.TournamentDateUtc,
            Location(l) ?? l.Tournament.Location), ct);
        o.CompetitionId = cup.Id;
        o.PreparedCompetition = true;
        l.Version++;
        await db.SaveChangesAsync(ct);
        return cup;
    }
}
