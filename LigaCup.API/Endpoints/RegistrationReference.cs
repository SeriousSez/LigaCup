using System.Security.Cryptography;

namespace LigaCup.API.Endpoints;

public delegate string NewRegistrationReference();

internal static class RegistrationReference
{
    internal static string Create()
    {
        var characters = RandomNumberGenerator.GetString("23456789ABCDEFGHJKMNPQRSTUVWXYZ", 8);
        return $"LC-{characters[..4]}-{characters[4..]}";
    }
}
