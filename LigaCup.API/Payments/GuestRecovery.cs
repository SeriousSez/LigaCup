using System.Security.Cryptography;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

// Never use staging's same-browser synthetic account pickup as proof of email ownership.
internal static class GuestRecovery
{
    internal sealed record Request(string? Reference, string? Email, string? Language)
    {
        public override string ToString() => "Guest recovery request";
    }
    internal sealed record Proof(string? Reference, string? Token)
    {
        public override string ToString() => "Guest recovery proof";
    }

    private static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal static string Contact(TeamRegistration r) =>
        PaymentLedger.Digest(new { purpose = "checkout/contact/v1", r.Id, email = r.Email.Trim().ToLowerInvariant() });
    private static string Link(RegistrationFinance f, string token) =>
        PaymentLedger.Digest(new { purpose = "checkout/recovery/v1", f.Realm, f.RegistrationId, token });

    private static IQueryable<RegistrationFinance> Guest(LigaCupContext db, PaymentPolicy policy, string? reference) =>
        db.Set<RegistrationFinance>().Include(f => f.Registration).Where(f => f.Realm == policy.Realm &&
            f.GuestDigest != null && f.Registration.Reference == reference && f.Registration.Source == RegistrationSource.Online &&
            !f.Registration.Entries.Any(e => e.SubmittedById != null) &&
            db.Organizations.Any(o => o.Id == f.Registration.OrganizationId && o.IsActive) &&
            db.Tournaments.Any(t => t.Id == f.Registration.TournamentId && t.OrganizationId == f.Registration.OrganizationId));

    internal static void Map(RouteGroupBuilder group)
    {
        var endpoints = group.MapGroup("/api/payments/recovery").RequireRateLimiting("guest-recovery");
        endpoints.MapPost("/request", Issue);
        endpoints.MapPost("/exchange", Exchange);
    }

    private static async Task<IResult> Issue(Request input, HttpContext h, LigaCupContext db,
        PaymentPolicy policy, AccountLaunch accounts, IAccountMail mail, CancellationToken ct)
    {
        if (!policy.Local || !accounts.Local || !accounts.Allows(h)) return Results.NotFound();
        h.Response.Headers.CacheControl = "private, no-store";
        if (input.Reference is not { Length: <= 32 } || input.Email is not { Length: > 0 and <= 200 }) return Results.Accepted();
        await using var tx = await db.BeginWriteAsync(ct);
        var f = await Guest(db, policy, input.Reference.Trim().ToUpperInvariant()).SingleOrDefaultAsync(ct);
        if (f == null || !string.Equals(input.Email.Trim(), f.Registration.Email, StringComparison.OrdinalIgnoreCase))
            return Results.Accepted();
        var r = f.Registration;
        var grant = await db.Set<CheckoutRecovery>().FindAsync([r.Id], ct);
        if (grant == null)
        {
            // Earlier enrollments have no immutable address binding. Exclude edited contacts.
            if (await db.RegisteredTeams.AnyAsync(e => e.RegistrationId == r.Id &&
                e.History.Any(a => a.Action == "correct" && a.Detail != null && a.Detail.Contains("contact")), ct))
                return Results.Accepted();
            grant = new CheckoutRecovery { RegistrationId = r.Id, ContactDigest = Contact(r) };
            db.Add(grant);
        }
        var now = db.Now();
        if (grant.ContactDigest != Contact(r) || grant.LinkExpiresUtc > now.AddMinutes(13)) return Results.Accepted();
        var token = Token();
        grant.LinkExpiresUtc = now.AddMinutes(15);
        grant.LinkDigest = Link(f, token);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);

        var url = $"{accounts.Origin}/checkout/recover#{r.Reference}.{token}";
        var english = input.Language == "en";
        mail.Enqueue(new AccountMessage(r.Email, english ? "View your LIGA CUP registration" : "Se din tilmelding til LIGA CUP",
            (english ? "Open your payment summary within 15 minutes. This link works once. Ignore this email if you did not request it."
                     : "Åbn din betalingsoversigt inden for 15 minutter. Linket virker én gang. Se bort fra mailen, hvis du ikke har bedt om den.")
            + "\n\n" + url, url, null));
        return Results.Accepted();
    }

    private static async Task<IResult> Exchange(Proof input, HttpContext h, LigaCupContext db, PaymentPolicy policy,
        AccountLaunch accounts, CancellationToken ct)
    {
        if (!policy.Local || !accounts.Local || !accounts.Allows(h)) return Results.NotFound();
        h.Response.Headers.CacheControl = "private, no-store";
        if (input.Reference is not { Length: <= 32 } || input.Token is not { Length: 64 }) return Results.BadRequest();
        await using var tx = await db.BeginWriteAsync(ct);
        var f = await Guest(db, policy, input.Reference).SingleOrDefaultAsync(ct);
        if (f == null) return Results.BadRequest();
        var grant = await db.Set<CheckoutRecovery>().FindAsync([f.RegistrationId], ct);
        var now = db.Now();
        if (grant?.LinkDigest == null || !(grant.LinkExpiresUtc > now) || grant.ContactDigest != Contact(f.Registration) ||
            !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(grant.LinkDigest), Convert.FromHexString(Link(f, input.Token))))
            return Results.BadRequest();
        var access = Token();
        grant.LinkDigest = null;
        grant.AccessDigest = PaymentWorkflow.HashAccess(access);
        grant.AccessExpiresUtc = now.AddMinutes(60);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return Results.Ok(new { f.Registration.Reference, access });
    }
}
