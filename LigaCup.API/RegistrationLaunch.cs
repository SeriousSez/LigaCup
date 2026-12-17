using LigaCup.Infrastructure.Configuration;

namespace LigaCup.API;

/// <summary>Immutable launch policy for one application process and verified release.</summary>
public sealed class RegistrationLaunch
{
    private readonly HashSet<int>? stagingEvents;
    private DateTimeOffset? expiresUtc;
    private readonly bool enabled;
    public bool Enabled => enabled && (expiresUtc == null || DateTimeOffset.UtcNow < expiresUtc);
    public bool PublicEnabled { get; private init; }
    public bool OffersEnabled { get; private init; }
    public bool AllowsPublic(int id) => PublicEnabled && Allows(id);
    public bool Restricted => stagingEvents != null;
    private Func<bool>? participantAccess;
    public bool Allows(int eventId) => Enabled && (stagingEvents == null || stagingEvents.Contains(eventId))
        && (participantAccess?.Invoke() ?? true);

    internal static RegistrationLaunch ForParticipants(StagingParticipants scope, IHttpContextAccessor accessor) =>
        new(true, [scope.Tournament])
        {
            expiresUtc = scope.End,
            participantAccess = () => accessor.HttpContext is { } http && scope.Allows(http)
        };

    private RegistrationLaunch(bool enabled, HashSet<int>? events = null)
    {
        this.enabled = PublicEnabled = OffersEnabled = enabled;
        stagingEvents = events;
    }

    public static RegistrationLaunch From(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
    {
        if (env.IsStaging())
        {
            // Validate the private approval independently of environment, command-line and array overrides.
            var path = Path.Combine(env.ContentRootPath, "appsettings.Staging.json");
            if (File.Exists(path))
            {
                using var input = File.OpenRead(path);
                using var file = new ConfigurationManager();
                file.AddJsonStream(input);
                // An invalid or expired participant overlay must never fall back to a general registration window.
                if (file.GetSection("Accounts").Exists()) return new(false);
                if (file.GetValue<bool>("StagingRegistration:ManagementOnly"))
                    return Management(env, config, verifiedRelease, file);
            }
            if (config.GetValue<bool>("StagingRegistration:ManagementOnly"))
                throw new InvalidOperationException("Management approval file missing.");
        }
        return Configure(env, config, verifiedRelease);
    }

    private static RegistrationLaunch Management(IHostEnvironment env, IConfiguration config, string? verifiedRelease,
        IConfiguration approval)
    {
        const string prefix = "StagingRegistration:";
        var approvedIds = approval.GetSection(prefix + "TournamentIds").Get<int[]>();
        var launch = Configure(env, config, verifiedRelease);
        if (!launch.Restricted || launch.PublicEnabled || launch.OffersEnabled ||
            !approval.GetValue<bool>(prefix + "ManagementOnly") || !approval.GetValue<bool>(prefix + "Enabled") ||
            !config.GetValue<bool>(prefix + "ManagementOnly") ||
            approval.GetValue("Registration:Public", true) || approval.GetValue("Registration:Offers", true) ||
            approval[prefix + "ApprovedRelease"] != verifiedRelease ||
            approvedIds is not { Length: > 0 } || approvedIds.Distinct().Count() != approvedIds.Length ||
            !approvedIds.SequenceEqual(config.GetSection(prefix + "TournamentIds").Get<int[]>() ?? []) ||
            config[prefix + "ExpiresUtc"] != approval[prefix + "ExpiresUtc"] ||
            !DateTimeOffset.TryParseExact(approval[prefix + "ExpiresUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var end) ||
            config.GetValue<bool>("Payments:Enabled") || config.GetValue<bool>("Email:ExternalDelivery"))
            throw new InvalidOperationException("Invalid effective staging management policy.");
        launch.expiresUtc = end;
        return launch;
    }

    private static RegistrationLaunch Configure(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
    {
        var settings = config.GetSection("StagingRegistration");
        if (!settings.GetValue<bool>("Enabled"))
        {
            var local = env.IsDevelopment() || env.IsEnvironment("Testing");
            return new(local)
            {
                PublicEnabled = local && config.GetValue("Registration:Public", true),
                OffersEnabled = local && config.GetValue("Registration:Offers", true)
            };
        }

        var site = HostedDatabase.For("Staging");
        var ids = settings.GetSection("TournamentIds").Get<int[]>();
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>();
        if (env.EnvironmentName != site.Environment || config["AllowedHosts"] != site.ApiHost ||
            origins is not [var origin] || origin != "https://" + site.WebHost ||
            string.IsNullOrWhiteSpace(verifiedRelease) || settings["ApprovedRelease"] != verifiedRelease ||
            ids is not { Length: > 0 } || ids.Any(id => id <= 0))
            throw new InvalidOperationException("Invalid protected staging registration configuration.");

        // Validates provider, database name, server and TLS settings without opening a connection.
        site.Validate(config);
        // These restrictions can only narrow an already approved, release-bound test window.
        return new(true, ids.ToHashSet())
        {
            PublicEnabled = config.GetValue("Registration:Public", true),
            OffersEnabled = config.GetValue("Registration:Offers", true)
        };
    }
}
