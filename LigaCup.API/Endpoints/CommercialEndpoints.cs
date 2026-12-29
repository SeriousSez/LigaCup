using System.Net.Mail;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record OfferingInput(int Id, string Name, string? Age, string? Level, string? PlayingFormat, int? CompetitionId,
    int FeeMinor, string Currency, int? Capacity, DateTime? OpensUtc, DateTime? ClosesUtc, bool Active, bool ManuallyClosed, int SortOrder, bool InheritFee = false, bool InheritCapacity = false,
    PricingModel? PricingModel = null, bool InheritSquadLimit = true, int? SquadLimit = null, ConditionsInput? Conditions = null);
public record ListingInput(int Version, PublicationState Publication, bool ResultsOnly, string? PublicTitle, string? Summary,
    string? Details, string? Venue, string? Address, string? LocationUrl, string? CoverUrl, DateTime? EndsUtc,
    DateTime? OpensUtc, DateTime? ClosesUtc, OfferingInput[] Offerings, int[] ContactIds, bool? ShowVenueMap = null,
    ConditionsInput? Conditions = null);
public record ContactInput(int Id, string? Revision, string Email, string? Label, ContactPurpose Purpose,
    bool Active, bool IsPublic, bool PrimaryPublic, bool Verified, bool? TournamentEligible = null, bool? TournamentDefault = null);

public static class CommercialEndpoints
{
    internal static IQueryable<CommercialListing> Listings(LigaCupContext db) => db.Listings
        .Include(l => l.Tournament).Include(l => l.VenueVersion).Include(l => l.Offerings).Include(l => l.Contacts).AsSplitQuery();

    internal static IQueryable<OrganizationContact> ConfirmedContacts(LigaCupContext db) => db.Contacts.AsNoTracking().Where(c =>
        c.Active && c.Verified
        && db.Organizations.Any(o => o.IsActive && o.Id == c.OrganizationId)).OrderByDescending(c => c.PrimaryPublic).ThenBy(c => c.Id);

    private static object PublicContact(OrganizationContact c) => new { c.Email, c.Label, c.PrimaryPublic };
    internal static IEnumerable<OrganizationContact> Assigned(CommercialListing l, IEnumerable<OrganizationContact> contacts) =>
        contacts.Where(c => c.OrganizationId == l.Tournament.OrganizationId &&
            (l.Contacts.Count == 0 ? c.TournamentDefault : l.Contacts.Any(a => a.ContactId == c.Id)));

    internal static (string? Venue, string? Address) PublicVenue(CommercialListing l, VenueDetails? savedVenue)
    {
        var t = l.Tournament;
        return (l.Venue ?? (string.IsNullOrWhiteSpace(savedVenue?.Name) ? l.Address ?? savedVenue?.Address() : savedVenue.Name)
            ?? (l.ResultsOnly && !t.HideMatchAddresses ? t.Location : null), l.Address ?? savedVenue?.Address());
    }

    internal static RegistrationAvailability PublicAvailability(ParticipationOffering o, CommercialListing l,
        PlaceCounts counts, DateTime now, bool enabled, bool manual = false)
    {
        var state = counts.Next(o, l, now, manual).Status;
        return !enabled && state == RegistrationAvailability.Open ? RegistrationAvailability.Unavailable : state;
    }

    internal static object View(CommercialListing l, IEnumerable<OrganizationContact> contacts, IReadOnlyDictionary<int, string> competitionLinks, int? teamCount = null, bool registrationEnabled = false, IReadOnlyDictionary<int, PlaceCounts>? occupied = null, DateTime? asOf = null, bool manual = false)
    {
        var t = l.Tournament;
        var savedVenue = l.VenueVersion?.Read();
        var now = asOf ?? DateTime.UtcNow;
        var (venue, address) = PublicVenue(l, savedVenue);
        var query = string.Join(", ", new[] { venue, address }.Distinct().Where(s => !string.IsNullOrWhiteSpace(s)));
        // A public address override may describe a different site from the pinned venue.
        var pinned = l.Address == null ? savedVenue : null;
        var venueDirections = string.IsNullOrWhiteSpace(savedVenue?.Directions) ? null : savedVenue.Directions;
        var directions = l.LocationUrl ?? venueDirections ?? pinned?.DirectionsLink()
            ?? (query.Length > 0 ? "https://www.google.com/maps/dir/?api=1&destination=" + Uri.EscapeDataString(query) : null);
        return new
        {
            t.Id,
            t.Slug,
            title = l.PublicTitle ?? t.Name,
            environment = PlayingConditions.Summary(l.Offerings.Where(o => !l.ResultsOnly && o.Active)
                .Select(o => o.Environment ?? l.Environment).DefaultIfEmpty(l.Environment)),
            pitches = TournamentService.SelectedPitches(l).Select((label, index) =>
            {
                var pitch = savedVenue?.Pitches.FirstOrDefault(p => p.Active && p.Identifier == label);
                return new { number = index + 1, label, name = pitch?.Name, environment = pitch?.Environment, surface = pitch?.Surface };
            }),
            l.Summary,
            l.Details,
            l.ResultsOnly,
            registrationEnabled = registrationEnabled && !l.ResultsOnly,
            t.Status,
            t.Format,
            teamCount,
            t.TournamentDateUtc,
            l.EndsUtc,
            venue, address, locationUrl = directions, l.ShowVenueMap,
            mapLocation = !l.ShowVenueMap || query.Length == 0 ? null : new
            {
                latitude = pinned?.Latitude, longitude = pinned?.Longitude, placeId = pinned?.PlaceId, query
            },
            parking = savedVenue == null ? null : t.Parking ?? System.Net.WebUtility.HtmlEncode(savedVenue.Parking),
            parkingMap = savedVenue?.ParkingMap,
            practical = savedVenue?.Practical,
            rules = l.WizardStep == 0 ? null : t.Rules,
            l.CoverUrl,
            l.OpensUtc,
            l.ClosesUtc,
            contacts = Assigned(l, contacts).DistinctBy(c => c.Email, StringComparer.OrdinalIgnoreCase).Select(PublicContact),
            offerings = l.Offerings.Where(o => !l.ResultsOnly && o.Active).OrderBy(o => o.SortOrder).ThenBy(o => o.Id).Select(o => new
            {
                o.Id,
                o.Name,
                o.Age,
                o.Level,
                o.PlayingFormat,
                conditions = ConditionsInput.Effective(l, o),
                startsUtc = t.TournamentDateUtc,
                endsUtc = l.EndsUtc,
                pricingModel = o.Pricing(l), squadLimit = o.MaxPlayers(l),
                feeMinor = o.InheritFee ? l.DefaultFeeMinor : o.FeeMinor,
                currency = o.InheritFee ? l.DefaultCurrency ?? "DKK" : o.Currency,
                capacity = o.InheritCapacity ? l.DefaultCapacity : o.Capacity,
                opensUtc = o.OpensUtc ?? l.OpensUtc,
                closesUtc = o.ClosesUtc ?? l.ClosesUtc,
                occupied = occupied?.GetValueOrDefault(o.Id).Occupied ?? 0,
                reserved = occupied?.GetValueOrDefault(o.Id).Reserved ?? 0,
                remaining = (occupied?.GetValueOrDefault(o.Id) ?? default).Remaining(o.Limit(l)),
                availableToNewTeams = (occupied?.GetValueOrDefault(o.Id) ?? default).AvailableToNewTeams(o.Limit(l)),
                availability = PublicAvailability(o, l, occupied?.GetValueOrDefault(o.Id) ?? default, now, registrationEnabled, manual),
                canWait = registrationEnabled && (occupied?.GetValueOrDefault(o.Id) ?? default).Next(o, l, now, manual).CanWait,
                competitionId = o.CompetitionId is int linked && competitionLinks.ContainsKey(linked) ? o.CompetitionId : null,
                competitionSlug = o.CompetitionId is int id ? competitionLinks.GetValueOrDefault(id) : null
            })
        };
    }

    private static object Editor(CommercialListing l, OrganizationContact[] contacts, Dictionary<int, string> links, Dictionary<int, PlaceCounts> counts, DateTime now, object preparation, bool online) => new
    {
        preparation,
        conditions = ConditionsInput.From(l.Environment, l.Surfaces, l.RequireSurface),
        l.Version,
        l.Publication,
        l.ResultsOnly,
        l.PublicTitle,
        l.Summary,
        l.Details,
        l.Venue,
        l.Address,
        l.LocationUrl,
        l.ShowVenueMap,
        l.CoverUrl,
        l.EndsUtc,
        l.OpensUtc,
        l.ClosesUtc,
        l.DefaultPricingModel, l.DefaultSquadLimit, l.DefaultFeeMinor, defaultCurrency = l.DefaultCurrency ?? "DKK", l.DefaultCapacity,
        planning = new { l.Tournament.Name, l.Tournament.TournamentDateUtc, l.Tournament.Revision, l.Tournament.Location,
            l.Tournament.Rules, l.Tournament.Parking, l.WizardStep, l.VenueVersionId, venueId = l.VenueVersion?.VenueId,
            venueSnapshot = l.VenueVersion?.Read(), pitches = TournamentService.SelectedPitches(l) },
        contactIds = l.Contacts.Select(c => c.ContactId),
        offerings = l.Offerings.OrderBy(o => o.SortOrder).ThenBy(o => o.Id).Select(o => new OfferingInput(o.Id, o.Name, o.Age, o.Level,
            o.PlayingFormat, o.CompetitionId, o.FeeMinor, o.Currency, o.Capacity, o.OpensUtc, o.ClosesUtc, o.Active, o.ManuallyClosed, o.SortOrder, o.InheritFee, o.InheritCapacity, o.PricingModel, o.InheritSquadLimit, o.SquadLimit,
            ConditionsInput.From(o.Environment, o.Surfaces, o.RequireSurface))),
        contactOptions = contacts.Select(c => new { c.Id, c.Email, c.Label, c.TournamentDefault }),
        required = Required(l, contacts),
        preview = View(l, contacts, links, registrationEnabled: online, occupied: counts, asOf: now)
    };

    private static async Task<object> EditorView(LigaCupContext db, CommercialListing l, OrganizationContact[] contacts, CancellationToken ct, RegistrationLaunch launch)
    {
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        var counts = await CategoryCapacity.Read(db, l.Offerings.Select(o => o.Id).ToArray(), now, ct);
        var ids = l.Offerings.Select(o => o.CompetitionId).OfType<int>().Append(l.TournamentId).Distinct().ToArray();
        var teams = await db.Teams.Where(t => ids.Contains(t.TournamentId))
            .Select(t => new { t.TournamentId, t.Name, t.SquadSize, roster = t.Players.Count }).ToListAsync(ct);
        var entries = await db.RegisteredTeams.Where(e => e.Registration.TournamentId == l.TournamentId
            && (e.Allocation == AllocationStatus.Accepted || e.Allocation == AllocationStatus.Submitted || e.Allocation == AllocationStatus.Waiting))
            .Select(e => new { e.OfferingId, e.Name, e.Allocation, e.SportingTeamId, players = e.CorrectedPlayerCount ?? e.PlayerCount }).ToListAsync(ct);
        var warnings = new HashSet<string>();
        foreach (var o in l.Offerings)
        {
            if (o.MaxPlayers(l) is not int limit) continue;
            foreach (var team in teams.Where(t => t.TournamentId == o.CompetitionId && (t.SquadSize > limit || t.roster > limit)))
                warnings.Add($"{o.Name} · {team.Name} ({Math.Max(team.SquadSize ?? 0, team.roster)} > {limit})");
            foreach (var e in entries.Where(e => e.OfferingId == o.Id && e.players > limit))
                warnings.Add($"{o.Name} · {e.Name} ({e.players} > {limit})");
        }
        var online = launch.PublicEnabled && !l.ResultsOnly;
        var preparation = new {
            registered = entries.Count(e => e.Allocation != AllocationStatus.Waiting),
            unconverted = entries.Count(e => e.Allocation != AllocationStatus.Waiting && e.SportingTeamId == null),
            teams = teams.Count, warnings, online, manual = !l.ResultsOnly && launch.Enabled,
            groups = await db.Groups.CountAsync(g => ids.Contains(g.TournamentId), ct),
            matches = await db.Matches.CountAsync(m => ids.Contains(m.TournamentId) && m.KickoffUtc != null, ct),
            available = l.Offerings.Any(o => o.Limit(l) == null) ? (long?)null :
                l.Offerings.Sum(o => (long)(counts.GetValueOrDefault(o.Id).AvailableToNewTeams(o.Limit(l)) ?? 0))
        };
        return Editor(l, contacts, await Links(db, ct), counts, now, preparation, online);
    }

    private static List<string> Required(CommercialListing l, OrganizationContact[] contacts)
    {
        var required = new List<string>();
        if (string.IsNullOrWhiteSpace(l.PublicTitle ?? l.Tournament.Name)) required.Add("publicTitle");
        if (!l.ResultsOnly)
        {
            if (l.Tournament.TournamentDateUtc == null || l.EndsUtc < l.Tournament.TournamentDateUtc) required.Add("dates");
            if (string.IsNullOrWhiteSpace(l.Venue ?? l.VenueVersion?.Read().Label())) required.Add("venue");
            if (!l.Offerings.Any(o => o.Active)) required.Add("offerings");
            if (!Assigned(l, contacts).Any()) required.Add("contacts");
        }
        return required;
    }

    public static void MapCommercialEndpoints(this WebApplication app)
    {
        var launch = app.Services.GetRequiredService<RegistrationLaunch>();
        app.MapPost("/api/listings/discover", Discovery.Search);
        app.MapGet("/api/listings", async (LigaCupContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var listings = await Listings(db).AsNoTracking().Where(l => db.PublishedTournaments.Any(t => t.Id == l.TournamentId)).ToListAsync(ct);
            var links = await db.PublishedTournaments.ToDictionaryAsync(t => t.Id, t => t.Slug, ct);
            var counts = await db.Teams.Where(team => db.PublishedTournaments.Any(t => t.Id == team.TournamentId))
                .GroupBy(team => team.TournamentId).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Id, g => g.Count, ct);
            var occupied = await CategoryCapacity.Read(db, listings.SelectMany(l => l.Offerings).Select(o => o.Id).ToArray(), now, ct);
            return Results.Ok(listings.Select(l => View(l, [], links, counts.GetValueOrDefault(l.TournamentId), launch.PublicEnabled, occupied, now)));
        });
        app.MapGet("/api/listings/{slug}", async (string slug, LigaCupContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var l = await Listings(db).AsNoTracking().SingleOrDefaultAsync(l => db.PublishedTournaments.Any(t => t.Id == l.TournamentId && t.Slug == slug), ct);
            return l == null ? Results.NotFound() : Results.Ok(View(l, await ConfirmedContacts(db).Where(c => c.TournamentEligible && c.OrganizationId == l.Tournament.OrganizationId).ToArrayAsync(ct),
                await db.PublishedTournaments.Where(t => t.OrganizationId == l.Tournament.OrganizationId).ToDictionaryAsync(t => t.Id, t => t.Slug, ct), await db.Teams.CountAsync(t => t.TournamentId == l.TournamentId, ct), launch.PublicEnabled,
                await CategoryCapacity.Read(db, l.Offerings.Select(o => o.Id).ToArray(), now, ct), now));
        });
        app.MapGet("/api/contact", async (LigaCupContext db, PublicWebsite site, CancellationToken ct) => Results.Ok(
            (await ConfirmedContacts(db).Where(c => c.OrganizationId == site.OrganizationId && c.IsPublic).ToListAsync(ct))
                .DistinctBy(c => c.Email, StringComparer.OrdinalIgnoreCase).Select(PublicContact)));

        var admin = app.MapGroup("/api/admin/commercial").RequireAuthorization().WithMetadata(new OrganizationPolicy(Permission.Edit, true));
        admin.MapGet("/{id:int}", async (int id, LigaCupContext db, CancellationToken ct) =>
        {
            var l = await Load(db, id, ct);
            return Results.Ok(await EditorView(db, l, await ContactsFor(db, ct), ct, launch));
        }).WithMetadata(new OrganizationPolicy(Permission.Read));
        admin.MapGet("/preview/{slug}", async (string slug, LigaCupContext db, CancellationToken ct) =>
        {
            var id = await db.Tournaments.Where(t => t.OrganizationId == db.OrganizationScope && t.Slug == slug)
                .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            var l = await Load(db, id, ct);
            var now = db.CapacityClock.GetUtcNow().UtcDateTime;
            return Results.Ok(View(l, await ContactsFor(db, ct), await Links(db, ct), registrationEnabled: launch.PublicEnabled, occupied:
                await CategoryCapacity.Read(db, l.Offerings.Select(o => o.Id).ToArray(), now, ct), asOf: now));
        }).WithMetadata(new OrganizationPolicy(Permission.Read));
        admin.MapPost("/{id:int}", SaveListing);
        var addresses = app.MapGroup("/api/admin/organization/contacts").RequireAuthorization().WithMetadata(new OrganizationPolicy(Permission.Settings, true));
        addresses.MapGet("/", async (LigaCupContext db, CancellationToken ct) => Results.Ok(
            (await db.Contacts.Where(c => c.OrganizationId == db.OrganizationScope).OrderBy(c => c.Id).ToArrayAsync(ct)).Select(ContactDto)));
        addresses.MapPost("/", SaveContact);
    }

    internal static Task<OrganizationContact[]> ContactsFor(LigaCupContext db, CancellationToken ct) =>
        ConfirmedContacts(db).Where(c => c.OrganizationId == db.OrganizationScope && c.TournamentEligible).ToArrayAsync(ct);
    private static Task<Dictionary<int, string>> Links(LigaCupContext db, CancellationToken ct) =>
        db.PublishedTournaments.ToDictionaryAsync(t => t.Id, t => t.Slug, ct);
    internal static async Task<CommercialListing> Load(LigaCupContext db, int id, CancellationToken ct)
    {
        var tournament = await db.Tournaments.SingleOrDefaultAsync(t => t.Id == id && t.OrganizationId == db.OrganizationScope, ct)
            ?? throw new KeyNotFoundException();
        return await Listings(db).SingleOrDefaultAsync(l => l.TournamentId == id, ct)
            ?? new CommercialListing { Tournament = tournament, TournamentId = id };
    }

    private static string? Limited(string? s, int max, string field)
    {
        s = s?.Trim();
        if (s?.Length > max) throw new RequestValidationException(field, "tooLong");
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static async Task<IResult> SaveListing(int id, ListingInput input, LigaCupContext db, RegistrationLaunch launch, CancellationToken ct)
    {
        return await Apply(await Load(db, id, ct), input, db, launch, ct);
    }

    internal static async Task<IResult> Apply(CommercialListing l, ListingInput input, LigaCupContext db, RegistrationLaunch launch, CancellationToken ct)
    {
        var id = l.TournamentId;
        if (input.Version != l.Version) throw new RequestConflictException("revision");
        if (!Enum.IsDefined(input.Publication) || input.Offerings == null || input.Offerings.Length > 100 || input.ContactIds == null || input.ContactIds.Length > 100)
            throw new RequestValidationException("listing", "invalid");
        var contacts = await ContactsFor(db, ct);
        if (input.ContactIds.Except(l.Contacts.Select(c => c.ContactId)).Except(contacts.Select(c => c.Id)).Any()) throw new RequestValidationException("contacts", "invalid");
        l.PublicTitle = Limited(input.PublicTitle, 120, "publicTitle");
        if (input.Conditions is { } defaults)
        {
            l.Surfaces = defaults.Validate() ?? PlayingSurface.Unspecified;
            l.Environment = defaults.Environment ?? PlayingEnvironment.Unspecified;
            l.RequireSurface = defaults.RequireSurface;
        }
        l.Summary = Limited(input.Summary, 320, "summary");
        l.Details = Limited(input.Details, 4000, "details");
        l.Venue = Limited(input.Venue, 160, "venue");
        l.Address = Limited(input.Address, 240, "address");
        if (input.ShowVenueMap.HasValue) l.ShowVenueMap = input.ShowVenueMap.Value;
        l.LocationUrl = Limited(input.LocationUrl, 500, "locationUrl");
        if (l.LocationUrl != null && (!Uri.TryCreate(l.LocationUrl, UriKind.Absolute, out var link) || link.Scheme != "https" || link.UserInfo.Length > 0))
            throw new RequestValidationException("locationUrl", "invalid");
        l.CoverUrl = Limited(input.CoverUrl, 500, "coverUrl");
        if (l.CoverUrl != null && !TournamentMedia.OwnedPath(l.CoverUrl, l.Tournament.OrganizationId, id))
            throw new RequestValidationException("coverUrl", "invalid");
        l.EndsUtc = input.EndsUtc;
        l.OpensUtc = input.OpensUtc;
        l.ClosesUtc = input.ClosesUtc;
        l.Publication = input.Publication;
        l.ResultsOnly = input.ResultsOnly;
        if (l.EndsUtc < l.Tournament.TournamentDateUtc || l.ClosesUtc <= l.OpensUtc) throw new RequestValidationException("dates", "invalid");
        if (l.Id == 0) db.Listings.Add(l);
        foreach (var existing in l.Contacts.Where(c => !input.ContactIds.Contains(c.ContactId)).ToArray()) l.Contacts.Remove(existing);
        foreach (var contactId in input.ContactIds.Distinct().Except(l.Contacts.Select(c => c.ContactId)).ToArray())
            l.Contacts.Add(new ListingContact { ContactId = contactId });

        var competitions = await db.Tournaments.Select(t => t.Id).ToListAsync(ct);
        var seen = new HashSet<int>();
        foreach (var item in input.Offerings)
        {
            var o = item.Id == 0 ? new ParticipationOffering() : l.Offerings.SingleOrDefault(o => o.Id == item.Id);
            if (o == null || item.Id != 0 && !seen.Add(item.Id) || item.CompetitionId.HasValue && !competitions.Contains(item.CompetitionId.Value))
                throw new RequestValidationException("offerings", "invalid");
            o.Name = Limited(item.Name, 120, "offerings") ?? throw new RequestValidationException("offerings", "name");
            o.Age = Limited(item.Age, 40, "age");
            o.Level = Limited(item.Level, 60, "level");
            o.PlayingFormat = Limited(item.PlayingFormat, 40, "playingFormat");
            if (item.Conditions is { } conditions)
            {
                o.Surfaces = conditions.Validate();
                o.Environment = conditions.Environment;
                o.RequireSurface = conditions.RequireSurface;
            }
            if (item.FeeMinor < 0 || item.Currency is not ("DKK" or "EUR" or "SEK") || item.Capacity < 0)
                throw new RequestValidationException("priceCapacity", "invalid");
            o.PricingModel = ParticipationPricing.Validate(item.InheritFee ? null : item.PricingModel, item.FeeMinor);
            RequestValidation.Require(item.SquadLimit is null or > 0, "squadLimit", "invalid");
            o.InheritSquadLimit = item.InheritSquadLimit;
            o.SquadLimit = item.SquadLimit;
            o.InheritFee = item.InheritFee;
            o.InheritCapacity = item.InheritCapacity;
            if (o.CompetitionId != item.CompetitionId)
            {
                if (await db.RegisteredTeams.AnyAsync(e => e.OfferingId == o.Id && e.SportingTeamId != null, ct))
                    throw new RequestConflictException("withdrawFirst");
                o.PreparedCompetition = false;
            }
            o.Currency = item.Currency;
            o.FeeMinor = item.FeeMinor;
            o.Capacity = item.Capacity;
            o.OpensUtc = item.OpensUtc;
            o.ClosesUtc = item.ClosesUtc;
            if ((o.ClosesUtc ?? l.ClosesUtc) <= (o.OpensUtc ?? l.OpensUtc)) throw new RequestValidationException("dates", "invalid");
            o.Active = item.Active;
            o.ManuallyClosed = item.ManuallyClosed;
            o.CompetitionId = item.CompetitionId;
            o.SortOrder = item.SortOrder;
            if (item.Id == 0) l.Offerings.Add(o);
        }
        foreach (var removed in l.Offerings.Where(o => o.Id != 0 && !seen.Contains(o.Id)).ToList())
        {
            if (await db.RegisteredTeams.AnyAsync(e => e.OfferingId == removed.Id && (e.SportingTeamId != null || e.Allocation == AllocationStatus.Waiting
                || e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved), ct))
                throw new RequestConflictException("activeQueue");
            l.Offerings.Remove(removed);
        }
        var missing = Required(l, contacts);
        if (l.Publication == PublicationState.Published && missing.Count > 0)
            throw new RequestValidationException(missing[0], "required");
        l.Version++;
        await db.SaveChangesAsync(ct);
        await CategoryCapacity.Reconcile(db, l, db.CapacityClock.GetUtcNow().UtcDateTime, ct);
        return Results.Ok(await EditorView(db, l, contacts, ct, launch));
    }

    private static ContactInput ContactDto(OrganizationContact c) => new(c.Id, EditRevision.For(c), c.Email, c.Label, c.Purpose,
        c.Active, c.IsPublic, c.PrimaryPublic, c.Verified, c.TournamentEligible, c.TournamentDefault);

    private static async Task<IResult> SaveContact(ContactInput input, LigaCupContext db, CancellationToken ct)
    {
        var org = db.OrganizationScope!.Value;
        var c = input.Id == 0 ? new OrganizationContact { OrganizationId = org }
            : await db.Contacts.SingleOrDefaultAsync(c => c.OrganizationId == org && c.Id == input.Id, ct) ?? throw new KeyNotFoundException();
        if (c.Id != 0) EditingCommands.RequireRevision(input.Revision, EditRevision.For(c));
        var email = Limited(input.Email, 200, "email");
        if (!MailAddress.TryCreate(email, out var address) || email != address.Address || !Enum.IsDefined(input.Purpose))
            throw new RequestValidationException("email", "invalid");
        var eligible = input.TournamentEligible ?? c.TournamentEligible;
        var defaultContact = input.TournamentDefault ?? c.TournamentDefault;
        if ((defaultContact && !eligible) || (input.PrimaryPublic && !(input.IsPublic && input.Active && input.Verified))) throw new RequestValidationException("visibility", "invalid");
        if (await db.Contacts.AnyAsync(other => other.OrganizationId == org && other.Id != c.Id && other.Email.ToLower() == email.ToLower() && other.Purpose == input.Purpose, ct))
            throw new RequestConflictException("duplicateContact");
        c.Email = email;
        c.Label = Limited(input.Label, 80, "label");
        c.Active = input.Active;
        c.Purpose = input.Purpose;
        c.IsPublic = input.IsPublic;
        c.TournamentEligible = eligible;
        c.TournamentDefault = defaultContact;
        c.PrimaryPublic = input.PrimaryPublic;
        c.Verified = input.Verified;
        if (input.PrimaryPublic)
            await db.Contacts.Where(other => other.OrganizationId == org && other.Id != c.Id && other.PrimaryPublic)
                .ExecuteUpdateAsync(set => set.SetProperty(other => other.PrimaryPublic, false), ct);
        if (c.Id == 0) db.Contacts.Add(c);
        await db.SaveChangesAsync(ct);
        return Results.Ok(ContactDto(c));
    }
}
