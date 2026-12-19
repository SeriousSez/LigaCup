using System.Net;
using System.Security.Cryptography;
using System.Text;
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

internal sealed class SubmissionReport
{
    public volatile Submission Result;
    public string? ReviewId { get; init; }
}

internal sealed class AccountDelivery(AccountLaunch launch, StagingMailPolicy policy, AccountSmtp smtp,
    ILogger<AccountDelivery> logger) : BackgroundService, IAccountMail
{
    private record Work(AccountMessage Message, SubmissionReport? Report);
    private readonly Channel<Work> messages = Channel.CreateBounded<Work>(100);

    public void Enqueue(AccountMessage message)
    {
        if (launch.Local && launch.Capture != null && !messages.Writer.TryWrite(new(message, null)))
            logger.LogWarning("Local account capture queue full.");
    }

    // Only the protected staging path can queue external work. Never retain HttpContext.
    public void Stage(HttpContext http, AccountMessage message, string? currentAddress, AccountPurpose purpose,
        int userId, StagingCapture capture)
    {
        var result = policy.Decide(http, currentAddress, message.To, purpose);
        var report = new SubmissionReport { Result = result,
            ReviewId = result == Submission.Queued ? Guid.NewGuid().ToString("N") : null };
        capture.Capture(http, message, purpose, userId, report);
        if (report.Result == Submission.Queued && !messages.Writer.TryWrite(new(message, report)))
        {
            report.Result = Submission.Busy;
            logger.LogWarning("Account delivery queue full.");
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
                else if (launch.Staging && policy.Settings.Mode == "ApprovedStaging" && work.Report != null)
                    work.Report.Result = await smtp.Submit(policy.Settings, work.Message, work.Report.ReviewId!, stoppingToken);
            }
            catch (Exception)
            {
                if (work.Report != null) work.Report.Result = Submission.Failed;
                logger.LogWarning("Account message unavailable. Request a new link.");
            }
        }
    }
}

internal sealed class StagingMailPolicy
{
    public StagingMailSettings Settings { get; }
    private readonly string? release;
    private readonly byte[]? key;
    private readonly TimeProvider clock;
    private readonly List<(DateTimeOffset At, string Address)> attempts = [];

    public StagingMailPolicy(StagingMailSettings settings, string? release, string? root, TimeProvider clock)
    {
        settings.Validate();
        Settings = settings;
        this.release = release;
        this.clock = clock;
        if (settings.Mode == "ApprovedStaging" && !string.IsNullOrEmpty(release) && root is { Length: >= 32 })
            key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(root),
                "LigaCup/Staging/mail-approval/v1"u8);
    }

    public static StagingMailPolicy Load(IHostEnvironment env, AccountLaunch launch, IConfiguration config, string? release)
    {
        var file = Path.Combine(AppContext.BaseDirectory, StagingMailSettings.FileName);
        if (!env.IsStaging() || !launch.Staging || !launch.Enabled || release == null || !File.Exists(file))
            return new(new(), null, null, TimeProvider.System);
        var root = config["Jwt:Key"]!;
        return new(StagingMailSettings.Open(File.ReadAllBytes(file), root, release), release, root, TimeProvider.System);
    }

    public Submission Decide(HttpContext http, string? source, string destination, AccountPurpose purpose)
    {
        if (key == null) return Submission.Capture;
        var path = http.Request.Path.Value;
        var validAction = purpose switch
        {
            AccountPurpose.Verify => path is "/api/account/signup" or "/api/account/resend",
            AccountPurpose.Reset => path == "/api/account/forgot",
            AccountPurpose.ChangeEmail => path == "/api/account/email",
            _ => false
        };
        // The shared tester password, a user-supplied flag or an approved address alone is insufficient.
        if (!validAction || !string.Equals(source, Settings.Signup, StringComparison.OrdinalIgnoreCase) ||
            destination != (purpose == AccountPurpose.ChangeEmail ? Settings.Change : Settings.Signup) ||
            http.Request.Headers.Origin != StagingAccess.WebOrigin || http.Items[StagingAccess.SessionClaim] == null ||
            http.Request.Cookies["__Host-LigaCupStageApi"] is not { Length: > 0 } cookie ||
            http.Request.Headers["X-LigaCup-Mail-Approval"].ToString() is not { Length: 64 } signature ||
            signature.Any(c => !char.IsAsciiHexDigit(c))) return Submission.PolicyBlocked;
        var payload = $"{release}\n{cookie}\n{path}\n{destination}";
        var expected = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload));
        if (!CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(signature)))
            return Submission.PolicyBlocked;

        lock (attempts)
        {
            var now = clock.GetUtcNow();
            attempts.RemoveAll(x => x.At <= now.AddHours(-1));
            if (attempts.Count >= 8 || attempts.Count(x => x.Address == destination) >= 5)
                return Submission.Limited;
            attempts.Add((now, destination));
        }
        return Submission.Queued;
    }
}
