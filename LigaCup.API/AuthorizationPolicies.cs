using System.Security.Claims;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API;

public enum Permission { Context, Platform, Read, Edit, Members, Settings, Duty }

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
        if (http.Request.Headers.TryGetValue("X-Organization-Id", out var selected))
        {
            if (!int.TryParse(selected, out var orgId) || orgId <= 0) return false;
            memberships = memberships.Where(m => m.OrganizationId == orgId);
        }

        var choices = await memberships.Select(m => new { m.OrganizationId, m.Role }).Take(2).ToListAsync(ct);
        if (choices.Count != 1) return false;
        var membership = choices[0];
        db.OrganizationScope = membership.OrganizationId;
        http.Items[typeof(OrganizationRole)] = membership.Role;
        return permission switch
        {
            Permission.Read => Enum.IsDefined(membership.Role),
            Permission.Edit => membership.Role.CanEdit(),
            Permission.Members => membership.Role is OrganizationRole.Owner or OrganizationRole.Administrator,
            Permission.Settings => membership.Role == OrganizationRole.Owner,
            _ => false
        };
    }
}

public sealed record OrganizationPolicy(Permission Permission, bool UseEditingContract = false, bool ReadOnly = false);
