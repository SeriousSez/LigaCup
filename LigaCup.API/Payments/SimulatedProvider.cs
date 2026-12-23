using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

// The simulator has its own commit boundary, like a remote acquirer. There is deliberately
// no participant API for constructing an event, choosing a merchant, signing or setting a balance.
public sealed class SimulatedProvider(LigaCupContext db, PaymentPolicy policy, IDataProtectionProvider protection)
    : IPaymentProvider, IAuthorizePayment, ICapturePayment, ICancelPayment, IRefundPayment,
        IReconcilePayment, IVerifyPaymentWebhook, ISimulatePayment
{
    public string Name => PaymentPolicy.Simulator;
    public MerchantMode Mode => MerchantMode.Simulation;
    public bool PartialRefunds => true;

    public Task<PaymentNotice> CreateCheckout(ProviderRequest request, CancellationToken ct) => Execute(request, PaymentAction.Checkout, ct);
    public Task<PaymentNotice> Authorize(ProviderRequest request, CancellationToken ct) => Execute(request, PaymentAction.Authorize, ct);
    public Task<PaymentNotice> Capture(ProviderRequest request, CancellationToken ct) => Execute(request, PaymentAction.Capture, ct);
    public Task<PaymentNotice> Cancel(ProviderRequest request, CancellationToken ct) => Execute(request, PaymentAction.Cancel, ct);
    public Task<PaymentNotice> Refund(ProviderRequest request, CancellationToken ct) => Execute(request, PaymentAction.Refund, ct);
    public Task<PaymentNotice> Simulate(ProviderRequest request, PaymentAction outcome, CancellationToken ct) =>
        Execute(request, outcome, ct);

    private void Check(ProviderRequest r)
    {
        if (db.Database.CurrentTransaction != null) throw new InvalidOperationException("Provider called inside writer transaction.");
        policy.Guard(r.Configuration, r.Configuration.OrganizationId, r.Currency, r.Reference);
        policy.Guard(r.Configuration, r.Configuration.OrganizationId, r.Currency, r.OperationKey);
    }

    private PaymentNotice Notice(ProviderRequest r, SimulatedResult result)
    {
        if (result.Realm != policy.Realm || result.Merchant != r.Configuration.Merchant ||
            result.ProviderReference != r.Reference || result.Currency != r.Currency || result.AmountMinor != r.AmountMinor)
            throw new RequestConflictException("paymentMismatch");
        return new(result.Realm, Name, result.Merchant, result.ProviderReference, result.ProviderKey,
            result.ProviderKey + "/event", result.ProviderKey + "/transaction", result.State, result.AmountMinor, result.Currency);
    }

    public async Task<PaymentNotice?> Status(ProviderRequest r, CancellationToken ct)
    {
        Check(r);
        var result = await db.Set<SimulatedResult>().AsNoTracking().SingleOrDefaultAsync(s => s.ProviderKey == r.OperationKey, ct);
        return result == null ? null : Notice(r, result);
    }

    public async Task<PaymentNotice?> Reconcile(ProviderRequest r, CancellationToken ct)
    {
        var notice = await Status(r, ct);
        if (notice != null) return notice;
        // Only this gateway can prove an operation never ran. Fence a missing result under
        // the same writer lock as Execute, so a delayed original cannot subsequently take money.
        await using var tx = await db.BeginWriteAsync(ct);
        var result = await db.Set<SimulatedResult>().SingleOrDefaultAsync(s => s.ProviderKey == r.OperationKey, ct);
        if (result == null)
        {
            var now = db.CapacityClock.GetUtcNow().UtcDateTime;
            if (!await db.Set<PaymentOperation>().AnyAsync(o => o.ProviderKey == r.OperationKey &&
                o.CompletedUtc == null && o.CreatedUtc < now.AddMinutes(-2), ct)) return null;
            result = Store(r, PaymentState.Failed, now);
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
        return Notice(r, result);
    }

    private SimulatedResult Store(ProviderRequest r, PaymentState state, DateTime now)
    {
        var result = new SimulatedResult
        {
            ProviderKey = r.OperationKey, ProviderReference = r.Reference, Realm = policy.Realm,
            Merchant = r.Configuration.Merchant, AmountMinor = r.AmountMinor, Currency = r.Currency, State = state, AtUtc = now
        };
        db.Add(result);
        return result;
    }

    private async Task<PaymentNotice> Execute(ProviderRequest r, PaymentAction action, CancellationToken ct)
    {
        Check(r);
        await using var tx = await db.BeginWriteAsync(ct);
        var prior = await db.Set<SimulatedResult>().SingleOrDefaultAsync(s => s.ProviderKey == r.OperationKey, ct);
        if (prior != null) return Notice(r, prior);
        var org = r.Configuration.OrganizationId;
        var f = await PaymentLedger.Books(db).SingleAsync(f => f.Realm == policy.Realm && f.Registration.OrganizationId == org &&
            f.Attempts.Any(a => a.ProviderReference == r.Reference), ct);
        var a = f.Attempts.Single(a => a.ProviderReference == r.Reference);
        var operation = a.Operations.Single(o => o.ProviderKey == r.OperationKey);
        if (operation.Action != action || operation.CompletedUtc != null || operation.AmountMinor != r.AmountMinor ||
            a.ConfigurationId != r.Configuration.Id || a.Currency != r.Currency)
            throw new RequestConflictException("paymentMismatch");
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        var current = await policy.Latest(db, org, ct);
        var approved = current is { Active: true } && policy.Compatible(current, org)
            && (action == PaymentAction.Refund || current.Id == a.ConfigurationId)
            && await db.Organizations.AnyAsync(o => o.Id == org && o.IsActive, ct)
            && current.Currencies.Split(',').Contains(r.Currency) && current.Merchant == r.Configuration.Merchant;
        var state = action switch
        {
            _ when !approved => PaymentState.Failed,
            PaymentAction.Refund when a.State is PaymentState.Paid or PaymentState.PartiallyRefunded
                => a.Movements.Where(m => m.Kind == MovementKind.Refund).Sum(m => m.AmountMinor) + r.AmountMinor == a.AmountMinor
                    ? PaymentState.Refunded : PaymentState.PartiallyRefunded,
            _ when a.OpenRegistrationId == null || a.Revision != PaymentLedger.Revision(f.Registration) => PaymentState.Failed,
            _ when a.ExpiresUtc <= now || action == PaymentAction.Expire => PaymentState.Expired,
            PaymentAction.Cancel => PaymentState.Cancelled,
            PaymentAction.Authorize when a.State == PaymentState.Pending => PaymentState.Authorized,
            PaymentAction.Capture when a.State == PaymentState.Authorized => PaymentState.Paid,
            PaymentAction.Checkout or PaymentAction.Pending when a.State == PaymentState.Pending => PaymentState.Pending,
            PaymentAction.Succeed or PaymentAction.Uncertain when a.State == PaymentState.Pending => PaymentState.Paid,
            _ => PaymentState.Failed
        };
        var result = Store(r, state, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        if (action == PaymentAction.Uncertain) throw new TimeoutException();
        return Notice(r, result);
    }

    private IDataProtector Signer => protection.CreateProtector("LigaCup.PaymentSimulation.v1", policy.Realm.ToString(), policy.Callback);
    internal string Sign(byte[] body) => Convert.ToBase64String(Signer.Protect(SHA256.HashData(body)));

    public PaymentNotice? Verify(ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, string path)
    {
        if (!policy.CanSimulate || path != policy.Callback || body.Length is 0 or > 8192 ||
            !headers.TryGetValue("X-Simulation-Signature", out var signature)) return null;
        try
        {
            var digest = Signer.Unprotect(Convert.FromBase64String(signature));
            if (!CryptographicOperations.FixedTimeEquals(digest, SHA256.HashData(body.Span))) return null;
            var notice = JsonSerializer.Deserialize<PaymentNotice>(body.Span);
            return notice?.Realm == policy.Realm && notice.Provider == Name ? notice : null;
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException) { return null; }
    }
}
