using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LigaCup.Infrastructure;

public static class OrganizationBootstrap
{
    public static async Task CheckHistoricalRelationshipsAsync(LigaCupContext db)
    {
        // Read-only checks on the previous schema, before MySQL executes any implicitly committed DDL.
        var violations = await db.Database.SqlQueryRaw<int>("""
            SELECT 1 AS Value FROM Tournaments t WHERE t.FirstHomeTeamId IS NOT NULL AND NOT EXISTS
                (SELECT 1 FROM Teams p WHERE p.Id = t.FirstHomeTeamId AND p.TournamentId = t.Id)
            UNION ALL SELECT 1 FROM Teams t JOIN `Groups` g ON g.Id = t.GroupId WHERE g.TournamentId <> t.TournamentId
            UNION ALL SELECT 1 FROM Matches m JOIN `Groups` g ON g.Id = m.GroupId WHERE g.TournamentId <> m.TournamentId
            UNION ALL SELECT 1 FROM Matches m JOIN Teams t ON t.Id IN (m.HomeTeamId, m.AwayTeamId) WHERE t.TournamentId <> m.TournamentId
            UNION ALL SELECT 1 FROM MatchEvents e JOIN Matches m ON m.Id = e.MatchId JOIN Teams t ON t.Id = e.TeamId
                WHERE m.TournamentId <> t.TournamentId
            UNION ALL SELECT 1 FROM MatchEvents e JOIN Players p ON p.Id = e.PlayerId WHERE p.TeamId <> e.TeamId
            """).Take(1).ToListAsync();
        if (violations.Count != 0)
            throw new InvalidOperationException("Historical tournament relationships require review before upgrading.");
    }

    // Called inside the same writer transaction as account provisioning.
    public static async Task AssignAsync(LigaCupContext db, string? ownerId, string? platformId, ILogger logger)
    {
        var organization = await db.Organizations.SingleAsync(o => o.Slug == "ligacup-fodbold");
        if (!await db.OrganizationMemberships.AnyAsync(m => m.OrganizationId == organization.Id &&
            m.Role == OrganizationRole.Owner && m.IsActive && m.User.IsActive))
        {
            var user = await DesignatedAccount(ownerId, "Bootstrap:OwnerUserId");
            var membership = await db.OrganizationMemberships.SingleOrDefaultAsync(m =>
                m.OrganizationId == organization.Id && m.UserId == user.Id);
            if (membership == null)
            {
                membership = new OrganizationMembership { OrganizationId = organization.Id, UserId = user.Id };
                db.OrganizationMemberships.Add(membership);
            }
            membership.Role = OrganizationRole.Owner;
            membership.IsActive = true;
            membership.UpdatedAtUtc = DateTime.UtcNow;
            logger.LogInformation("Initial owner assigned to account {Id} in organization {Organization}", user.Id, organization.Id);
        }
        if (!await db.Users.AnyAsync(u => u.IsActive && u.Role == UserRole.Admin))
        {
            var user = await DesignatedAccount(platformId, "Bootstrap:PlatformAdminUserId");
            user.Role = UserRole.Admin;
            await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, DateTime.UtcNow));
            logger.LogInformation("Initial platform administrator assigned to account {Id}", user.Id);
        }
        await db.SaveChangesAsync();

        async Task<User> DesignatedAccount(string? value, string setting)
        {
            if (!int.TryParse(value, out var id) || id <= 0 ||
                await db.Users.SingleOrDefaultAsync(u => u.Id == id && u.IsActive) is not { } user)
                throw new InvalidOperationException($"Configure {setting} with the ID of an explicitly designated active account.");
            return user;
        }
    }
}
