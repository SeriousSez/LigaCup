using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record RegistrationContact(string Name, string Email, string Phone);
public record TeamInput(string Name, int OfferingId, RegistrationContact? Contact);
public record RegistrationInput(string Club, string Country, string? ClubIdentifier, RegistrationContact Contact,
    string? Notes, TeamInput[] Teams, string ReviewToken);
public record RegistrationEvent(string Title, DateTime? TournamentDateUtc, DateTime? EndsUtc, string? Venue,
    string? Address, string? Rules, string? Conditions, string[] Contacts);
public record QuotedCategory(int OfferingId, string Category, int FeeMinor, string Currency, DateTime? ClosesUtc);
public record FeeTotal(string Currency, long FeeMinor);
public record RegistrationReview(RegistrationEvent Event, QuotedCategory[] Lines, FeeTotal[] Totals, string ReviewToken);

public static class RegistrationEndpoints
{
    private static readonly HashSet<string> Countries = ReadCountryCodes();

    private static HashSet<string> ReadCountryCodes()
    {
        using var data = typeof(RegistrationEndpoints).Assembly.GetManifestResourceStream("LigaCup.CountryCodes")!;
        return JsonSerializer.Deserialize<HashSet<string>>(data)!;
    }

    internal static bool Enabled(IHostEnvironment env) => env.IsDevelopment() || env.IsEnvironment("Testing");

    public static void AddRegistrationLimits(this IServiceCollection services) => services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.AddPolicy("registration", http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "local", _ => new FixedWindowRateLimiterOptions
            { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    });

    internal static Task<Dictionary<int, int>> CountEntries(LigaCupContext db, int[] ids, CancellationToken ct) =>
        ids.Length == 0 ? Task.FromResult(new Dictionary<int, int>()) :
        db.CapacityEntries.Where(e => e.OfferingId.HasValue && ids.Contains(e.OfferingId.Value))
            .GroupBy(e => e.OfferingId!.Value).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);

    public static void MapRegistrationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/registrations/{slug}", OrganizerList).RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Edit));
        if (!Enabled(app.Environment)) return;
        var group = app.MapGroup("/api/listings/{slug}/registration")
            .WithMetadata(new RequestSizeLimitAttribute(65536)).RequireRateLimiting("registration");
        group.MapPost("/review", async (string slug, int[] offeringIds, LigaCupContext db, CancellationToken ct) =>
        {
            var (_, review) = await Quote(db, slug, offeringIds, ct);
            return Results.Ok(review);
        });
        group.MapPost("/", Submit);
    }

    private static async Task<(CommercialListing Listing, RegistrationReview Review)> Quote(
        LigaCupContext db, string slug, int[] ids, CancellationToken ct)
    {
        if (ids.Length is < 1 or > 20) throw Invalid("teams");
        var l = await CommercialEndpoints.Listings(db).AsNoTracking().SingleOrDefaultAsync(l => !l.ResultsOnly
            && db.PublishedTournaments.Any(t => t.Id == l.TournamentId && t.Slug == slug), ct) ?? throw new KeyNotFoundException();
        var counts = await CountEntries(db, ids.Distinct().ToArray(), ct);
        var categories = l.Offerings.ToDictionary(o => o.Id);
        var now = DateTime.UtcNow;
        foreach (var group in ids.GroupBy(id => id))
        {
            if (!categories.TryGetValue(group.Key, out var o) || !o.Active)
                throw new RequestConflictException("Unavailable");
            var state = o.Availability(l, true, now, counts.GetValueOrDefault(o.Id), group.Count());
            if (state != RegistrationAvailability.Open) throw new RequestConflictException(state.ToString());
        }
        var contacts = await CommercialEndpoints.ConfirmedContacts(db)
            .Where(c => c.TournamentEligible && c.OrganizationId == l.Tournament.OrganizationId).ToArrayAsync(ct);
        var venue = l.VenueVersion?.Read();
        var info = new RegistrationEvent(l.PublicTitle ?? l.Tournament.Name, l.Tournament.TournamentDateUtc, l.EndsUtc,
            l.Venue ?? venue?.Name, l.Address ?? venue?.Address(), LigaCup.ApplicationService.Security.RichHtml.Sanitize(l.Tournament.Rules), l.Details,
            CommercialEndpoints.Assigned(l, contacts).Select(c => c.Email).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        var lines = ids.Select(id => categories[id]).Select(o => new QuotedCategory(o.Id, o.Name,
            o.InheritFee ? l.DefaultFeeMinor : o.FeeMinor, o.InheritFee ? l.DefaultCurrency ?? "DKK" : o.Currency,
            o.ClosesUtc ?? l.ClosesUtc)).ToArray();
        var token = Hash(JsonSerializer.Serialize(new { l.TournamentId, info, lines }));
        return (l, new RegistrationReview(info, lines, Totals(lines.Select(o => new FeeTotal(o.Currency, o.FeeMinor))), token));
    }

    private static FeeTotal[] Totals(IEnumerable<FeeTotal> fees) => fees.GroupBy(p => p.Currency)
        .Select(g => new FeeTotal(g.Key, g.Sum(p => p.FeeMinor))).ToArray();
    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
    private static RequestValidationException Invalid(string field) => new(field, "invalid");
    private static string? Text(string? value, string field, int max, bool required = true)
    {
        value = value?.Trim();
        if ((required && string.IsNullOrEmpty(value)) || value?.Length > max) throw Invalid(field);
        return string.IsNullOrEmpty(value) ? null : value;
    }
    private static RegistrationContact Contact(RegistrationContact? c, string prefix = "")
    {
        var name = Text(c?.Name, prefix + "name", 120)!;
        var email = Text(c?.Email, prefix + "email", 200)!;
        var phone = Text(c?.Phone, prefix + "phone", 40)!;
        if (!MailAddress.TryCreate(email, out var address) || address.Address != email) throw Invalid(prefix + "email");
        if (phone.Count(char.IsAsciiDigit) < 4 || phone.Any(ch => !char.IsAsciiDigit(ch) && !"+() .-/".Contains(ch))) throw Invalid(prefix + "phone");
        return new(name, email, phone);
    }

    private static async Task<IResult> Submit(string slug, RegistrationInput input, HttpRequest http, LigaCupContext db,
        [FromServices] NewRegistrationReference nextReference, CancellationToken ct)
    {
        if (!Guid.TryParseExact(http.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            throw Invalid("operation");
        if (input.Teams is not { Length: >= 1 and <= 20 } || input.Teams.Any(t => t == null)) throw Invalid("teams");
        var operation = Hash(key.ToString("D"));
        var hash = Hash(JsonSerializer.Serialize(new { slug, input }));
        await using var tx = await db.BeginWriteAsync(ct);
        var saved = await db.Registrations.Include(r => r.Entries).SingleOrDefaultAsync(r => r.OperationHash == operation, ct);
        if (saved != null)
            return saved.RequestHash == hash ? Results.Ok(Receipt(saved)) : Results.Conflict(new { message = "operation" });

        var (listing, review) = await Quote(db, slug, input.Teams.Select(t => t.OfferingId).ToArray(), ct);
        if (review.ReviewToken != input.ReviewToken) return Results.Conflict(new { message = "reviewChanged", review });
        var contact = Contact(input.Contact);
        var country = Text(input.Country, "country", 2)!.ToUpperInvariant();
        if (!Countries.Contains(country)) throw Invalid("country");

        // BeginWriteAsync serializes allocation across instances. The unique index also guards storage.
        var reference = nextReference();
        for (var attempt = 1; await db.Registrations.AnyAsync(r => r.Reference == reference, ct); attempt++)
        {
            if (attempt >= 8) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            reference = nextReference();
        }
        var now = DateTime.UtcNow;
        var registration = new TeamRegistration
        {
            TournamentId = listing.TournamentId, OrganizationId = listing.Tournament.OrganizationId,
            Reference = reference, OperationHash = operation, RequestHash = hash,
            Club = Text(input.Club, "club", 120)!, Country = country,
            ClubIdentifier = Text(input.ClubIdentifier, "clubIdentifier", 80, false), Notes = Text(input.Notes, "notes", 1000, false),
            ContactName = contact.Name, Email = contact.Email, Phone = contact.Phone,
            EventSnapshot = JsonSerializer.Serialize(review.Event), CreatedUtc = now, ModifiedUtc = now,
        };
        foreach (var (team, line) in input.Teams.Zip(review.Lines))
        {
            var adult = team.Contact == null ? null : Contact(team.Contact, $"teams[{registration.Entries.Count}].");
            registration.Entries.Add(new RegisteredTeam
            {
                OfferingId = line.OfferingId, Category = line.Category, FeeMinor = line.FeeMinor, Currency = line.Currency,
                Name = Text(team.Name, "teamName", 120)!, ContactName = adult?.Name, Email = adult?.Email, Phone = adult?.Phone
            });
        }
        db.Registrations.Add(registration);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return Results.Ok(Receipt(registration));
    }

    private static object Receipt(TeamRegistration r) => new
    {
        r.Reference, r.Status, r.CreatedUtc, @event = JsonSerializer.Deserialize<RegistrationEvent>(r.EventSnapshot),
        teams = r.Entries.OrderBy(e => e.Id).Select(e => new { e.Name, e.Category, e.FeeMinor, e.Currency }),
        totals = Totals(r.Entries.OrderBy(e => e.Id).Select(e => new FeeTotal(e.Currency, e.FeeMinor)))
    };

    private static async Task<IResult> OrganizerList(string slug, LigaCupContext db, CancellationToken ct)
    {
        var id = await db.Tournaments.Where(t => t.Slug == slug && t.OrganizationId == db.OrganizationScope)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
        var rows = await db.Registrations.AsNoTracking().Where(r => r.OrganizationId == db.OrganizationScope && r.TournamentId == id)
            .OrderByDescending(r => r.CreatedUtc).Select(r => new
            {
                r.Reference, r.Club, r.Country, r.ClubIdentifier, r.CreatedUtc, r.Status, r.ContactName, r.Email, r.Phone, r.Notes,
                teams = r.Entries.OrderBy(e => e.Id).Select(e => new { e.Name, e.Category, e.ContactName, e.Email, e.Phone, e.FeeMinor, e.Currency })
            }).ToListAsync(ct);
        return Results.Ok(rows);
    }
}
