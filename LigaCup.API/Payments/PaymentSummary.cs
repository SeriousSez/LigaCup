using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;

namespace LigaCup.API.Payments;

internal static class PaymentSummary
{
    internal static string Revision(RegistrationFinance f, MerchantConfiguration? config) => PaymentLedger.Digest(new
    {
        configuration = config?.Id, registration = PaymentLedger.Revision(f.Registration),
        attempts = f.Attempts.OrderBy(a => a.Id).Select(a => new { a.Id, a.State, a.Unresolved, a.ReviewReason, count = a.Operations.Count })
    });

    internal static object View(RegistrationFinance f, MerchantConfiguration? config, bool owner)
    {
        var open = f.Attempts.SingleOrDefault(a => a.OpenRegistrationId != null);
        var lines = f.Registration.Entries.OrderBy(e => e.Id).Select(e =>
        {
            var o = f.Obligations.SingleOrDefault(o => o.RegisteredTeamId == e.Id);
            return new
            {
                entryId = owner ? (int?)e.Id : null, e.Name, e.Category, e.PricingModel, e.UnitPriceMinor,
                quantity = e.PricingModel == PricingModel.PerPlayer ? e.CurrentPlayers : 1,
                e.Allocation, e.Currency, amountMinor = o?.Amount ?? 0, dueMinor = o == null ? 0 : f.Due(o),
                capturedMinor = o == null ? 0 : f.Total(o, MovementKind.Capture),
                refundedMinor = o == null ? 0 : f.Total(o, MovementKind.Refund),
                creditMinor = o == null ? 0 : f.Credit(o)
            };
        }).ToArray();
        var review = lines.Any(l => l.creditMinor > 0) || f.Attempts.Any(a => a.ReviewReason != null || a.Unresolved)
            || open != null && open.ConfigurationId != config?.Id;
        var latest = f.Attempts.MaxBy(a => a.Id);
        var state = review ? "ReconciliationRequired" : open != null ? open.State.ToString() :
            lines.Any(l => l.dueMinor > 0) ? latest?.State is PaymentState.Failed or PaymentState.Cancelled or PaymentState.Expired
                ? latest.State.ToString() : lines.Any(l => l.capturedMinor > 0) ? "PartiallyPaid" : "Outstanding" :
            lines.Any(l => l.refundedMinor > 0) ? lines.All(l => l.capturedMinor == l.refundedMinor) ? "Refunded" : "PartiallyRefunded" :
            lines.Any(l => l.capturedMinor > 0) ? "Paid" :
            latest?.State == PaymentState.Expired ? "Expired" :
            lines.All(l => l.Allocation is AllocationStatus.Cancelled or AllocationStatus.Declined or AllocationStatus.Expired)
                ? "Cancelled" : lines.All(l => l.PricingModel == PricingModel.Free) ? "Free" : "NothingDue";
        return new
        {
            simulated = true, state, revision = Revision(f, config), lines, reservationMinutes = config?.ReservationMinutes,
            checkout = open?.CheckoutToken, checkoutCurrency = open?.Currency, expiresUtc = open?.ExpiresUtc,
            canAct = config != null && !review && (open == null || open.ConfigurationId == config.Id),
            totals = lines.GroupBy(l => l.Currency).Select(g => new
            {
                currency = g.Key, dueMinor = g.Sum(l => l.dueMinor), amountMinor = g.Sum(l => l.amountMinor),
                capturedMinor = g.Sum(l => l.capturedMinor), refundedMinor = g.Sum(l => l.refundedMinor),
                supported = config?.Currencies.Split(',').Contains(g.Key) == true
            }),
            receipts = !owner ? null : f.Attempts.Where(a => a.Refundable() > 0).Select(a => new
            {
                checkout = a.CheckoutToken, a.Currency, refundableMinor = a.Refundable(),
                lines = a.Allocations.Select(p => new
                {
                    entryId = f.Obligations.Single(o => o.Id == p.ObligationId).RegisteredTeamId,
                    refundableMinor = a.Refundable(p.ObligationId)
                })
            })
        };
    }
}
