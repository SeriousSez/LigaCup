using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Services;

public readonly record struct PlaceCounts(int Occupied, int Reserved, int Waiting)
{
    public int Used => Occupied + Reserved;
    public int? Remaining(int? limit) => limit.HasValue ? Math.Max(0, limit.Value - Used) : null;

    public int? AvailableToNewTeams(int? limit) => Remaining(limit) is int remaining ? Math.Max(0, remaining - Waiting) : null;

    // Older queued entries have first claim even between an expiry and the next reconciliation.
    public (RegistrationAvailability Status, bool CanWait) Next(ParticipationOffering o, CommercialListing l, DateTime now)
    {
        var state = o.Availability(l, true, now, Used + Waiting);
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

    public static void Transition(RegisteredTeam entry, AllocationStatus state, DateTime now)
    {
        entry.Allocation = state;
        entry.OfferKeyHash = null;
        entry.History.Add(new AllocationChange { Status = state, AtUtc = now });
        entry.Registration.ModifiedUtc = now;
    }

    // Caller owns BeginWriteAsync, including the read of current policy and the triggering change.
    public static async Task Reconcile(LigaCupContext db, CommercialListing listing, DateTime now, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction == null) throw new InvalidOperationException("Allocation requires a write transaction.");
        var ids = listing.Offerings.Select(o => o.Id).ToArray();
        if (ids.Length == 0) return;
        var entries = db.RegisteredTeams.Include(e => e.Registration).Where(e => e.OfferingId.HasValue && ids.Contains(e.OfferingId.Value)
            && (e.Registration.Status == RegistrationStatus.Submitted || e.Registration.Status == RegistrationStatus.Accepted));
        foreach (var entry in await entries.Where(e => (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved)
            && e.ExpiresUtc <= now).ToListAsync(ct))
            Transition(entry, AllocationStatus.Expired, now);
        await db.SaveChangesAsync(ct);
        if (!await db.PublishedTournaments.AnyAsync(t => t.Id == listing.TournamentId, ct)) return;
        var counts = await Read(db, ids, now, ct);
        foreach (var o in listing.Offerings)
        {
            var c = counts.GetValueOrDefault(o.Id);
            if (c.Waiting == 0 || o.Availability(listing, true, now, c.Used) != RegistrationAvailability.Open) continue;
            var take = Math.Min(c.Waiting, c.Remaining(o.Limit(listing)) ?? c.Waiting);
            var queue = await entries.Where(e => e.OfferingId == o.Id && e.Allocation == AllocationStatus.Waiting)
                .OrderBy(e => e.Registration.CreatedUtc).ThenBy(e => e.Id).Take(take).ToListAsync(ct);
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
