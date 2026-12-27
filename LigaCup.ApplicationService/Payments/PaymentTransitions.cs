using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;

namespace LigaCup.ApplicationService.Payments;

public static class PaymentTransitions
{
    // The existing unique, immutable event key binds a provider resource to its operation.
    // Only the identifier is retained. Hosted URLs and provider payloads are transient.
    public static string? Resource(this PaymentAttempt a, PaymentOperation op) =>
        a.Events.SingleOrDefault(e => e.Outcome == "resource:" + op.RequestKey)?.EventKey?["resource/".Length..];

    public static bool Allowed(PaymentState from, PaymentAction action) => (from, action) switch
    {
        (PaymentState.Pending, PaymentAction.Pending or PaymentAction.Authorize or PaymentAction.Succeed or
            PaymentAction.Uncertain or PaymentAction.Fail or PaymentAction.Cancel or PaymentAction.Expire) => true,
        (PaymentState.Authorized, PaymentAction.Capture or PaymentAction.Cancel or PaymentAction.Expire) => true,
        (PaymentState.Paid or PaymentState.PartiallyRefunded, PaymentAction.Refund) => true,
        _ => false
    };

    public static long Refundable(this PaymentAttempt a, int? obligationId = null) =>
        a.Movements.Where(m => obligationId == null || m.ObligationId == obligationId)
            .Sum(m => m.Kind == MovementKind.Capture ? m.AmountMinor : m.Kind == MovementKind.Refund ? -m.AmountMinor : 0L);

    private static void Post(RegistrationFinance f, PaymentAttempt a, PaymentOperation operation, PaymentNotice notice, MovementKind kind, DateTime now)
    {
        long remaining = notice.AmountMinor;
        foreach (var p in a.Allocations.Where(p => operation.ObligationId == null || p.ObligationId == operation.ObligationId)
                     .OrderBy(p => p.ObligationId))
        {
            var amount = kind == MovementKind.Refund ? Math.Min(remaining, a.Refundable(p.ObligationId)) : p.AmountMinor;
            if (amount <= 0) continue;
            remaining = checked(remaining - amount);
            if (kind == MovementKind.Refund)
            {
                var obligation = f.Obligations.Single(o => o.Id == p.ObligationId);
                var credit = Math.Min(amount, f.Credit(obligation));
                if (credit > 0) a.Movements.Add(new PaymentMovement
                {
                    Kind = MovementKind.CreditSettlement, ObligationId = p.ObligationId,
                    TransactionReference = notice.TransactionReference, AmountMinor = credit, AtUtc = now
                });
            }
            a.Movements.Add(new PaymentMovement
            {
                Kind = kind, ObligationId = p.ObligationId, TransactionReference = notice.TransactionReference,
                AmountMinor = amount, AtUtc = now
            });
        }
        if (remaining != 0) throw new RequestConflictException("paymentMismatch");
    }

    // Only the verified event or authoritative provider response enters this method.
    public static void Apply(RegistrationFinance f, PaymentAttempt a, PaymentOperation operation, PaymentNotice notice, DateTime now)
    {
        if (a.RegistrationId != f.RegistrationId || a.Configuration.OrganizationId != f.Registration.OrganizationId ||
            a.Configuration.Realm != f.Realm || notice.Realm != f.Realm || notice.Provider != a.Configuration.Provider ||
            notice.Merchant != a.Configuration.Merchant || notice.Reference != a.ProviderReference ||
            notice.OperationKey != operation.ProviderKey || notice.Currency != a.Currency ||
            notice.AmountMinor != operation.AmountMinor || notice.EventKey is not { Length: > 0 and <= 160 } ||
            notice.TransactionReference is not { Length: > 0 and <= 160 })
            throw new RequestConflictException("paymentMismatch");
        if (notice.Resource is string resource)
        {
            if (resource.Length is 0 or > 150 || a.Resource(operation) is string previous && previous != resource)
                throw new RequestConflictException("paymentMismatch");
            if (a.Resource(operation) == null)
                a.Record(now, "resource:" + operation.RequestKey, "resource/" + resource);
        }
        // A provider can first acknowledge session creation and later notify the final
        // payment. An old pending/authorization notification cannot rewind a capture.
        var followUp = operation.Action == PaymentAction.Checkout && notice.State switch
        {
            PaymentState.Paid => !a.Movements.Any(m => m.Kind == MovementKind.Capture),
            PaymentState.Authorized => !a.Movements.Any(m => m.Kind is MovementKind.Authorization or MovementKind.Capture),
            PaymentState.Expired or PaymentState.Failed or PaymentState.Cancelled => a.OpenRegistrationId.HasValue,
            _ => false
        };
        if (operation.CompletedUtc.HasValue && !followUp)
        {
            if (operation.Action == PaymentAction.Refund && notice.State == PaymentState.Failed &&
                a.Movements.Any(m => m.Kind == MovementKind.Refund && m.TransactionReference == notice.TransactionReference))
                a.ReviewReason = "refundReversed";
            a.Record(now, "alreadyProcessed", notice.EventKey);
            return;
        }

        PaymentLedger.Synchronize(f, now);
        var open = a.OpenRegistrationId != null;
        switch (notice.State)
        {
            case PaymentState.Paid when operation.Action is PaymentAction.Checkout or PaymentAction.Succeed or PaymentAction.Capture or PaymentAction.Uncertain:
                Post(f, a, operation, notice, MovementKind.Capture, now);
                if (open) f.Close(a, PaymentState.Paid, now);
                else
                {
                    // The funds exist even if another registration now owns the place.
                    a.State = PaymentState.Paid;
                    a.ReviewReason = "lateCapture";
                }
                break;
            case PaymentState.PartiallyRefunded or PaymentState.Refunded when operation.Action == PaymentAction.Refund:
                Post(f, a, operation, notice, MovementKind.Refund, now);
                a.State = a.Refundable() == 0 ? PaymentState.Refunded : PaymentState.PartiallyRefunded;
                break;
            case PaymentState.Authorized when operation.Action is PaymentAction.Checkout or PaymentAction.Authorize:
                Post(f, a, operation, notice, MovementKind.Authorization, now);
                if (open) a.State = PaymentState.Authorized;
                else a.ReviewReason = "lateAuthorization";
                break;
            case PaymentState.Failed when operation.Action == PaymentAction.Refund:
                // A failed refund leaves the capture and the remaining refundable balance intact.
                operation.CompletedUtc = now;
                a.Record(now, "refundFailed", notice.EventKey);
                return;
            case PaymentState.Cancelled or PaymentState.Expired or PaymentState.Failed:
                if (notice.State == PaymentState.Cancelled && notice.Detail == "reservationReleased" &&
                    a.ReviewReason is "lateAuthorization" or "authorizationReview" or "captureFailed")
                    a.ReviewReason = null;
                if (open)
                {
                    if (a.State == PaymentState.Authorized && notice.State == PaymentState.Failed)
                        a.ReviewReason = "authorizationReview";
                    f.Close(a, notice.State, now);
                }
                break;
            case PaymentState.Pending when notice.Resource != null:
                // Keep the durable operation outstanding through hosted checkout and pending refunds.
                if (notice.Detail == "captureFailed") a.ReviewReason = "captureFailed";
                a.Record(now, notice.Detail ?? "pending", notice.EventKey);
                return;
            case PaymentState.Pending when operation.Action is PaymentAction.Checkout or PaymentAction.Pending:
                break;
            default:
                throw new RequestConflictException("paymentMismatch");
        }
        if (notice.Resource != null && operation.Action == PaymentAction.Checkout)
        {
            if (notice.State != PaymentState.Authorized)
            {
                operation.CompletedUtc ??= now;
                foreach (var child in a.Operations.Where(o => o.Action is PaymentAction.Cancel or PaymentAction.Capture && o.CompletedUtc == null))
                    child.CompletedUtc = now;
            }
        }
        else operation.CompletedUtc ??= now;
        a.Record(now, a.ReviewReason ?? notice.State.ToString(), notice.EventKey);
        PaymentLedger.Synchronize(f, now);
    }
}
