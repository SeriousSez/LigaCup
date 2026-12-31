using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Security;

/// <summary>
/// Administrator-only account management. Every mutation is guarded against
/// leaving the site with no way back in, which is easy to do by accident.
/// </summary>
public class UserService(LigaCupContext dbContext)
{
    public async Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var users = await dbContext.Users
            .AsNoTracking()
            .OrderBy(user => user.Username)
            .ToListAsync(cancellationToken);

        return users.Select(ToDto).ToList();
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        RequestValidation.EnumValue(request.Role, "role");
        var username = (request.Username ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidOperationException("A username is required.");
        }

        NewPasswordPolicy.Require(request.Password);

        var normalized = username.ToLower();
        if (await dbContext.Users.AnyAsync(user => user.Username.ToLower() == normalized || user.Email != null && user.Email.ToLower() == normalized, cancellationToken))
        {
            throw new InvalidOperationException("That username is already taken.");
        }

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        if (email is not null)
        {
            var normalizedEmail = email.ToLower();
            if (await dbContext.Users.AnyAsync(user => user.Username.ToLower() == normalizedEmail || user.Email != null && user.Email.ToLower() == normalizedEmail, cancellationToken))
            {
                throw new InvalidOperationException("That email address is already in use.");
            }
        }

        var created = new User
        {
            Username = username,
            Email = email,
            EmailKey = email?.ToLowerInvariant(),
            Role = request.Role,
            IsActive = true,
            PasswordHash = PasswordHasher.Hash(request.Password)
        };

        dbContext.Users.Add(created);
        await dbContext.SaveChangesAsync(cancellationToken);

        return ToDto(created);
    }

    public async Task<UserDto> UpdateAsync(int id, int currentUserId, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        RequestValidation.EnumValue(request.Role, "role");
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        var user = await dbContext.Users.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException($"User {id} was not found.");

        if (user.ClosedUtc != null || user.BannedUtc != null || user.SuspendedUntilUtc > dbContext.CapacityClock.GetUtcNow().UtcDateTime)
            throw new InvalidOperationException("Use account management for restricted accounts.");
        var losingAdmin = user.Role == UserRole.Admin && (request.Role != UserRole.Admin || !request.IsActive);
        if (losingAdmin && await IsLastActiveAdminAsync(user.Id, cancellationToken))
        {
            throw new InvalidOperationException("The last administrator cannot be demoted or deactivated.");
        }

        if (user.Id == currentUserId && !request.IsActive)
        {
            throw new InvalidOperationException("You cannot deactivate your own account.");
        }

        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        var changed = user.Role != request.Role || user.IsActive != request.IsActive || user.Email != email;
        if (changed) await RevokeSessionsAsync(user.Id, cancellationToken);
        if (!request.IsActive) await ProtectOrganizationOwners(user.Id, cancellationToken);
        if (user.Email != email)
        {
            var key = email?.ToLowerInvariant();
            if (key != null && await dbContext.Users.AnyAsync(u => u.Id != id &&
                (u.Username.ToLower() == key || u.Email != null && u.Email.ToLower() == key), cancellationToken))
                throw new InvalidOperationException("That email address is already in use.");
            user.VerifiedUtc = null;
            user.EmailKey = key;
        }
        if (changed)
            Record(user, currentUserId, user.IsActive == request.IsActive ? "update" : request.IsActive ? "reactivate" : "deactivate");
        user.Email = email;
        user.Role = request.Role;
        user.IsActive = request.IsActive;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);
        return ToDto(user);
    }

    public async Task ResetPasswordAsync(int id, int actorId, string password, CancellationToken cancellationToken = default)
    {
        NewPasswordPolicy.Require(password);

        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        var user = await dbContext.Users.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new KeyNotFoundException($"User {id} was not found.");

        if (!user.CanSignIn(dbContext.CapacityClock.GetUtcNow().UtcDateTime))
            throw new InvalidOperationException("This account cannot sign in.");
        Record(user, actorId, "setPassword");
        user.PasswordHash = PasswordHasher.Hash(password);
        await RevokeSessionsAsync(user.Id, cancellationToken, passwordReset: true);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);
    }

    public async Task<bool> DeleteAsync(int id, int currentUserId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await dbContext.BeginWriteAsync(cancellationToken);
        if (id == currentUserId)
        {
            throw new InvalidOperationException("You cannot delete your own account.");
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (user is null)
        {
            return false;
        }

        if (user.ClosedUtc != null || user.BannedUtc != null || user.SuspendedUntilUtc != null ||
            await dbContext.OrganizationMemberships.AnyAsync(m => m.UserId == id, cancellationToken) ||
            await dbContext.AccountActions.AnyAsync(a => a.ActorId == id, cancellationToken) ||
            await dbContext.Duties.AnyAsync(d => d.UserId == id, cancellationToken) ||
            await dbContext.SportingEntries.AnyAsync(e => e.ActorId == id, cancellationToken) ||
            await dbContext.Set<Notification>().AnyAsync(n => n.UserId == id, cancellationToken) ||
            await dbContext.AccountTokens.AnyAsync(t => t.UserId == id, cancellationToken))
            throw new InvalidOperationException("Use account management to close this account.");
        if (user.Role == UserRole.Admin && await IsLastActiveAdminAsync(user.Id, cancellationToken))
        {
            throw new InvalidOperationException("The last administrator cannot be deleted.");
        }

        await ProtectOrganizationOwners(user.Id, cancellationToken);
        if (await dbContext.TeamMemberships.AnyAsync(m => m.UserId == id, cancellationToken)
            || await dbContext.ProfileRevisions.AnyAsync(r => r.ActorId == id, cancellationToken)
            || await dbContext.RegisteredTeams.AnyAsync(e => e.SubmittedById == id, cancellationToken))
            throw new InvalidOperationException("Review participant history before deleting this account.");
        Record(user, currentUserId, "delete");
        dbContext.Users.Remove(user);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitOwnedAsync(cancellationToken);
        return true;
    }

    public void Record(User user, int actor, string action, string? reason = null, DateTime? until = null)
    {
        user.ManagementVersion++;
        dbContext.AccountActions.Add(new AccountAction { UserId = user.Id, ActorId = actor,
            Action = action, Reason = reason, UntilUtc = until, AtUtc = dbContext.CapacityClock.GetUtcNow().UtcDateTime });
    }

    public async Task<bool> IsRequiredOwnerAsync(User user, CancellationToken ct)
    {
        if (user.Role == UserRole.Admin && await IsLastActiveAdminAsync(user.Id, ct)) return true;
        var owners = dbContext.OrganizationMemberships.Where(m => m.Role == OrganizationRole.Owner && m.IsActive);
        return await owners.AnyAsync(m => m.UserId == user.Id &&
            !owners.Any(other => other.OrganizationId == m.OrganizationId && other.UserId != user.Id &&
                dbContext.AvailableUsers.Any(u => u.Id == other.UserId)), ct);
    }

    private async Task ProtectOrganizationOwners(int userId, CancellationToken ct)
    {
        var teams = dbContext.TeamMemberships.Where(m => m.Role == TeamRole.Owner && dbContext.AvailableUsers.Any(u => u.Id == m.UserId) && m.Team.ArchivedUtc == null);
        if (await teams.AnyAsync(m => m.UserId == userId &&
            !teams.Any(other => other.ManagedTeamId == m.ManagedTeamId && other.UserId != userId), ct))
            throw new InvalidOperationException("Assign another active team owner first.");
        var owners = dbContext.OrganizationMemberships.Where(m => m.Role == OrganizationRole.Owner && m.IsActive && dbContext.AvailableUsers.Any(u => u.Id == m.UserId));
        if (await owners.AnyAsync(m => m.UserId == userId &&
            !owners.Any(other => other.OrganizationId == m.OrganizationId && other.UserId != userId), ct))
            throw new InvalidOperationException("Assign another active organization owner first.");
    }

    public async Task RevokeSessionsAsync(int userId, CancellationToken cancellationToken, bool passwordReset = false)
    {
        await dbContext.AccountTokens.Where(t => t.UserId == userId &&
            (passwordReset || t.Purpose != AccountPurpose.FirstSignIn)).ExecuteDeleteAsync(cancellationToken);
        await dbContext.RefreshTokens.Where(token => token.UserId == userId && token.RevokedUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedUtc, DateTime.UtcNow), cancellationToken);

    }

    private async Task<bool> IsLastActiveAdminAsync(int excludingUserId, CancellationToken cancellationToken) =>
        !await dbContext.AvailableUsers.AnyAsync(
            user => user.Id != excludingUserId && user.Role == UserRole.Admin,
            cancellationToken);

    private UserDto ToDto(User user) => new(
        user.Id,
        user.Username,
        user.Email,
        user.Role,
        user.IsActive,
        user.CreatedUtc,
        user.LastLoginUtc) { Revision = user.Revision, Restricted = user.BannedUtc != null || user.ClosedUtc != null ||
            user.SuspendedUntilUtc > dbContext.CapacityClock.GetUtcNow().UtcDateTime };
}
