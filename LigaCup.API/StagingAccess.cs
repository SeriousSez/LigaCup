using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;

namespace LigaCup.API;

public static class StagingAccess
{
    private const string Scheme = "StagingTester";
    internal const string WebOrigin = "https://staging.ligacupfodbold.dk";

    public static void AddStagingAccess(this IServiceCollection services)
    {
        services.AddAuthentication().AddCookie(Scheme, options =>
        {
            options.Cookie.Name = "__Host-LigaCupStageApi";
            options.Cookie.Path = "/";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
        });
    }

    public static void UseStagingAccess(this IApplicationBuilder app, IConfiguration configuration, string webOrigin = WebOrigin, string? requiredApiHost = null)
    {
        var digest = Convert.FromHexString(configuration["StagingAccess:PasswordHash"]
            ?? throw new InvalidOperationException("Staging tester credential is missing."));
        if (digest.Length != 32) throw new InvalidOperationException("Invalid staging password hash.");
        var release = configuration["Release:Id"]!;
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            context.Response.Headers.CacheControl = "private, no-store";
            var request = context.Request;
            var origin = request.Headers.Origin.ToString();
            if (requiredApiHost != null && (!request.IsHttps ||
                !string.Equals(request.Host.Host, requiredApiHost, StringComparison.OrdinalIgnoreCase) ||
                request.Host.Port is not (null or 443)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (origin.Length > 0 && origin != webOrigin && origin != "https://staging.api.ligacupfodbold.dk")
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            if (request.Path == "/staging-access" && HttpMethods.IsPost(request.Method))
            {
                if (origin != webOrigin || request.ContentType != "application/x-www-form-urlencoded"
                    || request.ContentLength is not (> 0 and <= 1024))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                var form = await request.ReadFormAsync(context.RequestAborted);
                var password = form["password"].ToString();
                if (!CryptographicOperations.FixedTimeEquals(digest, SHA256.HashData(Encoding.UTF8.GetBytes(password))))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }
                var identity = new ClaimsIdentity([new Claim("stage-release", release)], Scheme);
                await context.SignInAsync(Scheme, new ClaimsPrincipal(identity));
                context.Response.StatusCode = StatusCodes.Status204NoContent;
                return;
            }
            var session = await context.AuthenticateAsync(Scheme);
            if (!session.Succeeded || session.Principal?.FindFirst("stage-release")?.Value != release)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            // Application authorization continues to use the independent JWT bearer scheme.
            await next();
        });
    }
}
