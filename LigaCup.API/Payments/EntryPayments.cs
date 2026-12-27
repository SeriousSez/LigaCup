using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

internal sealed record EntryPayment(string State, long OriginalMinor, long AmountMinor, long CapturedMinor,
    long DueMinor, long RefundedMinor, bool Enrolled, bool CanPay);

internal static class EntryPayments
{
    // One scoped batch, independent of page size. No provider calls, event payloads, contact fields or operation keys.
    internal static async Task<Dictionary<int, EntryPayment>> Read(LigaCupContext db, PaymentPolicy policy,
        IQueryable<RegisteredTeam> scope, DateTime now, CancellationToken ct)
    {
        var lines = await scope.Select(e => new { e.Id, e.RegistrationId, e.Registration.OrganizationId,
            e.PricingModel, e.FeeMinor, e.Currency, e.Allocation, e.ExpiresUtc }).ToArrayAsync(ct);
        if (lines.Length == 0) return [];
        var ids = scope.Select(e => e.RegistrationId);
        var books = await db.Set<RegistrationFinance>().AsNoTracking().AsSplitQuery()
            .Where(f => f.Realm == policy.Realm && ids.Contains(f.RegistrationId))
            .Include(f => f.Obligations).ThenInclude(o => o.Changes)
            .Include(f => f.Attempts).ThenInclude(a => a.Movements)
            .Include(f => f.Attempts).ThenInclude(a => a.Allocations)
            .Select(f => new { book = f, unresolved = f.Attempts.Any(a => a.Operations.Any(o => o.CompletedUtc == null)) })
            .ToDictionaryAsync(f => f.book.RegistrationId, ct);
        var orgs = lines.Select(l => l.OrganizationId).Distinct().ToArray();
        var versions = await db.Set<MerchantConfiguration>().AsNoTracking()
            .Where(c => orgs.Contains(c.OrganizationId) && c.Realm == policy.Realm &&
                !db.Set<MerchantConfiguration>().Any(v => v.OrganizationId == c.OrganizationId &&
                    v.Provider == c.Provider && v.Realm == c.Realm && v.Id > c.Id)).ToListAsync(ct);
        var active = versions.Where(c => c.Active && policy.Compatible(c, c.OrganizationId)).ToLookup(c => c.OrganizationId);
        var result = new Dictionary<int, EntryPayment>();
        foreach (var e in lines)
        {
            var data = books.GetValueOrDefault(e.RegistrationId);
            var f = data?.book;
            var o = f?.Obligations.SingleOrDefault(o => o.RegisteredTeamId == e.Id);
            var expired = e.Allocation == AllocationStatus.CheckoutReserved && e.ExpiresUtc <= now;
            var amount = expired ? 0 : o?.Amount ?? 0;
            var paid = o == null ? 0 : f!.Total(o, MovementKind.Capture);
            var refund = o == null ? 0 : f!.Total(o, MovementKind.Refund);
            var due = expired || o == null ? 0 : f!.Due(o);
            var open = f?.Attempts.SingleOrDefault(a => a.OpenRegistrationId != null);
            var review = f != null && (f.Attempts.Any(a => a.ReviewReason != null) || f.Obligations.Any(x => f.Credit(x) > 0) ||
                data!.unresolved && (open == null || open.ExpiresUtc <= now ||
                    active[e.OrganizationId].Any(c => c.Id == open.ConfigurationId && c.Mode == MerchantMode.Simulation)) ||
                open != null && !active[e.OrganizationId].Any(c => c.Id == open.ConfigurationId));
            var pending = open != null && open.ExpiresUtc > now && open.Allocations.Any(a => a.ObligationId == o?.Id);
            var total = f?.Obligations.Where(line => line.Currency == e.Currency).Sum(line => f.Due(line)) ?? 0;
            var available = active[e.OrganizationId].Any(c => PaymentSummary.Supports(c, e.Currency, total));
            var state = e.Allocation is AllocationStatus.Waiting or AllocationStatus.Offered && o == null ? "NothingDue" :
                e.PricingModel == PricingModel.Free ? "Free" : f == null ? "Unavailable" :
                review && o != null ? "ReconciliationRequired" : pending ? "Pending" :
                due > 0 && paid > 0 ? "PartiallyPaid" : due > 0 ? available ? "Outstanding" : "Unavailable" :
                refund > 0 ? refund == paid ? "Refunded" : "PartiallyRefunded" : paid > 0 ? "Paid" :
                expired || e.Allocation == AllocationStatus.Expired ? "Expired" : "NothingDue";
            result[e.Id] = new(state, e.FeeMinor, amount, paid, due, refund, f != null,
                !review && available && due > 0 && (open == null || pending));
        }
        return result;
    }
}
