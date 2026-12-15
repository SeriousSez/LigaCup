using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace LigaCup.Migration;

public static class TournamentImport
{
    public static async Task<ImportReport> RunAsync(ImportOptions options, string? targetConnectionString)
    {
        var report = new ImportReport(options.Mode);
        try { await Run(options, targetConnectionString, report); }
        catch (ImportValidationException ex) { report.Block(ex.Message, report.Stage); }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26)
        { report.Block("invalid-sqlite-database", "source"); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Provider, parser and file exceptions may contain a DSN, historical content or identities.
            var type = ex.GetBaseException();
            var code = type is MySqlException sql ? $"mysql-{sql.Number}" : type.GetType().Name;
            report.Block(code, report.Stage);
            report.ExitCode = 4;
        }
        return report;
    }

    private static async Task Run(ImportOptions options, string? targetConnectionString, ImportReport report)
    {
        var path = Path.GetFullPath(options.Source);
        MediaPlan.SafeAncestors(path);
        if (!File.Exists(path) || new[] { "-wal", "-journal", "-shm" }.Any(s => File.Exists(path + s)))
        {
            report.Block("standalone-sqlite-backup-required", "source");
            return;
        }
        using var original = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = new Uri(path).AbsoluteUri + "?immutable=1", Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        using var snapshot = new SqliteConnection("Data Source=:memory:");
        await original.OpenAsync();
        await snapshot.OpenAsync();
        original.BackupDatabase(snapshot);
        await original.CloseAsync();
        await using var source = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite(snapshot).Options);
        var config = new ConfigurationManager { ["Database:ExpectedName"] = options.Database, ["ConnectionStrings:LigaCupMySql"] = targetConnectionString };
        report.Stage = "target-identity";
        MySqlConnectionStringBuilder builder;
        try { builder = new(DatabaseConfiguration.GetMySqlConnectionString(config)) { Pooling = false }; }
        catch (InvalidOperationException) { report.Block("invalid-target-configuration-or-name", "target"); return; }
        await using var target = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(builder.ConnectionString).Options);
        await target.Database.OpenConnectionAsync();
        if (!target.Database.GetDbConnection().ServerVersion.StartsWith("8.4.", StringComparison.Ordinal)
            || (await Strings(target, "SELECT DATABASE()")).Single() != options.Database)
        {
            report.Block("mysql-identity-or-version", "target");
            return;
        }

        report.Stage = "preflight";
        var names = DatabaseSnapshot.ImportOrder.Select(t => target.Model.FindEntityType(t)!.GetTableName()!).ToHashSet();
        var sourceTables = await Strings(source, "SELECT name FROM sqlite_master WHERE type='table' AND name NOT GLOB 'sqlite_*'");
        var expectedSource = names.Append("__EFMigrationsHistory").ToHashSet();
        var history = (await source.Database.GetAppliedMigrationsAsync()).ToArray();
        var known = source.Database.GetMigrations().ToArray();
        var legacy = history.LastOrDefault() == "20261113000000_CommandReceipts" && history.SequenceEqual(known.Take(history.Length));
        var organizationSchema = history.LastOrDefault() == "20261212025446_OrganizationFoundation" && history.SequenceEqual(known.Take(history.Length));
        var commercialSchema = history.LastOrDefault() == "20261212064814_CommercialFoundation" && history.SequenceEqual(known.Take(history.Length));
        var organizerSchema = history.LastOrDefault() == "20261212184720_OrganizerPlanning" && history.SequenceEqual(known.Take(history.Length));
        var venueMapSchema = history.LastOrDefault() == "20261212204051_TournamentVenueMap" && history.SequenceEqual(known.Take(history.Length));
        var contactsSchema = history.LastOrDefault() == "20261213003340_IndependentTournamentContacts" && history.SequenceEqual(known.Take(history.Length));
        var registrationSchema = history.LastOrDefault() == "20261213021043_PublicTeamRegistration" && history.SequenceEqual(known.Take(history.Length));
        var allocationSchema = history.LastOrDefault() == "20261213030951_CategoryAllocation" && history.SequenceEqual(known.Take(history.Length));
        var managementSchema = history.LastOrDefault() == "20261213034231_OrganizerRegistrationManagement" && history.SequenceEqual(known.Take(history.Length));
        var hasAllocation = allocationSchema || managementSchema;
        var upgrade = hasAllocation || registrationSchema || legacy || organizationSchema || commercialSchema || organizerSchema || venueMapSchema || contactsSchema;
        if (upgrade && !hasAllocation) expectedSource.Remove("AllocationChange");
        if (upgrade && !hasAllocation && !registrationSchema) expectedSource.ExceptWith(["Registrations", "RegisteredTeams"]);
        var predatesOrganizer = legacy || organizationSchema || commercialSchema;
        if (predatesOrganizer) expectedSource.ExceptWith(["Venues", "VenueVersions"]);
        if (legacy || organizationSchema)
            expectedSource.ExceptWith(["Listings", "ParticipationOffering", "Contacts", "ListingContact"]);
        if (legacy) expectedSource.ExceptWith(["Organizations", "OrganizationMemberships"]);
        if (!expectedSource.SetEquals(sourceTables.Where(n => n != "__EFMigrationsLock")) || (!upgrade && !history.SequenceEqual(known)))
            report.Block("unsupported-sqlite-schema", "source");
        if (!(await Strings(source, "PRAGMA integrity_check")).SequenceEqual(["ok"])) report.Block("integrity-check", "source");
        if ((await Strings(source, "SELECT name FROM sqlite_master WHERE type IN ('view','trigger')")).Count > 0)
            report.Block("unexpected-source-view-or-trigger", "source");
        if (report.ExitCode != 0) return;
        if ((await Strings(source, "PRAGMA foreign_key_check")).Count != 0)
        {
            report.Block("foreign-key-check", "source");
            if (upgrade) return;
        }

        if (upgrade)
        {
            // SQLite rebuilds some tables during this upgrade. Reject unknown legacy columns before the rebuild.
            foreach (var type in DatabaseSnapshot.ImportOrder.Where(t => expectedSource.Contains(source.Model.FindEntityType(t)!.GetTableName()!)))
            {
                var entity = source.Model.FindEntityType(type)!;
                var columns = await Strings(source, $"SELECT name FROM pragma_table_info('{entity.GetTableName()}')");
                var expectedColumns = entity.GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                if (!hasAllocation && !registrationSchema && !contactsSchema && type == typeof(OrganizationContact)) expectedColumns.ExceptWith(["TournamentEligible", "TournamentDefault"]);
                if (!hasAllocation && !registrationSchema && !venueMapSchema && !contactsSchema && type == typeof(CommercialListing)) expectedColumns.Remove("ShowVenueMap");
                if (type == typeof(Team)) expectedColumns.Remove("SquadSize");
                if (type == typeof(CommercialListing)) expectedColumns.ExceptWith(["DefaultPricingModel", "DefaultSquadLimit"]);
                if (type == typeof(ParticipationOffering)) expectedColumns.ExceptWith(["PricingModel", "InheritSquadLimit", "SquadLimit"]);
                if (type == typeof(TeamRegistration)) expectedColumns.Remove("Source");
                if (type == typeof(RegisteredTeam)) expectedColumns.ExceptWith(["PricingModel", "PlayerCount", "UnitPriceMinor", "CorrectedPlayerCount"]);
                if (!managementSchema && type == typeof(AllocationChange)) expectedColumns.ExceptWith(["ActorId", "Action", "Detail"]);
                if (!managementSchema && type == typeof(RegisteredTeam)) expectedColumns.ExceptWith(["QueueTicket", "OriginalName", "OriginalCategory"]);
                if (!hasAllocation && type == typeof(RegisteredTeam)) expectedColumns.ExceptWith(["Allocation", "InitiallyWaiting", "SportingTeamId", "ReservedUtc", "ExpiresUtc", "OfferKeyHash"]);
                if (!hasAllocation && type == typeof(CommercialListing)) expectedColumns.ExceptWith(["DefaultWaitingList", "DefaultWaitingLimit", "DefaultOfferMinutes"]);
                if (!hasAllocation && type == typeof(ParticipationOffering)) expectedColumns.ExceptWith(["WaitingList", "InheritWaitingLimit", "WaitingLimit", "OfferMinutes"]);
                if (predatesOrganizer && type == typeof(Match)) expectedColumns.Remove("PitchLabel");
                if (predatesOrganizer && type == typeof(CommercialListing)) expectedColumns.ExceptWith(["VenueVersionId", "SelectedPitches", "DefaultFeeMinor", "DefaultCurrency", "DefaultCapacity", "WizardStep"]);
                if (predatesOrganizer && type == typeof(ParticipationOffering)) expectedColumns.ExceptWith(["InheritFee", "InheritCapacity", "PreparedCompetition"]);
                if (legacy && (type == typeof(Tournament) || type == typeof(CommandReceipt))) expectedColumns.Remove("OrganizationId");
                if (legacy && type == typeof(MatchEvent)) expectedColumns.Remove("TournamentId");
                if (!expectedColumns.SetEquals(columns)) report.Block("unexpected-legacy-columns", entity.GetTableName()!);
            }
            if (report.ExitCode != 0) return;
            await source.Database.MigrateAsync();
            report.Info("upgraded-in-memory-backup", "source");
        }
        var expected = await DatabaseSnapshot.ReadAsync(source, target, report, true);
        expected.ValidateRelationships(report);
        foreach (var type in target.Model.GetEntityTypes())
        foreach (var fk in type.GetForeignKeys())
        {
            var parent = expected.Tables.Single(t => t.Type == fk.PrincipalEntityType.ClrType);
            foreach (var row in expected.Tables.Single(t => t.Type == type.ClrType).Rows.Values)
            {
                var values = fk.Properties.Select(p => p.PropertyInfo!.GetValue(row)).ToArray();
                if (values.Any(v => v == null)) continue;
                if (!parent.Rows.TryGetValue(values[0]!, out var principal) ||
                    !fk.PrincipalKey.Properties.Select(p => p.PropertyInfo!.GetValue(principal)).SequenceEqual(values))
                    report.Block("missing-parent", type.GetTableName()!);
            }
        }
        await CheckLoginNames(target, expected, report);
        if (report.NormalizedTimestamps > 0) report.Warn("utc-truncated-to-microseconds", "datetime(6)");
        var media = new MediaPlan(options, report);
        media.Inventory(expected);
        foreach (var table in expected.Tables)
        {
            report.Tables[table.Name] = new(table.Rows.Count, table.Type == typeof(RefreshToken) ? 0 : table.Rows.Count);
            foreach (var c in table.Columns.Where(c => c.GetMaxLength() != null && c.ClrType == typeof(string)))
                if (table.Rows.Values.Any(r => c.PropertyInfo!.GetValue(r) is string s && s.EnumerateRunes().Count() > c.GetMaxLength()))
                    report.Block("target-length", table.Name + "." + c.Name);
        }
        report.Info("all-source-sessions-excluded", "RefreshTokens");
        if (report.ExitCode != 0) return;
        foreach (var (cup, counts) in expected.TournamentCounts())
            report.Tournaments[cup] = counts.ToDictionary(p => p.Key, p => new TableResult(p.Value, p.Value));

        var tables = await Strings(target, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()");
        if ((await Strings(target, "SELECT ROUTINE_NAME FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA=DATABASE()")).Count > 0
            || (await Strings(target, "SELECT EVENT_NAME FROM information_schema.EVENTS WHERE EVENT_SCHEMA=DATABASE()")).Count > 0)
            report.Block("unexpected-target-routine-or-event", "target");
        if ((await Strings(target, "SELECT TRIGGER_NAME FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE()")).Count > 0)
            report.Block("unexpected-target-triggers", "target");
        // MySQL on Windows normalizes table identifiers to lowercase. Keep exact checks on case-sensitive servers.
        var comparer = (await Strings(target, "SELECT @@lower_case_table_names")).Single() == "1"
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        if (tables.Count > 0 && (!names.Append("__EFMigrationsHistory").Append("LigaCupWriteLock").ToHashSet(comparer).SetEquals(tables)
            || !target.Database.GetMigrations().SequenceEqual(await target.Database.GetAppliedMigrationsAsync())))
            report.Block("unexpected-target-schema", "target");
        if (report.ExitCode != 0) return;
        if (tables.Count == 0)
        {
            if (options.Mode == ImportMode.Verify) { report.Block("missing-target-schema", "target"); return; }
            if (options.Mode == ImportMode.DryRun) { report.Info("would-create-schema", "target"); report.Stage = "complete"; return; }
            report.Stage = "create-target-schema";
            await target.Database.MigrateAsync();
        }

        report.Stage = "target-schema";
        if ((await Strings(target, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND (ENGINE IS NULL OR ENGINE <> 'InnoDB')")).Count > 0
            || (await Strings(target, "SELECT TABLE_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME <> '__EFMigrationsHistory' AND COLLATION_NAME <> 'utf8mb4_0900_bin'")).Count > 0)
        { report.Block("target-engine-or-collation", "target"); return; }
        foreach (var table in expected.Tables)
        {
            var columns = await Strings(target, $"SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='{table.Name}'");
            if (!columns.ToHashSet(StringComparer.Ordinal).SetEquals(table.Columns.Select(c => c.Name)))
                report.Block("unexpected-target-columns", table.Name);
        }
        if (report.ExitCode != 0) return;

        await using var transaction = await target.BeginWriteAsync();
        if (!(await Strings(target, "SELECT Id FROM LigaCupWriteLock ORDER BY Id")).SequenceEqual(["1"]))
        { report.Block("unexpected-target-lock-rows", "target"); return; }
        if (options.Mode != ImportMode.Verify)
        {
            foreach (var table in expected.Tables)
            {
                var count = int.Parse((await Strings(target, $"SELECT COUNT(*) FROM `{table.Name}`")).Single());
                report.Tables[table.Name] = report.Tables[table.Name] with { Actual = count };
                if (table.Type == typeof(Organization) && count == 1 && await target.Organizations.AnyAsync(o =>
                    o.Id == 1 && o.Slug == "ligacup-fodbold" && o.Name == "LigaCup Fodbold" && o.IsActive &&
                    o.Description == null && o.ContactEmail == null && o.CreatedAtUtc == new DateTime(2026, 12, 12)
                    && o.UpdatedAtUtc == o.CreatedAtUtc)) continue;
                if (count != 0) report.Block("target-has-data", table.Name);
            }
            if (report.ExitCode != 0) return;
            if (options.Mode == ImportMode.DryRun) { report.Stage = "complete"; return; }

            report.Stage = "import";
            // Replace only the pristine migration seed, inside the import transaction.
            await target.Organizations.Where(o => o.Id == 1).ExecuteDeleteAsync();
            foreach (var table in expected.Tables.Where(t => t.Type != typeof(RefreshToken)))
            {
                foreach (var batch in table.Rows.Values.Chunk(250))
                {
                    var copies = batch.Select(table.Copy).ToList();
                    // The initial home team points back into the tournament being imported.
                    // Restore that optional edge after both parents have their original IDs.
                    foreach (var cup in copies.OfType<Tournament>()) cup.FirstHomeTeamId = null;
                    target.AddRange(copies);
                    await target.SaveChangesAsync();
                    target.ChangeTracker.Clear();
                }
            }
            foreach (var cup in expected.Rows<Tournament>().Where(t => t.FirstHomeTeamId.HasValue))
                await target.Tournaments.Where(t => t.Id == cup.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.FirstHomeTeamId, cup.FirstHomeTeamId));
        }
        report.Stage = "reconcile";
        var actual = await DatabaseSnapshot.ReadAsync(target, target, report, false);
        foreach (var table in expected.Tables)
        {
            var imported = actual.Tables.Single(t => t.Type == table.Type);
            var counts = report.Tables[table.Name] with { Actual = imported.Rows.Count };
            report.Tables[table.Name] = counts;
            if (counts.Actual != counts.Expected) report.Block("row-count", table.Name);
            if (table.Type == typeof(RefreshToken)) continue;
            foreach (var (id, row) in table.Rows)
            {
                if (!imported.Rows.TryGetValue(id, out var item)) { report.Block("missing-id", table.Name); continue; }
                foreach (var c in table.Columns)
                    if (!Equals(c.PropertyInfo!.GetValue(row), c.PropertyInfo.GetValue(item)))
                        report.Block("field-mismatch", table.Name + "." + c.Name);
            }
        }
        if (report.ExitCode != 0) return;
        foreach (var (cup, counts) in actual.TournamentCounts())
        foreach (var (name, count) in counts)
        {
            var check = report.Tournaments[cup][name];
            report.Tournaments[cup][name] = check with { Actual = count };
            if (check.Expected != count) report.Block("tournament-count", $"{cup}/{name}");
        }
        await target.Database.ExecuteSqlRawAsync("SET SESSION information_schema_stats_expiry=0");
        foreach (var table in actual.Tables.Where(t => t.Type != typeof(CommandReceipt)))
        {
            var next = (await Strings(target, $"SELECT AUTO_INCREMENT FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='{table.Name}'")).Single();
            if (!long.TryParse(next, out var id) || id <= table.Rows.Keys.Cast<int>().DefaultIfEmpty().Max() || id > int.MaxValue)
                report.Block("invalid-next-id", table.Name);
        }
        await CheckTournamentResponses(source, target, expected, report);
        if (report.ExitCode != 0) return;
        report.Stage = "media";
        media.Transfer(options.Mode == ImportMode.Import);
        if (report.ExitCode != 0) return;
        if (options.Mode == ImportMode.Import)
        {
            report.Stage = "commit";
            await transaction!.CommitAsync();
            report.Committed = true;
        }
        report.Stage = "complete";
    }

    private static async Task CheckLoginNames(MySqlLigaCupContext target, DatabaseSnapshot source, ImportReport report)
    {
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        using var command = target.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT LOWER(CONVERT(@name USING utf8mb4) COLLATE utf8mb4_0900_bin)";
        var value = command.CreateParameter();
        value.ParameterName = "@name";
        command.Parameters.Add(value);
        foreach (var user in source.Rows<User>())
        foreach (var name in new[] { user.Username, user.Email }.OfType<string>())
        {
            value.Value = name;
            var folded = (string)(await command.ExecuteScalarAsync())!;
            if (names.TryGetValue(folded, out var owner) && owner != user.Id) report.Block("ambiguous-login", $"Users/{user.Id}");
            names[folded] = user.Id;
        }
    }

    private static async Task CheckTournamentResponses(LigaCupContext source, LigaCupContext target, DatabaseSnapshot expected, ImportReport report)
    {
        var left = new TournamentService(source);
        var right = new TournamentService(target);
        var time = DateTime.UtcNow;
        foreach (var t in expected.Rows<Tournament>())
        {
            var graph = (await left.LoadGraphAsync(t.Id))!;
            expected.Table<Tournament>().CopyTo(t, graph);
            foreach (var team in graph.Teams) expected.Table<Team>().CopyTo(expected.Table<Team>().Rows[team.Id], team);
            foreach (var m in graph.Matches)
            {
                expected.Table<Match>().CopyTo(expected.Table<Match>().Rows[m.Id], m);
                foreach (var team in new[] { m.HomeTeam, m.AwayTeam }.OfType<Team>())
                    expected.Table<Team>().CopyTo(expected.Table<Team>().Rows[team.Id], team);
            }
            var before = JsonSerializer.SerializeToNode(left.BuildDetail(graph, time));
            var after = JsonSerializer.SerializeToNode(right.BuildDetail((await right.LoadGraphAsync(t.Id))!, time));
            if (!JsonNode.DeepEquals(before, after)) report.Block("public-detail-mismatch", $"Tournaments/{t.Id}");
            else report.VerifiedTournamentResponses++;
        }
    }

    internal static async Task<List<string>> Strings(LigaCupContext db, string sql)
    {
        using DbCommand command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync()) values.Add(Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
        return values;
    }
}
