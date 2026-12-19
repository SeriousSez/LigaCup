using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

/// <summary>One-time test mail scoped to the requesting tester session. Never forwarded to SMTP or disk.</summary>
public sealed class StagingCapture(IDataProtectionProvider protection, TimeProvider clock) : IDisposable
{
    private readonly IDataProtector messages = protection.CreateProtector("LigaCup.Staging.Mail.v1");
    private readonly ITimeLimitedDataProtector browsers = protection.CreateProtector("LigaCup.Staging.Recovery.v1")
        .ToTimeLimitedDataProtector();
    private readonly MemoryCache pending = new(new MemoryCacheOptions { SizeLimit = 200 });
    private readonly object sync = new();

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

    private static object Key(string session, string address, AccountPurpose purpose) =>
        (session, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address.Trim().ToLowerInvariant()))), purpose);

    // Only the original signup session or the signed-in account may generate a fresh verification.
    public bool CanResend(HttpContext http, User user) =>
        http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value == user.Id.ToString() ||
        http.Items[StagingAccess.SessionClaim] is string session && pending.TryGetValue(("verify", session, user.Id), out _);

    private sealed record Envelope(DateTimeOffset Until, byte[] Data);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    internal void RememberSignup(HttpContext http, AccountPurpose purpose, int userId)
    {
        if (http.Items[StagingAccess.SessionClaim] is not string session) return;
        if (purpose == AccountPurpose.Verify)
            pending.Set(("verify", session, userId), true,
                new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(8) });
    }

    internal void Capture(HttpContext http, AccountMessage message, AccountPurpose purpose)
    {
        if (!AccountAddress.Synthetic(message.To) || http.Items[StagingAccess.SessionClaim] is not string session) return;
        var entry = new Envelope(clock.GetUtcNow() + Lifetime,
            messages.Protect(JsonSerializer.SerializeToUtf8Bytes(message with { Html = null })));
        lock (sync) pending.Set(Key(session, message.To, purpose), entry,
            new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Lifetime });
    }

    public record Pickup(string Address, AccountPurpose Purpose);
    public IResult Take(HttpContext http, Pickup request)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (http.Request.Headers.Origin != StagingAccess.WebOrigin ||
            http.Items[StagingAccess.SessionClaim] is not string session || !AccountAddress.Synthetic(request.Address))
            return Results.NotFound();
        var key = Key(session, request.Address, request.Purpose);
        lock (sync)
        {
            if (!pending.TryGetValue<Envelope>(key, out var item) || item == null) return Results.NotFound();
            pending.Remove(key);
            if (item.Until <= clock.GetUtcNow()) return Results.NotFound();
            var mail = JsonSerializer.Deserialize<AccountMessage>(messages.Unprotect(item.Data))!;
            return Results.Ok(new { mail.To, mail.Subject, mail.Body, mail.Action,
                submission = nameof(Submission.Capture) });
        }
    }

    public void Dispose() => pending.Dispose();
}
