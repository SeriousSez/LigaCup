using System.Text;
using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

namespace LigaCup.API.Payments;

// Never set a process-wide API key. Use Stripe's SDK with a pooled, non-redirecting,
// telemetry-free transport. No request/response logging handlers or client-selected host.
internal sealed class StripeTransport : IDisposable
{
    private readonly HttpClient http;
    internal StripeTransport(HttpMessageHandler handler)
    {
        http = new(handler) { Timeout = TimeSpan.FromSeconds(12) };
        Client = new SystemNetHttpClient(http, maxNetworkRetries: 0, enableTelemetry: false);
    }
    internal Stripe.IHttpClient Client { get; }
    public void Dispose() => http.Dispose();
}

internal sealed class StripeProvider(PaymentPolicy policy, LigaCupContext db, StripeTransport transport, TimeProvider clock)
    : IPaymentProvider, ICancelPayment, IRefundPayment, IReconcilePayment, IVerifyPaymentWebhook
{
    internal const string Version = "2026-12-16.endive";
    public string Name => PaymentPolicy.StripeName;
    public MerchantMode Mode => MerchantMode.Sandbox;
    public bool PartialRefunds => true;
    private static RequestConflictException Mismatch() => new("paymentMismatch");
    private static DateTime Utc(DateTime time) => DateTime.SpecifyKind(time, DateTimeKind.Utc);
    private static bool Id(string? id, string prefix) => id is { Length: <= 120 } && id.StartsWith(prefix, StringComparison.Ordinal)
        && id.Length > prefix.Length && id[prefix.Length..].All(char.IsAsciiLetterOrDigit);
    private static string Token(string reference) => reference[^32..];
    private static Dictionary<string, string> Metadata(ProviderRequest r) =>
        new() { ["lc_attempt"] = Token(r.Reference), ["lc_operation"] = Token(r.OperationKey) };

    private static bool Matches(Dictionary<string, string>? meta, ProviderRequest r) =>
        meta?.GetValueOrDefault("lc_attempt") == Token(r.Reference) &&
        meta.GetValueOrDefault("lc_operation") == Token(r.OperationKey);

    // Missing livemode must not deserialize to a trusted default false.
    private static bool TestMode(StripeEntity entity) => entity.RawJsonElement is { ValueKind: JsonValueKind.Object } raw &&
        raw.TryGetProperty("livemode", out var mode) && mode.ValueKind == JsonValueKind.False;

    internal static bool SupportsAmount(string currency, long amount) => amount <= 99999999 && currency switch
    {
        "DKK" => amount >= 250,
        "EUR" => amount >= 50,
        "SEK" => amount >= 300,
        _ => false
    };

    private async Task<StripeClient> Merchant(StripeTestSettings key, CancellationToken ct, bool requireCharges)
    {
        if (db.Database.CurrentTransaction != null || !policy.CanSimulate || !policy.Sandboxes.Contains(key) ||
            StripeConfiguration.ApiVersion != Version) throw Mismatch();
        var client = new StripeClient(key.SecretKey, httpClient: transport.Client);
        var account = await client.V1.Accounts.GetSelfAsync(new RequestOptions(), ct);
        if (account.Id != key.Account || account.Object != "account") throw Mismatch();
        var balance = await client.V1.Balance.GetAsync(new RequestOptions(), ct);
        if (!TestMode(balance) || balance.Object != "balance") throw Mismatch();
        // A new Standard sandbox can accept test cards before business details are submitted.
        // Keep the staging guard and require explicit flags even for local test Checkout.
        if (requireCharges && !account.ChargesEnabled &&
            !(policy.Realm is PaymentRealm.Development or PaymentRealm.Testing && account.Type == "standard" &&
              account.RawJsonElement is { } raw &&
              raw.TryGetProperty("charges_enabled", out var charges) && charges.ValueKind == JsonValueKind.False &&
              raw.TryGetProperty("details_submitted", out var submitted) && submitted.ValueKind == JsonValueKind.False))
            throw Mismatch();
        return client;
    }

    internal async Task<bool> Available(StripeTestSettings key, CancellationToken ct)
    {
        if (!policy.Local) return false;
        try { await Merchant(key, ct, true); return true; }
        catch (Exception e) when (e is StripeException or HttpRequestException or RequestConflictException or
            TaskCanceledException or JsonException or IOException)
        { return false; }
    }

    public Task<PaymentNotice> CreateCheckout(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Checkout, ct);
    public Task<PaymentNotice> Cancel(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Cancel, ct);
    public Task<PaymentNotice> Refund(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Refund, ct);
    public Task<PaymentNotice?> Status(ProviderRequest r, CancellationToken ct) => Reconcile(r, ct);
    public async Task<PaymentNotice?> Reconcile(ProviderRequest r, CancellationToken ct) => await Execute(r, null, ct);

    private async Task<PaymentNotice> Execute(ProviderRequest r, PaymentAction? action, CancellationToken ct)
    {
        var c = r.Configuration;
        policy.Guard(c, c.OrganizationId, r.Currency, r.Reference);
        policy.Guard(c, c.OrganizationId, r.Currency, r.OperationKey);
        if (r.CancelKey != null) policy.Guard(c, c.OrganizationId, r.Currency, r.CancelKey);
        if (c.Provider != Name || c.Mode != Mode || r.AmountMinor <= 0 ||
            r.Action is not (PaymentAction.Checkout or PaymentAction.Refund) ||
            action != null && action != r.Action && !(action == PaymentAction.Cancel && r.CancelKey != null))
            throw Mismatch();
        try
        {
            var client = await Merchant(policy.Keys(c) ?? throw Mismatch(), ct,
                r.Action == PaymentAction.Checkout && r.Resource == null && (action == PaymentAction.Checkout || r.AllowRetry));
            if (r.Action == PaymentAction.Refund) return await RefundStatus(client, r, action != null, ct);
            return await CheckoutStatus(client, r, action == PaymentAction.Checkout, ct);
        }
        // Stripe errors can contain customer data. No SDK exception, response, URL or key escapes.
        catch (Exception ex) when (ex is StripeException or HttpRequestException or JsonException or IOException)
        {
            throw new TimeoutException("Provider result requires verification.");
        }
    }

    // Repeat the financial and merchant checks after the identity roundtrip and before
    // any money-initiating POST, including replay. Never hold the SQL lock over HTTP.
    private async Task CheckWrite(ProviderRequest r, CancellationToken ct)
    {
        var org = r.Configuration.OrganizationId;
        db.ChangeTracker.Clear();
        await using var tx = await db.BeginWriteAsync(ct);
        var current = await policy.Latest(db, org, ct, Name);
        var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(f => f.Realm == policy.Realm &&
            f.Registration.OrganizationId == org && f.Attempts.Any(a => a.ProviderReference == r.Reference), ct) ?? throw Mismatch();
        var a = f.Attempts.Single(a => a.ProviderReference == r.Reference);
        var op = a.Operations.Single(o => o.ProviderKey == r.OperationKey);
        if (current?.Active != true || !policy.Compatible(current, org) || current.Merchant != r.Configuration.Merchant ||
            !current.Currencies.Split(',').Contains(r.Currency) || !await db.Organizations.AnyAsync(o => o.Id == org && o.IsActive, ct) ||
            op.CompletedUtc != null || op.AmountMinor != r.AmountMinor || op.Action != r.Action ||
            a.ConfigurationId != r.Configuration.Id || a.Currency != r.Currency) throw Mismatch();
        if (r.Action == PaymentAction.Refund)
        {
            if (a.Refundable(op.ObligationId) < op.AmountMinor || a.ReviewReason == "refundReversed" ||
                !a.Movements.Any(m => m.Kind == MovementKind.Capture && m.TransactionReference == r.Capture)) throw Mismatch();
        }
        else if (current.Id != a.ConfigurationId || a.OpenRegistrationId == null || a.ExpiresUtc <= db.Now() ||
            a.Revision != PaymentLedger.Revision(f.Registration) || a.State != PaymentState.Pending ||
            a.AmountMinor != r.AmountMinor || a.Allocations.Sum(p => p.AmountMinor) != r.AmountMinor ||
            a.Allocations.Any(p => f.Due(f.Obligations.Single(o => o.Id == p.ObligationId)) != p.AmountMinor) ||
            a.Operations.Any(o => o.Action == PaymentAction.Cancel)) throw Mismatch();
        await tx.CommitOwnedAsync(ct);
    }

    private PaymentNotice Notice(ProviderRequest r, string id, PaymentState state, string? transaction = null,
        string? detail = null, string? redirect = null) =>
        new(policy.Realm, Name, r.Configuration.Merchant, r.Reference, r.OperationKey,
            "stripe/" + PaymentLedger.Digest(new { r.OperationKey, id, state, detail }), transaction ?? id,
            state, r.AmountMinor, r.Currency) { Resource = id, Detail = detail, Redirect = redirect };

    private async Task<Session> Create(StripeClient client, ProviderRequest r, CancellationToken ct)
    {
        if (!SupportsAmount(r.Currency, r.AmountMinor) || r.Lines.Count is 0 or > 20 ||
            r.Lines.Any(l => l.Quantity < 1 || l.UnitAmount <= 0) ||
            r.Lines.Sum(l => checked(l.UnitAmount * l.Quantity)) != r.AmountMinor ||
            !Guid.TryParseExact(r.CheckoutToken, "N", out _)) throw Mismatch();
        await CheckWrite(r, ct);
        var path = $"{policy.ReturnOrigin}/payment/{r.CheckoutToken}/";
        return await client.V1.Checkout.Sessions.CreateAsync(new SessionCreateOptions
        {
            Mode = "payment", UiMode = "hosted_page", AllowedPaymentMethodTypes = ["card"],
            IntegrationIdentifier = "hosted_web_0001",
            ManagedPayments = new() { Enabled = false }, AdaptivePricing = new() { Enabled = false },
            PaymentIntentData = new() { CaptureMethod = "automatic", Metadata = Metadata(r) },
            Metadata = Metadata(r), SuccessUrl = path + "return", CancelUrl = path + "cancel",
            ExpiresAt = Utc(r.CreatedUtc).AddMinutes(35),
            LineItems = r.Lines.Select(l => new SessionLineItemOptions
            {
                Quantity = l.Quantity,
                PriceData = new() { Currency = r.Currency.ToLowerInvariant(), UnitAmount = l.UnitAmount,
                    ProductData = new() { Name = l.Description } }
            }).ToList(),
            Expand = ["payment_intent"]
        }, new() { IdempotencyKey = r.OperationKey }, ct);
    }

    private async Task<PaymentNotice> CheckoutStatus(StripeClient client, ProviderRequest r, bool create, CancellationToken ct)
    {
        var sessions = client.V1.Checkout.Sessions;
        var id = r.Resource ?? (Id(r.EventResource, "cs_test_") ? r.EventResource : null);
        var age = clock.GetUtcNow().UtcDateTime - Utc(r.CreatedUtc);
        if (id == null && !create)
        {
            // Recover an interrupted create even after Stripe prunes the idempotency key.
            var list = new SessionListOptions { Limit = 100, Created = new DateRangeOptions
                { GreaterThanOrEqual = Utc(r.CreatedUtc).AddMinutes(-2), LessThanOrEqual = Utc(r.CreatedUtc).AddMinutes(6) } };
            await foreach (var item in sessions.ListAutoPagingAsync(list, cancellationToken: ct))
                if (Matches(item.Metadata, r)) { id = item.Id; break; }
        }
        Session s;
        if (id != null && Id(id, "cs_test_"))
            s = await sessions.GetAsync(id, new() { Expand = ["payment_intent"] }, cancellationToken: ct);
        else if (id == null && (create || r.AllowRetry) && !r.CloseSession && age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(3))
            s = await Create(client, r, ct);
        else throw new TimeoutException();
        Validate(s, r, id);
        if (s.Status == "open" && (r.CloseSession || r.ExpiresUtc <= clock.GetUtcNow().UtcDateTime))
        {
            s = await sessions.ExpireAsync(s.Id, new() { Expand = ["payment_intent"] },
                new() { IdempotencyKey = r.CancelKey ?? r.OperationKey + "/expire" }, ct);
            Validate(s, r, id);
        }
        var pi = s.PaymentIntent;
        if (pi != null)
        {
            if (!TestMode(pi) || !Id(pi.Id, "pi_") || pi.Amount != r.AmountMinor ||
                pi.Currency != s.Currency || !Matches(pi.Metadata, r)) throw Mismatch();
            if (pi.Status == "succeeded")
            {
                if (pi.AmountReceived != r.AmountMinor) throw Mismatch();
                return Notice(r, s.Id, PaymentState.Paid, pi.Id);
            }
            if (pi.Status == "requires_capture" && pi.AmountCapturable == r.AmountMinor)
                return Notice(r, s.Id, PaymentState.Authorized, pi.Id);
            if (pi.Status is "processing" or "requires_capture")
                return Notice(r, s.Id, PaymentState.Pending, detail: "confirming");
        }
        if (s.Status == "expired") return Notice(r, s.Id,
            r.CancelKey != null && r.ExpiresUtc > clock.GetUtcNow().UtcDateTime ? PaymentState.Cancelled : PaymentState.Expired);
        if (s.Status == "complete" && pi?.Status is "canceled" or "requires_payment_method")
            return Notice(r, s.Id, PaymentState.Failed);
        string? url = null;
        // Check the original path too. Uri normalizes dot segments, escapes and backslashes.
        var path = s.Url?.Split('?', '#')[0];
        if (s.Status == "open" && !r.CloseSession && r.ExpiresUtc > clock.GetUtcNow().UtcDateTime &&
            Uri.TryCreate(s.Url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == "checkout.stripe.com" &&
            u.UserInfo == "" && u.IsDefaultPort &&
            (path == "https://checkout.stripe.com" + u.AbsolutePath || path == "https://checkout.stripe.com:443" + u.AbsolutePath) &&
            (u.AbsolutePath == "/c/pay/" + s.Id || u.AbsolutePath == "/g/pay/" + s.Id)) url = s.Url;
        var detail = pi?.Status == "requires_action" ? "authentication" :
            pi?.Status == "requires_payment_method" && pi.LastPaymentError != null ? "declined" :
            url != null ? "ready" : "confirming";
        return Notice(r, s.Id, PaymentState.Pending, detail: detail, redirect: url);
    }

    private static void Validate(Session s, ProviderRequest r, string? expected)
    {
        if (!Id(s.Id, "cs_test_") || expected != null && expected != s.Id || !TestMode(s) || s.Mode != "payment" ||
            s.AmountTotal != r.AmountMinor || s.Currency != r.Currency.ToLowerInvariant() || !Matches(s.Metadata, r) ||
            s.PaymentMethodTypes is not ["card"] || s.PaymentIntentId != null && s.PaymentIntent == null ||
            r.EventResource != null && r.EventResource != s.Id && r.EventResource != s.PaymentIntentId) throw Mismatch();
    }

    private async Task<PaymentNotice> RefundStatus(StripeClient client, ProviderRequest r, bool create, CancellationToken ct)
    {
        if (!Id(r.Capture, "pi_")) throw Mismatch();
        var refunds = client.V1.Refunds;
        var id = r.Resource ?? r.EventResource;
        if (!create && id == null)
        {
            await foreach (var item in refunds.ListAutoPagingAsync(new() { PaymentIntent = r.Capture, Limit = 100 }, cancellationToken: ct))
                if (Matches(item.Metadata, r)) { id = item.Id; break; }
        }
        Refund refund;
        var age = clock.GetUtcNow().UtcDateTime - Utc(r.CreatedUtc);
        if (Id(id, "re_")) refund = await refunds.GetAsync(id, cancellationToken: ct);
        else if (id == null && (create || r.AllowRetry) && age >= TimeSpan.Zero && age < TimeSpan.FromHours(23))
        {
            await CheckWrite(r, ct);
            refund = await refunds.CreateAsync(new() { PaymentIntent = r.Capture, Amount = r.AmountMinor, Metadata = Metadata(r) },
                new() { IdempotencyKey = r.OperationKey }, ct);
        }
        else throw new TimeoutException();
        // Refund has no livemode field. The checked account/balance and original test intent bind it.
        if (!Id(refund.Id, "re_") || id != null && refund.Id != id || r.EventResource != null && refund.Id != r.EventResource ||
            refund.RawJsonElement is { ValueKind: JsonValueKind.Object } raw && raw.TryGetProperty("livemode", out var mode) &&
                mode.ValueKind != JsonValueKind.False ||
            refund.PaymentIntentId != r.Capture || refund.Amount != r.AmountMinor ||
            refund.Currency != r.Currency.ToLowerInvariant() || !Matches(refund.Metadata, r)) throw Mismatch();
        return refund.Status switch
        {
            "succeeded" => Notice(r, refund.Id, PaymentState.Refunded),
            "failed" or "canceled" => Notice(r, refund.Id, PaymentState.Failed),
            _ => Notice(r, refund.Id, PaymentState.Pending, detail: "refundPending")
        };
    }

    // A verified snapshot is a lookup hint only. The workflow re-reads the mapped resource
    // under the pinned merchant and applies the current state, never the webhook's amount.
    public PaymentNotice? Verify(ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, string path)
    {
        if (!policy.Local || path != policy.StripeCallback || body.Length is 0 or > 262144 ||
            !headers.TryGetValue("Stripe-Signature", out var signature) || signature.Length > 2048) return null;
        try
        {
            var raw = new UTF8Encoding(false, true).GetString(body.Span);
            foreach (var key in policy.Sandboxes.DistinctBy(k => k.SigningSecret))
            {
                try { EventUtility.ValidateSignature(raw, signature, key.SigningSecret, 300, clock.GetUtcNow().ToUnixTimeSeconds()); }
                catch (StripeException) { continue; }
                using var doc = JsonDocument.Parse(body);
                var e = doc.RootElement;
                if (e.GetProperty("livemode").ValueKind != JsonValueKind.False || e.GetProperty("object").GetString() != "event" ||
                    e.GetProperty("api_version").GetString() != Version || !Id(e.GetProperty("id").GetString(), "evt_") ||
                    e.TryGetProperty("account", out var account) && account.GetString() != key.Account ||
                    e.TryGetProperty("context", out var context) && context.ValueKind != JsonValueKind.Null) return null;
                var obj = e.GetProperty("data").GetProperty("object");
                var resource = obj.GetProperty("id").GetString();
                var kind = e.GetProperty("type").GetString() switch
                {
                    "checkout.session.completed" or "checkout.session.expired" or "checkout.session.async_payment_failed" or
                        "checkout.session.async_payment_succeeded" when Id(resource, "cs_test_") => "checkout.session",
                    "payment_intent.succeeded" or "payment_intent.payment_failed" or "payment_intent.canceled"
                        when Id(resource, "pi_") => "payment_intent",
                    "refund.created" or "refund.updated" or "refund.failed" when Id(resource, "re_") => "refund",
                    _ => null
                };
                if (kind == null || obj.GetProperty("object").GetString() != kind ||
                    obj.TryGetProperty("livemode", out var mode) && mode.ValueKind != JsonValueKind.False) return null;
                var metadata = obj.GetProperty("metadata");
                var attempt = metadata.GetProperty("lc_attempt").GetString();
                var operation = metadata.GetProperty("lc_operation").GetString();
                if (!Guid.TryParseExact(attempt, "N", out _) || !Guid.TryParseExact(operation, "N", out _)) return null;
                var merchant = $"{policy.Realm}/stripe/{key.Organization}/{key.Account}";
                return new(policy.Realm, Name, merchant, merchant + "/" + attempt, merchant + "/" + operation,
                    e.GetProperty("id").GetString()!, resource!, PaymentState.Pending, 0, "");
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or
            ArgumentException or FormatException or OverflowException) { }
        return null;
    }
}
