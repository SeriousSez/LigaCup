using System.Net;
using System.Text.Json;
using System.Threading.Channels;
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
    Timeout, TemporaryRejection, RecipientRejected, PermanentRejection, Failed
}

internal sealed class AccountDelivery(AccountLaunch launch, StagingMailPolicy policy, IAccountSmtp smtp,
    ILogger<AccountDelivery> logger) : BackgroundService, IAccountMail
{
    private record Work(AccountMessage Message, string? Id);
    private readonly Channel<Work> messages = Channel.CreateBounded<Work>(100);

    public void Enqueue(AccountMessage message)
    {
        if (launch.Local && launch.Capture != null && !messages.Writer.TryWrite(new(message, null)))
            logger.LogWarning("Local account capture queue full.");
    }

    // Only committed, server-rendered account actions reach this method.
    public void Stage(HttpContext http, AccountMessage message, string? currentAddress, AccountPurpose purpose,
        int userId, StagingCapture capture, string requestId)
    {
        capture.RememberSignup(http, purpose, userId);
        if (AccountAddress.Synthetic(message.To))
        {
            capture.Capture(http, message, purpose);
            return;
        }
        try
        {
            var decision = policy.Reserve(http, currentAddress, message.To, purpose, userId, requestId);
            if (decision != Submission.Queued)
            {
                logger.LogWarning("Account SMTP skipped {Outcome}", decision);
                return;
            }
            if (!messages.Writer.TryWrite(new(message, requestId)))
            {
                policy.Complete(requestId, Submission.Busy);
                logger.LogWarning("Account delivery queue full.");
            }
        }
        catch (Exception)
        {
            // The account is already committed. Never fall back to a real-address pickup.
            logger.LogWarning("Account mail budget unavailable. SMTP suppressed.");
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in messages.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (!launch.Enabled) continue;
                if (launch.Local && launch.Capture != null)
                {
                    Directory.CreateDirectory(launch.Capture);
                    var path = Path.Combine(launch.Capture, Guid.NewGuid().ToString("N"));
                    await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(work.Message), stoppingToken);
                    File.Move(path + ".tmp", path + ".json");
                }
                else if (launch.Staging && policy.Settings.Mode == "StagingSmtp" && work.Id != null)
                {
                    var outcome = await smtp.Submit(policy.Settings, work.Message, work.Id, stoppingToken);
                    policy.Complete(work.Id, outcome);
                }
            }
            catch (Exception)
            {
                logger.LogWarning("Account mail or submission receipt unavailable.");
            }
        }
    }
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

    public Submission Reserve(HttpContext http, string? source, string destination, AccountPurpose purpose, int userId, string id)
    {
        if (Settings.Mode != "StagingSmtp" || limits == null || !AccountAddress.External(destination))
            return Submission.PolicyBlocked;
        var path = http.Request.Path.Value;
        var validAction = purpose switch
        {
            AccountPurpose.Verify => path is "/api/account/signup" or "/api/account/resend",
            AccountPurpose.Reset => path == "/api/account/forgot",
            AccountPurpose.ChangeEmail => path == "/api/account/email" && http.User.Identity?.IsAuthenticated == true,
            _ => false
        };
        if (!validAction || !HttpMethods.IsPost(http.Request.Method) || userId <= 0 ||
            (purpose != AccountPurpose.ChangeEmail && !string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)) ||
            http.Request.Headers.Origin != StagingAccess.WebOrigin || http.Items[StagingAccess.SessionClaim] is not string { Length: > 0 })
            return Submission.PolicyBlocked;
        var ip = http.Connection.RemoteIpAddress;
        if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
        return limits.Reserve(id, userId, destination, ip?.ToString() ?? "unknown") ? Submission.Queued : Submission.Limited;
    }

    public void Complete(string id, Submission result) => limits!.Complete(id, result);
}
