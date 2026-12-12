using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using LigaCup.Migration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Cryptography;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class OrganizationMigrationTests
{
    private static async Task SeedPriorSchema(LigaCupContext db)
    {
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync(db is MySqlLigaCupContext
            ? "20261211222458_InitialMySql" : "20261113000000_CommandReceipts");
        // Populate only columns that existed at the staging revision, with the original keys.
        async Task Insert<T>(T row, params string[] exclude) where T : class
        {
            var entity = db.Model.FindEntityType(typeof(T))!;
            using var insert = db.Database.GetDbConnection().CreateCommand();
            var columns = entity.GetProperties().Where(p => !exclude.Contains(p.Name)).ToList();
            foreach (var column in columns)
            {
                var value = column.PropertyInfo!.GetValue(row);
                var parameter = insert.CreateParameter();
                parameter.ParameterName = "@" + column.Name;
                parameter.Value = value is Enum e ? Convert.ToInt32(e) : value ?? DBNull.Value;
                insert.Parameters.Add(parameter);
            }
            insert.CommandText = $"INSERT INTO `{entity.GetTableName()}` ({string.Join(",", columns.Select(c => "`" + c.Name + "`"))}) " +
                $"VALUES ({string.Join(",", columns.Select(c => "@" + c.Name))})";
            await insert.ExecuteNonQueryAsync();
        }
        foreach (var (index, role) in Enum.GetValues<UserRole>().Index())
            await Insert(new User { Id = index + 10, Username = "user" + index, Role = role, PasswordHash = "preserved-hash" });
        await Insert(new Tournament { Id = 40, Slug = "classic", Name = "Classic", Rules = "<p>Public rules</p>",
            FirstHomeTeamId = 50, Parking = "<img src='/uploads/rules/map.png'>" }, "OrganizationId");
        await Insert(new TournamentGroup { Id = 20, TournamentId = 40, Name = "A" });
        await Insert(new Team { Id = 50, TournamentId = 40, GroupId = 20, Name = "Home" });
        await Insert(new Team { Id = 51, TournamentId = 40, Name = "Away" });
        await Insert(new Player { Id = 70, TeamId = 50, Name = "Player" });
        await Insert(new Match { Id = 60, TournamentId = 40, GroupId = 20, HomeTeamId = 50, AwayTeamId = 51, HomeScore = 2 });
        await Insert(new MatchEvent { Id = 80, MatchId = 60, TeamId = 50, PlayerId = 70, Minute = 12 }, "TournamentId");
        await Insert(new CommandReceipt { Id = "11:prior", RequestHash = new string('A', 64), StatusCode = 200, Body = "{}",
            ContentType = "application/json" }, "OrganizationId");
    }

    [Fact]
    public async Task PreviousProviderSchemaBackfillsGraphAndExplicitBootstrapIsAtomic()
    {
        using var mysql = LocalMySqlDatabase.Enabled ? new LocalMySqlDatabase() : null;
        await using LigaCupContext db = mysql == null
            ? new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite("Data Source=:memory:").Options)
            : new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(mysql.ConnectionString).Options);
        await SeedPriorSchema(db);
        await OrganizationBootstrap.CheckHistoricalRelationshipsAsync(db);
        await db.Database.ExecuteSqlRawAsync("UPDATE Tournaments SET FirstHomeTeamId = 9999 WHERE Id = 40");
        await Assert.ThrowsAsync<InvalidOperationException>(() => OrganizationBootstrap.CheckHistoricalRelationshipsAsync(db));
        await db.Database.ExecuteSqlRawAsync("UPDATE Tournaments SET FirstHomeTeamId = 50 WHERE Id = 40");
        // Stage the exact installed organization schema, then exercise the additive LIGA4 upgrade.
        await db.GetService<IMigrator>().MigrateAsync(db is MySqlLigaCupContext
            ? "20261212025453_OrganizationFoundation" : "20261212025446_OrganizationFoundation");
        var before = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        await db.Database.MigrateAsync();
        Assert.Equal(before, (await db.Database.GetAppliedMigrationsAsync()).SkipLast(1));
        Assert.Empty(await db.PublishedTournaments.ToListAsync());
        Assert.Empty(await db.Contacts.ToListAsync());
        Assert.Equal("ligacup-fodbold", (await db.Organizations.SingleAsync()).Slug);
        var cup = await db.Tournaments.SingleAsync();
        Assert.Equal((40, 1, "classic", 50), (cup.Id, cup.OrganizationId, cup.Slug, cup.FirstHomeTeamId));
        Assert.Contains("/uploads/rules/map.png", cup.Parking);
        Assert.Equal(2, (await db.Matches.SingleAsync()).HomeScore);
        var goal = await db.MatchEvents.SingleAsync();
        Assert.Equal((40, 50, 70, 12), (goal.TournamentId, goal.TeamId, goal.PlayerId, goal.Minute));
        Assert.Equal(1, (await db.CommandReceipts.SingleAsync()).OrganizationId);
        Assert.All(await db.Users.ToListAsync(), u => { Assert.Equal("preserved-hash", u.PasswordHash); Assert.NotEqual(UserRole.Admin, u.Role); });
        Assert.Equal(new[] { OrganizationRole.Viewer, OrganizationRole.TournamentManager, OrganizationRole.Administrator },
            await db.OrganizationMemberships.OrderBy(m => m.UserId).Select(m => m.Role).ToArrayAsync());
        foreach (var invalid in new[] { "", "10,11", "999" })
        {
            await using (var tx = await db.BeginWriteAsync())
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => OrganizationBootstrap.AssignAsync(db, "10", invalid, NullLogger.Instance));
            }
            db.ChangeTracker.Clear();
            Assert.False(await db.OrganizationMemberships.AnyAsync(m => m.Role == OrganizationRole.Owner));
        }
        await using (var tx = await db.BeginWriteAsync())
        {
            await OrganizationBootstrap.AssignAsync(db, "10", "11", NullLogger.Instance);
            await tx.CommitOwnedAsync();
        }
        Assert.Equal(10, (await db.OrganizationMemberships.SingleAsync(m => m.Role == OrganizationRole.Owner)).UserId);
        Assert.Equal(11, (await db.Users.SingleAsync(u => u.Role == UserRole.Admin)).Id);
    }

    [LocalMigrationFact, Trait("Category", "Migration")]
    public async Task LegacyBackupIsUpgradedInMemoryAndStillReconcilesOnVerify()
    {
        using var fixture = new MigrationFixture();
        Directory.CreateDirectory(fixture.Uploads);
        await File.WriteAllBytesAsync(Path.Combine(fixture.Uploads, "map.png"), [137, 80, 78, 71]);
        var old = Path.Combine(fixture.Root, "prior.db");
        await using (var db = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>()
            .UseSqlite(MigrationFixture.Sqlite(old)).Options)) await SeedPriorSchema(db);
        MigrationFixture.BackupTo(old, fixture.Backup);
        var digest = SHA256.HashData(File.ReadAllBytes(fixture.Backup));
        using var mysql = new LocalMySqlDatabase();
        foreach (var mode in new[] { ImportMode.DryRun, ImportMode.Import, ImportMode.Verify })
        {
            var result = await fixture.Run(mysql, mode);
            MigrationFixture.Success(result);
            Assert.Contains(result.Findings, f => f.Code == "upgraded-in-memory-backup");
        }
        Assert.Equal(digest, SHA256.HashData(File.ReadAllBytes(fixture.Backup)));
    }
}
