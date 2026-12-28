using System.Security.Cryptography;

namespace LigaCup.API.Endpoints;

public delegate string NewRegistrationReference();

internal static class RegistrationReference
{
    internal static string Create() => Create("LC");
    internal static string CreateEnquiry() => Create("LCQ");

    private static string Create(string prefix)
    {
        var characters = RandomNumberGenerator.GetString("23456789ABCDEFGHJKMNPQRSTUVWXYZ", 8);
        return $"{prefix}-{characters[..4]}-{characters[4..]}";
    }
}
