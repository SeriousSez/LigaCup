using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Security;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public static class AppearanceEndpoints
{
    public record Change(string? Mode, string? Theme);

    public static void MapAppearance(this IEndpointRouteBuilder app)
    {
        // Also available to staff and referees when participant registration is closed.
        var group = app.MapGroup("/api/auth/appearance").WithTags("Auth").RequireAuthorization();
        group.MapGet("", async (HttpContext http, LigaCupContext db, CancellationToken ct) =>
        {
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == http.AccountId(), ct);
            return Results.Ok(Appearance.For(user));
        });
        group.MapPatch("", async (Change change, HttpContext http, LigaCupContext db, AuthService auth, CancellationToken ct) =>
        {
            if (change is { Mode: null, Theme: null } ||
                change.Mode is not (null or "system" or "light" or "dark") ||
                change.Theme is not (null or "classic" or "midnight" or "graphite" or "stadium" or "crimson"))
                return Results.BadRequest();

            await using var tx = await db.BeginWriteAsync(ct);
            if (!await auth.IsSessionValidAsync(http.User, ct)) return Results.Unauthorized();
            var user = await db.Users.SingleAsync(u => u.Id == http.AccountId(), ct);
            if (change.Mode != null) user.AppearanceMode = change.Mode;
            if (change.Theme != null) user.ColourTheme = change.Theme;
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
            return Results.Ok(Appearance.For(user));
        });
    }
}
