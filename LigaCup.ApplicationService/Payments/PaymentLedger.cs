using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Payments;

public static class PaymentLedger
{
    public static string Digest(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    public static IQueryable<RegistrationFinance> Books(LigaCupContext db) =>
        db.Set<RegistrationFinance>().AsSplitQuery()
            .Include(f => f.Registration).ThenInclude(r => r.Entries)
            .Include(f => f.Obligations).ThenInclude(o => o.Changes)
            .Include(f => f.Attempts).ThenInclude(a => a.Configuration)
            .Include(f => f.Attempts).ThenInclude(a => a.Operations)
            .Include(f => f.Attempts).ThenInclude(a => a.Events)
            .Include(f => f.Attempts).ThenInclude(a => a.Allocations)
            .Include(f => f.Attempts).ThenInclude(a => a.Movements);

    public static bool Allocated(RegisteredTeam e) =>
        e.Registration.Status is RegistrationStatus.Accepted or RegistrationStatus.Submitted &&
        e.OfferingId != null && e.Allocation is AllocationStatus.Submitted or AllocationStatus.Accepted or AllocationStatus.CheckoutReserved;

    // Only the financial part of the registration revision. Taking a hold does not change its own quote.
    public static string Revision(TeamRegistration r) => Digest(new
    {
        r.Id, r.OrganizationId, r.TournamentId, r.Status,
        lines = r.Entries.OrderBy(e => e.Id).Select(e => new
        {
            e.Id, e.OfferingId, e.Name, e.Category, e.CurrentPlayers, e.UnitPriceMinor, e.PricingModel, e.Currency,
            status = e.Allocation == AllocationStatus.CheckoutReserved ? AllocationStatus.Submitted : e.Allocation
        })
    });

    public static long Total(this RegistrationFinance f, PaymentObligation o, MovementKind kind) =>
        f.Attempts.SelectMany(a => a.Movements).Where(m => m.ObligationId == o.Id && m.Kind == kind).Sum(m => m.AmountMinor);

    // Discretionary refunds do not reopen a fee. Settled credits reduce the historical
    // payment available to cover a subsequent increase in participation.
    public static long Due(this RegistrationFinance f, PaymentObligation o) =>
        Math.Max(0, o.Amount - f.Total(o, MovementKind.Capture) - f.Total(o, MovementKind.External)
            + f.Total(o, MovementKind.CreditSettlement));

    public static long Credit(this RegistrationFinance f, PaymentObligation o) =>
        Math.Max(0, f.Total(o, MovementKind.Capture) + f.Total(o, MovementKind.External) - f.Total(o, MovementKind.Refund) - o.Amount);

    public static void Record(this PaymentAttempt a, DateTime now, string outcome, string? eventKey = null) =>
        a.Events.Add(new PaymentEvent { State = a.State, AtUtc = now, Outcome = outcome, EventKey = eventKey });

    public static void Close(this RegistrationFinance f, PaymentAttempt a, PaymentState state, DateTime now)
    {
        if (a.OpenRegistrationId != f.RegistrationId) throw new RequestConflictException("paymentClosed");
        foreach (var plan in a.Allocations.Where(p => p.HoldsPlace))
        {
            var id = f.Obligations.Single(o => o.Id == plan.ObligationId).RegisteredTeamId;
            var entry = f.Registration.Entries.Single(e => e.Id == id);
            if (entry.Allocation != AllocationStatus.CheckoutReserved) continue;
            var expired = state == PaymentState.Expired || entry.ExpiresUtc <= now;
            CategoryCapacity.Transition(entry, expired ? AllocationStatus.Expired : AllocationStatus.Submitted, now,
                expired ? "checkoutExpired" : "checkoutReleased");
            if (!expired) entry.ReservedUtc = entry.ExpiresUtc = null;
        }
        if (a.State == PaymentState.Authorized && state is PaymentState.Superseded or PaymentState.Expired)
            a.ReviewReason = "authorizationReview";
        a.OpenRegistrationId = null;
        a.State = state;
    }

    public static void Synchronize(RegistrationFinance f, DateTime now, int? actor = null)
    {
        var registration = f.Registration;
        var open = f.Attempts.SingleOrDefault(a => a.OpenRegistrationId != null);
        if (open != null && (open.ExpiresUtc <= now || open.Revision != Revision(registration)))
        {
            f.Close(open, open.ExpiresUtc <= now ? PaymentState.Expired : PaymentState.Superseded, now);
            open.Record(now, "registrationOrExpiry");
        }
        var revision = Revision(registration);
        foreach (var e in registration.Entries)
        {
            var quantity = !Allocated(e) ? 0 : e.PricingModel == PricingModel.PerPlayer
                ? e.CurrentPlayers ?? 0 : 1;
            var amount = checked((long)e.UnitPriceMinor * quantity);
            if (!Enum.IsDefined(e.PricingModel) || e.Currency is not ("DKK" or "EUR" or "SEK") ||
                (e.PricingModel == PricingModel.Free ? e.UnitPriceMinor != 0 : e.UnitPriceMinor <= 0) ||
                amount is < 0 or > int.MaxValue || Allocated(e) && quantity < 1 ||
                e.FeeMinor != (long)e.UnitPriceMinor * (e.PricingModel == PricingModel.PerPlayer ? e.PlayerCount : 1))
                throw new RequestConflictException("invalidSnapshot");
            var o = f.Obligations.SingleOrDefault(x => x.RegisteredTeamId == e.Id);
            if (o == null)
            {
                if (amount == 0) continue;
                o = new PaymentObligation { RegistrationId = registration.Id, RegisteredTeamId = e.Id,
                    UnitPriceMinor = e.UnitPriceMinor, Currency = e.Currency, PricingModel = e.PricingModel };
                f.Obligations.Add(o);
            }
            if (o.Currency != e.Currency || o.PricingModel != e.PricingModel || o.UnitPriceMinor != e.UnitPriceMinor)
                throw new RequestConflictException("invalidSnapshot");
            var delta = amount - o.Amount;
            if (delta != 0) o.Changes.Add(new ObligationChange
            {
                Version = o.Changes.Count + 1, Revision = revision, Quantity = quantity,
                DeltaMinor = delta, AtUtc = now, ActorId = actor
            });
        }
    }

    // Invoked inside the allocation writer transaction, after saving the authoritative registration edits.
    public static async Task RegistrationChanged(LigaCupContext db, int registrationId, DateTime now, CancellationToken ct, int? actor = null)
    {
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("Missing registration transaction.");
        var f = await Books(db).SingleOrDefaultAsync(f => f.RegistrationId == registrationId, ct);
        if (f == null) return;
        Synchronize(f, now, actor ?? db.ActorId);
        await db.SaveChangesAsync(ct);
    }

    public static PaymentAttempt Reserve(RegistrationFinance f, MerchantConfiguration config, string currency, DateTime now)
    {
        if (config.OrganizationId != f.Registration.OrganizationId || config.Realm != f.Realm || !config.Active
            || config.Onboarding != MerchantStatus.Approved || config.ReservationMinutes is < 1 or > 1440 ||
            f.Attempts.Any(a => a.OpenRegistrationId != null || a.Unresolved || a.ReviewReason != null)
            || f.Obligations.Any(o => f.Credit(o) > 0) || !config.Currencies.Split(',').Contains(currency))
            throw new RequestConflictException("paymentUnavailable");

        var plans = new List<PaymentAllocation>();
        var expires = now.AddMinutes(config.ReservationMinutes);
        foreach (var o in f.Obligations.Where(o => o.Currency == currency && f.Due(o) > 0))
        {
            var e = f.Registration.Entries.Single(e => e.Id == o.RegisteredTeamId);
            if (!Allocated(e) || e.Allocation == AllocationStatus.CheckoutReserved) throw new RequestConflictException("allocationChanged");
            // Accepted places, sporting teams and already paid places must survive an abandoned top-up.
            bool hold = e.Allocation == AllocationStatus.Submitted && e.SportingTeamId == null &&
                f.Total(o, MovementKind.Capture) == 0 && f.Registration.Source == RegistrationSource.Online;
            if (hold)
            {
                CategoryCapacity.Transition(e, AllocationStatus.CheckoutReserved, now, "checkout");
                e.ReservedUtc = now;
                e.ExpiresUtc = expires;
            }
            plans.Add(new() { RegistrationId = f.RegistrationId, ObligationId = o.Id, AmountMinor = f.Due(o), HoldsPlace = hold });
        }
        if (plans.Count == 0) throw new RequestConflictException("nothingDue");
        var a = new PaymentAttempt
        {
            RegistrationId = f.RegistrationId, OpenRegistrationId = f.RegistrationId, Configuration = config, ConfigurationId = config.Id,
            Revision = Revision(f.Registration), Currency = currency, AmountMinor = plans.Sum(p => p.AmountMinor),
            Allocations = plans, ExpiresUtc = expires, CheckoutToken = Guid.NewGuid().ToString("N"),
            ProviderReference = $"{config.Merchant}/{Guid.NewGuid():N}"
        };
        a.Record(now, "reserved");
        f.Attempts.Add(a);
        return a;
    }
}
