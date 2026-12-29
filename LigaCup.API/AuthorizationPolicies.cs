using System.Security.Claims;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

public enum Permission { Context, Platform, Read, Edit, Members, Settings, Duty, CreateTournament, SaveEvent, WebsiteUsers }

// Release-controlled. The external option restores the previous editor model and isolated
// staging onboarding only. Website customer data never follows it to another organization.
internal sealed record OrganizerPolicy(PublicWebsite Website, bool External = false)
{
    internal const string SiteSlug = "ligacup-fodbold";
    internal bool IsSite(int id, string slug) => id == Website.OrganizationId && slug == SiteSlug;
    internal bool CanCreate(int id, string slug, OrganizationRole role) => External
        ? role.CanEdit()
        : IsSite(id, slug) && role is OrganizationRole.Owner or OrganizationRole.Administrator;

    internal bool CanViewUsers(int id, string slug, OrganizationRole role) =>
        IsSite(id, slug) && role == OrganizationRole.Owner;
}

public static class AuthorizationPolicies
{
    public static bool CanEdit(this OrganizationRole role) =>
        role is OrganizationRole.Owner or OrganizationRole.Administrator or OrganizationRole.TournamentManager;

    public static bool CanManage(this OrganizationRole actor, OrganizationRole target) =>
        actor == OrganizationRole.Owner || actor == OrganizationRole.Administrator &&
            target is OrganizationRole.TournamentManager or OrganizationRole.Viewer;

    public static async Task<bool> AuthorizeAsync(HttpContext http, LigaCupContext db, Permission permission)
    {
        var ct = http.RequestAborted;
        var id = int.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (permission == Permission.Context) return true;
        if (permission == Permission.Duty) return await Endpoints.MatchDay.Authorize(http, db, id, ct);
        if (permission == Permission.Platform)
            return await db.Users.AnyAsync(u => u.Id == id && u.IsActive && u.Role == UserRole.Admin, ct);

        var memberships = db.OrganizationMemberships.AsNoTracking().Where(m =>
            m.UserId == id && m.User.IsActive && m.IsActive && m.Organization.IsActive);
        int? requested = null;
        if (http.Request.Headers.TryGetValue("X-Organization-Id", out var selected))
        {
            if (!int.TryParse(selected, out var orgId) || orgId <= 0) return false;
            requested = orgId;
            memberships = memberships.Where(m => m.OrganizationId == orgId);
        }

        var policy = http.RequestServices.GetRequiredService<OrganizerPolicy>();
        if (permission == Permission.WebsiteUsers)
        {
            var site = policy.Website.OrganizationId;
            if (requested.HasValue && requested != site) return false;
            if (!await db.Organizations.AnyAsync(o => o.Id == site && o.IsActive && o.Slug == OrganizerPolicy.SiteSlug, ct))
                return false;
            var role = await memberships.Where(m => m.OrganizationId == site).Select(m => (OrganizationRole?)m.Role)
                .SingleOrDefaultAsync(ct);
            if (role != OrganizationRole.Owner && !await AuthorizeAsync(http, db, Permission.Platform)) return false;
            db.OrganizationScope = site;
            http.Items[typeof(OrganizationRole)] = role;
            return true;
        }

        var choices = await memberships.Select(m => new { m.OrganizationId, m.Organization.Slug, m.Role }).Take(2).ToListAsync(ct);
        if (choices.Count != 1) return false;
        var membership = choices[0];
        db.OrganizationScope = membership.OrganizationId;
        http.Items[typeof(OrganizationRole)] = membership.Role;
        var create = policy.CanCreate(membership.OrganizationId, membership.Slug, membership.Role);
        http.Items[Permission.CreateTournament] = create;
        return permission switch
        {
            Permission.CreateTournament => create,
            Permission.SaveEvent => int.TryParse(http.Request.RouteValues["id"]?.ToString(), out var eventId)
                && (eventId == 0 ? create : membership.Role.CanEdit()),
            Permission.Read => Enum.IsDefined(membership.Role),
            Permission.Edit => membership.Role.CanEdit(),
            Permission.Members => membership.Role is OrganizationRole.Owner or OrganizationRole.Administrator,
            Permission.Settings => membership.Role == OrganizationRole.Owner,
            _ => false
        };
    }
}

public sealed record OrganizationPolicy(Permission Permission, bool UseEditingContract = false, bool ReadOnly = false);
