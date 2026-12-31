using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;

namespace LigaCup.API.Endpoints;

/// <summary>One write transaction per HTTP command, including its durable retry receipt.</summary>
public static class EditingCommands
{
    public static void UseEditingCommands(this WebApplication app) => app.Use(async (context, next) =>
    {
        var path = (context.Request.Path.Value ?? "").ToLowerInvariant().TrimEnd('/');
        var metadata = context.GetEndpoint()?.Metadata;
        var launch = metadata?.GetMetadata<RegistrationLaunch>();
        if (launch?.Staging == true && HttpMethods.IsPost(context.Request.Method) &&
            context.Request.Headers.Origin != StagingAccess.WebOrigin)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        var policy = metadata?.GetMetadata<OrganizationPolicy>();
        if (policy == null) { await next(context); return; }

        context.Response.Headers.CacheControl = "private, no-store";
        var db = context.RequestServices.GetRequiredService<LigaCupContext>();
        var ct = context.RequestAborted;
        var read = policy.ReadOnly || context.Request.Method is "GET" or "HEAD";
        // Keep the staging event lookup and command (including receipt replay) under one lock.
        await using var transaction = read && launch?.Staging != true ? null : await db.BeginWriteAsync(ct);
        var auth = context.RequestServices.GetRequiredService<LigaCup.ApplicationService.Security.AuthService>();
        if (!read && !await auth.IsSessionValidAsync(context.User, ct))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        if (!await AuthorizationPolicies.AuthorizeAsync(context, db, policy.Permission))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        int? stagingEvent = null;
        if (launch?.Staging == true)
        {
            var slug = context.Request.RouteValues["slug"] as string;
            stagingEvent = await db.Tournaments.Where(t => t.OrganizationId == db.OrganizationScope && t.Slug == slug)
                .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct);
            if (!stagingEvent.HasValue)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }
        db.ActorId = int.Parse(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (policy.Permission == Permission.Platform)
            app.Logger.LogInformation("Platform operation {Method} {Path} by account {AccountId}",
                context.Request.Method, path, context.User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (read) {
            if (path.StartsWith("/api/admin/tournaments/") || path.StartsWith("/api/admin/commercial/") || path == "/api/admin/organizer/venues")
                await context.SignInAsync(TournamentMedia.Scheme, context.User);
            await next(context);
            return;
        }
        var useReceipt = policy.UseEditingContract && !context.Request.HasFormContentType;
        var body = "";
        if (useReceipt)
        {
            context.Request.EnableBuffering();
            body = await new StreamReader(context.Request.Body, leaveOpen: true).ReadToEndAsync(ct);
            context.Request.Body.Position = 0;
        }
        var key = useReceipt ? context.Request.Headers["Idempotency-Key"].ToString() : "";
        if (policy.Permission == Permission.Duty && (!Guid.TryParseExact(key, "D", out var command) || command == Guid.Empty))
            throw new RequestValidationException("operation", "Missing command identifier.");
        if (key.Length > 100) throw new RequestValidationException("operation", "Operation key is too long.");
        var scope = context.User.FindFirstValue(ClaimTypes.NameIdentifier) + ":" + key;
        if (stagingEvent.HasValue)
            scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"stage-registration/{stagingEvent}/{scope}")));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(context.Request.Method + context.Request.Path.Value + body)));
        if (key.Length > 0)
        {
            var receipt = await db.CommandReceipts.FindAsync(scope);
            if (receipt is not null)
            {
                // Historical receipts all belonged to the initial organization. Platform account commands
                // still require current platform authority and the exact original path and payload.
                if (receipt.RequestHash != hash || (policy.Permission != Permission.Platform && receipt.OrganizationId != db.OrganizationScope))
                    throw new RequestConflictException("This operation ID was already used for a different request.");
                context.Response.StatusCode = receipt.StatusCode;
                context.Response.ContentType = receipt.ContentType;
                await context.Response.WriteAsync(receipt.Body);
                return;
            }
        }

        // Intentional immediate commands have their own semantics. Replacement forms need a baseline.
        if (useReceipt && context.Request.Method == "PUT" && !path.EndsWith("/group") && !path.EndsWith("/password")
            && !path.EndsWith("/status") && !path.EndsWith("/stoppage") && !path.EndsWith("/matches/bulk"))
        {
            object? entity = null;
            var numbers = Regex.Matches(path, @"\d+").Select(m => int.Parse(m.Value)).ToArray();
            if (numbers.Length > 0)
            {
                var id = numbers[^1];
                entity = path.Contains("/matches/") ? await db.Matches.FindAsync(id)
                    : path.Contains("/teams/") ? await db.Teams.FindAsync(id)
                    : path.Contains("/players/") ? await db.Players.FindAsync(id)
                    : path.Contains("/users/") ? await db.Users.FindAsync(id)
                    : path.Contains("/groups/") ? null : await db.Tournaments.FindAsync(id);
            }
            if (entity is not null)
            {
                using var json = JsonDocument.Parse(string.IsNullOrEmpty(body) ? "{}" : body);
                var expected = json.RootElement.TryGetProperty("revision", out var value) ? value.GetString() : null;
                RequireRevision(expected, EditRevision.For(entity, path.StartsWith("/api/live/")));
            }
        }

        // Cover changes without a match push (fixture generation, deletion, seeding,
        // publication, venue and roster edits). Remember visibility before withdrawal.
        int? publicId = null;
        if ((path.StartsWith("/api/admin/tournaments/") || path.StartsWith("/api/admin/commercial/")
            || path.StartsWith("/api/admin/organizer/events/"))
            && int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var tournamentId)
            && await db.PublishedTournaments.AnyAsync(t => t.Id == tournamentId && t.OrganizationId == db.OrganizationScope, ct))
            publicId = tournamentId;
        var sporting = policy.Permission == Permission.Duty || path.StartsWith("/api/live/");
        var before = sporting ? await SportingLog.Before(context, db, ct) : null;
        var original = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context);
            if (context.Response.StatusCode < 400)
            {
                buffer.Position = 0;
                var result = await new StreamReader(buffer, leaveOpen: true).ReadToEndAsync();
                if (before != null) await SportingLog.Record(context, db, before, key, ct);
                if (key.Length > 0)
                    db.CommandReceipts.Add(new CommandReceipt { Id = scope, OrganizationId = db.OrganizationScope, RequestHash = hash,
                        StatusCode = context.Response.StatusCode, Body = result, ContentType = context.Response.ContentType ?? "application/json" });
                await db.SaveChangesAsync(context.RequestAborted);
                await transaction!.CommitAsync(context.RequestAborted);
                var notifications = context.RequestServices.GetRequiredService<PendingNotifications>();
                if (policy.Permission == Permission.Platform && path.StartsWith("/api/admin/users/") &&
                    context.Request.Method is "DELETE" or "PUT" &&
                    int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var accountId))
                    notifications.Disconnect.Add(accountId);
                if (path.StartsWith("/api/admin/") && int.TryParse(context.Request.RouteValues["id"]?.ToString(), out var changed)
                    && (path.StartsWith("/api/admin/tournaments/") || path.StartsWith("/api/admin/organizer/events/")))
                    notifications.ChangedTournament = changed;
                await notifications.FlushAsync(publicId);
                if (context.Items[typeof(Notification)] is Notification mail)
                    await MailWorker.TestCapture(context, mail);
            }
            else await transaction!.RollbackAsync();
            buffer.Position = 0;
            await buffer.CopyToAsync(original);
        }
        finally { context.Response.Body = original; }
    });

    public static void RequireRevision(string? expected, string actual)
    {
        if (string.IsNullOrEmpty(expected) || expected != actual)
            throw new RequestConflictException("This record changed or its revision is missing. Reload server values, review your preserved draft, and resolve the conflict before saving.");
    }
}
