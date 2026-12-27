using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LigaCup.API.Payments;

internal sealed record VippsAmount(string Currency, long Value);
internal sealed record VippsAggregate(VippsAmount AuthorizedAmount, VippsAmount CapturedAmount,
    VippsAmount CancelledAmount, VippsAmount RefundedAmount);
internal sealed record VippsMethod(string Type);
internal sealed record VippsDetails(string Reference, string State, VippsAmount Amount, VippsMethod PaymentMethod,
    VippsAggregate? Aggregate, string? RedirectUrl);
internal sealed record VippsEvent(string Reference, string PspReference, string Name, VippsAmount Amount,
    DateTimeOffset Timestamp, bool? Success, string? IdempotencyKey, string? Msn);
internal sealed record VippsCreated(string Reference, string RedirectUrl);

// This singleton owns only per-credential token slots and a connection pool. No default
// authentication headers, automatic redirects, cookies, request logging or write retries.
internal sealed class VippsClient(PaymentPolicy policy, TimeProvider clock, HttpMessageHandler handler) : IDisposable
{
    private const string Payments = "epayment/v1/payments";
    private readonly HttpClient http = new(handler)
    {
        BaseAddress = new("https://apitest.vipps.no/"), Timeout = TimeSpan.FromSeconds(8),
        MaxResponseContentBufferSize = 512 * 1024
    };
    private sealed record Token(
        [property: JsonPropertyName("token_type")] string Type,
        [property: JsonPropertyName("access_token")] string Value,
        [property: JsonPropertyName("expires_on")] long Until,
        [property: JsonPropertyName("expires_in")] long Lifetime);
    private sealed record Registrations(JsonElement Webhooks);
    private sealed class Slot
    {
        internal readonly SemaphoreSlim Gate = new(1);
        internal Token? Cached;
    }
    private readonly ConcurrentDictionary<VippsTestSettings, Slot> slots = new();

    private static HttpRequestMessage Request(VippsTestSettings k, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Merchant-Serial-Number", k.Msn);
        request.Headers.Add("Ocp-Apim-Subscription-Key", k.SubscriptionKey);
        request.Headers.Add("Vipps-System-Name", "ligacup");
        request.Headers.Add("Vipps-System-Version", "2.0");
        return request;
    }

    private async Task<Token> Access(VippsTestSettings k, Token? rejected, CancellationToken ct)
    {
        if (!policy.Local || !policy.SalesUnits.Contains(k)) throw new HttpRequestException();
        var slot = slots.GetOrAdd(k, _ => new());
        await slot.Gate.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow().ToUnixTimeSeconds();
            if (slot.Cached is { } cached && !ReferenceEquals(cached, rejected) && cached.Until > now + 60)
                return cached;
            slot.Cached = null;
            using var request = Request(k, HttpMethod.Post, "accesstoken/get");
            request.Headers.Add("client_id", k.ClientId);
            request.Headers.Add("client_secret", k.ClientSecret);
            using var response = await http.SendAsync(request, ct);
            var token = await Read<Token>(response, ct);
            if (token.Type != "Bearer" || token.Value is not { Length: > 0 and <= 16384 } ||
                token.Value.Any(c => c is < '!' or > '~') || token.Lifetime <= 60 || token.Until <= now + 60)
                throw new HttpRequestException();
            return slot.Cached = token with { Until = Math.Min(token.Until, now + Math.Min(3600, token.Lifetime)) };
        }
        finally { slot.Gate.Release(); }
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new JsonException();
    }

    private async Task<HttpResponseMessage> Send(VippsTestSettings k, string path, CancellationToken ct,
        object? body = null, string? operation = null, Func<Task>? checkWrite = null)
    {
        Token? rejected = null;
        while (true)
        {
            var token = await Access(k, rejected, ct);
            using var request = Request(k, body == null ? HttpMethod.Get : HttpMethod.Post, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
            if (body != null)
            {
                request.Content = JsonContent.Create(body);
                if (operation != null) request.Headers.Add("Idempotency-Key", operation);
                await checkWrite!();
            }
            var response = await http.SendAsync(request, ct);
            if (response.StatusCode != HttpStatusCode.Unauthorized || rejected != null) return response;
            response.Dispose();
            rejected = token; // A single reauthentication, preserving the original body and key.
        }
    }

    internal async Task<bool> Available(VippsTestSettings k, CancellationToken ct)
    {
        try
        {
            // A read scoped by MSN checks the sales-unit grant, not just token issuance.
            using var response = await Send(k, "webhooks/v1/webhooks", ct);
            return (await Read<Registrations>(response, ct)).Webhooks.ValueKind == JsonValueKind.Array;
        }
        catch (Exception ex) when (TransportError(ex)) { return false; }
    }

    internal static bool TransportError(Exception ex) =>
        ex is HttpRequestException or JsonException or IOException or TaskCanceledException or FormatException;

    internal async Task<VippsCreated?> Create(VippsTestSettings k, string reference, string operation,
        VippsAmount amount, string returnUrl, Func<Task> check, CancellationToken ct)
    {
        using var response = await Send(k, Payments, ct, new
        {
            reference, amount, paymentMethod = new VippsMethod("WALLET"), userFlow = "WEB_REDIRECT",
            returnUrl, paymentDescription = "LIGA CUP"
        }, operation, check);
        if (response.StatusCode == HttpStatusCode.BadRequest) return null;
        return await Read<VippsCreated>(response, ct);
    }

    internal async Task<VippsDetails> Details(VippsTestSettings k, string reference, CancellationToken ct)
    {
        using var response = await Send(k, $"{Payments}/{reference}", ct);
        return await Read<VippsDetails>(response, ct);
    }

    internal async Task<VippsEvent[]> Events(VippsTestSettings k, string reference, CancellationToken ct)
    {
        using var response = await Send(k, $"{Payments}/{reference}/events", ct);
        return await Read<VippsEvent[]>(response, ct);
    }

    internal async Task<bool> Adjust(VippsTestSettings k, string reference, string action, string operation,
        VippsAmount amount, Func<Task> check, CancellationToken ct)
    {
        // Cancel is inherently scoped to the remaining reservation and has no Idempotency-Key parameter.
        var cancel = action == "cancel";
        using var response = await Send(k, $"{Payments}/{reference}/{action}", ct,
            cancel ? new { cancelTransactionOnly = false } : new { modificationAmount = amount },
            cancel ? null : operation, check);
        if (response.StatusCode == HttpStatusCode.BadRequest) return false;
        response.EnsureSuccessStatusCode();
        return true; // An acknowledgement alone never establishes capture or refund.
    }

    public void Dispose() => http.Dispose();
}
