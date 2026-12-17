using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record DiscoveryFilter(double? Latitude = null, double? Longitude = null, double? Radius = null,
    bool Nearest = false, string? TeamType = null, string? Age = null, string? Level = null,
    string? PlayingFormat = null, string? Availability = null, string? Environment = null,
    string? Query = null, DateTime? From = null, string Period = "all", DateTime? Today = null,
    int Page = 1, int Size = 12);

internal static class Discovery
{
    internal static bool ValidPoint(double? lat, double? lng) =>
        (lat == null && lng == null) || (lat is >= -90 and <= 90 && lng is >= -180 and <= 180);

    private static double Haversine(double lat, double lng, double targetLat, double targetLng)
    {
        const double radians = Math.PI / 180;
        static double Square(double x) => x * x;
        var a = Square(Math.Sin((targetLat - lat) * radians / 2)) +
            Math.Cos(lat * radians) * Math.Cos(targetLat * radians) * Square(Math.Sin((targetLng - lng) * radians / 2));
        return 2 * 6371.0088 * Math.Asin(Math.Sqrt(Math.Clamp(a, 0, 1)));
    }

    private static string? Period(CommercialListing l, DateTime today)
    {
        var t = l.Tournament;
        if (t.Status == TournamentStatus.InProgress) return "live";
        if (t.Status is TournamentStatus.Completed or TournamentStatus.Archived ||
            (l.EndsUtc ?? t.TournamentDateUtc) < today) return "past";
        return !l.ResultsOnly && t.TournamentDateUtc.HasValue ? "upcoming" : null;
    }

    private sealed record Match(CommercialListing Listing, double? Distance, int[] Categories);

    // Keep the search origin out of URLs, caches, event DTOs and storage. No team identifier is accepted.
    internal static async Task<IResult> Search(DiscoveryFilter f, LigaCupContext db, TimeProvider clock,
        RegistrationLaunch launch, HttpResponse response, CancellationToken ct)
    {
        response.Headers.CacheControl = "no-store";
        if (!ValidPoint(f.Latitude, f.Longitude) || f.Latitude == null && (f.Radius != null || f.Nearest) ||
            f.Radius is < 0 or > 20100 || f.Page is < 1 or > 1000000 || f.Size is < 1 or > 100 ||
            f.TeamType is not (null or "" or "Youth" or "Senior") || f.Query?.Length > 240 ||
            f.Period is not ("all" or "live" or "upcoming" or "past"))
            throw new RequestValidationException("filters", "invalid");

        var now = clock.GetUtcNow().UtcDateTime;
        var today = f.Today ?? now.Date;
        var listings = await CommercialEndpoints.Listings(db).AsNoTracking()
            .Where(l => db.PublishedTournaments.Any(t => t.Id == l.TournamentId)).ToListAsync(ct);
        var links = listings.ToDictionary(l => l.TournamentId, l => l.Tournament.Slug);
        var venues = listings.ToDictionary(l => l.TournamentId, l => l.VenueVersion?.Read());
        var categories = listings.Where(l => !l.ResultsOnly).SelectMany(l => l.Offerings.Where(o => o.Active)).ToArray();
        var counts = await CategoryCapacity.Read(db, categories.Select(o => o.Id).ToArray(), now, ct);
        var availability = listings.Where(l => !l.ResultsOnly).SelectMany(l => l.Offerings.Where(o => o.Active)
            .Select(o => (o.Id, State: CommercialEndpoints.PublicAvailability(o, l, counts.GetValueOrDefault(o.Id),
                now, launch.PublicEnabled).ToString()))).ToDictionary(x => x.Id, x => x.State);

        // Only published, same-organization category venues can supersede an event venue.
        // An address override invalidates the pin, even when the previous venue has coordinates.
        var byId = listings.ToDictionary(l => l.TournamentId);
        double? Distance(CommercialListing l, ParticipationOffering? o)
        {
            if (f.Latitude is not double lat || f.Longitude is not double lng) return null;
            if (o?.CompetitionId is int id && byId.TryGetValue(id, out var linked) &&
                linked.Tournament.OrganizationId == l.Tournament.OrganizationId &&
                (linked.VenueVersionId != null || linked.Address != null || linked.Venue != null)) l = linked;
            var v = venues[l.TournamentId];
            if (l.Address != null || v?.Latitude is not decimal y || v.Longitude is not decimal x ||
                !ValidPoint((double)y, (double)x)) return null;
            return Haversine(lat, lng, (double)y, (double)x);
        }

        static bool Accepts(string? filter, string? value) => string.IsNullOrEmpty(filter) || filter == value;
        bool EnvironmentMatches(PlayingEnvironment env) => f.Environment == "Mixed" ||
            env == PlayingEnvironment.Mixed || Accepts(f.Environment, env.ToString());
        var categoryFilter = new[] { f.TeamType, f.Age, f.Level, f.PlayingFormat, f.Availability }.Any(s => !string.IsNullOrEmpty(s));
        var query = f.Query?.Trim();
        var matches = new List<Match>();
        foreach (var l in listings)
        {
            var t = l.Tournament;
            if (f.Period != "all" && Period(l, today) != f.Period ||
                f.From.HasValue && !((l.EndsUtc ?? t.TournamentDateUtc) >= f.From)) continue;
            var (venue, address) = CommercialEndpoints.PublicVenue(l, venues[l.TournamentId]);
            if (!string.IsNullOrEmpty(query) && !new[] { l.PublicTitle ?? t.Name, venue, address }
                .Any(s => s?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)) continue;
            var offers = l.Offerings.Where(o => !l.ResultsOnly && o.Active).ToArray();
            if (f.Environment == "Mixed" && PlayingConditions.Summary(offers.Select(o => o.Environment ?? l.Environment)
                    .DefaultIfEmpty(l.Environment)) != PlayingEnvironment.Mixed) continue;
            if (offers.Length == 0)
            {
                var km = Distance(l, null);
                if (!categoryFilter && EnvironmentMatches(l.Environment) && (f.Radius == null || km <= f.Radius))
                    matches.Add(new(l, km, []));
                continue;
            }
            var relevant = offers.Where(o =>
                    Accepts(f.TeamType, ManagedTeams.IsYouthGroup(o.Age) ? "Youth" : o.Age == "Senior" ? "Senior" : null) &&
                    Accepts(f.Age, o.Age) && Accepts(f.Level, o.Level) && Accepts(f.PlayingFormat, o.PlayingFormat) &&
                    Accepts(f.Availability, availability[o.Id]) && EnvironmentMatches(o.Environment ?? l.Environment))
                .Select(o => (o.Id, Km: Distance(l, o))).Where(x => f.Radius == null || x.Km <= f.Radius)
                .OrderBy(x => x.Km ?? double.PositiveInfinity).ThenBy(x => x.Id).ToArray();
            if (relevant.Length > 0) matches.Add(new(l, relevant[0].Km, relevant.Select(x => x.Id).ToArray()));
        }

        var sorted = matches.OrderBy(m => f.Nearest ? m.Distance ?? double.PositiveInfinity : 0)
            .ThenBy(m => (m.Listing.Tournament.TournamentDateUtc?.Ticks ?? 0) * (f.Period == "past" ? -1 : 1))
            .ThenBy(m => m.Listing.TournamentId);
        var page = sorted.Skip((f.Page - 1) * f.Size).Take(f.Size).ToArray();
        var ids = page.Select(m => m.Listing.TournamentId).ToArray();
        var teams = await db.Teams.Where(t => ids.Contains(t.TournamentId)).GroupBy(t => t.TournamentId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        return Results.Ok(new
        {
            total = matches.Count,
            options = new
            {
                age = categories.Select(o => o.Age).OfType<string>().Distinct(),
                level = categories.Select(o => o.Level).OfType<string>().Distinct(),
                playingFormat = categories.Select(o => o.PlayingFormat).OfType<string>().Distinct(),
                availability = availability.Values.Distinct()
            },
            items = page.Select(m => new
            {
                listing = CommercialEndpoints.View(m.Listing, [], links, teams.GetValueOrDefault(m.Listing.TournamentId),
                    launch.PublicEnabled, counts, now),
                distanceKm = m.Distance,
                matchingIds = m.Categories
            })
        });
    }
}
