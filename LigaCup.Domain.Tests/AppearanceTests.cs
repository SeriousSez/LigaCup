using System.Net;
using System.Net.Http.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class AppearanceTests
{
    private const string Path = "/api/auth/appearance";

    [Fact]
    public async Task UpgradeKeepsOnlyExistingAccountsWithTheirAccessAndTournamentData()
    {
        using var mysql = LocalMySqlDatabase.Enabled ? new LocalMySqlDatabase() : null;
        await using LigaCupContext db = mysql == null
            ? new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite("Data Source=:memory:").Options)
            : new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(mysql.ConnectionString).Options);
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync(mysql == null
            ? "20261231184359_AccountManagement" : "20261231184403_AccountManagement");
        // A post-cleanup database has gaps. No bootstrap account or removed user should be recreated.
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Users (Id, Username, PasswordHash, Role, IsActive, CreatedUtc, ManagementVersion)
            VALUES (17, 'operator', 'first', 2, 1, '2026-12-01 10:00:00', 3),
                   (41, 'organizer', 'second', 0, 1, '2026-12-01 10:00:00', 1)
            """);
        db.OrganizationMemberships.AddRange(
            new OrganizationMembership { UserId = 17, OrganizationId = 1, Role = OrganizationRole.Owner },
            new OrganizationMembership { UserId = 41, OrganizationId = 1, Role = OrganizationRole.Administrator });
        const string rules = "<img src='/uploads/rules/preserved.png'>";
        db.Tournaments.Add(new Tournament { Id = 66, OrganizationId = 1, Name = "Existing", Slug = "existing", Rules = rules });
        await db.SaveChangesAsync();
        db.Add(new TeamRegistration {
            TournamentId = 66, OrganizationId = 1, Reference = "kept", OperationHash = new string('A', 64),
            RequestHash = new string('B', 64), Club = "Existing", Country = "DK", ContactName = "Test",
            Email = "test@example.test", Phone = "11111111", EventSnapshot = "{}", CreatedUtc = DateTime.UtcNow,
            ModifiedUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.EndsWith("_PersonalAppearance", Assert.Single(await db.Database.GetPendingMigrationsAsync()));
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.False(db.Database.HasPendingModelChanges());
        var users = await db.Users.OrderBy(u => u.Id).ToArrayAsync();
        Assert.Equal([(17, UserRole.Admin, "first", 3), (41, UserRole.Viewer, "second", 1)],
            users.Select(u => (u.Id, u.Role, u.PasswordHash, u.ManagementVersion)).ToArray());
        Assert.All(users, u => {
            Assert.True(u.IsActive);
            Assert.Null(u.AppearanceMode);
            Assert.Null(u.ColourTheme);
            Assert.Equal(new Appearance("system", "classic"), Appearance.For(u));
        });
        var grants = await db.OrganizationMemberships.OrderBy(m => m.UserId).ToArrayAsync();
        Assert.Equal([(17, OrganizationRole.Owner), (41, OrganizationRole.Administrator)],
            grants.Select(m => (m.UserId, m.Role)).ToArray());
        Assert.All(grants, m => Assert.True(m.IsActive && m.OrganizationId == 1));
        Assert.Equal(rules, (await db.Tournaments.SingleAsync()).Rules);
        Assert.Equal("kept", (await db.Set<TeamRegistration>().SingleAsync()).Reference);
    }

    [Fact]
    public async Task DisplayPreferencesArePersonalValidatedAndIndependentOfAccountManagement()
    {
        using var factory = new Phase1ApiFactory();
        using var client = factory.CreateEditingClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync(Path, new { mode = "dark" })).StatusCode);
        var defaults = new Appearance("system", "classic");
        var first = await Phase1ApiFactory.Login(client);
        Assert.Equal(defaults, first.Appearance);
        var revision = "";
        await factory.InDb(async db => revision = (await db.Users.SingleAsync()).Revision);
        foreach (var bad in new object[] { new { }, new { mode = "Dark" }, new { mode = "dark", theme = "unknown" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PatchAsJsonAsync(Path, bad)).StatusCode);
        var response = await client.GetAsync(Path);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal(defaults, await response.Content.ReadFromJsonAsync<Appearance>());
        (await client.PatchAsJsonAsync(Path, new { theme = "midnight" })).EnsureSuccessStatusCode();
        using var otherDevice = factory.CreateClient();
        Assert.Equal(new Appearance("system", "midnight"), (await Phase1ApiFactory.Login(otherDevice)).Appearance);
        (await otherDevice.PatchAsJsonAsync(Path, new { mode = "dark" })).EnsureSuccessStatusCode();
        var saved = new Appearance("dark", "midnight");
        Assert.Equal(saved, await client.GetFromJsonAsync<Appearance>(Path));
        await factory.InDb(async db => Assert.Equal(revision, (await db.Users.SingleAsync()).Revision));
        const string password = "local-test-password!";
        (await client.PostAsJsonAsync("/api/admin/users", new CreateUserRequest("other", null, password, UserRole.Viewer)))
            .EnsureSuccessStatusCode();
        using var otherUser = factory.CreateClient();
        Assert.Equal(defaults, (await Phase1ApiFactory.Login(otherUser, "other", password)).Appearance);
        var separate = new Appearance("light", "crimson");
        (await otherUser.PatchAsJsonAsync(Path, separate)).EnsureSuccessStatusCode();
        Assert.Equal(separate, await otherUser.GetFromJsonAsync<Appearance>(Path));
        Assert.Equal(saved, await client.GetFromJsonAsync<Appearance>(Path));
        var renewed = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken));
        Assert.Equal(saved, (await renewed.Content.ReadFromJsonAsync<AuthResponse>())!.Appearance);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync(Path, defaults)).StatusCode);
    }
}
