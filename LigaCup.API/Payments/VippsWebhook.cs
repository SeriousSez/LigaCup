using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;

namespace LigaCup.API.Payments;

internal sealed partial class VippsProvider
{
    private static string EventIdentity(VippsEvent e) =>
        PaymentLedger.Digest(new { e.Reference, e.PspReference, e.Name, e.Amount, e.Success });

    public PaymentNotice? Verify(ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, string path)
    {
        if (!policy.Local || path != policy.VippsCallback || body.Length is 0 or > 16384 ||
            !headers.TryGetValue("Host", out var host) || string.IsNullOrEmpty(host) ||
            !headers.TryGetValue("x-ms-date", out var date) ||
            !DateTimeOffset.TryParseExact(date, "r", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ||
            (clock.GetUtcNow() - time).Duration() > TimeSpan.FromMinutes(5) ||
            !headers.TryGetValue("x-ms-content-sha256", out var hash) ||
            hash != Convert.ToBase64String(SHA256.HashData(body.Span)) ||
            !headers.TryGetValue("Authorization", out var auth) || auth.Length > 256) return null;
        var signed = Encoding.UTF8.GetBytes($"POST\n{path}\n{date};{host};{hash}");
        var supplied = Encoding.ASCII.GetBytes(auth);
        bool Signed(string? secret)
        {
            if (secret == null) return false;
            var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed);
            var expected = "HMAC-SHA256 SignedHeaders=x-ms-date;host;x-ms-content-sha256&Signature=" + Convert.ToBase64String(mac);
            return CryptographicOperations.FixedTimeEquals(supplied, Encoding.ASCII.GetBytes(expected));
        }

        var verified = policy.SalesUnits.Where(k => Signed(k.WebhookSecret) || Signed(k.PreviousWebhookSecret)).ToArray();
        if (verified.Length == 0) return null;
        VippsEvent? e;
        try { e = JsonSerializer.Deserialize<VippsEvent>(body.Span, JsonSerializerOptions.Web); }
        catch (JsonException) { return null; }
        if (e == null || e.Msn != verified[0].Msn || !Guid.TryParseExact(e.Reference, "N", out _) ||
            e.PspReference is not { Length: > 0 and <= 128 } || e.Success == null || e.Amount?.Currency != "DKK" ||
            e.Name is not ("CREATED" or "AUTHORIZED" or "ABORTED" or "EXPIRED" or "TERMINATED" or
                "CAPTURED" or "CANCELLED" or "REFUNDED")) return null;
        var merchant = policy.Merchant(verified[0]);
        var refund = e.Name == "REFUNDED";
        if (refund && !Guid.TryParseExact(e.IdempotencyKey, "N", out _)) return null;
        var identity = EventIdentity(e);
        // Lookup only. The workflow binds the signing version and retrieves the same event
        // and current aggregate through the pinned API credential before committing a receipt.
        return new(policy.Realm, Name, merchant, merchant + "/" + e.Reference,
            refund ? merchant + "/" + e.IdempotencyKey : "", merchant + "/" + identity, identity,
            PaymentState.Pending, 0, "")
        { VerifiedCredentials = verified.Select(k => $"{merchant}/{k.Version}/api").ToArray() };
    }
}
