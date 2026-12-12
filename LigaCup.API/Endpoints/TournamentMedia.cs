using System.Security.Claims;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using LigaCup.ApplicationService.Security;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public static partial class TournamentMedia
{
    internal const string Scheme = "WorkspaceImages";
    [GeneratedRegex(@"^[0-9a-f]{32}\.(png|jpe?g|gif|webp)$", RegexOptions.CultureInvariant)]
    private static partial Regex ImageName();
    internal static bool OwnedPath(string path, int org, int tournament)
    {
        var prefix = $"/uploads/rules/{org}/{tournament}/";
        return path.StartsWith(prefix, StringComparison.Ordinal) && ImageName().IsMatch(path[prefix.Length..]);
    }

    internal static bool OwnedVenuePath(string? path, int organization)
    {
        var prefix = $"/uploads/rules/{organization}/venues/";
        return path != null && path.StartsWith(prefix, StringComparison.Ordinal) && ImageName().IsMatch(path[prefix.Length..]);
    }

    public static void MapTournamentMedia(this WebApplication app)
    {
        app.MapGet("/uploads/rules/{**relative}", async (string relative, HttpContext http, LigaCupContext db, AuthService auth, IWebHostEnvironment env, CancellationToken ct) =>
        {
            var segments = relative.Split('/');
            if (segments.Any(s => string.IsNullOrWhiteSpace(s) || s is "." or ".." || s.EndsWith('.') || s.EndsWith(' ') ||
                s.Any(c => !char.IsLetterOrDigit(c) && c is not ('_' or '-' or '.' or ' ')))) return Results.NotFound();
            var contentType = Path.GetExtension(relative).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                _ => null
            };
            if (contentType == null) return Results.NotFound();
            var path = "/uploads/rules/" + relative;
            var org = segments.Length >= 2 && ImageName().IsMatch(segments[^1]) && int.TryParse(segments[0], out var owner) ? owner : (int?)null;
            var cup = segments.Length == 3 && org.HasValue && int.TryParse(segments[1], out var id) ? id : (int?)null;
            var session = await http.AuthenticateAsync(Scheme);
            var user = http.User.Identity?.IsAuthenticated == true ? http.User : session.Principal;
            var allowed = false;
            if (org.HasValue && user != null && int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
                && await auth.IsSessionValidAsync(user, ct))
                allowed = await db.OrganizationMemberships.AnyAsync(m => m.OrganizationId == org && m.UserId == userId &&
                    m.IsActive && m.User.IsActive && m.Organization.IsActive, ct);
            if (!allowed)
            {
                var readable = db.PublishedTournaments;
                if (user != null && int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var memberId) && await auth.IsSessionValidAsync(user, ct))
                    readable = readable.Union(db.Tournaments.Where(t => db.OrganizationMemberships.Any(m => m.OrganizationId == t.OrganizationId
                        && m.UserId == memberId && m.IsActive && m.User.IsActive && m.Organization.IsActive)));
                var publicCups = readable.Where(t => (!org.HasValue || t.OrganizationId == org) && (!cup.HasValue || t.Id == cup));
                if (org is int venueOrg && OwnedVenuePath(path, venueOrg))
                {
                    var versions = await db.Listings.Where(l => l.VenueVersionId != null && !l.ResultsOnly
                        && publicCups.Any(t => t.Id == l.TournamentId)).Select(l => l.VenueVersion!).Distinct().ToListAsync(ct);
                    allowed = versions.Any(v => v.Read().ParkingMap == path);
                }
                allowed = allowed || await db.Listings.AnyAsync(l => l.CoverUrl == path && publicCups.Any(t => t.Id == l.TournamentId), ct);
                if (!allowed)
                {
                    var html = await publicCups.Where(t => t.Rules!.Contains(path) || t.Parking!.Contains(path))
                        .Select(t => new { t.Rules, t.Parking }).ToListAsync(ct);
                    allowed = html.Any(t => References(t.Rules, path) || References(t.Parking, path));
                }
                if (!allowed)
                {
                    var logos = await db.Teams.Where(t => t.LogoUrl!.Contains(path) && publicCups.Any(p => p.Id == t.TournamentId))
                        .Select(t => t.LogoUrl).ToListAsync(ct);
                    allowed = logos.Any(url => SamePath(url, path));
                }
            }
            if (!allowed) return Results.NotFound();
            var file = Path.Combine(env.WebRootPath, "uploads", "rules", Path.Combine(segments));
            for (var dir = new FileInfo(file).Directory; dir != null && dir.Exists; dir = dir.Parent)
                if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) return Results.NotFound();
            if (new FileInfo(file) is { Exists: true } media && media.Attributes.HasFlag(FileAttributes.ReparsePoint)) return Results.NotFound();
            if (!File.Exists(file)) return Results.NotFound();
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file, contentType);
        });
    }

    private static bool References(string? html, string path)
    {
        if (string.IsNullOrEmpty(html)) return false;
        using var doc = new HtmlParser().ParseDocument(html);
        return doc.QuerySelectorAll("img[src]").Any(img => SamePath(img.GetAttribute("src"), path));
    }

    private static bool SamePath(string? url, string path) =>
        Uri.TryCreate(new Uri("https://local.invalid/"), url, out var address) && address.AbsolutePath == path;
}
