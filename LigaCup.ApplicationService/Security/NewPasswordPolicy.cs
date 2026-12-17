using System.Diagnostics.CodeAnalysis;

namespace LigaCup.ApplicationService.Security;

/// <summary>Only for establishing credentials. Login and reauthentication verify the original hash.</summary>
public static class NewPasswordPolicy
{
    public const int Minimum = 15;
    public const int Maximum = 256;

    public static bool Accepts([NotNullWhen(true)] string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.EnumerateRunes().Count() is >= Minimum and <= Maximum;

    public static void Require([NotNull] string? value)
    {
        if (!Accepts(value))
            throw new InvalidOperationException($"Use a password of {Minimum} to {Maximum} characters.");
    }
}
