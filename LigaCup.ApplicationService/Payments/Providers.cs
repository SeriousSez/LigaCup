using LigaCup.Domain.Entities;

namespace LigaCup.ApplicationService.Payments;

public record ProviderRequest(MerchantConfiguration Configuration, string Reference, string OperationKey,
    string Currency, long AmountMinor, DateTime ExpiresUtc);
public record PaymentNotice(PaymentRealm Realm, string Provider, string Merchant, string Reference,
    string OperationKey, string EventKey, string TransactionReference, PaymentState State, long AmountMinor, string Currency);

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
