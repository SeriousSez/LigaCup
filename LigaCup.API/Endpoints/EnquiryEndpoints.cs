using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

internal sealed record PublicWebsite(int OrganizationId);

internal delegate string NewEnquiryReference();

internal static class EnquiryEndpoints
{
    private const int MaxBytes = 24 * 1024;

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    private sealed record Input(Guid RequestId, string Type, string? Club, string Name, string Email,
        string? Phone, string? Area, DateOnly? PreferredDate, int? Teams, string? Ages, string? Format,
        string? Message, string? Language, string? Website);

    private sealed record Search(string? Query, EnquiryStatus? Status, int Page);
    private sealed record Change(EnquiryStatus Status, int Version);

    internal static void MapEnquiries(this WebApplication app)
    {
        if (app.Environment.IsProduction()) return;
        app.MapPost("/api/contact/enquiries", Submit)
            .RequireRateLimiting("enquiries").WithMetadata(new RequestSizeLimitAttribute(MaxBytes));

        var owner = app.MapGroup("/api/admin/organization/enquiries").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Settings), new RequestSizeLimitAttribute(2048));
        // Keep private names and addresses out of URL and access logs.
        owner.MapPost("/search", List).WithMetadata(new OrganizationPolicy(Permission.Settings, ReadOnly: true));
        owner.MapGet("/{reference}", async (string reference, LigaCupContext db, CancellationToken ct) =>
        {
            var e = await Owned(db).AsNoTracking().SingleOrDefaultAsync(e => e.Reference == reference, ct);
            return e == null ? Results.NotFound() : Results.Ok(new
            {
                e.Reference, e.Club, e.Name, e.Email, e.Phone, e.Area, e.Type, e.PreferredDate, e.Teams,
                e.Ages, e.Format, e.Message, e.Language, e.CreatedUtc, e.Status, e.Version, e.UpdatedUtc
            });
        });
        owner.MapPost("/{reference}/status", async (string reference, Change change, LigaCupContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(change.Status)) return Results.BadRequest();
            var e = await Owned(db).SingleOrDefaultAsync(e => e.Reference == reference, ct);
            if (e == null) return Results.NotFound();
            if (e.Version != change.Version) return Results.Conflict();
            if (e.Status != change.Status)
            {
                e.Status = change.Status;
                e.Version++;
                e.UpdatedById = db.ActorId;
                e.UpdatedUtc = db.Now();
                await db.SaveChangesAsync(ct);
            }
            return Results.Ok(new { e.Status, e.Version, e.UpdatedUtc });
        });
    }

    private static IQueryable<ClubEnquiry> Owned(LigaCupContext db) =>
        db.Enquiries.Where(e => e.OrganizationId == db.OrganizationScope);

    private static async Task<IResult> List(Search search, LigaCupContext db, CancellationToken ct)
    {
        const int size = 25;
        if (search.Page is < 0 or > 100000 || search.Query?.Length > 200 ||
            search.Status is { } status && !Enum.IsDefined(status)) return Results.BadRequest();
        var rows = Owned(db).AsNoTracking();
        if (search.Status != null) rows = rows.Where(e => e.Status == search.Status);
        if (!string.IsNullOrWhiteSpace(search.Query))
        {
            var term = search.Query.Trim().ToLowerInvariant();
            rows = rows.Where(e => e.Reference.ToLower().Contains(term) || (e.Club != null && e.Club.ToLower().Contains(term)) ||
                e.Name.ToLower().Contains(term) || e.Email.ToLower().Contains(term));
        }
        var results = await rows.OrderByDescending(e => e.CreatedUtc).ThenBy(e => e.Reference)
            .Skip(search.Page * size).Take(size + 1).Select(e => new
            {
                e.Reference, e.Club, e.Name, e.Type, e.CreatedUtc, e.Status, e.PreferredDate, e.Teams, e.Area
            }).ToListAsync(ct);
        return Results.Ok(new { items = results.Take(size), more = results.Count > size });
    }

    private static bool Invalid(string? s, int max, bool multiline = false) => s != null &&
        (s.Length > max || s.Any(c => (char.IsControl(c) && !(multiline && c is '\r' or '\n' or '\t')) ||
            char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator));

    private static string? Optional(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static IEnumerable<string> Errors(Input p)
    {
        if (p.RequestId == Guid.Empty || !string.IsNullOrEmpty(p.Website)) yield return "form";
        if (p.Type is not ("Tournament" or "General" or "Other")) yield return "type";
        if ((p.Type == "Tournament" && string.IsNullOrWhiteSpace(p.Club)) || Invalid(p.Club, 120)) yield return "club";
        if (string.IsNullOrWhiteSpace(p.Name) || Invalid(p.Name, 120)) yield return "name";
        if (Invalid(p.Email, 200) || !AccountAddress.Valid(p.Email?.Trim())) yield return "email";
        if (Invalid(p.Phone, 32) || Optional(p.Phone) is { } phone &&
            (phone.Any(c => !char.IsAsciiDigit(c) && !"+() .-".Contains(c)) || !phone.Any(char.IsAsciiDigit))) yield return "phone";
        if (Invalid(p.Area, 100)) yield return "area";
        if ((p.Type != "Tournament" && string.IsNullOrWhiteSpace(p.Message)) || Invalid(p.Message, 3000, true)) yield return "message";
        if (p.Type != "Tournament" && (p.PreferredDate != null || p.Teams != null || p.Ages != null || p.Format != null))
            yield return "type";
        if (p.PreferredDate?.Year < 1000) yield return "preferredDate";
        if (p.Teams is < 1 or > 9999) yield return "teams";
        if (Invalid(p.Ages, 160)) yield return "ages";
        if (p.Format is not (null or "Indoor" or "Outdoor")) yield return "format";
    }

    private static async Task<IResult> Submit(HttpContext http, PublicWebsite site, LigaCupContext db,
        IHostEnvironment host, MailEvents mail, [FromServices] NewEnquiryReference nextReference, CancellationToken ct)
    {
        var request = http.Request;
        if (host.IsStaging() && request.Headers.Origin != StagingAccess.WebOrigin) return Results.StatusCode(403);
        if (!request.HasJsonContentType() || request.Query.Count != 0 || request.Headers.ContainsKey("X-Organization-Id"))
            return Results.BadRequest();
        if (request.ContentLength > MaxBytes) return Results.StatusCode(413);
        // Enforce the same byte ceiling for chunked input and hosts without a request-size feature.
        var body = new byte[MaxBytes + 1];
        Input? p;
        try
        {
            var length = await request.Body.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, ct);
            if (length > MaxBytes) return Results.StatusCode(413);
            p = JsonSerializer.Deserialize<Input>(body.AsSpan(0, length), JsonSerializerOptions.Web);
        }
        catch (JsonException) { return Results.BadRequest(); }
        catch (BadHttpRequestException ex) { return Results.StatusCode(ex.StatusCode); }
        if (p == null) return Results.BadRequest();
        var fields = Errors(p).ToArray();
        if (fields.Length != 0) return Results.BadRequest(new { fields });

        var org = site.OrganizationId;
        var key = PaymentLedger.Digest(p.RequestId);
        var digest = PaymentLedger.Digest(new
        {
            p.Type, club = Optional(p.Club), name = p.Name.Trim(), email = p.Email.Trim().ToLowerInvariant(),
            phone = Optional(p.Phone), area = Optional(p.Area), p.PreferredDate, p.Teams, ages = Optional(p.Ages),
            p.Format, message = Optional(p.Message)
        });
        await using var tx = await db.BeginWriteAsync(ct);
        if (!await db.Organizations.AnyAsync(o => o.Id == org && o.IsActive, ct)) return Results.StatusCode(503);
        var rows = db.Enquiries.Where(e => e.OrganizationId == org);
        var existing = await rows.SingleOrDefaultAsync(e => e.RequestDigest == key, ct);
        if (existing != null)
            return existing.ContentDigest == digest ? Results.Ok(new { existing.Reference }) : Results.Conflict();
        var now = db.Now();
        var recent = now.AddMinutes(-10);
        if (await rows.AnyAsync(e => e.ContentDigest == digest && e.CreatedUtc > recent, ct)) return Results.Conflict();
        var hour = now.AddHours(-1);
        if (await rows.CountAsync(e => e.CreatedUtc > hour, ct) >= 60) return Results.StatusCode(429);

        // The global writer lock serializes allocation across organizations. The PK is the final guard.
        string? reference = null;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var candidate = nextReference();
            if (await db.Enquiries.AnyAsync(e => e.Reference == candidate, ct)) continue;
            reference = candidate;
            break;
        }
        if (reference == null) return Results.StatusCode(503);
        var enquiry = new ClubEnquiry
        {
            Reference = reference,
            OrganizationId = org, RequestDigest = key, ContentDigest = digest,
            Type = p.Type, Club = Optional(p.Club), Name = p.Name.Trim(), Email = p.Email.Trim(),
            Phone = Optional(p.Phone), Area = Optional(p.Area), Message = Optional(p.Message),
            PreferredDate = p.PreferredDate, Teams = p.Teams, Ages = Optional(p.Ages), Format = p.Format,
            Language = p.Language == "en" ? "en" : "da", CreatedUtc = now
        };
        db.Enquiries.Add(enquiry);
        await mail.Enquiry(db, enquiry, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return Results.Ok(new { enquiry.Reference });
    }
}
