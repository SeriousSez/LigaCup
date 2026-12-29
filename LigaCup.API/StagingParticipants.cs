using LigaCup.API.Endpoints;
using LigaCup.Infrastructure;
using LigaCup.ApplicationService.Payments;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace LigaCup.API;

internal static class StagingParticipants
{
    // The staging binary attests the release ID at startup. No mutable feature overlay or IIS policy change.
    internal static void Validate(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
    {
        var site = HostedDatabase.For("Staging");
        if (env.EnvironmentName != site.Environment || config["AllowedHosts"] != site.ApiHost ||
            config.GetSection("Cors:AllowedOrigins").Get<string[]>() is not [StagingAccess.WebOrigin] ||
            !Regex.IsMatch(verifiedRelease ?? "", @"\A[a-f0-9]{40}-[1-9][0-9]*-[1-9][0-9]*\z") ||
            config["Release:Id"] != verifiedRelease ||
            !Regex.IsMatch(config["StagingAccess:PasswordHash"] ?? "", @"\A[0-9a-fA-F]{64}\z") ||
            config.GetValue<bool>("Email:ExternalDelivery") || config.GetValue<bool>("Payments:Enabled") ||
            config.GetSection("StagingRegistration").Exists() || config.GetSection("Accounts:Acceptance").Exists())
            throw new InvalidOperationException("Invalid protected staging participant configuration.");
        site.Validate(config);
    }
}

/// <summary>One-time test mail scoped to the requesting tester session. Protected by the outbox and never forwarded to SMTP.</summary>
public sealed class StagingCapture(IDataProtectionProvider protection, TimeProvider clock) : IDisposable
{
    private readonly ITimeLimitedDataProtector browsers = protection.CreateProtector("LigaCup.Staging.Recovery.v1")
        .ToTimeLimitedDataProtector();
    private readonly MemoryCache pending = new(new MemoryCacheOptions { SizeLimit = 200 });

    // A shared tester password alone must never suffice to reset a different tester's account.
    // Bind this browser only after password authentication or proof consumption. Password/email changes
    // invalidate previous bindings. The cookie grants no application session or organization permissions.
    private static string Cookie(User user) => "__Host-LigaCupRecovery-" + user.Id;
    private static byte[] Stamp(User user) => SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{user.Id}/{user.PasswordHash}/{user.EmailKey}"));

    public void Remember(HttpContext http, User user)
    {
        if (user.VerifiedUtc == null || user.EmailKey == null || http.Items[StagingAccess.SessionClaim] == null) return;
        var duration = TimeSpan.FromDays(30);
        http.Response.Cookies.Append(Cookie(user), Convert.ToHexString(browsers.Protect(Stamp(user), duration)),
            new CookieOptions { Secure = true, HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = duration });
    }

    public bool CanRecover(HttpContext http, User user)
    {
        if (http.Request.Cookies[Cookie(user)] is not { } value || user.EmailKey == null) return false;
        try
        {
            var stamp = browsers.Unprotect(Convert.FromHexString(value), out _);
            return CryptographicOperations.FixedTimeEquals(stamp, Stamp(user));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return false; }
    }

    // Only the original signup session or the signed-in account may generate a fresh verification.
    public bool CanResend(HttpContext http, User user) =>
        http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value == user.Id.ToString() ||
        http.Items[StagingAccess.SessionClaim] is string session && pending.TryGetValue(("verify", session, user.Id), out _);

    internal void RememberSignup(HttpContext http, AccountPurpose purpose, int userId)
    {
        if (http.Items[StagingAccess.SessionClaim] is not string session) return;
        if (purpose == AccountPurpose.Verify)
            pending.Set(("verify", session, userId), true,
                new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(8) });
    }

    internal static bool CanInvite(HttpContext h) =>
        h.Request.Headers.Origin == StagingAccess.WebOrigin && h.Items[StagingAccess.SessionClaim] is string { Length: > 0 }
        && h.User.FindFirst("session")?.Value is { Length: > 0 };

    internal static string InvitationTag(HttpContext h, Notification n)
    {
        if (!CanInvite(h) || !AccountAddress.Synthetic(n.Recipient)) throw new UnauthorizedAccessException();
        return PaymentLedger.Digest(new { gate = h.Items[StagingAccess.SessionClaim], actor = h.AccountId(),
            login = h.User.FindFirst("session")!.Value, n.Id, n.Kind, n.Recipient, n.OrganizationId, n.TournamentId });
    }

    public record HelperPickup(int DutyId, int Version, string Address);

    // The editor middleware owns this write transaction. Never store a pickup in a retry receipt.
    internal async Task<IResult> TakeHelper(int id, HelperPickup request, HttpContext h, LigaCupContext db,
        MailRenderer renderer, CancellationToken ct)
    {
        if (!CanInvite(h) || !AccountAddress.Synthetic(request.Address)) return Results.NotFound();
        var now = clock.GetUtcNow().UtcDateTime;
        var duty = await db.Duties.SingleOrDefaultAsync(d => d.Id == request.DutyId && d.Version == request.Version &&
            d.TournamentId == id && d.Tournament.OrganizationId == db.OrganizationScope && d.Email == request.Address &&
            d.AcceptedUtc == null && d.RevokedUtc == null && d.ExpiresUtc > now && d.Digest != null, ct);
        if (duty == null) return Results.NotFound();
        var n = await db.Set<Notification>().SingleOrDefaultAsync(n => n.Kind == MailKind.HelperInvitation &&
            n.OrganizationId == db.OrganizationScope && n.TournamentId == id && n.Recipient == duty.Email &&
            n.ProofDigest == duty.Digest && n.State == MailState.Scheduled && n.ExpiresUtc > now, ct);
        if (n == null || n.ClientTag != InvitationTag(h, n)) return Results.NotFound();
        var mail = await renderer.Render(n, ct);
        if (mail == null) return Results.NotFound();
        n.State = MailState.Captured;
        n.SealedProof = null;
        return Results.Ok(new { mail.To, mail.Subject, mail.Body, mail.Action, submission = nameof(Submission.Capture) });
    }

    public record Pickup(string Address, AccountPurpose Purpose);
    public async Task<IResult> Take(HttpContext http, Pickup request, LigaCupContext db, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (http.Request.Headers.Origin != StagingAccess.WebOrigin ||
            http.Items[StagingAccess.SessionClaim] is not string session || !AccountAddress.Synthetic(request.Address) ||
            request.Purpose is not (AccountPurpose.Verify or AccountPurpose.Reset or AccountPurpose.ChangeEmail))
            return Results.NotFound();
        var address = request.Address.Trim().ToLowerInvariant();
        var kind = Enum.Parse<MailKind>(request.Purpose.ToString());
        await using var tx = await db.BeginWriteAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var n = await db.Set<Notification>().Where(n => n.Kind == kind && n.Recipient == address &&
            n.State == MailState.Scheduled && n.ExpiresUtc > now).OrderByDescending(n => n.CreatedUtc).FirstOrDefaultAsync(ct);
        if (n == null || n.ClientTag != PaymentLedger.Digest(new { session, n.Id })) return Results.NotFound();
        var mail = await http.RequestServices.GetRequiredService<MailRenderer>().Render(n, ct);
        if (mail == null) return Results.NotFound();
        n.State = MailState.Captured;
        n.SealedProof = null;
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return Results.Ok(new { mail.To, mail.Subject, mail.Body, mail.Action, submission = nameof(Submission.Capture) });
    }

    public void Dispose() => pending.Dispose();
}
