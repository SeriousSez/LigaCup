using System.Security.Cryptography;
using System.Text;
using LigaCup.Domain.Entities;

namespace LigaCup.API;

// No release ID in the key schedule. Keep the retiring key until its last queued link expires.
internal sealed class MailProofs
{
    private readonly string realm;
    private readonly byte[][] keys;

    public MailProofs(IWebHostEnvironment host, IConfiguration settings, StagingMailPolicy policy)
    {
        realm = host.EnvironmentName;
        var current = policy.Settings.ProofKey ?? settings["MailKeys:Current"];
        if (current == null && host.IsDevelopment())
        {
            var dir = Directory.CreateDirectory(Path.Combine(host.ContentRootPath, "App_Data"));
            var path = Path.Combine(dir.FullName, "mail.key");
            if (!File.Exists(path))
            {
                using var stream = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(RandomNumberGenerator.GetBytes(32));
                stream.Flush(true);
            }
            var key = File.ReadAllBytes(path);
            if (key.Length != 32) throw new InvalidOperationException("Invalid development mail key.");
            current = Convert.ToBase64String(key);
        }
        // Hosted startup already requires the persistent protected environment signing secret.
        current ??= settings["Jwt:Key"];
        if (current is not { Length: >= 32 }) throw new InvalidOperationException("Missing persistent mail key.");
        keys = new[] { current, policy.Settings.PreviousProofKey ?? settings["MailKeys:Previous"] }.Where(k => k != null)
            .Select(k => k!.Length < 32 ? throw new InvalidOperationException("Invalid mail key.") :
                HMACSHA256.HashData(Encoding.UTF8.GetBytes(k), Encoding.UTF8.GetBytes($"LigaCup/{realm}/mail/proof/v1"))).ToArray();
    }

    private static byte[] Binding(Notification n) => Encoding.UTF8.GetBytes(
        $"{n.Id}/{n.Kind}/{n.UserId}/{n.RegistrationId}/{n.EntryId}/{n.ProofDigest}/{n.Recipient}");

    public void Protect(Notification n, string token)
    {
        var data = new byte[28 + Encoding.ASCII.GetByteCount(token)];
        RandomNumberGenerator.Fill(data.AsSpan(0, 12));
        using var cipher = new AesGcm(keys[0], 16);
        cipher.Encrypt(data.AsSpan(0, 12), Encoding.ASCII.GetBytes(token), data.AsSpan(28), data.AsSpan(12, 16), Binding(n));
        n.SealedProof = Convert.ToBase64String(data);
    }

    public string Open(Notification n)
    {
        var data = Convert.FromBase64String(n.SealedProof!);
        if (data.Length != 92) throw new CryptographicException();
        foreach (var key in keys)
        {
            try
            {
                using var cipher = new AesGcm(key, 16);
                Span<byte> plain = new byte[64];
                cipher.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), plain, Binding(n));
                return Encoding.ASCII.GetString(plain);
            }
            catch (AuthenticationTagMismatchException) { }
        }
        throw new CryptographicException();
    }
}
