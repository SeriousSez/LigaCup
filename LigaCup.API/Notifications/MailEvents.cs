using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.API.Endpoints;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LigaCup.API;

internal sealed record RouteChoice(int ContactId, bool Registrations, bool Payments, bool Exceptions, bool Enquiries = false);
internal sealed record BoundRoute(RouteChoice Choice, string AddressDigest);

internal static class MailRoutes
{
    internal static string Address(string email) => PaymentLedger.Digest(email.Trim().ToLowerInvariant());

    internal static IQueryable<OrganizationContact> Eligible(LigaCupContext db, int org) =>
        db.Contacts.AsNoTracking().Where(c => c.OrganizationId == org && c.Active && c.Verified &&
            (c.Purpose == ContactPurpose.Operational || c.Purpose == ContactPurpose.Payment || c.Purpose == ContactPurpose.Registration));

    internal static bool Allows(OrganizationContact c, RouteChoice r) =>
        (!r.Enquiries || c.Purpose == ContactPurpose.Operational) &&
        (!r.Registrations || c.Purpose != ContactPurpose.Payment) &&
        (!(r.Payments || r.Exceptions) || c.Purpose != ContactPurpose.Registration);

    internal static async Task<List<(OrganizationContact Contact, string Language)>> Resolve(
        LigaCupContext db, int org, int tournament, MailKind kind, CancellationToken ct)
    {
        if (kind is not (MailKind.Registration or MailKind.Cancelled or MailKind.OfferAccepted or
            MailKind.Payment or MailKind.Refund or MailKind.Review or MailKind.ClubEnquiry)) return [];
        if (kind == MailKind.ClubEnquiry && tournament != 0) return [];
        var rule = await db.Set<MailPreference>().AsNoTracking().Where(p => p.OrganizationId == org && !p.Inherit &&
            (p.TournamentId == tournament || p.TournamentId == 0)).OrderByDescending(p => p.TournamentId).FirstOrDefaultAsync(ct);
        if (rule == null) return [];
        var routes = JsonSerializer.Deserialize<BoundRoute[]>(rule.Routes)!.Where(r => kind switch
        {
            MailKind.Refund or MailKind.Payment => r.Choice.Payments,
            MailKind.Review => r.Choice.Exceptions,
            MailKind.ClubEnquiry => r.Choice.Enquiries,
            _ => r.Choice.Registrations
        }).ToArray();
        if (routes.Length == 0) return [];
        var ids = routes.Select(r => r.Choice.ContactId).ToArray();
        var contacts = await Eligible(db, org).Where(c => ids.Contains(c.Id)).OrderBy(c => c.Id).ToListAsync(ct);
        return contacts.Where(c => routes.Any(r => r.Choice.ContactId == c.Id && Allows(c, r.Choice) &&
            r.AddressDigest == Address(c.Email))).DistinctBy(c => Address(c.Email)).Select(c => (c, rule.Language)).ToList();
    }
}

// Allocation changes run through both payment and capacity services, including expiry triggered by a read.
// Observe the actual state transition under the same writer as the allocation history.
internal sealed class MailEvents(IHttpContextAccessor accessor, AccountLaunch accounts, RegistrationLaunch registrations,
    MailProofs proofs, StagingMailPolicy policy) : SaveChangesInterceptor
{
    private Notification Create(LigaCupContext db, MailKind kind, string to, string? language, string businessKey)
    {
        var now = db.Now();
        var n = new Notification
        {
            Kind = kind, Recipient = to, Language = language == "en" ? "en" : "da",
            CreatedUtc = now, NextUtc = now, ExpiresUtc = now.AddDays(2),
            ClientTag = policy.Client(accessor.HttpContext),
            EventKey = PaymentLedger.Digest(new { kind, businessKey })
        };
        db.Add(n);
        return n;
    }

    internal Notification Helper(LigaCupContext db, MatchDuty duty, string token, int organization)
    {
        var n = Create(db, MailKind.HelperInvitation, duty.Email, duty.Language, duty.Digest!);
        n.OrganizationId = organization;
        n.TournamentId = duty.TournamentId;
        n.ExpiresUtc = duty.ExpiresUtc;
        n.ProofDigest = duty.Digest;
        if (accounts.Staging)
        {
            n.ClientTag = StagingCapture.InvitationTag(accessor.HttpContext!, n);
            ScheduleCapture(n, db.Now());
        }
        proofs.Protect(n, token);
        return n;
    }

    private static void ScheduleCapture(Notification n, DateTime now)
    {
        n.State = MailState.Scheduled;
        n.NextUtc = new[] { n.ExpiresUtc ?? throw new InvalidOperationException("Missing proof expiry."), now.AddMinutes(10) }.Min();
        n.ExpiresUtc = n.NextUtc;
    }

    internal async Task Enquiry(LigaCupContext db, ClubEnquiry enquiry, CancellationToken ct)
    {
        void Add(MailKind kind, string to, string language, int? contact)
        {
            var n = Create(db, kind, to, language, $"{enquiry.Reference}/{contact}");
            n.OrganizationId = enquiry.OrganizationId;
            n.EnquiryReference = enquiry.Reference;
            n.ContactId = contact;
        }
        foreach (var (c, language) in await MailRoutes.Resolve(db, enquiry.OrganizationId, 0, MailKind.ClubEnquiry, ct))
            Add(MailKind.ClubEnquiry, c.Email, language, c.Id);
        // No visitor subscription or external sends. Only reserved addresses can exercise the local template.
        if (accounts.Local && AccountAddress.Synthetic(enquiry.Email))
            Add(MailKind.EnquiryAcknowledgement, enquiry.Email, enquiry.Language, null);
    }

    internal static async Task CancelProofs(LigaCupContext db, IQueryable<Notification> query, CancellationToken ct)
    {
        // A submission already on the wire must keep its lease and record the real outcome.
        // Scrub its retry material so a later temporary error cannot revive this link.
        await query.Where(n => n.Submitting && n.SealedProof != null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.SealedProof, (string?)null), ct);
        await query.Where(n => n.ProofDigest != null && !n.Submitting && n.SealedProof != null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.State, MailState.Cancelled)
                .SetProperty(n => n.SealedProof, (string?)null).SetProperty(n => n.Lease, (string?)null)
                .SetProperty(n => n.LeaseUntilUtc, (DateTime?)null), ct);
    }

    internal async Task<Notification> Account(LigaCupContext db, AccountToken grant, string token, string language,
        string? source, HttpContext h, CancellationToken ct)
    {
        var kind = Enum.Parse<MailKind>(grant.Purpose.ToString());
        await CancelProofs(db, db.Set<Notification>().Where(n => n.UserId == grant.UserId && n.Kind == kind), ct);
        var n = Create(db, kind, grant.Address, language, grant.Digest);
        n.UserId = grant.UserId;
        n.ExpiresUtc = grant.ExpiresUtc;
        n.ProofDigest = grant.Digest;
        if (accounts.Staging)
        {
            if (h.Items[StagingAccess.SessionClaim] is not string session || h.Request.Headers.Origin != StagingAccess.WebOrigin)
                throw new UnauthorizedAccessException();
            if (AccountAddress.External(n.Recipient) && !StagingMailPolicy.AllowsProof(h, source, n.Recipient, grant.Purpose, grant.UserId))
                throw new UnauthorizedAccessException();
            if (AccountAddress.Synthetic(n.Recipient))
            {
                n.ClientTag = PaymentLedger.Digest(new { session, n.Id });
                ScheduleCapture(n, db.Now());
            }
        }
        proofs.Protect(n, token);
        return n;
    }

    internal async Task<Notification> Guest(LigaCupContext db, TeamRegistration r, CheckoutRecovery grant, string token,
        string? language, CancellationToken ct)
    {
        await CancelProofs(db, db.Set<Notification>().Where(n => n.Kind == MailKind.GuestRecovery && n.RegistrationId == r.Id), ct);
        var n = Create(db, MailKind.GuestRecovery, r.Email, language, grant.LinkDigest!);
        Scope(n, r);
        n.ExpiresUtc = grant.LinkExpiresUtc;
        n.ProofDigest = grant.LinkDigest;
        proofs.Protect(n, token);
        return n;
    }

    private static void Scope(Notification n, TeamRegistration r)
    {
        n.RegistrationId = r.Id;
        n.OrganizationId = r.OrganizationId;
        n.TournamentId = r.TournamentId;
    }

    internal async Task<Notification?> Registration(LigaCupContext db, TeamRegistration r, MailKind kind, string key,
        CancellationToken ct, int? entry = null, string? receipt = null)
    {
        if (!registrations.Enabled) return null;
        Notification Add(string to, string? lang, int? contact)
        {
            var n = Create(db, kind, to, lang, $"{r.OrganizationId}/{r.Id}/{key}/{contact}");
            Scope(n, r);
            n.EntryId = entry;
            n.Receipt = receipt;
            n.ContactId = contact;
            return n;
        }
        foreach (var (c, language) in await MailRoutes.Resolve(db, r.OrganizationId, r.TournamentId, kind, ct))
            Add(c.Email, language, c.Id);
        return Add(r.Email, r.Language, null);
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,
        InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (data.Context is not LigaCupContext db || db.Database.CurrentTransaction == null)
            return result;
        foreach (var user in db.ChangeTracker.Entries<User>().Where(x => x.State == EntityState.Modified).ToList())
        {
            var u = user.Entity;
            var password = user.Property(x => x.PasswordHash);
            var email = user.Property(x => x.Email);
            if (u.ClosedUtc != null || user.Property(x => x.VerifiedUtc).OriginalValue == null || email.OriginalValue == null ||
                (password.OriginalValue == password.CurrentValue && email.OriginalValue == email.CurrentValue)) continue;
            var language = await db.Set<Notification>().Where(n => n.UserId == u.Id)
                .OrderByDescending(n => n.CreatedUtc).Select(n => n.Language).FirstOrDefaultAsync(ct);
            void Alert(MailKind kind, string address) =>
                Create(db, kind, address, language, Guid.NewGuid().ToString("N")).UserId = u.Id;
            if (password.OriginalValue != password.CurrentValue) Alert(MailKind.PasswordChanged, email.OriginalValue);
            if (email.OriginalValue != email.CurrentValue)
            {
                Alert(MailKind.PreviousAddress, email.OriginalValue);
                if (u.VerifiedUtc != null && u.Email != null) Alert(MailKind.AddressChanged, u.Email);
            }
        }

        if (!registrations.Enabled) return result;
        foreach (var row in db.ChangeTracker.Entries<RegisteredTeam>().Where(x => x.State == EntityState.Modified).ToList())
        {
            var team = row.Entity;
            var prior = row.Property(e => e.Allocation).OriginalValue;
            if (prior == AllocationStatus.Offered && (prior != team.Allocation || row.Property(e => e.OfferKeyHash).IsModified))
                await CancelProofs(db, db.Set<Notification>().Where(n => n.EntryId == team.Id && n.Kind == MailKind.Offer), ct);
            if (team.Allocation == prior) continue;
            var action = team.History.LastOrDefault()?.Action;
            MailKind? kind = team.Allocation switch
            {
                AllocationStatus.Offered when registrations.OffersEnabled => MailKind.Offer,
                AllocationStatus.Waiting => MailKind.Waiting,
                AllocationStatus.Accepted => prior == AllocationStatus.Offered ? MailKind.OfferAccepted : MailKind.Confirmed,
                AllocationStatus.Expired => prior == AllocationStatus.Offered ? MailKind.OfferExpired : MailKind.CheckoutExpired,
                AllocationStatus.Declined => prior == AllocationStatus.Offered && action == null ? MailKind.OfferDeclined : MailKind.Rejected,
                AllocationStatus.Cancelled => MailKind.Cancelled,
                _ => null
            };
            if (kind == null) continue;
            var serial = await db.Set<AllocationChange>().CountAsync(a => a.RegisteredTeamId == team.Id, ct);
            var n = await Registration(db, team.Registration, kind.Value, $"team/{team.Id}/{serial}", ct, team.Id);
            if (n != null && kind == MailKind.Offer)
            {
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                row.Property(e => e.OfferKeyHash).CurrentValue = n.ProofDigest = CapacityEndpoints.Digest(token);
                n.ExpiresUtc = team.ExpiresUtc;
                proofs.Protect(n, token);
            }
        }
        return result;
    }
}
