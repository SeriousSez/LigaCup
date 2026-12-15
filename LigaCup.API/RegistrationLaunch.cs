using LigaCup.Infrastructure.Configuration;

namespace LigaCup.API;

/// <summary>Immutable launch policy for one application process and verified release.</summary>
public sealed class RegistrationLaunch
{
    private readonly HashSet<int>? stagingEvents;
    public bool Enabled { get; }
    public bool PublicEnabled { get; private init; }
    public bool OffersEnabled { get; private init; }
    public bool AllowsPublic(int id) => PublicEnabled && Allows(id);
    public bool Restricted => stagingEvents != null;
    public bool Allows(int eventId) => Enabled && (stagingEvents == null || stagingEvents.Contains(eventId));

    private RegistrationLaunch(bool enabled, HashSet<int>? events = null)
    {
        Enabled = PublicEnabled = OffersEnabled = enabled;
        stagingEvents = events;
    }

    public static RegistrationLaunch From(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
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
