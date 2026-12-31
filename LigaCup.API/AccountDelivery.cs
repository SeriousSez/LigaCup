using System.Net;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure.Configuration;

namespace LigaCup.API;

public sealed record AccountLaunch(bool Local, string Origin, DateTimeOffset Until, int ResetMinutes, string? Capture)
{
    public bool Staging { get; init; }
    public bool Enabled => DateTimeOffset.UtcNow < Until;

    public static AccountLaunch From(IHostEnvironment env, IConfiguration config, string? release)
    {
        var closed = new AccountLaunch(false, "", DateTimeOffset.MinValue, 30, null);
        if (env.IsStaging())
        {
            StagingParticipants.Validate(env, config, release);
            return new(false, StagingAccess.WebOrigin, DateTimeOffset.MaxValue, 10, null) { Staging = true };
        }
        if (!config.GetValue<bool>("Accounts:Enabled")) return closed;
        var reset = config.GetValue("Accounts:ResetMinutes", 30);
        if (reset is < 1 or > 60) throw new InvalidOperationException("Invalid password recovery lifetime.");
        if (env.IsDevelopment() || env.IsEnvironment("Testing"))
        {
            var origin = config["Cors:AllowedOrigins:0"] ?? "http://localhost:4200";
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var web) || !web.IsLoopback ||
                (!env.IsEnvironment("Testing") && (config["urls"]?.Split(';') is not { Length: > 0 } bindings ||
                bindings.Any(b => !Uri.TryCreate(b, UriKind.Absolute, out var u) || !u.IsLoopback))))
                throw new InvalidOperationException("Participant review requires explicit loopback bindings.");
            return new(true, web.GetLeftPart(UriPartial.Authority), DateTimeOffset.MaxValue, reset,
                env.IsEnvironment("Testing") ? null : Path.Combine(env.ContentRootPath, "App_Data", "account-mail"));
        }
        return closed; // Production accounts and SMTP require a separate launch review.
    }

    public bool Allows(HttpContext http) => Enabled && (Local
        ? (http.Connection.RemoteIpAddress is not { } ip || IPAddress.IsLoopback(ip)) && http.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]"
        : HttpMethods.IsGet(http.Request.Method) || http.Request.Headers.Origin == Origin);
}

public sealed record AccountMessage(string To, string Subject, string Body, string Action, string? Html)
{
    public override string ToString() => "Account email";
}

public interface IAccountMail
{
    void Enqueue(AccountMessage message);
}

internal enum Submission
{
    Capture, PolicyBlocked, Limited, Queued, Busy, Accepted, AuthenticationFailed, ConnectionFailed,
    Timeout, TemporaryRejection, RecipientRejected, PermanentRejection, Failed, Uncertain
}

internal sealed class StagingMailPolicy
{
    public StagingMailSettings Settings { get; }
    private readonly StagingMailLimits? limits;

    internal StagingMailPolicy(StagingMailSettings settings, StagingMailLimits? limits)
    {
        settings.Validate();
        Settings = settings;
        this.limits = limits;
    }

    public static StagingMailPolicy Load(IHostEnvironment env, AccountLaunch launch, IConfiguration config, string? release)
    {
        var file = Path.Combine(AppContext.BaseDirectory, StagingMailSettings.FileName);
        if (!env.IsStaging() || !launch.Staging || !launch.Enabled || release == null || !File.Exists(file))
            return new(new(), null);
        var root = config["Jwt:Key"]!;
        var directory = Path.Combine(env.ContentRootPath, "App_Data", "staging-mail");
        return new(StagingMailSettings.Open(File.ReadAllBytes(file), root, release),
            new StagingMailLimits(directory, root, TimeProvider.System));
    }

    internal static bool AllowsProof(HttpContext http, string? source, string destination, AccountPurpose purpose, int userId)
    {
        if (!AccountAddress.External(destination)) return false;
        var path = http.Request.Path.Value;
        // Only the two authorized management endpoints can request a proof for the stored address.
        var management = http.GetEndpoint()?.Metadata.GetMetadata<OrganizationPolicy>()?.Permission is
                Permission.WebsiteUsers or Permission.Platform &&
            path?.TrimEnd('/').EndsWith("/management", StringComparison.Ordinal) == true &&
            http.User.Identity?.IsAuthenticated == true && http.User.FindFirst("session") != null &&
            http.Request.RouteValues["id"]?.ToString() == userId.ToString();
        var validAction = purpose switch
        {
            AccountPurpose.Verify => management || path is "/api/account/signup" or "/api/account/resend",
            AccountPurpose.Reset => management || path == "/api/account/forgot",
            AccountPurpose.ChangeEmail => path == "/api/account/email" && http.User.Identity?.IsAuthenticated == true,
            _ => false
        };
        return validAction && HttpMethods.IsPost(http.Request.Method) && userId > 0 &&
            (purpose == AccountPurpose.ChangeEmail || string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) &&
            http.Request.Headers.Origin == StagingAccess.WebOrigin && http.Items[StagingAccess.SessionClaim] is string { Length: > 0 };
    }

    internal string? Client(HttpContext? h)
    {
        var ip = h?.Connection.RemoteIpAddress;
        if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
        return limits?.Client(ip?.ToString() ?? "unknown");
    }

    internal bool Budget(Notification n, string attempt) => limits != null &&
        limits.ReserveTagged(attempt, n.UserId, n.Recipient, n.ClientTag, n.OrganizationId);

    public void Complete(string id, Submission result) => limits!.Complete(id, result);
}
