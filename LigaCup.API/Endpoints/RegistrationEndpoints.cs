using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using System.Text.Json.Serialization;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record RegistrationContact(string Name, string Email, string Phone);
public record TeamInput(string Name, int OfferingId, RegistrationContact? Contact,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PlayerCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ManagedTeamId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ProfileVersion = null);
public record QuoteInput(int OfferingId, int? PlayerCount);
public record RegistrationInput(string Club, string Country, string? ClubIdentifier, RegistrationContact Contact,
    string? Notes, TeamInput[] Teams, string ReviewToken,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AcknowledgeWaiting = false);
public record RegistrationEvent(string Title, DateTime? TournamentDateUtc, DateTime? EndsUtc, string? Venue,
    string? Address, string? Rules, string? Conditions, string[] Contacts);
public record QuotedCategory(int OfferingId, string Category, int FeeMinor, string Currency, DateTime? ClosesUtc, AllocationStatus Allocation,
    PricingModel PricingModel, int UnitPriceMinor, int? PlayerCount);
public record FeeTotal(string Currency, long FeeMinor);
public record RegistrationReview(RegistrationEvent Event, QuotedCategory[] Lines, FeeTotal[] Totals, string ReviewToken, bool CheckoutEligible);

public static class RegistrationEndpoints
{
    private static readonly HashSet<string> Countries = ReadCountryCodes();

    private static HashSet<string> ReadCountryCodes()
    {
        using var data = typeof(RegistrationEndpoints).Assembly.GetManifestResourceStream("LigaCup.CountryCodes")!;
        return JsonSerializer.Deserialize<HashSet<string>>(data)!;
    }

    public static void AddRegistrationLimits(this IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("enquiries", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 8, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        options.AddPolicy("sign-in", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        options.AddPolicy("jobs", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 12, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        options.AddPolicy("guest-recovery", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 12, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
        options.AddPolicy("account", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        options.AddPolicy("registration", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    });

    public static void MapRegistrationEndpoints(this WebApplication app)
    {
        var launch = app.Services.GetRequiredService<RegistrationLaunch>();
        var routes = app.MapGroup("").WithMetadata(launch);
        routes.MapGet("/api/admin/registrations/{slug}", OrganizerList).RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Edit));
        if (!launch.Enabled) return;
        routes.MapCapacityEndpoints(launch.OffersEnabled);
        routes.MapRegistrationManagement();
        var manual = routes.MapGroup("/api/admin/registrations/{slug}/manual").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Edit), new RequestSizeLimitAttribute(65536));
        manual.MapGet("/", async (string slug, LigaCupContext db, CancellationToken ct) =>
        {
            var listing = await CapacityEndpoints.Listing(slug, db, ct);
            var now = db.CapacityClock.GetUtcNow().UtcDateTime;
            return Results.Ok(CommercialEndpoints.View(listing, [], new Dictionary<int, string>(),
                registrationEnabled: true, manual: true, asOf: now,
                occupied: await CategoryCapacity.Read(db, listing.Offerings.Select(o => o.Id).ToArray(), now, ct)));
        });
        manual.MapPost("/review", Review);
        manual.MapPost("/quote", ReviewTeams);
        manual.MapPost("/", Submit);
        if (!launch.PublicEnabled) return;
        var group = routes.MapGroup("/api/listings/{slug}/registration")
            .WithMetadata(new RequestSizeLimitAttribute(65536)).RequireRateLimiting("registration");
        group.MapPost("/review", Review);
        group.MapPost("/quote", ReviewTeams);
        group.MapPost("/", Submit);
    }

    private static async Task<IResult> Review(string slug, int[] offeringIds, LigaCupContext db, [FromServices] RegistrationLaunch launch,
        [FromServices] PaymentPolicy payments, CancellationToken ct)
    {
        return await ReviewTeams(slug, offeringIds.Select(id => new QuoteInput(id, null)).ToArray(), db, launch, payments, ct);
    }

    private static async Task<IResult> ReviewTeams(string slug, QuoteInput[] teams, LigaCupContext db, [FromServices] RegistrationLaunch launch,
        [FromServices] PaymentPolicy payments, CancellationToken ct)
    {
        var (_, review) = await Quote(db, launch, payments, slug, teams, db.CapacityClock.GetUtcNow().UtcDateTime, ct);
        return Results.Ok(review);
    }

    private static async Task<(CommercialListing Listing, RegistrationReview Review)> Quote(
        LigaCupContext db, RegistrationLaunch launch, PaymentPolicy payments, string slug, QuoteInput[] teams, DateTime now, CancellationToken ct)
    {
        if (teams.Length is < 1 or > 20 || teams.Any(t => t == null)) throw Invalid("teams");
        var ids = teams.Select(t => t.OfferingId).ToArray();
        // ActorId is set exclusively by the authenticated organization policy middleware.
        var manual = db.ActorId.HasValue;
        var query = CommercialEndpoints.Listings(db).AsNoTracking().Where(l => !l.ResultsOnly && l.Tournament.Slug == slug);
        var l = await (manual ? query.Where(l => l.Tournament.OrganizationId == db.OrganizationScope)
            : query.Where(l => db.PublishedTournaments.Any(t => t.Id == l.TournamentId))).SingleOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException();
        if (!(manual ? launch.Enabled : launch.PublicEnabled)) throw new KeyNotFoundException();
        var counts = await CategoryCapacity.Read(db, ids.Distinct().ToArray(), now, ct);
        var categories = l.Offerings.ToDictionary(o => o.Id);
        var lines = new List<QuotedCategory>();
        foreach (var (id, players) in teams)
        {
            if (!categories.TryGetValue(id, out var o) || !o.Active)
                throw new RequestConflictException("Unavailable");
            var count = counts.GetValueOrDefault(id);
            var (state, canWait) = count.Next(o, l, now, manual);
            if (state != RegistrationAvailability.Open && !canWait) throw new RequestConflictException(state.ToString());
            var allocation = canWait ? AllocationStatus.Waiting : AllocationStatus.Submitted;
            counts[id] = canWait ? count with { Waiting = count.Waiting + 1 } : count with { Occupied = count.Occupied + 1 };
            var unit = o.InheritFee ? l.DefaultFeeMinor : o.FeeMinor;
            var model = o.Pricing(l);
            var amount = ParticipationPricing.Total(model, unit, players, o.MaxPlayers(l));
            lines.Add(new(o.Id, o.Name, amount, o.InheritFee ? l.DefaultCurrency ?? "DKK" : o.Currency,
                manual ? null : o.ClosesUtc ?? l.ClosesUtc, allocation, model, unit, players));
        }
        var contacts = await CommercialEndpoints.ConfirmedContacts(db)
            .Where(c => c.TournamentEligible && c.OrganizationId == l.Tournament.OrganizationId).ToArrayAsync(ct);
        var venue = l.VenueVersion?.Read();
        var info = new RegistrationEvent(l.PublicTitle ?? l.Tournament.Name, l.Tournament.TournamentDateUtc, l.EndsUtc,
            l.Venue ?? venue?.Label(), l.Address ?? venue?.Address(), LigaCup.ApplicationService.Security.RichHtml.Sanitize(l.Tournament.Rules), l.Details,
            CommercialEndpoints.Assigned(l, contacts).Select(c => c.Email).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var totals = Totals(lines.Where(o => o.Allocation == AllocationStatus.Submitted).Select(o => new FeeTotal(o.Currency, o.FeeMinor)));
        // Bind the next step to the reviewed allocation and merchant eligibility. Live readiness stays at checkout.
        var checkoutEligible = !manual && totals.Any(t => t.FeeMinor > 0) &&
            (await payments.Active(db, l.Tournament.OrganizationId, ct))
                .Any(c => totals.Any(t => PaymentSummary.Supports(c, t.Currency, t.FeeMinor)));
        var token = Hash(JsonSerializer.Serialize(new { l.TournamentId, info, lines, checkoutEligible }));
        return (l, new RegistrationReview(info, lines.ToArray(), totals, token, checkoutEligible));
    }

    private static FeeTotal[] Totals(IEnumerable<FeeTotal> fees) => fees.GroupBy(p => p.Currency)
        .Select(g => new FeeTotal(g.Key, g.Sum(p => p.FeeMinor))).ToArray();
    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    private static RequestValidationException Invalid(string field) => new(field, "invalid");
    internal static string? Text(string? value, string field, int max, bool required = true)
    {
        value = value?.Trim();
        if ((required && string.IsNullOrEmpty(value)) || value?.Length > max) throw Invalid(field);
        return string.IsNullOrEmpty(value) ? null : value;
    }
    internal static RegistrationContact Contact(RegistrationContact? c, string prefix = "")
    {
        var name = Text(c?.Name, prefix + "name", 120)!;
        var email = Text(c?.Email, prefix + "email", 200)!;
        var phone = Text(c?.Phone, prefix + "phone", 40)!;
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email) throw Invalid(prefix + "email");
        if (phone.Count(char.IsAsciiDigit) < 4 || phone.Any(ch => !char.IsAsciiDigit(ch) && !"+() .-/".Contains(ch))) throw Invalid(prefix + "phone");
        return new(name, email, phone);
    }

    internal static string Country(string value)
    {
        var country = Text(value, "country", 2)!.ToUpperInvariant();
        return Countries.Contains(country) ? country : throw Invalid("country");
    }

    private static async Task<IResult> Submit(string slug, RegistrationInput input, HttpRequest http, LigaCupContext db,
        [FromServices] NewRegistrationReference nextReference, [FromServices] RegistrationLaunch launch,
        [FromServices] PaymentPolicy payments, CancellationToken ct)
    {
        if (!Guid.TryParseExact(http.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            throw Invalid("operation");
        if (input.Teams is not { Length: >= 1 and <= 20 } || input.Teams.Any(t => t == null)) throw Invalid("teams");
        var linked = input.Teams.Any(t => t.ManagedTeamId.HasValue);
        if (linked && (db.ActorId.HasValue || input.Teams.Any(t => !t.ManagedTeamId.HasValue))) throw Invalid("teams");
        var context = http.HttpContext;
        var accounts = context.RequestServices.GetRequiredService<AccountLaunch>();
        if (linked && !accounts.Allows(context)) return Results.NotFound();
        if (linked && context.User.Identity?.IsAuthenticated != true) return Results.Unauthorized();
        int? participant = linked ? context.AccountId() : null;
        var operation = Hash(db.ActorId.HasValue ? $"manual/{db.OrganizationScope}/{db.ActorId}/{key:D}" :
            linked ? $"participant/{participant}/{key:D}" : key.ToString("D"));
        var hash = Hash(JsonSerializer.Serialize(new { slug, input }));
        await using var tx = await db.BeginWriteAsync(ct);
        var profiles = new Dictionary<int, ManagedTeam>();
        if (participant is int actor)
        {
            if (!await context.RequestServices.GetRequiredService<LigaCup.ApplicationService.Security.AuthService>()
                .IsSessionValidAsync(context.User, ct)) return Results.Unauthorized();
            var ids = input.Teams.Select(t => t.ManagedTeamId!.Value).Distinct().ToArray();
            profiles = await ManagedTeams.Memberships(db, actor)
                .Where(m => m.User.VerifiedUtc != null && ids.Contains(m.ManagedTeamId))
                .Select(m => m.Team).ToDictionaryAsync(t => t.Id, ct);
            if (profiles.Count != ids.Length) return Results.NotFound();
        }
        var saved = await db.Registrations.Include(r => r.Entries).SingleOrDefaultAsync(r => r.OperationHash == operation, ct);
        if (saved != null)
            return saved.RequestHash == hash ? Results.Ok(await Receipt(saved, db, ct)) : Results.Conflict(new { message = "operation" });

        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        var (listing, review) = await Quote(db, launch, payments, slug, input.Teams.Select(t => new QuoteInput(t.OfferingId, t.PlayerCount)).ToArray(), now, ct);
        if (review.ReviewToken != input.ReviewToken) return Results.Conflict(new { message = "reviewChanged", review });
        if (review.Lines.Any(l => l.Allocation == AllocationStatus.Waiting) && !input.AcknowledgeWaiting)
            throw Invalid("acknowledgeWaiting");
        await CategoryCapacity.Reconcile(db, listing, now, ct);
        var contact = Contact(input.Contact);
        var country = Country(input.Country);

        // BeginWriteAsync serializes allocation across instances. The unique index also guards storage.
        var reference = nextReference();
        for (var attempt = 1; await db.Registrations.AnyAsync(r => r.Reference == reference, ct); attempt++)
        {
            if (attempt >= 8) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            reference = nextReference();
        }
        var registration = new TeamRegistration
        {
            TournamentId = listing.TournamentId, OrganizationId = listing.Tournament.OrganizationId,
            Source = db.ActorId.HasValue ? RegistrationSource.Manual : RegistrationSource.Online,
            Language = context.Request.Headers["X-LigaCup-Language"] == "en" ? "en" : "da",
            Reference = reference, OperationHash = operation, RequestHash = hash,
            Club = Text(input.Club, "club", 120)!, Country = country,
            ClubIdentifier = Text(input.ClubIdentifier, "clubIdentifier", 80, false), Notes = Text(input.Notes, "notes", 1000, false),
            ContactName = contact.Name, Email = contact.Email, Phone = contact.Phone,
            EventSnapshot = JsonSerializer.Serialize(review.Event), CreatedUtc = now, ModifiedUtc = now,
        };
        var keys = new HashSet<string>();
        var ticket = review.Lines.Any(l => l.Allocation == AllocationStatus.Waiting) ? await CategoryCapacity.NextTicket(db, ct) : 0;
        foreach (var (team, line) in input.Teams.Zip(review.Lines))
        {
            string? categoryKey = null;
            ManagedTeam? profile = null;
            if (team.ManagedTeamId is int teamId)
            {
                profile = profiles[teamId];
                if (profile.ArchivedUtc.HasValue || profile.Version != team.ProfileVersion || profile.Name != team.Name ||
                    profile.Club != registration.Club || profile.Country != registration.Country)
                    throw new RequestConflictException("profileChanged");
                categoryKey = $"{teamId}/{line.OfferingId}";
                if (!keys.Add(categoryKey) || await db.RegisteredTeams.AnyAsync(t => t.ActiveTeamCategory == categoryKey, ct))
                    throw new RequestConflictException("duplicateTeam");
            }
            var adult = team.Contact == null ? null : Contact(team.Contact, $"teams[{registration.Entries.Count}].");
            registration.Entries.Add(new RegisteredTeam
            {
                ManagedTeamId = profile?.Id, SubmittedById = participant, ActiveTeamCategory = categoryKey,
                ProfileSnapshot = profile == null ? null : ManagedTeams.Snapshot(profile),
                Allocation = line.Allocation, InitiallyWaiting = line.Allocation == AllocationStatus.Waiting,
                QueueTicket = line.Allocation == AllocationStatus.Waiting ? ticket++ : null,
                History = [new AllocationChange { Status = line.Allocation, AtUtc = now, ActorId = db.ActorId ?? participant,
                    Action = db.ActorId.HasValue ? "manual" : "submitted" }],
                PricingModel = line.PricingModel, UnitPriceMinor = line.UnitPriceMinor, PlayerCount = line.PlayerCount,
                OfferingId = line.OfferingId, Category = line.Category, FeeMinor = line.FeeMinor, Currency = line.Currency,
                Name = Text(team.Name, "teamName", 120)!, ContactName = adult?.Name, Email = adult?.Email, Phone = adult?.Phone
            });
        }
        db.Registrations.Add(registration);
        await db.SaveChangesAsync(ct);
        await context.RequestServices.GetRequiredService<Payments.PaymentWorkflow>().Enroll(registration, context, ct);
        await context.RequestServices.GetRequiredService<MailEvents>().Registration(db, registration, MailKind.Registration, "created", ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return Results.Ok(await Receipt(registration, db, ct));
    }

    private static async Task<object> Receipt(TeamRegistration r, LigaCupContext db, CancellationToken ct) => new
    {
        paymentEnabled = r.Source == RegistrationSource.Online && await db.Set<RegistrationFinance>().AnyAsync(f => f.RegistrationId == r.Id, ct),
        r.Reference, status = RegistrationStatus.Submitted, r.CreatedUtc, @event = JsonSerializer.Deserialize<RegistrationEvent>(r.EventSnapshot),
        teams = r.Entries.OrderBy(e => e.Id).Select(e => new { Name = e.OriginalName ?? e.Name, Category = e.OriginalCategory ?? e.Category, e.PricingModel, e.UnitPriceMinor, e.PlayerCount, e.FeeMinor, e.Currency,
            allocation = e.InitiallyWaiting ? AllocationStatus.Waiting : AllocationStatus.Submitted }),
        totals = Totals(r.Entries.Where(e => !e.InitiallyWaiting).OrderBy(e => e.Id).Select(e => new FeeTotal(e.Currency, e.FeeMinor)))
    };

    private static async Task<IResult> OrganizerList(string slug, LigaCupContext db, CancellationToken ct)
    {
        var id = await db.Tournaments.Where(t => t.Slug == slug && t.OrganizationId == db.OrganizationScope)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
        var rows = await db.Registrations.AsNoTracking().Where(r => r.OrganizationId == db.OrganizationScope && r.TournamentId == id)
            .OrderByDescending(r => r.CreatedUtc).Select(r => new
            {
                r.Reference, r.Source, r.Club, r.Country, r.ClubIdentifier, r.CreatedUtc, r.Status, r.ContactName, r.Email, r.Phone, r.Notes,
                teams = r.Entries.OrderBy(e => e.Id).Select(e => new { e.Id, e.OfferingId, e.Allocation, e.ExpiresUtc, e.Name, e.Category, e.ContactName, e.Email, e.Phone, e.FeeMinor, e.Currency })
            }).ToListAsync(ct);
        return Results.Ok(rows);
    }
}
