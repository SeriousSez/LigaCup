using System.Text.Json;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

try
{
    var model = new MySqlDesignFactory().CreateDbContext([]);
    using (model)
    {
        var migrations = model.Database.GetMigrations().ToArray();
        if (args is ["manifest"]) { Console.WriteLine(JsonSerializer.Serialize(migrations)); return 0; }
        if (args.Length != 3 || args[0] is not ("plan" or "apply")) return 2;
        var site = HostedDatabase.For(args[1]);
        var config = new ConfigurationManager
        {
            ["Database:Provider"] = "MySql", ["Database:ExpectedName"] = site.Name,
            ["ConnectionStrings:LigaCupMySql"] = Environment.GetEnvironmentVariable("DB_CONNECTION")
        };
        MySqlConnectionStringBuilder connection;
        try { connection = site.Validate(config); }
        catch (InvalidOperationException)
        {
            var supplied = new MySqlConnectionStringBuilder(config.GetConnectionString("LigaCupMySql"));
            Console.Error.WriteLine($"Staging/release connection policy: expected host={supplied.Server == HostedDatabase.Server}, " +
                $"port={supplied.Port == 3306}, database={supplied.Database == site.Name}, " +
                $"TCP={supplied.ConnectionProtocol == MySqlConnectionProtocol.Sockets}, verified TLS={supplied.SslMode == MySqlSslMode.VerifyFull}.");
            return 1;
        }
        connection.Pooling = false;
        if (args[2] != migrations[^1]) throw new InvalidOperationException();
        await using var db = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(connection.ConnectionString).Options);
        await site.CheckSession(db);
        using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT GET_LOCK(@lock, 15)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@lock";
        parameter.Value = "LigaCup.release." + site.Name;
        command.Parameters.Add(parameter);
        if (Convert.ToInt32(await command.ExecuteScalarAsync()) != 1) throw new InvalidOperationException();
        var applied = await HostedDatabase.AppliedPrefix(db);
        var pending = migrations.Skip(applied.Length).ToArray();
        command.CommandText = "SELECT @@character_set_server, @@collation_server";
        string charset, collation;
        using (var reader = await command.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync()) throw new InvalidOperationException();
            charset = reader.GetString(0);
            collation = reader.GetString(1);
        }
        command.CommandText = "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()";
        var tables = new HashSet<string>();
        using (var reader = await command.ExecuteReaderAsync()) while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        if (applied.Length == 0 && tables.Count != 0) throw new InvalidOperationException("Nonempty unversioned schema.");
        // Validate the operator's two designations before taking the site through an upgrade.
        var needsOwners = pending.Contains("20261212025453_OrganizationFoundation");
        if (needsOwners && applied.Length > 0) await OrganizationBootstrap.CheckHistoricalRelationshipsAsync(db);
        if (!needsOwners && applied.Contains("20261212025453_OrganizationFoundation"))
        {
            needsOwners = !await db.OrganizationMemberships.AnyAsync(m => m.Organization.Slug == "ligacup-fodbold" &&
                m.Role == LigaCup.Domain.Enums.OrganizationRole.Owner && m.IsActive && m.User.IsActive) ||
                !await db.Users.AnyAsync(u => u.IsActive && u.Role == LigaCup.Domain.Enums.UserRole.Admin);
        }
        var owner = Environment.GetEnvironmentVariable("BOOTSTRAP_OWNER_USER_ID");
        var platform = Environment.GetEnvironmentVariable("BOOTSTRAP_PLATFORM_ADMIN_USER_ID");
        if (needsOwners)
        {
            var fresh = applied.Length == 0 && tables.Count == 0;
            foreach (var value in new[] { owner, platform })
                if (!int.TryParse(value, out var id) || id <= 0 || (fresh ? id != 1 : !await db.Users.AnyAsync(u => u.Id == id && u.IsActive)))
                    throw new InvalidOperationException("Set both bootstrap account IDs to designated active users.");
        }
        if (args[0] == "plan")
        {
            var path = Environment.GetEnvironmentVariable("MYSQL_OPTION_FILE") ?? throw new InvalidOperationException();
            static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";
            var fileOptions = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) fileOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using var file = new FileStream(path, fileOptions);
            using var writer = new StreamWriter(file);
            writer.WriteLine("[client]");
            writer.WriteLine($"host={HostedDatabase.Server}\nport=3306\nprotocol=tcp\nssl-mode=VERIFY_IDENTITY\nssl-ca=/etc/ssl/certs/ca-certificates.crt");
            writer.WriteLine("user=" + Quote(connection.UserID));
            writer.WriteLine("password=" + Quote(connection.Password));
        }
        else
        {
            var backedUp = JsonSerializer.Deserialize<string[]>(Environment.GetEnvironmentVariable("BACKED_UP_MIGRATIONS") ?? "");
            if (Environment.GetEnvironmentVariable("APPROVED_MIGRATION") != migrations[^1]
                || backedUp is null || !backedUp.SequenceEqual(applied)) throw new InvalidOperationException();
            await db.Database.MigrateAsync();
            if (needsOwners)
            {
                await using var tx = await db.BeginWriteAsync();
                if (applied.Length == 0 && tables.Count == 0)
                    await LigaCup.ApplicationService.Security.InitialAccount.CreateAsync(db,
                        Environment.GetEnvironmentVariable("ADMIN_USERNAME"), Environment.GetEnvironmentVariable("ADMIN_PASSWORD"),
                        Environment.GetEnvironmentVariable("ADMIN_EMAIL"), Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
                await OrganizationBootstrap.AssignAsync(db, owner, platform, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
                await tx.CommitOwnedAsync();
            }
            await site.Ready(db);
        }
        Console.WriteLine(JsonSerializer.Serialize(new { database = site.Name, existing = tables.Count != 0, applied, pending, charset, collation, bootstrapOwnerId = needsOwners ? owner : null, bootstrapPlatformId = needsOwners ? platform : null }));
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetBaseException() is MySqlException sql ? $"Release database check failed (MySQL {sql.Number})." : "Release database identity, schema, approval or configuration check failed.");
    return 1;
}
