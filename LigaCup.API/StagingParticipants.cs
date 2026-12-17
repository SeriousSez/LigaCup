using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LigaCup.Domain.Entities;
using Microsoft.AspNetCore.Mvc;

namespace LigaCup.API;

/// <summary>Additional, independent approval on top of the existing eight-hour staging tester session.</summary>
public sealed class StagingParticipants
{
    private readonly byte[] tester, reader, publicKey;
    private readonly HashSet<string> recipients;
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public int Tournament { get; }
    public bool Active => DateTimeOffset.UtcNow >= Start && DateTimeOffset.UtcNow < End;

    private StagingParticipants(DateTimeOffset start, DateTimeOffset end, int tournament,
        string[] addresses, byte[] tester, byte[] reader, byte[] publicKey)
    {
        Start = start;
        End = end;
        Tournament = tournament;
        recipients = new(addresses, StringComparer.Ordinal);
        this.tester = tester;
        this.reader = reader;
        this.publicKey = publicKey;
    }

    internal static StagingParticipants? Read(IConfiguration file, IConfiguration effective, string release, DateTimeOffset end)
    {
        var match = Regex.Match(release, @"\A[a-f0-9]{40}-([1-9][0-9]*)-[1-9][0-9]*\z");
        const string prefix = "Accounts:Acceptance:";
        var approval = file.GetSection(prefix.TrimEnd(':'));
        var actual = effective.GetSection(prefix.TrimEnd(':'));
        if (!match.Success || !approval.Exists() || !approval.AsEnumerable(true).OrderBy(x => x.Key)
                .SequenceEqual(actual.AsEnumerable(true).OrderBy(x => x.Key)) ||
            approval["Capture"] != "EncryptedMemory" ||
            effective.GetValue<bool>("Email:ExternalDelivery") || effective.GetValue<bool>("Payments:Enabled") ||
            effective.GetValue<bool>("StagingRegistration:Enabled") ||
            file["Accounts:ResetMinutes"] != "2" || effective["Accounts:ResetMinutes"] != "2" ||
            !DateTimeOffset.TryParseExact(approval["StartsUtc"], "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var start) ||
            start > DateTimeOffset.UtcNow || end <= DateTimeOffset.UtcNow || end <= start || end - start > TimeSpan.FromHours(2) ||
            !int.TryParse(approval["TournamentId"], out var tournament) || tournament <= 26)
            return null;

        var addresses = approval.GetSection("Recipients").Get<string[]>();
        var scoped = new[] { "coach", "other", "changed" }.Select(role => $"lc-{match.Groups[1].Value}-{role}@example.test");
        if (addresses == null || !addresses.SequenceEqual(scoped)) return null;
        try
        {
            var tester = Convert.FromHexString(approval["TesterSha256"] ?? "");
            var reader = Convert.FromHexString(approval["ReaderSha256"] ?? "");
            var key = Convert.FromBase64String(approval["PublicKey"] ?? "");
            if (tester.Length != 32 || reader.Length != 32 || tester.SequenceEqual(reader)) return null;
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(key, out var consumed);
            if (rsa.KeySize != 4096 || consumed != key.Length) return null;
            return new(start, end, tournament, addresses, tester, reader, key);
        }
        catch (Exception e) when (e is FormatException or CryptographicException or ArgumentException) { return null; }
    }

    public bool Recipient(string? email) => email != null && recipients.Contains(email);
    public bool Participant(User user) => Recipient(user.Email) && user.Username.StartsWith("lc-", StringComparison.Ordinal)
        && user.CreatedUtc >= Start.UtcDateTime && user.CreatedUtc < End.UtcDateTime;

    private static bool Matches(string? proof, byte[] hash) => proof is { Length: 64 } &&
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(proof)), hash);

    public bool Allows(HttpContext http) => Active && http.Request.IsHttps &&
        http.Request.Host.Value == "staging.api.ligacupfodbold.dk" && http.Request.Headers.Origin == StagingAccess.WebOrigin &&
        Matches(http.Request.Cookies["__Host-LigaCupParticipant"], tester);

    public bool CanRead(HttpContext http, string proof) => Allows(http) && Matches(proof, reader);

    public byte[] Seal(string body)
    {
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(publicKey, out _);
        var bytes = Encoding.UTF8.GetBytes(body);
        try { return rsa.Encrypt(bytes, RSAEncryptionPadding.OaepSHA256); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}

/// <summary>One encrypted message per approved recipient. No filesystem, outbound transport or durable retry.</summary>
public sealed class StagingCapture : IDisposable
{
    private readonly Dictionary<string, (DateTimeOffset Expiry, byte[] Ciphertext)> pending = new();
    private readonly Timer timer;
    private readonly StagingParticipants scope;
    private readonly TimeProvider clock;

    public StagingCapture(StagingParticipants scope, TimeProvider clock)
    {
        this.scope = scope;
        this.clock = clock;
        timer = new Timer(_ => Purge(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
    }

    public void Capture(AccountMessage message)
    {
        if (!scope.Active || !scope.Recipient(message.To)) return;
        var sealedBody = scope.Seal(message.Body);
        lock (pending) pending[message.To] = (clock.GetUtcNow().AddMinutes(5), sealedBody);
    }

    private void Purge()
    {
        lock (pending)
        {
            foreach (var item in pending)
                if (!scope.Active || item.Value.Expiry <= clock.GetUtcNow()) pending.Remove(item.Key);
        }
    }

    public record ReadRequest(string Address, string Proof);
    public IResult Take(HttpContext http, ReadRequest request)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        if (!scope.CanRead(http, request.Proof) || !scope.Recipient(request.Address)) return Results.NotFound();
        lock (pending)
        {
            if (!pending.Remove(request.Address, out var item) || item.Expiry <= clock.GetUtcNow()) return Results.NotFound();
            return Results.Bytes(item.Ciphertext, "application/octet-stream");
        }
    }

    public void Dispose()
    {
        timer.Dispose();
        lock (pending) pending.Clear();
    }
}
