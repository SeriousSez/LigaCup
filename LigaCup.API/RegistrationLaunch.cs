using LigaCup.Infrastructure.Configuration;

namespace LigaCup.API;

/// <summary>Immutable launch policy for one application process and verified release.</summary>
public sealed class RegistrationLaunch
{
    private readonly HashSet<int>? stagingEvents;
    public bool Enabled { get; }
    public bool Restricted => stagingEvents != null;
    public bool Allows(int eventId) => Enabled && (stagingEvents == null || stagingEvents.Contains(eventId));

    private RegistrationLaunch(bool enabled, HashSet<int>? events = null)
    {
        Enabled = enabled;
        stagingEvents = events;
    }

    public static RegistrationLaunch From(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
    {
        var settings = config.GetSection("StagingRegistration");
        if (!settings.GetValue<bool>("Enabled"))
            return new(env.IsDevelopment() || env.IsEnvironment("Testing"));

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
        return new(true, ids.ToHashSet());
    }
}
