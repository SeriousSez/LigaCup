using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LigaCup.Infrastructure.Configuration;

// This file is created only after candidate verification. The installed IIS configuration
// stays immutable. No SMTP values enter the configuration providers or their debug views.
public sealed class StagingMailSettings
{
    public const string FileName = "ligacup-mail.config";
    private const string Mailbox = "info@ligacupfodbold.dk";
    public string Mode { get; init; } = "Capture";
    public string Host { get; init; } = "websmtp.simply.com";
    public int Port { get; init; } = 587;
    public string Tls { get; init; } = "StartTls";
    public int TimeoutSeconds { get; init; } = 15;
    public string User { get; init; } = Mailbox;
    public string Sender { get; init; } = Mailbox;
    public string DisplayName { get; init; } = "LIGA CUP";
    public string? ReplyTo { get; init; }
    public string? Password { get; init; }
    public string? ProofKey { get; init; }
    public string? PreviousProofKey { get; init; }
    public string? TriggerKey { get; init; }
    public bool ExternalOnly { get; init; }

    public void Validate()
    {
        if (ProofKey is { Length: < 32 } || PreviousProofKey is { Length: < 32 } ||
            TriggerKey is { Length: < 32 } || (PreviousProofKey != null && ProofKey == null) ||
            (ExternalOnly && TriggerKey == null) ||
            (TriggerKey != null && (TriggerKey == ProofKey || TriggerKey == PreviousProofKey)))
            throw new InvalidOperationException("Invalid staging notification keys.");
        if (Mode == "Capture" && Password == null) return;
        if (Mode != "StagingSmtp" || Host != "websmtp.simply.com" || Port != 587 || Tls != "StartTls" ||
            TimeoutSeconds is < 3 or > 30 || Sender != Mailbox || User != Sender || DisplayName != "LIGA CUP" ||
            ReplyTo is not (null or Mailbox) || string.IsNullOrWhiteSpace(Password))
            throw new InvalidOperationException("Invalid restricted staging mail configuration.");
    }

    private static byte[] Key(string root)
    {
        if (root.Length < 32) throw new InvalidOperationException("Missing staging protection key.");
        return HMACSHA256.HashData(Encoding.UTF8.GetBytes(root), "LigaCup/Staging/mail-config/v1"u8);
    }

    public byte[] Seal(string root, string release)
    {
        Validate();
        var data = JsonSerializer.SerializeToUtf8Bytes(this);
        var result = new byte[28 + data.Length];
        RandomNumberGenerator.Fill(result.AsSpan(0, 12));
        using var aes = new AesGcm(Key(root), 16);
        aes.Encrypt(result.AsSpan(0, 12), data, result.AsSpan(28), result.AsSpan(12, 16), Encoding.UTF8.GetBytes(release));
        CryptographicOperations.ZeroMemory(data);
        return result;
    }

    public static StagingMailSettings Open(byte[] file, string root, string release)
    {
        if (file.Length is < 29 or > 16384) throw new InvalidDataException();
        using var aes = new AesGcm(Key(root), 16);
        var data = new byte[file.Length - 28];
        aes.Decrypt(file.AsSpan(0, 12), file.AsSpan(28), file.AsSpan(12, 16), data, Encoding.UTF8.GetBytes(release));
        try
        {
            var settings = JsonSerializer.Deserialize<StagingMailSettings>(data) ?? throw new InvalidDataException();
            settings.Validate();
            return settings;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }
}
