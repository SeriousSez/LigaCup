using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using LigaCup.Migration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using LigaCup.ApplicationService.Services;
using MySql.Data.MySqlClient;

namespace LigaCup.Domain.Tests;

[Trait("Category", "Migration")]
public class MigrationTests
{
    private static MySqlLigaCupContext Context(LocalMySqlDatabase db) =>
        new(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(db.ConnectionString).Options);

    [LocalMigrationFact, Trait("LegacyImport", "true")]
    public async Task CliProducesJsonAndGuardsTheDatabaseName()
    {
        using var fixture = new MigrationFixture();
        await fixture.Seed();
        using var mysql = new LocalMySqlDatabase();
        async Task<JsonElement> Run(string mode, string name, int expectedExit)
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in new[] { typeof(TournamentImport).Assembly.Location, mode, "--source", fixture.Backup,
                "--database", name, "--media-source", fixture.Uploads, "--media-target", fixture.Destination,
                "--old-base-url", "https://old.example.test" }) start.ArgumentList.Add(arg);
            start.Environment["LIGACUP_IMPORT_MYSQL"] = mysql.ConnectionString;
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.Equal(expectedExit, process.ExitCode);
            Assert.Empty(await error);
            using var document = JsonDocument.Parse(await output);
            Assert.Equal(expectedExit, document.RootElement.GetProperty("exitCode").GetInt32());
            return document.RootElement.Clone();
        }
        await Run("import", "mismatched_name", 3);
        foreach (var mode in new[] { "dry-run", "import", "verify" })
        {
            var json = await Run(mode, MigrationFixture.DbName(mysql), 0);
            Assert.Equal("complete", json.GetProperty("stage").GetString());
            Assert.Equal(mode == "import", json.GetProperty("committed").GetBoolean());
            Assert.Equal(0, json.GetProperty("rewrittenUrls").GetInt32());
        }
    }

    [LocalMigrationFact, Trait("LegacyImport", "true")]
    public async Task BackupImportAuthenticationRollbackAndReconciliation()
    {
        using var fixture = new MigrationFixture();
        await fixture.Seed();
        var digest = SHA256.HashData(File.ReadAllBytes(fixture.Backup));
        using var mysql = new LocalMySqlDatabase();
        var dry = await fixture.Run(mysql, ImportMode.DryRun);
        MigrationFixture.Success(dry);
        Assert.Contains(dry.Findings, f => f.Code == "would-create-schema");
        Assert.False(Directory.Exists(fixture.Destination));
        var result = await fixture.Run(mysql, ImportMode.Import);
        MigrationFixture.Success(result);
        Assert.True(result.Committed);
        Assert.Equal(3, result.VerifiedTournamentResponses);
        Assert.Equal(3, result.RewrittenUrls);
        Assert.True(result.NormalizedTimestamps > 0);
        Assert.Equal(new TableResult(1, 0, 0), result.Tables["RefreshTokens"]);
        Assert.Contains(result.Findings, f => f.Code == "orphan-upload");
        Assert.All(result.Tournaments.Values, counts => Assert.All(counts.Values, c => Assert.Equal(c.Expected, c.Actual)));
        Assert.False(File.Exists(Path.Combine(fixture.Destination, "unused.png")));
        MigrationFixture.Success(await fixture.Run(mysql, ImportMode.Verify));
        Assert.Contains((await fixture.Run(mysql, ImportMode.Import)).Findings, f => f.Code == "target-has-data");

        var restored = Path.Combine(fixture.Root, "rollback.db");
        MigrationFixture.BackupTo(fixture.Backup, restored);
        using var rollback = new MigrationHost("Sqlite", MigrationFixture.Sqlite(restored), fixture.Key);
        using var migrated = new MigrationHost("MySql", mysql.ConnectionString, fixture.Key);
        using var sqlite = rollback.CreateClient();
        using var client = migrated.CreateClient();
        foreach (var browser in new[] { sqlite, client })
        {
            var detail = (await browser.GetFromJsonAsync<TournamentDetailDto>("/api/tournaments/cup-200", Phase1ApiFactory.Json))!;
            Assert.Equal(2, detail.Matches.Count);
            Assert.Contains("external.example.test", detail.Tournament.Parking);
            Assert.Contains(browser == sqlite ? "old.example.test" : "new.example.test", detail.Rules);
        }
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fixture.PriorSession.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(fixture.PriorSession.RefreshToken))).StatusCode);
        foreach (var browser in new[] { sqlite, client })
        {
            await Phase1ApiFactory.Login(browser, MigrationFixture.Username, fixture.Password);
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/admin/users")).StatusCode);
        }
        await using var target = Context(mysql);
        client.DefaultRequestHeaders.Add("Idempotency-Key", "cup-op");
        using var replay = await client.PostAsync("/api/live/matches/100/score/home/1", null);
        replay.EnsureSuccessStatusCode();
        Assert.Equal(fixture.PriorReply, await replay.Content.ReadAsStringAsync());
        Assert.Equal(3, (await target.Matches.FindAsync(100))!.HomeScore);
        var extra = new Tournament { OrganizationId = 1, Name = "After cutover", Slug = "after-cutover" };
        target.Tournaments.Add(extra);
        await target.SaveChangesAsync();
        Assert.True(extra.Id > 300);
        Assert.Contains((await fixture.Run(mysql, ImportMode.Verify)).Findings, f => f.Code == "row-count");
        Assert.Equal(digest, SHA256.HashData(File.ReadAllBytes(fixture.Backup)));
    }

    [LocalMigrationFact, Trait("LegacyImport", "true")]
    public async Task MidImportFailureRollsBackAndRetryReusesOnlyMatchingMedia()
    {
        using var fixture = new MigrationFixture();
        await fixture.Seed();
        using var mysql = new LocalMySqlDatabase();
        await using var target = Context(mysql);
        await target.Database.MigrateAsync();
        await target.Database.ExecuteSqlRawAsync("ALTER TABLE Matches ADD CONSTRAINT rehearsal_score CHECK (HomeScore < 1)");
        var failed = await fixture.Run(mysql, ImportMode.Import);
        Assert.Equal("import", failed.Stage);
        Assert.False(failed.Committed);
        Assert.NotEqual(0, failed.ExitCode);
        Assert.Empty(await target.Users.ToListAsync());
        Assert.Empty(await target.Teams.ToListAsync());
        await target.Database.ExecuteSqlRawAsync("ALTER TABLE Matches DROP CHECK rehearsal_score");
        var relative = Path.Combine("2024", "kort.png");
        Directory.CreateDirectory(Path.Combine(fixture.Destination, "2024"));
        var file = Path.Combine(fixture.Destination, relative);
        await File.WriteAllTextAsync(file, "unrelated");
        Assert.Contains((await fixture.Run(mysql, ImportMode.Import)).Findings, f => f.Code == "destination-media-conflict");
        Assert.Equal("unrelated", await File.ReadAllTextAsync(file));
        File.Copy(Path.Combine(fixture.Uploads, relative), file, true);
        MigrationFixture.Success(await fixture.Run(mysql, ImportMode.Import));
        await target.Database.ExecuteSqlRawAsync("UPDATE Matches SET SortOrder=9 WHERE Id=100");
        Assert.Contains((await fixture.Run(mysql, ImportMode.Verify)).Findings,
            f => f.Code == "field-mismatch" && f.Location == "Matches.SortOrder");
        await target.Database.ExecuteSqlRawAsync("UPDATE Matches SET SortOrder=5 WHERE Id=100");
        File.Delete(file);
        Assert.Contains((await fixture.Run(mysql, ImportMode.Verify)).Findings, f => f.Code == "media-checksum-mismatch");
    }

    [LocalMigrationFact, Trait("LegacyImport", "true")]
    public async Task InvalidHistoricalRelationshipsIdentifiersMediaAndSchemaBlockBeforeWriting()
    {
        using var fixture = new MigrationFixture();
        await fixture.Seed();
        using var mysql = new LocalMySqlDatabase();
        File.Delete(Path.Combine(fixture.Uploads, "2024", "kort.png"));
        using var conn = new SqliteConnection(MigrationFixture.Sqlite(fixture.Backup));
        await conn.OpenAsync();
        using var edit = conn.CreateCommand();
        edit.CommandText = """
            PRAGMA foreign_keys=OFF;
            UPDATE Tournaments SET FirstHomeTeamId=200 WHERE Id=100;
            UPDATE Matches SET HomeTeamId=200 WHERE Id=100;
            UPDATE MatchEvents SET PlayerId=200 WHERE Id=100;
            INSERT INTO Users (Id,CreatedUtc,Email,IsActive,LastLoginUtc,PasswordHash,Role,Username) SELECT 18, CreatedUtc, Email, IsActive, LastLoginUtc, PasswordHash, Role, 'PRØVELEDER' FROM Users WHERE Id=17;
            """;
        await edit.ExecuteNonQueryAsync();
        await conn.CloseAsync();
        var invalid = await fixture.Run(mysql, ImportMode.DryRun);
        foreach (var code in new[] { "first-home-team", "foreign-match-participant", "invalid-event-attribution", "missing-upload", "ambiguous-login" })
            Assert.Contains(invalid.Findings, f => f.Code == code);
        await conn.OpenAsync();
        edit.CommandText = "DELETE FROM __EFMigrationsHistory";
        await edit.ExecuteNonQueryAsync();
        await conn.CloseAsync();
        Assert.Contains((await fixture.Run(mysql, ImportMode.Import)).Findings, f => f.Code == "unsupported-sqlite-schema");
    }

    [LocalMigrationFact, Trait("LegacyImport", "true")]
    public async Task PreflightRejectsUnsafePathsInvalidDatesOversizedFieldsAndOrphans()
    {
        using var fixture = new MigrationFixture();
        await fixture.Seed();
        using var mysql = new LocalMySqlDatabase();
        async Task Edit(string sql)
        {
            using var connection = new SqliteConnection(MigrationFixture.Sqlite(fixture.Backup));
            await connection.OpenAsync();
            using var edit = connection.CreateCommand();
            edit.CommandText = sql;
            await edit.ExecuteNonQueryAsync();
        }
        await Edit("UPDATE Tournaments SET Rules=REPLACE(Rules, 'old.example.test/', 'old.example.test/legacy/'); UPDATE Teams SET LogoUrl='//old.example.test/legacy/uploads/rules/2024/kort.png?v=2' WHERE Id=100");
        var mounted = fixture.Options(mysql, ImportMode.DryRun) with
        { OldBase = new Uri("https://old.example.test/legacy"), NewBase = new Uri("https://new.example.test/club") };
        var plan = await TournamentImport.RunAsync(mounted, mysql.ConnectionString);
        MigrationFixture.Success(plan);
        Assert.Equal(4, plan.RewrittenUrls);
        await Edit("UPDATE Tournaments SET Rules=REPLACE(Rules, 'old.example.test/legacy/', 'old.example.test/'); UPDATE Teams SET LogoUrl='/uploads/rules/../other' WHERE Id=100");
        Assert.Contains((await fixture.Run(mysql, ImportMode.DryRun)).Findings, f => f.Code == "unsafe-upload-path");
        await Edit("UPDATE Teams SET LogoUrl=NULL, Name=hex(zeroblob(70)) WHERE Id=100; UPDATE Players SET ShirtNumber='invalid' WHERE Id=200; UPDATE Tournaments SET TournamentDateUtc='08/06/2024' WHERE Id=300");
        var invalid = await fixture.Run(mysql, ImportMode.DryRun);
        Assert.Contains(invalid.Findings, f => f.Code == "string-too-long");
        Assert.Contains(invalid.Findings, f => f.Code == "invalid-value-or-date" && f.Location == "Tournaments.TournamentDateUtc");
        await Edit("PRAGMA foreign_keys=OFF; UPDATE Players SET TeamId=9999 WHERE Id=100");
        Assert.Contains((await fixture.Run(mysql, ImportMode.Import)).Findings, f => f.Code == "foreign-key-check");
        Assert.False(Directory.Exists(fixture.Destination));
    }

    [LocalDumpFact]
    public async Task ManagementBackupUpgradesBothMigrationsWithoutRepricingOrClassifyingExistingEvents()
    {
        const string baseline = "20261213034310_OrganizerRegistrationManagement";
        using var source = new LocalMySqlDatabase();
        using var restored = new LocalMySqlDatabase();
        using var fixture = new MigrationFixture();
        await using var old = Context(source);
        await PlayingConditionsTests.SeedPreviousVersion(old);
        await old.GetService<IMigrator>().MigrateAsync(baseline);
        await old.Database.ExecuteSqlRawAsync("UPDATE ParticipationOffering SET FeeMinor=12000");
        await old.Database.ExecuteSqlRawAsync("UPDATE Listings SET DefaultFeeMinor=15000");
        var before = await HistoricalPublication.Inventory(old, "local", "https://example.test");
        var dump = Path.Combine(fixture.Root, "management.sql");
        await LogicalDump(source, dump, restore:false);
        await LogicalDump(restored, dump, restore:true);
        await using var recovered = Context(restored);
        Assert.Equal(await old.Database.GetAppliedMigrationsAsync(), await recovered.Database.GetAppliedMigrationsAsync());
        Assert.Equal(new[] { "20261215121836_FlexibleParticipation", "20261215133607_PlayingConditions", "20261217010747_ParticipantAccounts", "20261217052333_TeamDiscovery", "20261223152020_SharedPayments", "20261227153946_UnifiedCheckout", "20261228074949_TransactionalMail", "20261228124200_ClubEnquiries", "20261229093616_MatchDuties", "20261231184403_AccountManagement", "20270101000011_PersonalAppearance" },
            await recovered.Database.GetPendingMigrationsAsync());
        await recovered.Database.MigrateAsync();
        Assert.Equal(recovered.Database.GetMigrations(), await recovered.Database.GetAppliedMigrationsAsync());
        Assert.Equal(baseline, (await old.Database.GetAppliedMigrationsAsync()).Last());
        var after = await HistoricalPublication.Inventory(recovered, "local", "https://example.test");
        Assert.Equal(before.Tournaments.ToArray(), after.Tournaments.ToArray());
        var listing = await recovered.Listings.Include(l => l.VenueVersion).Include(l => l.Offerings).SingleAsync();
        Assert.Equal((39, PricingModel.PerTeam, 15000, PlayingEnvironment.Unspecified),
            (listing.VenueVersionId, listing.DefaultPricingModel, listing.DefaultFeeMinor, listing.Environment));
        Assert.Equal(PlayingEnvironment.Unspecified, Assert.Single(listing.VenueVersion!.Read().Pitches).Environment);
        var category = Assert.Single(listing.Offerings);
        Assert.Equal((57, 12000, PricingModel.PerTeam), (category.Id, category.FeeMinor, category.PricingModel));
        Assert.Null(category.Environment);
        Assert.Null(category.Surfaces);
        var entry = await recovered.RegisteredTeams.SingleAsync();
        Assert.Equal((57, 61, 40000, 40000, PricingModel.PerTeam),
            (entry.OfferingId, entry.SportingTeamId, entry.FeeMinor, entry.UnitPriceMinor, entry.PricingModel));
        Assert.Null(entry.PlayerCount);
        var match = await recovered.Matches.SingleAsync();
        Assert.Equal((77, 52, 61, 62, 3, 1), (match.Id, match.GroupId, match.HomeTeamId, match.AwayTeamId, match.HomeScore, match.AwayScore));
    }

    [LocalDumpFact]
    public async Task ParticipantMigrationRestoresPopulatedR2BAndPreservesLegacyIdentityAndResults()
    {
        const string baseline = "20261215133607_PlayingConditions";
        using var source = new LocalMySqlDatabase();
        using var restored = new LocalMySqlDatabase();
        using var fixture = new MigrationFixture();
        await using var old = Context(source);
        await PlayingConditionsTests.SeedPreviousVersion(old);
        await old.Database.MigrateAsync();
        var legacy = new User { Id = 22, Username = "legacy", PasswordHash = "preserved-hash" };
        old.Users.Add(legacy);
        old.OrganizationMemberships.Add(new() { User = legacy, OrganizationId = 1, Role = LigaCup.Domain.Enums.OrganizationRole.Owner });
        await old.SaveChangesAsync();
        await old.GetService<IMigrator>().MigrateAsync(baseline);
        var dump = Path.Combine(fixture.Root, "r2b.sql");
        await LogicalDump(source, dump, restore:false);
        await LogicalDump(restored, dump, restore:true);
        await using var recovered = Context(restored);
        Assert.Equal(baseline, (await recovered.Database.GetAppliedMigrationsAsync()).Last());
        Assert.Equal(new[] { "20261217010747_ParticipantAccounts", "20261217052333_TeamDiscovery", "20261223152020_SharedPayments", "20261227153946_UnifiedCheckout", "20261228074949_TransactionalMail", "20261228124200_ClubEnquiries", "20261229093616_MatchDuties", "20261231184403_AccountManagement", "20270101000011_PersonalAppearance" }, await recovered.Database.GetPendingMigrationsAsync());
        await recovered.Database.MigrateAsync();
        Assert.Empty(await recovered.Database.GetPendingMigrationsAsync());
        var owner = await recovered.OrganizationMemberships.Include(m => m.User).SingleAsync();
        Assert.Equal((1, 22, "legacy", "preserved-hash"), (owner.OrganizationId, owner.UserId, owner.User.Username, owner.User.PasswordHash));
        Assert.Empty(await recovered.TeamMemberships.ToListAsync());
        Assert.Empty(await recovered.ManagedTeams.ToListAsync());
        var row = await recovered.RegisteredTeams.Include(e => e.Registration).SingleAsync();
        Assert.Null(row.ManagedTeamId);
        Assert.Null(row.SubmittedById);
        Assert.Equal(("R2AHISTORY", 57, 61, 8, 40000, "DKK"),
            (row.Registration.Reference, row.OfferingId, row.SportingTeamId, row.PlayerCount, row.FeeMinor, row.Currency));
        var match = await recovered.Matches.SingleAsync();
        Assert.Equal((77, 52, 61, 62, 3, 1), (match.Id, match.GroupId, match.HomeTeamId, match.AwayTeamId, match.HomeScore, match.AwayScore));
        Assert.Equal("indoor-cup", (await recovered.PublishedTournaments.SingleAsync()).Slug);
        Assert.Equal(baseline, (await old.Database.GetAppliedMigrationsAsync()).Last());
    }

    [LocalDumpFact]
    public async Task PlayingConditionsRestoreR2AAndUpgradeOnIndependentMySqlSchema()
    {
        using var source = new LocalMySqlDatabase();
        using var restored = new LocalMySqlDatabase();
        await using var old = Context(source);
        await PlayingConditionsTests.SeedPreviousVersion(old);
        using var fixture = new MigrationFixture();
        var dump = Path.Combine(fixture.Root, "r2a.sql");
        await LogicalDump(source, dump, restore:false);
        await LogicalDump(restored, dump, restore:true);
        await using var recovered = Context(restored);
        await PlayingConditionsTests.VerifyUpgrade(recovered);
        Assert.Equal("20261215121836_FlexibleParticipation", (await old.Database.GetAppliedMigrationsAsync()).Last());
    }

    [LocalDumpFact]
    public async Task MySqlLogicalBackupRestoresIntoIndependentSchema()
    {
        using var fixture = new MigrationFixture();
        using var source = new LocalMySqlDatabase();
        using var restored = new LocalMySqlDatabase();
        await using (var original = Context(source))
        {
            await fixture.SeedGraph(original);
            var category = await original.Set<ParticipationOffering>().SingleAsync();
            original.Registrations.Add(new TeamRegistration {
                OrganizationId=1, TournamentId=100, Reference="C00FFEE0", OperationHash=new string('A',64),
                RequestHash=new string('B',64), Club="Synthetic IF", Country="DK", ContactName="Test Coach",
                Email="coach@example.test", Phone="12345678", EventSnapshot="{}", CreatedUtc=DateTime.UtcNow, ModifiedUtc=DateTime.UtcNow,
                Entries=[new RegisteredTeam { Name="Synthetic Blue", OfferingId=category.Id, Category=category.Name,
                    Currency="DKK", FeeMinor=32000, InitiallyWaiting=true, Allocation=AllocationStatus.Offered,
                    OriginalName="Synthetic First", OriginalCategory="Previous category", QueueTicket=4_000_000_000L,
                    ReservedUtc=DateTime.UtcNow, ExpiresUtc=DateTime.UtcNow.AddHours(2), OfferKeyHash=new string('C',64),
                    History=[new() { Status=AllocationStatus.Waiting, AtUtc=DateTime.UtcNow.AddHours(-1), ActorId=1, Action="transfer", Detail="Previous category → Synthetic" },
                        new() { Status=AllocationStatus.Offered, AtUtc=DateTime.UtcNow }] }]
            });
            await original.SaveChangesAsync();
            original.ChangeTracker.Clear();
            Assert.Equal("Previous category → Synthetic", (await original.Set<AllocationChange>()
                .SingleAsync(h => h.Action == "transfer")).Detail);
        }
        var dump = Path.Combine(fixture.Root, "rehearsal.sql");
        await LogicalDump(source, dump, restore: false);
        Assert.True(new FileInfo(dump).Length > 0);
        await LogicalDump(restored, dump, restore: true);
        await using var target = Context(restored);
        Assert.Equal(target.Database.GetMigrations(), await target.Database.GetAppliedMigrationsAsync());
        Assert.Equal(3, await target.Tournaments.CountAsync());
        Assert.Equal(5, await target.Matches.CountAsync());
        var registration = await target.Registrations.Include(r=>r.Entries).SingleAsync();
        Assert.Equal("coach@example.test",registration.Email);
        var entry = Assert.Single(registration.Entries);
        Assert.Equal(32000, entry.FeeMinor);
        Assert.Equal(("Synthetic First", "Previous category", 4_000_000_000L), (entry.OriginalName, entry.OriginalCategory, entry.QueueTicket));
        var change=await target.Set<AllocationChange>().SingleAsync(h=>h.RegisteredTeamId==entry.Id && h.Action=="transfer");
        Assert.Equal((1, "Previous category → Synthetic"), (change.ActorId, change.Detail));
        Assert.Equal(AllocationStatus.Offered, entry.Allocation);
        Assert.True(entry.ExpiresUtc > entry.ReservedUtc);
        Assert.Equal(2, await target.Set<AllocationChange>().CountAsync(h => h.RegisteredTeamId == entry.Id));
    }

    [LocalDumpFact]
    public async Task AcceptedContactSchemaBackupRestoresAndUpgradesWithIdenticalInventory()
    {
        const string baseline = "20261213003352_IndependentTournamentContacts";
        using var fixture = new MigrationFixture();
        using var source = new LocalMySqlDatabase();
        using var isolated = new LocalMySqlDatabase();
        await using var old = Context(source);
        await fixture.SeedGraph(old);
        await old.GetService<IMigrator>().MigrateAsync(baseline);
        var before = await HistoricalPublication.Inventory(old, "local", "https://example.test");
        var dump = Path.Combine(fixture.Root, "before-registration.sql");
        await LogicalDump(source, dump, restore:false);
        await LogicalDump(isolated, dump, restore:true);
        await using var recovered = Context(isolated);
        Assert.Equal(baseline, (await recovered.Database.GetAppliedMigrationsAsync()).Last());
        var candidate = await HistoricalPublication.Inventory(recovered, "local", "https://example.test");
        Assert.Equal(before.Tournaments.ToArray(), candidate.Tournaments.ToArray());
        await recovered.Database.MigrateAsync();
        Assert.Equal(recovered.Database.GetMigrations(), await recovered.Database.GetAppliedMigrationsAsync());
        var upgraded = await HistoricalPublication.Inventory(recovered, "local", "https://example.test");
        Assert.Equal(before.Tournaments.ToArray(), upgraded.Tournaments.ToArray());
        Assert.Empty(await recovered.Registrations.ToListAsync());
    }

    private sealed class LocalDumpFactAttribute : LocalMigrationFactAttribute
    {
        public LocalDumpFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LIGACUP_TEST_CONTAINER"))
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LIGACUP_TEST_MYSQL_BIN")))
                Skip = "Supply the local test container or MySQL client directory for the dump rehearsal.";
        }
    }

    private static async Task LogicalDump(LocalMySqlDatabase db, string dump, bool restore)
    {
        var start = new ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardInput = restore, RedirectStandardError = true };
        var clients = Environment.GetEnvironmentVariable("LIGACUP_TEST_MYSQL_BIN");
        if (!string.IsNullOrEmpty(clients))
        {
            var connection = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(db.ConnectionString);
            var tool = restore ? "mysql" : "mysqldump";
            start.FileName = Path.Combine(clients, OperatingSystem.IsWindows() ? tool + ".exe" : tool);
            start.Environment["MYSQL_PWD"] = connection.Password;
            foreach (var arg in new[] { "--no-defaults", "--host=127.0.0.1", "--port=" + connection.Port,
                "--user=" + connection.UserID, "--ssl-mode=REQUIRED", "--default-character-set=utf8mb4" })
                start.ArgumentList.Add(arg);
            if (!restore)
                foreach (var arg in new[] { "--single-transaction", "--no-tablespaces", "--set-gtid-purged=OFF" })
                    start.ArgumentList.Add(arg);
            start.ArgumentList.Add(MigrationFixture.DbName(db));
        }
        else
        {
            start.FileName = "docker";
            var container = Environment.GetEnvironmentVariable("LIGACUP_TEST_CONTAINER")!;
            start.ArgumentList.Add("exec");
            if (restore) start.ArgumentList.Add("-i");
            foreach (var arg in new[] { container, "sh", "-c", restore
                ? """MYSQL_PWD="$MYSQL_PASSWORD" exec mysql --default-character-set=utf8mb4 -u"$MYSQL_USER" "$1" """
                : """MYSQL_PWD="$MYSQL_PASSWORD" exec mysqldump --default-character-set=utf8mb4 --single-transaction --no-tablespaces --set-gtid-purged=OFF -u"$MYSQL_USER" "$1" """,
                "sh", MigrationFixture.DbName(db) }) start.ArgumentList.Add(arg);
        }
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        await using var file = restore ? File.OpenRead(dump) : File.Create(dump);
        if (restore)
        {
            await file.CopyToAsync(process.StandardInput.BaseStream);
            process.StandardInput.Close();
        }
        else await process.StandardOutput.BaseStream.CopyToAsync(file);
        await process.WaitForExitAsync();
        await error;
        Assert.Equal(0, process.ExitCode);
    }
}
