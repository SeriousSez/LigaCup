using LigaCup.Domain.Entities;
using LigaCup.ApplicationService.Payments;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Services;

public readonly record struct PlaceCounts(int Occupied, int Reserved, int Waiting)
{
    public int Used => Occupied + Reserved;
    public int? Remaining(int? limit) => limit.HasValue ? Math.Max(0, limit.Value - Used) : null;

    public int? AvailableToNewTeams(int? limit) => Remaining(limit) is int remaining ? Math.Max(0, remaining - Waiting) : null;

    // Older queued entries have first claim even between an expiry and the next reconciliation.
    public (RegistrationAvailability Status, bool CanWait) Next(ParticipationOffering o, CommercialListing l, DateTime now, bool manual = false)
    {
        // Organizer entry ignores the public calendar and publication, never the queue or capacity.
        var state = manual && o.Active && !l.ResultsOnly
            ? AvailableToNewTeams(o.Limit(l)) == 0 ? RegistrationAvailability.Full : RegistrationAvailability.Open
            : o.Availability(l, true, now, Used + Waiting);
        var queueAfterOffers = Math.Max(0, Waiting - (Remaining(o.Limit(l)) ?? Waiting));
        return (state, state == RegistrationAvailability.Full && (o.WaitingList ?? l.DefaultWaitingList)
            && (o.QueueLimit(l) is not int max || queueAfterOffers < max));
    }
}

public static class CategoryCapacity
{
    // A competition can be linked for results by several categories. Unlinked roster teams
    // belong to its oldest category, independently of display order or the selected query IDs.
    internal static IQueryable<ParticipationOffering> RosterCategories(LigaCupContext db) =>
        db.Set<ParticipationOffering>().Where(o => o.CompetitionId != null && !db.Set<ParticipationOffering>()
            .Any(earlier => earlier.CompetitionId == o.CompetitionId && earlier.Id < o.Id));

    public static async Task<Dictionary<int, PlaceCounts>> Read(LigaCupContext db, int[] ids, DateTime now, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var groups = await db.RegisteredTeams.Where(e => e.OfferingId.HasValue && ids.Contains(e.OfferingId.Value)
                && (e.Registration.Status == RegistrationStatus.Submitted || e.Registration.Status == RegistrationStatus.Accepted))
            .GroupBy(e => e.OfferingId!.Value).Select(g => new {
                Id = g.Key,
                Occupied = g.Count(e => e.Allocation == AllocationStatus.Submitted || e.Allocation == AllocationStatus.Accepted),
                Reserved = g.Count(e => (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved) && e.ExpiresUtc > now),
                Waiting = g.Count(e => e.Allocation == AllocationStatus.Waiting)
            }).ToArrayAsync(ct);
        var counts = groups.ToDictionary(g => g.Id, g => new PlaceCounts(g.Occupied, g.Reserved, g.Waiting));
        var sports = await (from o in RosterCategories(db)
            join t in db.Teams on o.CompetitionId equals (int?)t.TournamentId
            where ids.Contains(o.Id) && !db.RegisteredTeams.Any(e => e.SportingTeamId == t.Id)
            group t by o.Id into g select new { Id = g.Key, Count = g.Count() }).ToArrayAsync(ct);
        foreach (var g in sports)
        {
            var c = counts.GetValueOrDefault(g.Id);
            counts[g.Id] = c with { Occupied = c.Occupied + g.Count };
        }
        return counts;
    }

    public static IOrderedQueryable<RegisteredTeam> QueueOrder(this IQueryable<RegisteredTeam> entries) =>
        entries.OrderBy(e => e.QueueTicket.HasValue).ThenBy(e => e.QueueTicket)
            .ThenBy(e => e.Registration.CreatedUtc).ThenBy(e => e.Id);

    // Rank against the whole offering, but return positions only for the caller's visible entries.
    public static async Task<Dictionary<int, int>> WaitingPositions(this IQueryable<RegisteredTeam> entries,
        IEnumerable<(int Id, int? OfferingId)> visible, CancellationToken ct)
    {
        var waiting = visible.Where(e => e.OfferingId.HasValue).ToArray();
        if (waiting.Length == 0) return [];
        var ids = waiting.Select(e => e.Id).ToHashSet();
        var categories = waiting.Select(e => e.OfferingId!.Value).Distinct().ToArray();
        var queue = await entries.Where(e => e.OfferingId.HasValue && categories.Contains(e.OfferingId.Value)
                && e.Allocation == AllocationStatus.Waiting &&
                (e.Registration.Status == RegistrationStatus.Submitted || e.Registration.Status == RegistrationStatus.Accepted))
            .QueueOrder().Select(e => new { e.Id, e.OfferingId }).ToArrayAsync(ct);
        var positions = new Dictionary<int, int>();
        foreach (var group in queue.GroupBy(e => e.OfferingId))
            foreach (var (index, entry) in group.Index())
                if (ids.Contains(entry.Id)) positions[entry.Id] = index + 1;
        return positions;
    }

    public static async Task<long> NextTicket(LigaCupContext db, CancellationToken ct) =>
        checked((await db.RegisteredTeams.MaxAsync(e => e.QueueTicket, ct) ?? 0) + 1);

    public static void Record(RegisteredTeam entry, DateTime now, string? action = null, int? actor = null, string? detail = null)
    {
        entry.History.Add(new AllocationChange { Status = entry.Allocation, AtUtc = now, Action = action, ActorId = actor, Detail = detail });
        entry.Registration.ModifiedUtc = now;
    }

    public static void Transition(RegisteredTeam entry, AllocationStatus state, DateTime now, string? action = null, int? actor = null, string? detail = null)
    {
        if (state is AllocationStatus.Expired or AllocationStatus.Cancelled or AllocationStatus.Declined)
            entry.ActiveTeamCategory = null;
        entry.Allocation = state;
        entry.OfferKeyHash = null;
        Record(entry, now, action, actor, detail);
    }

    // Caller owns BeginWriteAsync, including the read of current policy and the triggering change.
    public static async Task Reconcile(LigaCupContext db, CommercialListing listing, DateTime now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("Allocation requires a write transaction.");
        var ids = listing.Offerings.Select(o => o.Id).ToArray();
        if (ids.Length == 0) return;
        var entries = db.RegisteredTeams.Include(e => e.Registration).Where(e => e.OfferingId.HasValue && ids.Contains(e.OfferingId.Value)
            && (e.Registration.Status == RegistrationStatus.Submitted || e.Registration.Status == RegistrationStatus.Accepted));
        var expired = await entries.Where(e => (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved)
            && e.ExpiresUtc <= now).ToListAsync(ct);
        foreach (var entry in expired)
            Transition(entry, AllocationStatus.Expired, now);
        await db.SaveChangesAsync(ct);
        foreach (var registration in expired.Select(e => e.RegistrationId).Distinct())
            await PaymentLedger.RegistrationChanged(db, registration, now, ct);
        if (!await db.PublishedTournaments.AnyAsync(t => t.Id == listing.TournamentId, ct)) return;
        var counts = await Read(db, ids, now, ct);
        foreach (var o in listing.Offerings)
        {
            var c = counts.GetValueOrDefault(o.Id);
            if (c.Waiting == 0 || o.Availability(listing, true, now, c.Used) != RegistrationAvailability.Open) continue;
            var take = Math.Min(c.Waiting, c.Remaining(o.Limit(listing)) ?? c.Waiting);
            var queue = await entries.Where(e => e.OfferingId == o.Id && e.Allocation == AllocationStatus.Waiting)
                .QueueOrder().Take(take).ToListAsync(ct);
            foreach (var entry in queue)
            {
                Transition(entry, AllocationStatus.Offered, now);
                entry.ReservedUtc = now;
                entry.ExpiresUtc = now.AddMinutes(o.OfferMinutes ?? listing.DefaultOfferMinutes);
            }
        }
        await db.SaveChangesAsync(ct);
    }
}
