using System.Text.Json;
using LigaCup.ApplicationService.Services;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

try
{
    if (args is ["seal-staging-stripe", var stripeRelease, var stripePath])
    {
        var root = Environment.GetEnvironmentVariable("JWT_KEY")!;
        var sealedKeys = StripeTestSettings.Seal(Environment.GetEnvironmentVariable("STRIPE_TEST")!, root, stripeRelease);
        _ = StripeTestSettings.Open(sealedKeys, root, stripeRelease);
        using var output = new FileStream(stripePath, FileMode.CreateNew, FileAccess.Write);
        output.Write(sealedKeys);
        return 0;
    }
    if (args is ["seal-staging-mail", var release, var sealedPath])
    {
        var mail = new StagingMailSettings
        {
            Mode = Environment.GetEnvironmentVariable("Email__Mode") ?? "",
            Password = Environment.GetEnvironmentVariable("Email__Password"),
            ProofKey = Environment.GetEnvironmentVariable("MailKeys__Current"),
            PreviousProofKey = Environment.GetEnvironmentVariable("MailKeys__Previous"),
            TriggerKey = Environment.GetEnvironmentVariable("Notifications__TriggerKey"),
            ExternalOnly = Environment.GetEnvironmentVariable("Notifications__ExternalOnly") == "true"
        };
        var key = Environment.GetEnvironmentVariable("JWT_KEY")!;
        if (mail.ProofKey == null || mail.TriggerKey == null || mail.ProofKey == key || mail.TriggerKey == key)
            throw new InvalidOperationException("Separate staging notification keys required.");
        var sealedMail = mail.Seal(key, release);
        _ = StagingMailSettings.Open(sealedMail, key, release);
        using var output = new FileStream(sealedPath, FileMode.CreateNew, FileAccess.Write);
        output.Write(sealedMail);
        return 0;
    }
    if (args.Length > 0 && args[0] is "inventory" or "reconcile") return await PublicationCommand.Run(args);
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
        PublicationPlan? classifications = null;
        string? publicationDigest = null;
        var origin = "https://" + site.WebHost;
        if (site.Environment == "Staging" && pending.Contains("20261212064836_CommercialFoundation") && tables.Contains("Tournaments"))
        {
            command.CommandText = "SELECT COUNT(*) FROM Tournaments";
            if (Convert.ToInt64(await command.ExecuteScalarAsync()) > 0)
            {
                var raw = Environment.GetEnvironmentVariable("STAGING_PUBLICATION_PLAN") ?? throw new InvalidOperationException("Missing reviewed inventory.");
                classifications = JsonSerializer.Deserialize<PublicationPlan>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                    ?? throw new InvalidOperationException("Empty publication plan.");
                var inventory = await HistoricalPublication.Inventory(db, site.Name, origin);
                HistoricalPublication.ApprovedResults(classifications, inventory);
                publicationDigest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)));
            }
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
            if (publicationDigest != Environment.GetEnvironmentVariable("BACKED_UP_PUBLICATION_DIGEST")) throw new InvalidOperationException("Publication approval changed after backup.");
            await db.Database.MigrateAsync();
            if (classifications != null) await HistoricalPublication.Reconcile(db, classifications, site.Name, origin);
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
        Console.WriteLine(JsonSerializer.Serialize(new { database = site.Name, existing = tables.Count != 0, applied, pending, charset, collation, publicationDigest, bootstrapOwnerId = needsOwners ? owner : null, bootstrapPlatformId = needsOwners ? platform : null }));
    }
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetBaseException() is MySqlException sql ? $"Release database check failed (MySQL {sql.Number})." : "Release database identity, schema, approval or configuration check failed.");
    return 1;
}
