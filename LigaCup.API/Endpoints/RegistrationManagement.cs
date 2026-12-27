using LigaCup.API.Payments;
using LigaCup.Domain.Enums;
using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.ApplicationService.Services;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public record EntrySearch(string? Q = null, int? Category = null, string? Status = null, string Sort = "date", bool Desc = true, int Page = 1, int Size = 25, string? Payment = null);
public record EntryCorrection(string Revision, string Name, string Club, string Country, string? ClubIdentifier,
    RegistrationContact Contact, RegistrationContact? TeamContact, string? Notes, int? PlayerCount = null);
public record EntryDecision(string Revision, string Action, string? Reason);
public record TransferRequest(int Destination, string Revision, string? Preview, bool AcceptWaiting);

internal static partial class RegistrationManagement
{
    internal static void MapRegistrationManagement(this RouteGroupBuilder app)
    {
        var g = app.MapGroup("/api/admin/registrations/{slug}").RequireAuthorization().WithMetadata(new OrganizationPolicy(Permission.Edit));
        g.MapPost("/entries/search", Search).WithMetadata(new OrganizationPolicy(Permission.Edit, ReadOnly: true));
        g.MapPost("/entries/{id:int}/detail", Detail);
        var commands = g.MapGroup("").WithMetadata(new OrganizationPolicy(Permission.Edit, true));
        commands.MapPost("/entries/{id:int}/correct", Correct);
        commands.MapPost("/entries/{id:int}/decision", Decide);
        commands.MapPost("/entries/{id:int}/transfer", Transfer);
        commands.MapPost("/conversion", ConvertTeams);
        commands.MapPost("/entries/{id:int}/withdraw", Withdraw);
    }

    private static IQueryable<RegisteredTeam> Entries(LigaCupContext db, int tournament) => db.RegisteredTeams
        .Where(e => e.Registration.OrganizationId == db.OrganizationScope && e.Registration.TournamentId == tournament);

    private static Task<CommercialListing> Listing(string slug, LigaCupContext db, CancellationToken ct) => CapacityEndpoints.Listing(slug, db, ct);

    private static async Task<RegisteredTeam> Entry(LigaCupContext db, int tournament, int id, CancellationToken ct) =>
        await Entries(db, tournament).Include(e => e.Registration).ThenInclude(r => r.Entries)
            .SingleOrDefaultAsync(e => e.Id == id, ct) ?? throw new KeyNotFoundException();

    private static string Fingerprint(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static string Revision(RegisteredTeam e) => Fingerprint(new[] { EditRevision.For(e), EditRevision.For(e.Registration) });
    private static void Check(RegisteredTeam e, string revision)
    {
        if (Revision(e) != revision) throw new RequestConflictException("staleRegistration");
    }
    private static bool Allocated(RegisteredTeam e) => e.Allocation is AllocationStatus.Submitted or AllocationStatus.Accepted;
    private static bool Terminal(RegisteredTeam e) => e.Allocation is AllocationStatus.Cancelled or AllocationStatus.Declined or AllocationStatus.Expired;

    private static async Task<IResult> Search(string slug, EntrySearch search, HttpContext h, [Microsoft.AspNetCore.Mvc.FromServices] PaymentPolicy policy, LigaCupContext db, CancellationToken ct)
    {
        var (q, category, status, sort, desc, page, size, payment) = search;
        var owner = h.Items[typeof(OrganizationRole)] is OrganizationRole.Owner;
        if (!owner && !string.IsNullOrEmpty(payment)) return Results.Forbid();
        h.Response.Headers.CacheControl = "private, no-store";
        if (page is < 1 or > 1000000 || size is < 1 or > 100 || q?.Length > 200) throw new RequestValidationException("search", "invalid");
        var tid = await db.Tournaments.Where(t => t.Slug == slug && t.OrganizationId == db.OrganizationScope)
            .Select(t => (int?)t.Id).SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
        var entries = Entries(db, tid).AsNoTracking();
        if (category.HasValue) entries = entries.Where(e => e.OfferingId == category);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLowerInvariant();
            entries = entries.Where(e => e.Name.ToLower().Contains(term) || e.Registration.Club.ToLower().Contains(term)
                || e.Registration.ContactName.ToLower().Contains(term) || e.Registration.Email.ToLower().Contains(term)
                || (e.ContactName != null && e.ContactName.ToLower().Contains(term)) || (e.Email != null && e.Email.ToLower().Contains(term))
                || e.Registration.Reference.ToLower().Contains(term));
        }
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        var rows = entries.Select(e => new
        {
            e.Id,
            e.Name,
            e.Category,
            e.OfferingId,
            e.Registration.Source, e.PricingModel, e.UnitPriceMinor,
            playerCount = e.CorrectedPlayerCount ?? e.PlayerCount,
            FeeMinor = e.CorrectedPlayerCount != null && e.PricingModel == PricingModel.PerPlayer
                ? e.UnitPriceMinor * e.CorrectedPlayerCount.Value : e.FeeMinor,
            e.Currency,
            e.SportingTeamId,
            e.Registration.Reference,
            e.Registration.Club,
            e.Registration.Country,
            e.Registration.CreatedUtc,
            registrationStatus = e.Registration.Status,
            allocation = (e.Allocation == AllocationStatus.Offered || e.Allocation == AllocationStatus.CheckoutReserved)
            && e.ExpiresUtc <= now ? AllocationStatus.Expired : e.Allocation
        });
        if (status == "registered") rows = rows.Where(e => e.allocation == AllocationStatus.Submitted || e.allocation == AllocationStatus.Accepted);
        else if (status == "cancelledRegistration") rows = rows.Where(e => e.registrationStatus == RegistrationStatus.Cancelled);
        else if (!string.IsNullOrEmpty(status))
        {
            if (!Enum.TryParse<AllocationStatus>(status, out var allocation) || !Enum.IsDefined(allocation)) throw new RequestValidationException("status", "invalid");
            rows = rows.Where(e => e.allocation == allocation);
        }
        Dictionary<int, EntryPayment>? balances = null;
        if (!string.IsNullOrEmpty(payment))
        {
            var filtered = rows.Select(r => r.Id);
            balances = await EntryPayments.Read(db, policy, entries.Where(e => filtered.Contains(e.Id)), now, ct);
            var ids = balances.Where(b => b.Value.State == payment).Select(b => b.Key).ToArray();
            rows = rows.Where(r => ids.Contains(r.Id));
        }
        var count = await rows.CountAsync(ct);
        var ordered = sort switch
        {
            "name" => desc ? rows.OrderByDescending(e => e.Name) : rows.OrderBy(e => e.Name),
            "club" => desc ? rows.OrderByDescending(e => e.Club) : rows.OrderBy(e => e.Club),
            "category" => desc ? rows.OrderByDescending(e => e.Category) : rows.OrderBy(e => e.Category),
            "status" => desc ? rows.OrderByDescending(e => e.allocation) : rows.OrderBy(e => e.allocation),
            "fee" => desc ? rows.OrderByDescending(e => e.Currency).ThenByDescending(e => e.FeeMinor) : rows.OrderBy(e => e.Currency).ThenBy(e => e.FeeMinor),
            "country" => desc ? rows.OrderByDescending(e => e.Country) : rows.OrderBy(e => e.Country),
            "date" => desc ? rows.OrderByDescending(e => e.CreatedUtc) : rows.OrderBy(e => e.CreatedUtc),
            _ => throw new RequestValidationException("sort", "invalid")
        };
        var items = await ordered.ThenBy(e => e.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var waiting = items.Where(e => e.allocation == AllocationStatus.Waiting).Select(e => e.Id).ToHashSet();
        var categories = items.Where(e => waiting.Contains(e.Id)).Select(e => e.OfferingId).Distinct().ToArray();
        var positions = new Dictionary<int, int>();
        if (waiting.Count > 0)
        {
            var queue = await Entries(db, tid).Where(e => categories.Contains(e.OfferingId) && e.Allocation == AllocationStatus.Waiting)
                .QueueOrder().Select(e => new { e.Id, e.OfferingId }).ToArrayAsync(ct);
            foreach (var group in queue.GroupBy(e => e.OfferingId))
                foreach (var (index, entry) in group.Index())
                    if (waiting.Contains(entry.Id)) positions[entry.Id] = index + 1;
        }
        Dictionary<int, EntryPayment>? payments = null;
        if (owner)
        {
            var pageIds = items.Select(r => r.Id).ToArray();
            balances ??= await EntryPayments.Read(db, policy, entries.Where(e => pageIds.Contains(e.Id)), now, ct);
            payments = balances.Where(p => pageIds.Contains(p.Key)).ToDictionary();
        }
        return Results.Ok(new { count, page, size, rows = items, positions, payments });
    }

    private static async Task<IResult> Detail(string slug, int id, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        await CategoryCapacity.Reconcile(db, l, db.CapacityClock.GetUtcNow().UtcDateTime, ct);
        var e = await Entry(db, l.TournamentId, id, ct);
        var r = e.Registration;
        var queue = e.Allocation == AllocationStatus.Waiting ? await Entries(db, l.TournamentId)
            .Where(x => x.OfferingId == e.OfferingId && x.Allocation == AllocationStatus.Waiting).QueueOrder().Select(x => x.Id).ToArrayAsync(ct) : [];
        var history = await db.Set<AllocationChange>().Where(h => h.RegisteredTeamId == id).OrderByDescending(h => h.Id)
            .Select(h => new { h.Action, h.Status, h.AtUtc, h.Detail, h.ActorId }).ToArrayAsync(ct);
        return Results.Ok(new
        {
            e.Id,
            e.Name,
            e.Category,
            e.OfferingId,
            e.Registration.Source, e.PricingModel, e.UnitPriceMinor,
            playerCount = e.CorrectedPlayerCount ?? e.PlayerCount,
            FeeMinor = e.CorrectedPlayerCount != null && e.PricingModel == PricingModel.PerPlayer
                ? e.UnitPriceMinor * e.CorrectedPlayerCount.Value : e.FeeMinor,
            e.Currency,
            e.Allocation,
            e.SportingTeamId,
            e.ReservedUtc,
            e.ExpiresUtc,
            r.Reference,
            r.Club,
            r.Country,
            r.ClubIdentifier,
            r.CreatedUtc,
            r.Notes,
            originalFeeMinor = e.FeeMinor, originalPlayerCount = e.PlayerCount,
            totals = r.Entries.Where(Allocated).GroupBy(t => t.Currency).Select(g => new FeeTotal(g.Key, g.Sum(t => (long)t.CurrentFeeMinor))),
            originalTotals = r.Entries.Where(t => !t.InitiallyWaiting).GroupBy(t => t.Currency).Select(g => new FeeTotal(g.Key, g.Sum(t => (long)t.FeeMinor))),
            revision = Revision(e),
            contact = new RegistrationContact(r.ContactName, r.Email, r.Phone),
            teamContact = e.ContactName == null ? null : new RegistrationContact(e.ContactName, e.Email!, e.Phone!),
            position = Array.IndexOf(queue, id) + 1,
            history,
            sporting = await Sporting(db, e, ct),
            siblings = r.Entries.OrderBy(t => t.Id).Select(t => new { t.Id, t.Name, t.Category, t.Allocation })
        });
    }

    private static async Task<IResult> Correct(string slug, int id, EntryCorrection input, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var e = await Entry(db, l.TournamentId, id, ct);
        Check(e, input.Revision);
        var r = e.Registration;
        var contact = RegistrationEndpoints.Contact(input.Contact);
        var adult = input.TeamContact == null ? null : RegistrationEndpoints.Contact(input.TeamContact);
        var club = RegistrationEndpoints.Text(input.Club, "club", 120)!;
        var country = input.Country == r.Country ? r.Country : RegistrationEndpoints.Country(input.Country);
        var identifier = RegistrationEndpoints.Text(input.ClubIdentifier, "clubIdentifier", 80, false);
        var notes = RegistrationEndpoints.Text(input.Notes, "notes", 1000, false);
        var name = RegistrationEndpoints.Text(input.Name, "teamName", 120)!;
        var shared = new List<string>();
        if ((r.Club, r.Country, r.ClubIdentifier) != (club, country, identifier)) shared.Add("club");
        if ((r.ContactName, r.Email, r.Phone) != (contact.Name, contact.Email, contact.Phone)) shared.Add("contact");
        if (r.Notes != notes) shared.Add("notes");
        (r.Club, r.Country, r.ClubIdentifier, r.Notes) = (club, country, identifier, notes);
        (r.ContactName, r.Email, r.Phone) = (contact.Name, contact.Email, contact.Phone);
        var local = new List<string>(shared);
        if (input.PlayerCount is int players && players != e.CurrentPlayers)
        {
            if (Terminal(e) || e.Allocation == AllocationStatus.CheckoutReserved && e.ExpiresUtc <= db.CapacityClock.GetUtcNow().UtcDateTime)
                throw new RequestConflictException("ineligible");
            var category = l.Offerings.SingleOrDefault(o => o.Id == e.OfferingId) ?? throw new RequestConflictException("ineligible");
            var amount = ParticipationPricing.Total(e.PricingModel, e.UnitPriceMinor, players, category.MaxPlayers(l));
            if (e.SportingTeamId is int teamId)
            {
                var team = await db.Teams.SingleAsync(t => t.Id == teamId && t.TournamentId == category.CompetitionId, ct);
                RequestValidation.Require(await db.Players.CountAsync(p => p.TeamId == teamId, ct) <= players, "playerCount", "roster");
                team.SquadSize = players;
            }
            local.Add($"players {e.CurrentPlayers} → {players}, {e.Currency} (minor) {e.CurrentFeeMinor} → {amount}");
            e.CorrectedPlayerCount = players;
        }
        if (e.Name != name) { e.OriginalName ??= e.Name; e.Name = name; local.Add("teamName"); }
        if ((e.ContactName, e.Email, e.Phone) != (adult?.Name, adult?.Email, adult?.Phone)) local.Add("teamContact");
        (e.ContactName, e.Email, e.Phone) = (adult?.Name, adult?.Email, adult?.Phone);
        foreach (var team in r.Entries)
        {
            var fields = team.Id == id ? local : shared;
            if (fields.Count > 0) CategoryCapacity.Record(team, db.CapacityClock.GetUtcNow().UtcDateTime, "correct", db.ActorId, string.Join(", ", fields));
        }
        await db.SaveChangesAsync(ct);
        await PaymentLedger.RegistrationChanged(db, r.Id, db.CapacityClock.GetUtcNow().UtcDateTime, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Decide(string slug, int id, EntryDecision input, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        await CategoryCapacity.Reconcile(db, l, now, ct);
        var e = await Entry(db, l.TournamentId, id, ct);
        Check(e, input.Revision);
        var reason = RegistrationEndpoints.Text(input.Reason, "reason", 500, false);
        var all = input.Action is "cancelAll" or "rejectAll";
        var targets = all ? e.Registration.Entries.Where(t => !Terminal(t)).ToArray() : [e];
        if (targets.Any(t => Terminal(t))) throw new RequestConflictException("terminalEntry");
        if (targets.Any(t => t.SportingTeamId.HasValue) && input.Action != "confirm") throw new RequestConflictException("withdrawFirst");
        var state = input.Action switch
        {
            "confirm" when e.Allocation == AllocationStatus.Submitted => AllocationStatus.Accepted,
            "cancel" or "cancelAll" => AllocationStatus.Cancelled,
            "reject" or "rejectAll" => AllocationStatus.Declined,
            _ => throw new RequestConflictException("ineligible")
        };
        foreach (var t in targets) CategoryCapacity.Transition(t, state, now, input.Action, db.ActorId, reason);
        if (e.Registration.Entries.All(Terminal))
            e.Registration.Status = e.Registration.Entries.Any(t => t.Allocation == AllocationStatus.Cancelled) ? RegistrationStatus.Cancelled : RegistrationStatus.Declined;
        await db.SaveChangesAsync(ct);
        await PaymentLedger.RegistrationChanged(db, e.RegistrationId, now, ct);
        await CategoryCapacity.Reconcile(db, l, now, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Transfer(string slug, int id, TransferRequest input, LigaCupContext db, CancellationToken ct)
    {
        var l = await Listing(slug, db, ct);
        var e = await Entry(db, l.TournamentId, id, ct);
        Check(e, input.Revision);
        if (Terminal(e) || e.Allocation == AllocationStatus.CheckoutReserved || input.Destination == e.OfferingId)
            throw new RequestConflictException("ineligible");
        var dest = l.Offerings.SingleOrDefault(o => o.Id == input.Destination) ?? throw new KeyNotFoundException();
        var now = db.CapacityClock.GetUtcNow().UtcDateTime;
        await CategoryCapacity.Reconcile(db, l, now, ct);
        Check(e, input.Revision);
        var c = (await CategoryCapacity.Read(db, [dest.Id], now, ct)).GetValueOrDefault(dest.Id);
        var (availability, canWait) = c.Next(dest, l, now, manual: true);
        var result = canWait ? AllocationStatus.Waiting : e.Allocation == AllocationStatus.Accepted ? AllocationStatus.Accepted : AllocationStatus.Submitted;
        var unit = dest.InheritFee ? l.DefaultFeeMinor : dest.FeeMinor;
        var needsCount = dest.MaxPlayers(l) is int max && (e.CurrentPlayers == null || e.CurrentPlayers > max)
            || dest.Pricing(l) == PricingModel.PerPlayer && e.CurrentPlayers == null;
        var fee = needsCount ? (int?)null : ParticipationPricing.Total(dest.Pricing(l), unit, e.CurrentPlayers, dest.MaxPlayers(l));
        var currency = dest.InheritFee ? l.DefaultCurrency ?? "DKK" : dest.Currency;
        var blocked = needsCount ? "squadLimit" : e.SportingTeamId.HasValue ? "withdrawFirst" : e.Allocation == AllocationStatus.Offered ? "activeOffer" : availability != RegistrationAvailability.Open && !canWait ? availability.ToString() : null;
        var targetKey = e.ManagedTeamId.HasValue ? $"{e.ManagedTeamId}/{dest.Id}" : null;
        if (targetKey != null && await db.RegisteredTeams.AnyAsync(t => t.ActiveTeamCategory == targetKey, ct))
            blocked = "ineligible";
        var preview = new
        {
            from = e.Category,
            to = dest.Name,
            dest.Id,
            availability,
            remaining = c.Remaining(dest.Limit(l)),
            result,
            feeMinor = fee,
            currency,
            originalFeeMinor = e.CurrentFeeMinor,
            originalCurrency = e.Currency,
            e.SportingTeamId,
            blocked
        };
        var token = Fingerprint(new { input.Revision, preview });
        if (input.Preview == null) return Results.Ok(new { preview, token });
        if (blocked != null || input.Preview != token || (canWait && !input.AcceptWaiting))
            throw new RequestConflictException(blocked ?? "transferChanged");
        var from = e.Category;
        e.OriginalCategory ??= from;
        e.ActiveTeamCategory = targetKey;
        e.OfferingId = dest.Id; e.Category = dest.Name;
        e.QueueTicket = canWait ? await CategoryCapacity.NextTicket(db, ct) : null;
        CategoryCapacity.Transition(e, result, now, "transfer", db.ActorId, $"{from} → {dest.Name}");
        await db.SaveChangesAsync(ct);
        await PaymentLedger.RegistrationChanged(db, e.RegistrationId, now, ct);
        await CategoryCapacity.Reconcile(db, l, now, ct);
        return Results.NoContent();
    }
}
