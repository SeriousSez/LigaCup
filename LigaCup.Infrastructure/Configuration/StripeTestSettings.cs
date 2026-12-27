using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LigaCup.Infrastructure.Configuration;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class StripeTestSettings
{
    public const string FileName = "ligacup-stripe.config";
    public required int Organization { get; init; }
    public required int Version { get; init; }
    public required string Account { get; init; }
    public required string SecretKey { get; init; }
    public required string SigningSecret { get; init; }

    public static StripeTestSettings[] Parse(string? json)
    {
        if (json == null) return [];
        StripeTestSettings[]? entries;
        try { entries = JsonSerializer.Deserialize<StripeTestSettings[]>(json); }
        catch (JsonException) { throw new InvalidDataException("Invalid sandbox configuration."); }
        if (entries is not { Length: > 0 and <= 32 } || entries.Any(e => e == null ||
            e.Organization <= 0 || e.Version <= 0 ||
            !Regex.IsMatch(e.Account ?? "", @"\Aacct_[a-zA-Z0-9]{6,48}\z") ||
            !Regex.IsMatch(e.SecretKey ?? "", @"\Ask_test_[a-zA-Z0-9_]{16,220}\z") ||
            !Regex.IsMatch(e.SigningSecret ?? "", @"\Awhsec_[a-zA-Z0-9_]{16,160}\z")) ||
            entries.DistinctBy(e => (e.Organization, e.Version)).Count() != entries.Length ||
            entries.GroupBy(e => e.Account).Any(g => g.DistinctBy(e => e.Organization).Count() != 1) ||
            entries.GroupBy(e => e.SigningSecret).Any(g => g.DistinctBy(e => e.Account).Count() != 1) ||
            entries.GroupBy(e => e.SecretKey).Any(g => g.DistinctBy(e => e.Account).Count() != 1))
            throw new InvalidDataException("Invalid sandbox configuration.");
        return entries;
    }

    // Same release-bound protection as staging mail, with a separate purpose and file.
    private static AesGcm Cipher(string root)
    {
        if (root.Length < 32) throw new InvalidOperationException("Missing staging protection key.");
        return new(HMACSHA256.HashData(Encoding.UTF8.GetBytes(root), "LigaCup/Staging/stripe-test/v1"u8), 16);
    }

    public static byte[] Seal(string json, string root, string release)
    {
        Parse(json);
        var data = Encoding.UTF8.GetBytes(json);
        var file = new byte[28 + data.Length];
        RandomNumberGenerator.Fill(file.AsSpan(0, 12));
        using var aes = Cipher(root);
        try { aes.Encrypt(file.AsSpan(0, 12), data, file.AsSpan(28), file.AsSpan(12, 16), Encoding.UTF8.GetBytes(release)); }
        finally { CryptographicOperations.ZeroMemory(data); }
        return file;
    }

    public static StripeTestSettings[] Open(byte[] file, string root, string release)
    {
        if (file.Length is < 29 or > 32768) throw new InvalidDataException();
        using var aes = Cipher(root);
        var data = new byte[file.Length - 28];
        try
        {
            aes.Decrypt(file.AsSpan(0, 12), file.AsSpan(28), file.AsSpan(12, 16), data, Encoding.UTF8.GetBytes(release));
            return Parse(Encoding.UTF8.GetString(data));
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
}
