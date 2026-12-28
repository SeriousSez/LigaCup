using LigaCup.ApplicationService.Payments;
using LigaCup.API.Endpoints;
using System.Text.Json;
using LigaCup.Domain.Entities;

namespace LigaCup.API.Payments;

internal static class PaymentSummary
{
    internal static string[] SimulationMethods(string currency, long amount) =>
        VippsProvider.SupportsAmount(currency, amount) ? ["mobilepay", "card"] : ["card"];

    internal static bool Supports(MerchantConfiguration c, string currency, long amount) =>
        c.Currencies.Split(',').Contains(currency) && c.Provider switch
        {
            PaymentPolicy.VippsName => VippsProvider.SupportsAmount(currency, amount),
            PaymentPolicy.StripeName => StripeProvider.SupportsAmount(currency, amount),
            PaymentPolicy.Simulator => amount > 0,
            _ => false
        };

    internal static string? Method(PaymentAttempt? a) => a?.Configuration.Provider switch
    {
        PaymentPolicy.StripeName => "card",
        PaymentPolicy.VippsName => "mobilepay",
        PaymentPolicy.Simulator => a.Events.FirstOrDefault(e => e.Outcome.StartsWith("simulation:", StringComparison.Ordinal))?.Outcome[11..],
        _ => null
    };

    internal static string Revision(RegistrationFinance f, MerchantConfiguration[] configs) => PaymentLedger.Digest(new
    {
        configurations = configs.Select(c => c.Id), registration = PaymentLedger.Revision(f.Registration),
        attempts = f.Attempts.OrderBy(a => a.Id).Select(a => new { a.Id, a.State, a.Unresolved, a.ReviewReason, count = a.Operations.Count })
    });

    internal static object View(RegistrationFinance f, MerchantConfiguration[] configs, bool owner, PaymentNotice? result,
        HashSet<int> unavailable, DateTime serverUtc, string? slug, Dictionary<int, string> availability, bool recoveryEnabled, Dictionary<int, ReceiptData> documents)
    {
        var open = f.Attempts.SingleOrDefault(a => a.OpenRegistrationId != null);
        var lines = f.Registration.Entries.OrderBy(e => e.Id).Select(e =>
        {
            var o = f.Obligations.SingleOrDefault(o => o.RegisteredTeamId == e.Id);
            return new
            {
                entryId = owner ? (int?)e.Id : null, e.Name, e.Category, e.PricingModel, e.UnitPriceMinor,
                quantity = e.PricingModel == PricingModel.PerPlayer ? e.CurrentPlayers : 1,
                conditionalFeeMinor = e.Allocation is AllocationStatus.Waiting or AllocationStatus.Offered && e.CurrentFeeMinor > 0
                    ? (int?)e.CurrentFeeMinor : null,
                e.Allocation, availability = availability.GetValueOrDefault(e.Id), e.Currency, amountMinor = o?.Amount ?? 0, dueMinor = o == null ? 0 : f.Due(o),
                capturedMinor = o == null ? 0 : f.Total(o, MovementKind.Capture),
                refundedMinor = o == null ? 0 : f.Total(o, MovementKind.Refund),
                creditMinor = o == null ? 0 : f.Credit(o)
            };
        }).ToArray();
        var unresolved = f.Attempts.SingleOrDefault(a => a.Unresolved);
        var acknowledged = unresolved != null && result?.Resource != null && result.Reference == unresolved.ProviderReference &&
            unresolved.Operations.Any(o => o.CompletedUtc == null && o.ProviderKey == result.OperationKey);
        var refundPending = acknowledged && result?.Detail == "refundPending";
        var review = lines.Any(l => l.creditMinor > 0) || f.Attempts.Any(a => a.ReviewReason != null) ||
            unresolved != null && (!acknowledged || open == null && !refundPending) ||
            open != null && !configs.Any(c => open.ConfigurationId == c.Id);
        var latest = f.Attempts.MaxBy(a => a.Id);
        var state = review ? "ReconciliationRequired" : refundPending ? "RefundPending" : open != null ? open.State.ToString() :
            lines.Any(l => l.dueMinor > 0) ? latest?.State is PaymentState.Failed or PaymentState.Cancelled or PaymentState.Expired
                ? latest.State.ToString() : lines.Any(l => l.capturedMinor > 0) ? "PartiallyPaid" : "Outstanding" :
            lines.Any(l => l.refundedMinor > 0) ? lines.All(l => l.capturedMinor == l.refundedMinor) ? "Refunded" : "PartiallyRefunded" :
            lines.Any(l => l.capturedMinor > 0) ? "Paid" :
            latest?.State == PaymentState.Expired ? "Expired" :
            lines.All(l => l.Allocation is AllocationStatus.Cancelled or AllocationStatus.Declined or AllocationStatus.Expired)
                ? "Cancelled" : lines.All(l => l.PricingModel == PricingModel.Free &&
                    l.Allocation is not (AllocationStatus.Waiting or AllocationStatus.Offered)) ? "Free" : "NothingDue";
        var info = JsonSerializer.Deserialize<RegistrationEvent>(f.Registration.EventSnapshot)!;
        return new
        {
            serverUtc, slug, info.Title, info.TournamentDateUtc, recoveryEnabled,
            guest = f.GuestDigest != null, method = Method(open ?? latest),
            history = f.Attempts.SelectMany(a => a.Movements.Where(m => m.Kind is MovementKind.Capture or MovementKind.Refund)
                .GroupBy(m => new { m.TransactionReference, m.Kind, m.AtUtc })
                .Select(g => new { g.Key.AtUtc, document = documents.GetValueOrDefault(g.Min(m => m.Id)), refund = g.Key.Kind == MovementKind.Refund, a.Currency,
                    amountMinor = g.Sum(m => m.AmountMinor), method = Method(a), simulation = a.Configuration.Mode == MerchantMode.Simulation }))
                .OrderByDescending(m => m.AtUtc),
            simulated = (open ?? latest)?.Configuration.Mode != MerchantMode.Sandbox, testMode = true,
            provider = (open ?? latest)?.Configuration.Provider, state, revision = Revision(f, configs), lines,
            reservationMinutes = configs.FirstOrDefault()?.ReservationMinutes,
            redirect = !review && acknowledged && open == unresolved && !open!.Operations.Any(o => o.Action == PaymentAction.Cancel)
                && (!owner || f.Registration.Source == RegistrationSource.Manual)
                ? result?.Redirect : null,
            detail = acknowledged ? result?.Detail : null,
            refundFailed = f.Attempts.SelectMany(a => a.Events).Where(e => e.Outcome is "refundFailed" or "Refunded" or "PartiallyRefunded")
                .MaxBy(e => e.Id)?.Outcome == "refundFailed",
            checkout = open?.CheckoutToken, checkoutCurrency = open?.Currency, expiresUtc = open?.ExpiresUtc,
            canAct = configs.Length > 0 && !review && !refundPending,
            totals = lines.GroupBy(l => l.Currency).Select(g => new
            {
                currency = g.Key, dueMinor = g.Sum(l => l.dueMinor), amountMinor = g.Sum(l => l.amountMinor),
                capturedMinor = g.Sum(l => l.capturedMinor), refundedMinor = g.Sum(l => l.refundedMinor),
                supported = configs.Any(c => !unavailable.Contains(c.Id) && c.Currencies.Split(',').Contains(g.Key)),
                mobilePayLimited = configs.Any(c => c.Provider == PaymentPolicy.VippsName &&
                    !VippsProvider.SupportsAmount(g.Key, g.Sum(l => l.dueMinor))),
                providers = configs.Where(c => open == null && !review && unresolved == null && g.Sum(l => l.dueMinor) > 0 &&
                    (!owner || f.Registration.Source == RegistrationSource.Manual) && !unavailable.Contains(c.Id) &&
                    Supports(c, g.Key, g.Sum(l => l.dueMinor)))
                    .Select(c => new { c.Provider, c.ReservationMinutes, methods = c.Provider switch
                    {
                        PaymentPolicy.Simulator => SimulationMethods(g.Key, g.Sum(l => l.dueMinor)),
                        PaymentPolicy.StripeName => new[] { "card" },
                        PaymentPolicy.VippsName => new[] { "mobilepay" },
                        _ => Array.Empty<string>()
                    } })
            }),
            receipts = !owner ? null : f.Attempts.Where(a => a.Refundable() > 0 && unresolved == null &&
                a.ReviewReason != "refundReversed" && configs.Any(c => c.Merchant == a.Configuration.Merchant &&
                    c.Currencies.Split(',').Contains(a.Currency))).Select(a => new
            {
                checkout = a.CheckoutToken, a.Configuration.Provider, a.Currency, refundableMinor = a.Refundable(),
                lines = a.Allocations.Select(p => new
                {
                    entryId = f.Obligations.Single(o => o.Id == p.ObligationId).RegisteredTeamId,
                    refundableMinor = a.Refundable(p.ObligationId)
                })
            })
        };
    }
}
