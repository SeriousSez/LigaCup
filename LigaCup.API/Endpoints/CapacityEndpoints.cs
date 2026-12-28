using System.Security.Cryptography;
using System.Text;
using LigaCup.ApplicationService.Services;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record CapacitySettings(int Version, int? OfferingId, bool InheritCapacity, int? Capacity,
    bool? WaitingList, bool InheritWaitingLimit, int? WaitingLimit, int? OfferMinutes);
public record ConfirmationSettings(int Version, bool AfterPayment);
public record OfferDecision(string Credential, string Action);

internal static class CapacityEndpoints
{
    internal static void MapCapacityEndpoints(this RouteGroupBuilder app, bool offersEnabled)
    {
        var admin = app.MapGroup("/api/admin/registrations/{slug}").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Edit));
        admin.MapPost("/capacity", Dashboard);
        admin.MapGet("/confirmation", async (string slug, LigaCupContext db, CancellationToken ct) =>
        {
            var tournament = await db.Tournaments.Where(t => t.Slug == slug && t.OrganizationId == db.OrganizationScope)
                .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
            return Results.Ok(await Confirmation(db, tournament, ct));
        }).WithMetadata(new OrganizationPolicy(Permission.Settings, ReadOnly: true));
        admin.MapPost("/confirmation", async (string slug, ConfirmationSettings input, LigaCupContext db, CancellationToken ct) =>
        {
            var listing = await Listing(slug, db, ct);
            var policy = await db.Set<RegistrationConfirmation>().SingleOrDefaultAsync(p => p.TournamentId == listing.TournamentId, ct);
            if ((policy?.Version ?? 0) != input.Version) return Results.Conflict();
            if (policy == null)
            {
                policy = new RegistrationConfirmation { TournamentId = listing.TournamentId };
                db.Add(policy);
            }
            policy.AfterPayment = input.AfterPayment;
            policy.Version++;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ConfirmationSettings(policy.Version, policy.AfterPayment));
        }).WithMetadata(new OrganizationPolicy(Permission.Settings, true));
        admin.MapPost("/settings", Settings).WithMetadata(new OrganizationPolicy(Permission.Edit, true));
        admin.MapPost("/{reference}/cancel", (string slug, string reference, LigaCupContext db, CancellationToken ct) =>
            Cancel(slug, reference, null, db, ct));
        admin.MapPost("/{reference}/teams/{teamId:int}/cancel", (string slug, string reference, int teamId, LigaCupContext db, CancellationToken ct) =>
            Cancel(slug, reference, teamId, db, ct));
        // No editing receipt. The raw credential is disclosed once to the authorized local tester.
        if (!offersEnabled) return;
        admin.MapPost("/teams/{teamId:int}/offer-access", Access);
        app.MapPost("/api/place-offers", Decide).WithMetadata(new RequestSizeLimitAttribute(2048)).RequireRateLimiting("registration");
    }

    internal static Task<CommercialListing> Listing(string slug, LigaCupContext db, CancellationToken ct) =>
        CommercialEndpoints.Listings(db).SingleAsyncOrMissing(l => l.Tournament.Slug == slug && l.Tournament.OrganizationId == db.OrganizationScope, ct);

    private static async Task<T> SingleAsyncOrMissing<T>(this IQueryable<T> source,
        System.Linq.Expressions.Expression<Func<T, bool>> predicate, CancellationToken ct) where T : class =>
        await source.SingleOrDefaultAsync(predicate, ct) ?? throw new KeyNotFoundException();

    private static async Task<ConfirmationSettings> Confirmation(LigaCupContext db, int tournament, CancellationToken ct) =>
        await db.Set<RegistrationConfirmation>().Where(p => p.TournamentId == tournament)
            .Select(p => new ConfirmationSettings(p.Version, p.AfterPayment)).SingleOrDefaultAsync(ct) ?? new ConfirmationSettings(0, false);

    private static async Task<IResult> Dashboard(string slug, HttpContext http, LigaCupContext db, [FromServices] RegistrationLaunch launch, CancellationToken ct, bool compact = false)
    {
        var l = await Listing(slug, db, ct);
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        await CategoryCapacity.Reconcile(db, l, now, ct);
        var counts = await CategoryCapacity.Read(db, l.Offerings.Select(o => o.Id).ToArray(), now, ct);
        var queue = compact ? [] : await db.RegisteredTeams.Where(e => e.Registration.OrganizationId == db.OrganizationScope
            && e.Registration.TournamentId == l.TournamentId && e.Allocation == AllocationStatus.Waiting)
            .QueueOrder().Select(e => new { e.OfferingId, e.Id }).ToArrayAsync(ct);
        var registrations = db.Registrations.Where(r => r.OrganizationId == db.OrganizationScope && r.TournamentId == l.TournamentId);
        var entries = registrations.SelectMany(r => r.Entries);
        var offers = await entries.Where(e => e.OfferingId != null && e.Allocation == AllocationStatus.Offered && e.ExpiresUtc > now)
            .GroupBy(e => e.OfferingId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
        var metrics = new {
            registered = await entries.CountAsync(e => e.Allocation == AllocationStatus.Submitted || e.Allocation == AllocationStatus.Accepted, ct),
            available = l.Offerings.Any(o=>o.Limit(l)==null) ? (long?)null : l.Offerings.Sum(o=>(long)(counts.GetValueOrDefault(o.Id).AvailableToNewTeams(o.Limit(l)) ?? 0)),
            waiting = counts.Values.Sum(c=>c.Waiting), offered = offers.Values.Sum(),
            occupied = counts.Values.Sum(c=>c.Occupied), reserved = counts.Values.Sum(c=>c.Reserved),
            cancelled = await registrations.CountAsync(r=>r.Status==RegistrationStatus.Cancelled,ct)
        };
        return Results.Ok(new {
            confirmation = http.Items[typeof(OrganizationRole)] is OrganizationRole.Owner ? await Confirmation(db, l.TournamentId, ct) : null,
            metrics, launch.OffersEnabled, l.Version, l.DefaultCapacity, l.DefaultWaitingList, l.DefaultWaitingLimit, l.DefaultOfferMinutes,
            categories = l.Offerings.OrderBy(o => o.SortOrder).ThenBy(o => o.Id).Select(o => {
                var c = counts.GetValueOrDefault(o.Id);
                return new { o.Id, o.Name, o.InheritCapacity, o.Capacity, o.WaitingList, o.InheritWaitingLimit, o.WaitingLimit, o.OfferMinutes,
                    activeOffers = offers.GetValueOrDefault(o.Id), limit = o.Limit(l), c.Occupied, c.Reserved, c.Waiting, remaining = c.Remaining(o.Limit(l)),
                    over = o.Limit(l) is int max ? Math.Max(0, c.Used - max) : 0,
                    queue = queue.Where(e => e.OfferingId == o.Id).Select(e => e.Id) };
            })
        });
    }

    private static async Task<IResult> Settings(string slug, CapacitySettings input, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        if (input.Version != l.Version) throw new RequestConflictException("revision");
        if (input.Capacity < 0 || input.WaitingLimit < 0 || input.OfferMinutes is < 1 or > 43200)
            throw new RequestValidationException("capacity", "invalid");
        if (input.OfferingId is int id)
        {
            var o = l.Offerings.SingleOrDefault(o => o.Id == id) ?? throw new KeyNotFoundException();
            o.InheritCapacity = input.InheritCapacity;
            o.Capacity = input.Capacity;
            o.WaitingList = input.WaitingList;
            o.InheritWaitingLimit = input.InheritWaitingLimit;
            o.WaitingLimit = input.WaitingLimit;
            o.OfferMinutes = input.OfferMinutes;
        }
        else
        {
            if (input.OfferMinutes == null || input.WaitingList == null) throw new RequestValidationException("defaults", "required");
            l.DefaultCapacity = input.Capacity;
            l.DefaultWaitingList = input.WaitingList.Value;
            l.DefaultWaitingLimit = input.WaitingLimit;
            l.DefaultOfferMinutes = input.OfferMinutes.Value;
        }
        l.Version++;
        await db.SaveChangesAsync(ct);
        await CategoryCapacity.Reconcile(db, l, db.CapacityClock.GetUtcNow().UtcDateTime, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Cancel(string slug, string reference, int? id, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var r = await db.Registrations.Include(r => r.Entries).SingleAsyncOrMissing(r => r.TournamentId == l.TournamentId
            && r.OrganizationId == db.OrganizationScope && r.Reference == reference, ct);
        await CancelEntries(l, r, id, db, db.ActorId, ct);
        return Results.NoContent();
    }

    internal static async Task CancelEntries(CommercialListing l, TeamRegistration r, int? id, LigaCupContext db, int? actor, CancellationToken ct)
    {
        if (id.HasValue && !r.Entries.Any(e => e.Id == id)) throw new KeyNotFoundException();
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        if (r.Entries.Any(e => (id == null || e.Id == id) && e.SportingTeamId != null)) throw new RequestConflictException("withdrawFirst");
        foreach (var e in r.Entries.Where(e => id == null || e.Id == id))
        {
            if (e.Allocation is AllocationStatus.Cancelled or AllocationStatus.Declined or AllocationStatus.Expired) continue;
            var expired = e.Allocation is AllocationStatus.CheckoutReserved or AllocationStatus.Offered && e.ExpiresUtc <= now;
            CategoryCapacity.Transition(e, expired ? AllocationStatus.Expired : AllocationStatus.Cancelled, now, expired ? "expired" : "cancel", actor);
        }
        if (r.Entries.All(e => e.Allocation is AllocationStatus.Cancelled or AllocationStatus.Declined or AllocationStatus.Expired)
            && r.Entries.Any(e => e.Allocation == AllocationStatus.Cancelled)) r.Status = RegistrationStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        await PaymentLedger.RegistrationChanged(db, r.Id, now, ct, actor);
        await CategoryCapacity.Reconcile(db, l, now, ct);
    }

    internal static string Digest(string key) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("liga-place-offer-v1/" + key)));

    private static async Task<IResult> Access(string slug, int teamId, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        await CategoryCapacity.Reconcile(db, l, now, ct);
        var e = await db.RegisteredTeams.SingleAsyncOrMissing(e => e.Id == teamId && e.Registration.TournamentId == l.TournamentId
            && e.Registration.OrganizationId == db.OrganizationScope, ct);
        if (e.Allocation != AllocationStatus.Offered) return Results.Conflict();
        var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        e.OfferKeyHash = Digest(credential);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { credential });
    }

    private static async Task<IResult> Decide(OfferDecision input, LigaCupContext db, [FromServices] RegistrationLaunch launch, CancellationToken ct)
    {
        if (input.Action is not ("inspect" or "accept" or "decline") || input.Credential is not { Length: 64 }
            || !input.Credential.All(char.IsAsciiHexDigit)) return Results.NotFound();
        await using var tx = await db.BeginWriteAsync(ct);
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        var hash = Digest(input.Credential);
        var e = await db.RegisteredTeams.Include(e => e.Registration).SingleOrDefaultAsync(e => e.OfferKeyHash == hash, ct);
        if (e?.Allocation != AllocationStatus.Offered || e.OfferingId == null || !launch.OffersEnabled) return Results.NotFound();
        var result = await ResolveOffer(e, input.Action, db, now, null, ct);
        if (result is IStatusCodeHttpResult { StatusCode: 200 or 410 }) await tx.CommitOwnedAsync(ct);
        return result;
    }

    internal static async Task<IResult> ResolveOffer(RegisteredTeam e, string action, LigaCupContext db, DateTime now, int? actor, CancellationToken ct)
    {
        var l = await CommercialEndpoints.Listings(db).SingleOrDefaultAsync(l => l.TournamentId == e.Registration.TournamentId
            && l.Tournament.OrganizationId == e.Registration.OrganizationId && db.PublishedTournaments.Any(t => t.Id == l.TournamentId), ct);
        if (l == null) return Results.NotFound();
        var o = l.Offerings.Single(o => o.Id == e.OfferingId);
        await CategoryCapacity.Reconcile(db, l, now, ct);
        if (e.Allocation == AllocationStatus.Expired)
        {
            return Results.StatusCode(StatusCodes.Status410Gone);
        }
        var counts = await CategoryCapacity.Read(db, [o.Id], now, ct);
        var canAccept = o.Availability(l, true, now, counts.GetValueOrDefault(o.Id).Used - 1) == RegistrationAvailability.Open;
        if (action == "accept" && !canAccept) return Results.Conflict();
        if (action != "inspect")
        {
            CategoryCapacity.Transition(e, action == "accept" ? AllocationStatus.Accepted : AllocationStatus.Declined, now, actor: actor);
            await db.SaveChangesAsync(ct);
            await PaymentLedger.RegistrationChanged(db, e.RegistrationId, now, ct, actor);
            await CategoryCapacity.Reconcile(db, l, now, ct);
        }
        return Results.Ok(new { e.Name, e.Category, feeMinor = e.CurrentFeeMinor, e.Currency, e.Allocation, e.ExpiresUtc, canAccept,
            tournament = l.PublicTitle ?? l.Tournament.Name, l.Tournament.TournamentDateUtc, venue = l.Venue ?? l.VenueVersion?.Read().Name ?? l.Tournament.Location });
    }
}
