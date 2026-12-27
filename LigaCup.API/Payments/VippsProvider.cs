using System.Text.RegularExpressions;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

internal sealed partial class VippsProvider(PaymentPolicy policy, LigaCupContext db, VippsClient client, TimeProvider clock)
    : IPaymentProvider, ICapturePayment, ICancelPayment, IRefundPayment, IReconcilePayment, IVerifyPaymentWebhook
{
    public string Name => PaymentPolicy.VippsName;
    public MerchantMode Mode => MerchantMode.Sandbox;
    public bool PartialRefunds => true;
    internal static bool SupportsAmount(string currency, long amount) => currency == "DKK" && amount is >= 1 and <= 65_000_000;
    private static TimeoutException Unverified() => new("Payment requires verification.");
    private static string Id(string key) => key[^32..]; // Only after policy.Guard checks the merchant and UUID.
    private static VippsAmount Amount(ProviderRequest r) => new(r.Currency, r.AmountMinor);
    private static string Transaction(ProviderRequest r, VippsEvent e) =>
        "vipps/" + PaymentLedger.Digest(new { r.Reference, e.PspReference });

    internal static bool SafeRedirect(string? url) => url is { Length: > 0 and <= 4096 } &&
        Regex.IsMatch(url, @"\Ahttps://pay-mt\.(mobilepay\.dk|mobilepay\.fi|vipps\.no)(?:[/?][^\s\\#]*)?\z") &&
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsDefaultPort && u.UserInfo == "" && u.Fragment == "";

    public Task<PaymentNotice> CreateCheckout(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Checkout, ct);
    public Task<PaymentNotice> Capture(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Capture, ct);
    public Task<PaymentNotice> Cancel(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Cancel, ct);
    public Task<PaymentNotice> Refund(ProviderRequest r, CancellationToken ct) => Execute(r, PaymentAction.Refund, ct);
    public Task<PaymentNotice?> Status(ProviderRequest r, CancellationToken ct) => Reconcile(r, ct);
    public async Task<PaymentNotice?> Reconcile(ProviderRequest r, CancellationToken ct) => await Execute(r, null, ct);

    private PaymentNotice Notice(ProviderRequest r, PaymentState state, string? detail = null,
        string? redirect = null, VippsEvent? source = null)
    {
        var resource = "vipps/" + PaymentLedger.Digest(r.OperationKey);
        return new(policy.Realm, Name, r.Configuration.Merchant, r.Reference, r.OperationKey,
            "vipps/" + PaymentLedger.Digest(new { r.OperationKey, state, detail, source?.PspReference }),
            source == null ? resource : Transaction(r, source), state, r.AmountMinor, r.Currency)
        { Resource = resource, Redirect = redirect, Detail = detail };
    }

    private async Task<PaymentNotice> Execute(ProviderRequest r, PaymentAction? write, CancellationToken ct)
    {
        var c = r.Configuration;
        if (db.Database.CurrentTransaction != null || !policy.Local || c.Provider != Name || c.Mode != Mode ||
            !SupportsAmount(r.Currency, r.AmountMinor) || !SupportsAmount(r.Currency, r.PaymentAmountMinor) ||
            r.Action is not (PaymentAction.Checkout or PaymentAction.Refund) ||
            (r.Action == PaymentAction.Refund) != (r.Capture != null) ||
            r.Action == PaymentAction.Checkout && r.AmountMinor != r.PaymentAmountMinor)
            throw Unverified();
        policy.Guard(c, c.OrganizationId, r.Currency, r.Reference);
        policy.Guard(c, c.OrganizationId, r.Currency, r.OperationKey);
        if (r.CaptureKey != null) policy.Guard(c, c.OrganizationId, r.Currency, r.CaptureKey);
        if (r.CancelKey != null) policy.Guard(c, c.OrganizationId, r.Currency, r.CancelKey);
        var key = policy.UnitKeys(c) ?? throw Unverified();
        var reference = Id(r.Reference);
        try
        {
            if (write == PaymentAction.Checkout)
            {
                if (!Guid.TryParseExact(r.CheckoutToken, "N", out _) || !await client.Available(key, ct)) throw Unverified();
                var created = await client.Create(key, reference, Id(r.OperationKey), Amount(r),
                    $"{policy.ReturnOrigin}/payment/{r.CheckoutToken}/return", () => CheckWrite(r, write.Value, ct), ct);
                if (created == null) return Notice(r, PaymentState.Failed);
                if (created.Reference != reference || !SafeRedirect(created.RedirectUrl)) throw Unverified();
                return Notice(r, PaymentState.Pending, "approvalPending", created.RedirectUrl);
            }

            var snapshot = await Retrieve(key, r, ct);
            if (write == null) return Map(r, snapshot);
            var (path, operation) = write switch
            {
                PaymentAction.Capture when snapshot.Reserved && r.CaptureKey != null => ("capture", r.CaptureKey),
                PaymentAction.Cancel when (snapshot.Reserved || snapshot.State == "CREATED") && r.CancelKey != null =>
                    ("cancel", r.CancelKey),
                PaymentAction.Refund when r.Action == PaymentAction.Refund &&
                    snapshot.Captured == r.PaymentAmountMinor && snapshot.Refunded == r.RefundedMinor &&
                    snapshot.Captured - snapshot.Refunded >= r.AmountMinor &&
                    !snapshot.Events.Any(e => e.IdempotencyKey == Id(r.OperationKey)) => ("refund", r.OperationKey),
                _ => (null, null)
            };
            if (path == null) return Map(r, snapshot);
            var accepted = await client.Adjust(key, reference, path, Id(operation!), Amount(r),
                () => CheckWrite(r, write.Value, ct), ct);
            return Map(r, await Retrieve(key, r, ct), rejected: !accepted);
        }
        catch (Exception ex) when (VippsClient.TransportError(ex))
        {
            // Never propagate provider errors, bearer values, URLs or response bodies.
            throw Unverified();
        }
    }

    private sealed record Snapshot(string State, long Captured, long Cancelled, long Refunded, string? Redirect,
        VippsEvent[] Events)
    {
        internal bool Reserved => State == "AUTHORIZED" && Captured == 0 && Cancelled == 0;
    }

    private async Task<Snapshot> Retrieve(VippsTestSettings key, ProviderRequest r, CancellationToken ct)
    {
        var reference = Id(r.Reference);
        var details = await client.Details(key, reference, ct);
        var amount = new VippsAmount(r.Currency, r.PaymentAmountMinor);
        if (details.Reference != reference || details.Amount != amount || details.PaymentMethod?.Type != "WALLET")
            throw Unverified();
        var events = await client.Events(key, reference, ct);
        if (events.Any(e => e == null || e.Reference != reference || e.PspReference is not { Length: > 0 and <= 128 } ||
                e.Amount?.Currency != r.Currency || e.Amount.Value < 0 || e.Success == null ||
                e.Msn != null && e.Msn != key.Msn) ||
            !events.Any(e => e.Name == "CREATED" && e.Success == true && e.Amount == amount) ||
            r.EventResource != null && !events.Any(e => EventIdentity(e) == r.EventResource))
            throw Unverified();
        long Read(VippsAmount? value) => value?.Currency == r.Currency && value.Value >= 0 && value.Value <= amount.Value
            ? value.Value : throw Unverified();
        var a = details.Aggregate;
        var authorized = details.State == "AUTHORIZED";
        if (a == null && authorized || a != null && Read(a.AuthorizedAmount) != (authorized ? amount.Value : 0))
            throw Unverified();
        var captured = a == null ? 0 : Read(a.CapturedAmount);
        var cancelled = a == null ? 0 : Read(a.CancelledAmount);
        var refunded = a == null ? 0 : Read(a.RefundedAmount);
        var captures = events.Where(e => e.Name == "CAPTURED" && e.Success == true).ToArray();
        if (captured + cancelled > (authorized ? amount.Value : 0) || refunded > captured ||
            captured != 0 && captured != amount.Value || cancelled != 0 && cancelled != amount.Value ||
            captures.Length != (captured == 0 ? 0 : 1) ||
            captures.Any(e => e.Amount != amount || r.Capture != null && Transaction(r, e) != r.Capture) ||
            events.Any(e => e.Amount.Value > amount.Value) ||
            events.Where(e => e.Name == "REFUNDED" && e.Success == true).Sum(e => e.Amount.Value) != refunded ||
            events.Any(e => e.Success == true && e.Name is "AUTHORIZED" or "ABORTED" or "EXPIRED" or "TERMINATED"
                && e.Name != details.State))
            throw Unverified();
        return new(details.State, captured, cancelled, refunded, details.RedirectUrl, events);
    }

    private PaymentNotice Map(ProviderRequest r, Snapshot s, bool rejected = false)
    {
        VippsEvent? Event(string name, bool success = true, string? key = null) =>
            s.Events.FirstOrDefault(e => e.Name == name && e.Success == success && e.Amount == Amount(r) &&
                (key == null || e.IdempotencyKey == Id(key)));
        if (r.Action == PaymentAction.Refund)
        {
            if (s.Captured != r.PaymentAmountMinor) throw Unverified();
            if (Event("REFUNDED", key: r.OperationKey) is { } refund &&
                s.Refunded >= r.AmountMinor && (s.Refunded == r.RefundedMinor + r.AmountMinor || s.Refunded == r.RefundedMinor))
                return Notice(r, PaymentState.Refunded, source: refund);
            if (s.Refunded != r.RefundedMinor) throw Unverified();
            var failed = Event("REFUNDED", false, r.OperationKey);
            return failed != null || rejected ? Notice(r, PaymentState.Failed, source: failed)
                : Notice(r, PaymentState.Pending, "refundPending");
        }

        if (s.Captured > 0)
        {
            var capture = Event("CAPTURED") ?? throw Unverified();
            if (r.CaptureKey != null && capture.IdempotencyKey != Id(r.CaptureKey)) throw Unverified();
            return Notice(r, PaymentState.Paid, source: capture);
        }
        if (s.Cancelled > 0)
            return Notice(r, PaymentState.Cancelled, "reservationReleased", source: Event("CANCELLED") ?? throw Unverified());
        return s.State switch
        {
            "CREATED" => Notice(r, PaymentState.Pending, r.CancelKey != null ? "cancelPending" :
                Event("AUTHORIZED", false) != null ? "declined" : "approvalPending",
                !r.CloseSession && SafeRedirect(s.Redirect) ? s.Redirect : null),
            "ABORTED" or "TERMINATED" => Notice(r, PaymentState.Cancelled),
            "EXPIRED" => Notice(r, PaymentState.Expired),
            "AUTHORIZED" when r.CancelKey != null => Notice(r, PaymentState.Pending, "cancelPending"),
            "AUTHORIZED" when r.CaptureKey != null => Notice(r, PaymentState.Pending,
                rejected || Event("CAPTURED", false, r.CaptureKey) != null ? "captureFailed" : "capturePending"),
            "AUTHORIZED" => Notice(r, PaymentState.Authorized, source: Event("AUTHORIZED") ?? throw Unverified()),
            _ => throw Unverified()
        };
    }

    // Revalidate after authentication and provider reads, including a 401 refresh.
    // The writer lock is released before each POST.
    private async Task CheckWrite(ProviderRequest r, PaymentAction action, CancellationToken ct)
    {
        var org = r.Configuration.OrganizationId;
        db.ChangeTracker.Clear();
        await using var tx = await db.BeginWriteAsync(ct);
        var current = await policy.Latest(db, org, ct, Name);
        var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(f => f.Realm == policy.Realm &&
            f.Registration.OrganizationId == org && f.Attempts.Any(a => a.ProviderReference == r.Reference), ct) ?? throw Unverified();
        var a = f.Attempts.Single(a => a.ProviderReference == r.Reference);
        var key = action switch { PaymentAction.Capture => r.CaptureKey, PaymentAction.Cancel => r.CancelKey, _ => r.OperationKey };
        var op = a.Operations.SingleOrDefault(o => o.ProviderKey == key && o.Action == action) ?? throw Unverified();
        if (current?.Active != true || !policy.Compatible(current, org) || current.Merchant != a.Configuration.Merchant ||
            !await db.Organizations.AnyAsync(o => o.Id == org && o.IsActive, ct) || op.CompletedUtc != null ||
            op.AmountMinor != r.AmountMinor || a.ConfigurationId != r.Configuration.Id || a.Currency != r.Currency ||
            a.AmountMinor != r.PaymentAmountMinor || a.Configuration.CredentialReference != r.Configuration.CredentialReference)
            throw Unverified();
        if (action == PaymentAction.Refund)
        {
            if (a.Refundable(op.ObligationId) < op.AmountMinor || a.ReviewReason == "refundReversed" ||
                !a.Movements.Any(m => m.Kind == MovementKind.Capture && m.TransactionReference == r.Capture) ||
                a.AmountMinor - a.Refundable() != r.RefundedMinor) throw Unverified();
        }
        else if (action != PaymentAction.Cancel && (current.Id != a.ConfigurationId || a.OpenRegistrationId == null ||
            a.ExpiresUtc <= db.Now() || a.Revision != PaymentLedger.Revision(f.Registration) || a.ReviewReason != null ||
            a.State != (action == PaymentAction.Checkout ? PaymentState.Pending : PaymentState.Authorized) ||
            a.AmountMinor != r.AmountMinor || a.Allocations.Sum(p => p.AmountMinor) != r.AmountMinor ||
            a.Allocations.Any(p => f.Due(f.Obligations.Single(o => o.Id == p.ObligationId)) != p.AmountMinor) ||
            a.Operations.Any(o => o.Action == PaymentAction.Cancel))) throw Unverified();
        await tx.CommitOwnedAsync(ct);
    }
}
