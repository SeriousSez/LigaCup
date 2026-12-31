using System.Security.Claims;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Endpoints;

public static class OrganizationEndpoints
{
    public record Settings(string Name, string? Description, string? ContactEmail, string Revision);
    public record CreateOrganization(string Name, string Slug, int OwnerUserId);
    public record NewStaff(string Username, string Password, OrganizationRole Role);
    public record MemberChange(string Username, OrganizationRole Role, bool IsActive, string? Revision);

    public static void MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        var org = app.MapGroup("/api/admin/organization").RequireAuthorization();
        org.MapGet("/context", async (ClaimsPrincipal principal, OrganizerPolicy policy, LigaCupContext db, CancellationToken ct) =>
        {
            var id = int.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var rows = await db.OrganizationMemberships.AsNoTracking()
                .Where(m => m.UserId == id && m.IsActive && m.User.IsActive && m.Organization.IsActive)
                .OrderBy(m => m.Organization.Name).Select(m => new { m.Organization, m.Role }).ToListAsync(ct);
            return rows.Where(m => Enum.IsDefined(m.Role)).Select(m => new
            {
                m.Organization.Id, m.Organization.Name, m.Role, m.Organization.Description, m.Organization.ContactEmail,
                revision = EditRevision.For(m.Organization),
                canCreateTournament = policy.CanCreate(m.Organization.Id, m.Organization.Slug, m.Role),
                canViewWebsiteUsers = policy.CanViewUsers(m.Organization.Id, m.Organization.Slug, m.Role),
                isWebsite = policy.IsSite(m.Organization.Id, m.Organization.Slug)
            });
        }).WithMetadata(new OrganizationPolicy(Permission.Context));

        org.MapPut("/settings", async (Settings settings, LigaCupContext db, CancellationToken ct) =>
        {
            if (!ValidName(settings.Name) || settings.Description?.Length > 2000 || settings.ContactEmail?.Length > 200)
                return Results.BadRequest();
            var organization = await db.Organizations.SingleAsync(o => o.Id == db.OrganizationScope, ct);
            EditingCommands.RequireRevision(settings.Revision, EditRevision.For(organization));
            organization.Name = settings.Name.Trim();
            organization.Description = settings.Description?.Trim();
            organization.ContactEmail = settings.ContactEmail?.Trim();
            organization.UpdatedAtUtc = DateTime.UtcNow;
            return Results.NoContent();
        }).WithMetadata(new OrganizationPolicy(Permission.Settings));

        org.MapGet("/members", async (LigaCupContext db, OrganizerPolicy policy, CancellationToken ct) =>
        {
            // An owner of a historical test organization can add a known username.
            // That operation must not become a way to look up private profile fields.
            var site = policy.Website.OrganizationId;
            var members = await db.OrganizationMemberships.AsNoTracking().Where(m => m.OrganizationId == db.OrganizationScope)
                .OrderBy(m => m.User.Username)
                .Select(m => new { member = m, profile = m.OrganizationId == site && m.Organization.Slug == OrganizerPolicy.SiteSlug })
                .Select(row => new
                {
                    row.member, row.member.User.Username,
                    FirstName = row.profile ? row.member.User.FirstName : null,
                    LastName = row.profile ? row.member.User.LastName : null,
                    Email = row.profile ? row.member.User.Email : null,
                    accountActive = db.AvailableUsers.Any(u => u.Id == row.member.UserId)
                }).ToListAsync(ct);
            return members.Select(m => new { m.Username, m.FirstName, m.LastName, m.Email, m.accountActive,
                m.member.Role, m.member.IsActive, revision = EditRevision.For(m.member) });
        }).WithMetadata(new OrganizationPolicy(Permission.Members));

        org.MapPost("/staff", async (NewStaff request, HttpContext http, UserService users, LigaCupContext db, CancellationToken ct) =>
        {
            var actor = (OrganizationRole)http.Items[typeof(OrganizationRole)]!;
            if (!Enum.IsDefined(request.Role) || !actor.CanManage(request.Role)) return Results.Forbid();
            if (request.Username?.Trim().Length is not (> 0 and <= 80)) return Results.BadRequest();
            try
            {
                var user = await users.CreateAsync(new CreateUserRequest(request.Username, null, request.Password, UserRole.Viewer), ct);
                db.OrganizationMemberships.Add(new OrganizationMembership { OrganizationId = db.OrganizationScope!.Value,
                    UserId = user.Id, Role = request.Role });
                return Results.NoContent();
            }
            catch (InvalidOperationException failure) { return Results.BadRequest(new { message = failure.Message }); }
        }).WithMetadata(new OrganizationPolicy(Permission.Members));

        org.MapPut("/members", async (MemberChange change, HttpContext http, LigaCupContext db, CancellationToken ct) =>
        {
            var actor = (OrganizationRole)http.Items[typeof(OrganizationRole)]!;
            if (!actor.CanManage(change.Role) || !Enum.IsDefined(change.Role)) return Results.Forbid();
            var user = await db.AvailableUsers.SingleOrDefaultAsync(u => u.Username == change.Username, ct);
            if (user == null) return Results.NotFound();
            var member = await db.OrganizationMemberships.SingleOrDefaultAsync(m =>
                m.OrganizationId == db.OrganizationScope && m.UserId == user.Id, ct);
            if (member == null)
            {
                if (change.Revision != null) return Results.Conflict();
                member = new OrganizationMembership { UserId = user.Id, OrganizationId = db.OrganizationScope!.Value };
                db.OrganizationMemberships.Add(member);
            }
            else
            {
                if (!actor.CanManage(member.Role)) return Results.Forbid();
                EditingCommands.RequireRevision(change.Revision, EditRevision.For(member));
                if (member.Role == OrganizationRole.Owner && member.IsActive &&
                    (change.Role != OrganizationRole.Owner || !change.IsActive) &&
                    !await db.OrganizationMemberships.AnyAsync(m => m.OrganizationId == member.OrganizationId && m.UserId != user.Id
                        && m.Role == OrganizationRole.Owner && m.IsActive && db.AvailableUsers.Any(u => u.Id == m.UserId), ct))
                    return Results.Conflict(new { message = "Assign another active owner first." });
            }
            member.Role = change.Role;
            member.IsActive = change.IsActive;
            member.UpdatedAtUtc = DateTime.UtcNow;
            return Results.NoContent();
        }).WithMetadata(new OrganizationPolicy(Permission.Members));

        var platform = app.MapGroup("/api/admin/platform/organizations").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Platform));
        platform.MapGet("/", async (LigaCupContext db, CancellationToken ct) => await db.Organizations
            .OrderBy(o => o.Name).Select(o => new { o.Id, o.Name, o.Slug, o.IsActive }).ToListAsync(ct));
        platform.MapPost("/", async (CreateOrganization request, LigaCupContext db, CancellationToken ct) =>
        {
            if (!ValidName(request.Name) || !ValidName(request.Slug) || TournamentService.Slugify(request.Slug) != request.Slug
                || !await db.AvailableUsers.AnyAsync(u => u.Id == request.OwnerUserId, ct)) return Results.BadRequest();
            if (await db.Organizations.AnyAsync(o => o.Slug == request.Slug, ct)) return Results.Conflict();
            var organization = new Organization { Name = request.Name.Trim(), Slug = request.Slug };
            db.OrganizationMemberships.Add(new OrganizationMembership { Organization = organization,
                UserId = request.OwnerUserId, Role = OrganizationRole.Owner });
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { organization.Id });
        });
        platform.MapPut("/{id:int}/active/{active:bool}", async (int id, bool active, LigaCupContext db, CancellationToken ct) =>
        {
            var organization = await db.Organizations.FindAsync([id], ct);
            if (organization == null) return Results.NotFound();
            organization.IsActive = active;
            organization.UpdatedAtUtc = DateTime.UtcNow;
            return Results.NoContent();
        });
    }

    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 120;
}
