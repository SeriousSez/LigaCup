using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LigaCup.ApplicationService.Security;

public static class InitialAccount
{
    public static async Task CreateAsync(LigaCupContext dbContext, string? username, string? password, string? email, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(username))
        {
            username = "admin";
        }

        // Provision only the first account. Existing identities are preserved on every restart.
        if (await dbContext.Users.AnyAsync())
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Configure Admin:Password to provision the initial account.");
            return;
        }

        NewPasswordPolicy.Require(password);
        dbContext.Users.Add(new User
        {
            Username = username,
            Email = string.IsNullOrWhiteSpace(email) ? null : email,
            PasswordHash = PasswordHasher.Hash(password),
            Role = UserRole.Viewer
        });

        await dbContext.SaveChangesAsync();
        logger.LogInformation("Created initial account.");
    }
}
