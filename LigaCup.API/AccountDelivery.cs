using System.Net;
using System.Net.Mail;
using System.Text.Json;
using System.Threading.Channels;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure.Configuration;

namespace LigaCup.API;

public sealed record AccountLaunch(bool Local, string Origin, DateTimeOffset Until, int ResetMinutes, string? Capture)
{
    public StagingParticipants? Acceptance { get; init; }
    public bool Enabled => DateTimeOffset.UtcNow < Until && (Acceptance?.Active ?? true);

    public static AccountLaunch From(IHostEnvironment env, IConfiguration config, string? release)
    {
        var closed = new AccountLaunch(false, "", DateTimeOffset.MinValue, 30, null);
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
        if (!env.IsStaging() && !env.IsProduction()) return closed;
        var site = HostedDatabase.For(env.EnvironmentName);
        var path = Path.Combine(env.ContentRootPath, $"appsettings.{site.Environment}.json");
        if (!File.Exists(path)) return closed;
        using var approval = new ConfigurationManager();
        using var file = File.OpenRead(path);
        approval.AddJsonStream(file);
        var hostedOrigin = "https://" + site.WebHost;
        if (string.IsNullOrEmpty(release) || approval["Accounts:ApprovedRelease"] != release ||
            config["Accounts:ApprovedRelease"] != release || !approval.GetValue<bool>("Accounts:Enabled") ||
            approval["Accounts:ExpiresUtc"] != config["Accounts:ExpiresUtc"] ||
            !DateTimeOffset.TryParseExact(approval["Accounts:ExpiresUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var until) ||
            config.GetSection("Cors:AllowedOrigins").Get<string[]>() is not [var allowed] || allowed != hostedOrigin ||
            config["AllowedHosts"] != site.ApiHost) return closed;
        site.Validate(config);
        if (env.IsStaging())
        {
            var scope = StagingParticipants.Read(approval, config, release, until);
            return scope == null ? closed : new(false, hostedOrigin, until, reset, null) { Acceptance = scope };
        }
        if (env.IsProduction() && (!approval.GetValue<bool>("Email:ExternalDelivery") ||
            !config.GetValue<bool>("Email:ExternalDelivery") || !approval.GetValue<bool>("Email:SenderAuthorized") ||
            !config.GetValue<bool>("Email:SenderAuthorized") ||
            new[] { "Host", "User", "Password" }.Any(k => string.IsNullOrWhiteSpace(config["Email:" + k])))) return closed;
        return new(false, hostedOrigin, until, reset, null);
    }

    public bool Allows(HttpContext http) => Enabled && (Acceptance?.Allows(http) ?? true) && (Local
        ? (http.Connection.RemoteIpAddress is not { } ip || IPAddress.IsLoopback(ip)) && http.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]"
        : HttpMethods.IsGet(http.Request.Method) || http.Request.Headers.Origin == Origin);
}

public sealed record AccountMessage(string To, string Subject, string Body);
public interface IAccountMail { void Enqueue(AccountMessage message); }

// Only enqueue after the database commit. No message bodies or provider errors enter application logs.
public sealed class AccountDelivery(AccountLaunch launch, IHostEnvironment env, IConfiguration config,
    ILogger<AccountDelivery> logger, StagingCapture? staging = null) : BackgroundService, IAccountMail
{
    private readonly Channel<AccountMessage> messages = Channel.CreateBounded<AccountMessage>(100);
    public void Enqueue(AccountMessage message)
    {
        if (!messages.Writer.TryWrite(message)) logger.LogWarning("Account delivery queue full.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in messages.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (!launch.Enabled) continue;
                if (launch.Acceptance != null)
                {
                    staging?.Capture(message);
                }
                else if (launch.Local && launch.Capture != null)
                {
                    Directory.CreateDirectory(launch.Capture);
                    var path = Path.Combine(launch.Capture, Guid.NewGuid().ToString("N"));
                    await File.WriteAllTextAsync(path + ".tmp", JsonSerializer.Serialize(message), stoppingToken);
                    File.Move(path + ".tmp", path + ".json");
                }
                else if (env.IsProduction() && !launch.Local)
                {
                    using var client = new SmtpClient(config["Email:Host"], config.GetValue("Email:Port", 587))
                    {
                        EnableSsl = true,
                        Credentials = new NetworkCredential(config["Email:User"], config["Email:Password"])
                    };
                    using var mail = new MailMessage("info@ligacupfodbold.dk", message.To, message.Subject, message.Body);
                    await client.SendMailAsync(mail, stoppingToken);
                }
            }
            catch (Exception) { logger.LogWarning("Could not deliver account email. Request a new link."); }
        }
    }

    public static AccountMessage Template(string address, AccountPurpose purpose, string language, string link, int minutes)
    {
        var english = language == "en";
        var title = purpose switch
        {
            AccountPurpose.Reset => english ? "Reset your password" : "Nulstil din adgangskode",
            AccountPurpose.ChangeEmail => english ? "Confirm your new email address" : "Bekræft din nye e-mailadresse",
            _ => english ? "Verify your email" : "Bekræft din e-mail"
        };
        var note = english ? $"The link expires in {minutes} minutes. If you did not request this, ignore this email."
            : $"Linket udløber om {minutes} minutter. Hvis du ikke har bedt om dette, kan du se bort fra mailen.";
        return new(address, "LIGA CUP · " + title, $"{title}\n\n{link}\n\n{note}\n\nLIGA CUP");
    }
}
