using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace LigaCup.API.Payments;

// Only MT sales-unit credentials. No configurable API origin, partner or live mode.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class VippsTestSettings
{
    public required int Organization { get; init; }
    public required int Version { get; init; }
    public required string Environment { get; init; }
    public required string Country { get; init; }
    public required string Msn { get; init; }
    public required string ClientId { get; init; }
    public required string ClientSecret { get; init; }
    public required string SubscriptionKey { get; init; }
    public string? WebhookSecret { get; init; }
    public string? PreviousWebhookSecret { get; init; }

    internal static VippsTestSettings[] Parse(string? json)
    {
        if (json == null) return [];
        VippsTestSettings[]? keys;
        try { keys = JsonSerializer.Deserialize<VippsTestSettings[]>(json); }
        catch (JsonException) { throw new InvalidDataException("Invalid MT configuration."); }
        static bool Valid(string? s) => s is { Length: >= 16 and <= 512 } && s.All(c => c is >= '!' and <= '~');
        if (keys is not { Length: > 0 and <= 32 } || keys.Any(k => k == null ||
            k.Organization < 1 || k.Version < 1 || k.Environment != "MT" || k.Country != "DK" ||
            !Regex.IsMatch(k.Msn ?? "", @"\A[1-9][0-9]{3,9}\z") ||
            !Valid(k.ClientId) || !Valid(k.ClientSecret) || !Valid(k.SubscriptionKey) ||
            k.WebhookSecret != null && !Valid(k.WebhookSecret) ||
            k.PreviousWebhookSecret != null && (k.WebhookSecret == null || !Valid(k.PreviousWebhookSecret))) ||
            keys.DistinctBy(k => (k.Organization, k.Version)).Count() != keys.Length ||
            keys.GroupBy(k => k.Msn).Any(g => g.DistinctBy(k => k.Organization).Count() != 1) ||
            keys.SelectMany(k => new[] { k.ClientId, k.ClientSecret, k.SubscriptionKey, k.WebhookSecret, k.PreviousWebhookSecret }
                .OfType<string>().Select(value => (value, k.Msn)))
                .GroupBy(v => v.value).Any(g => g.DistinctBy(v => v.Msn).Count() != 1))
            throw new InvalidDataException("Invalid MT configuration.");
        return keys;
    }
}
