using LigaCup.Domain.Entities;

namespace LigaCup.ApplicationService.Payments;

public record CheckoutLine(string Description, long UnitAmount, int Quantity);
public record ProviderRequest(MerchantConfiguration Configuration, string Reference, string OperationKey,
    string Currency, long AmountMinor, DateTime ExpiresUtc)
{
    public PaymentAction Action { get; init; }
    public DateTime CreatedUtc { get; init; }
    public string? Resource { get; init; }
    public string? Capture { get; init; }
    public string? CheckoutToken { get; init; }
    public IReadOnlyList<CheckoutLine> Lines { get; init; } = [];
    public bool CloseSession { get; init; }
    public bool AllowRetry { get; init; }
    public string? CancelKey { get; init; }
    public string? CaptureKey { get; init; }
    public long PaymentAmountMinor { get; init; }
    public long RefundedMinor { get; init; }
    public string? EventResource { get; init; }
}
public record PaymentNotice(PaymentRealm Realm, string Provider, string Merchant, string Reference,
    string OperationKey, string EventKey, string TransactionReference, PaymentState State, long AmountMinor, string Currency)
{
    public string? Resource { get; init; }
    public string? Redirect { get; init; }
    public string? Detail { get; init; }
    public IReadOnlyList<string>? VerifiedCredentials { get; init; }
}

// Optional capabilities are independent. In particular a hosted checkout need not support separate authorization.
public interface IPaymentProvider
{
    string Name { get; }
    MerchantMode Mode { get; }
    Task<PaymentNotice> CreateCheckout(ProviderRequest request, CancellationToken ct);
    Task<PaymentNotice?> Status(ProviderRequest request, CancellationToken ct);
}

public interface IAuthorizePayment { Task<PaymentNotice> Authorize(ProviderRequest request, CancellationToken ct); }
public interface ICapturePayment { Task<PaymentNotice> Capture(ProviderRequest request, CancellationToken ct); }
public interface ICancelPayment { Task<PaymentNotice> Cancel(ProviderRequest request, CancellationToken ct); }
public interface IRefundPayment
{
    bool PartialRefunds { get; }
    Task<PaymentNotice> Refund(ProviderRequest request, CancellationToken ct);
}
public interface IReconcilePayment { Task<PaymentNotice?> Reconcile(ProviderRequest request, CancellationToken ct); }
public interface IVerifyPaymentWebhook
{
    PaymentNotice? Verify(ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, string path);
}
public interface ISimulatePayment
{
    Task<PaymentNotice> Simulate(ProviderRequest request, PaymentAction outcome, CancellationToken ct);
}
