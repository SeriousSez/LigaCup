namespace LigaCup.API;

/// <summary>Staging uses the normal publication, organization and capacity rules for every event.</summary>
public sealed record RegistrationLaunch(bool Enabled, bool PublicEnabled, bool OffersEnabled, bool Staging)
{
    public static RegistrationLaunch From(IHostEnvironment env, IConfiguration config, string? verifiedRelease)
    {
        if (env.IsStaging())
        {
            StagingParticipants.Validate(env, config, verifiedRelease);
            return new(true, true, true, true);
        }
        var local = env.IsDevelopment() || env.IsEnvironment("Testing");
        return new(local, local && config.GetValue("Registration:Public", true),
            local && config.GetValue("Registration:Offers", true), false);
    }
}
