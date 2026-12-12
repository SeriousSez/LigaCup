using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace LigaCup.Infrastructure.Configuration;

public sealed record HostedDatabase(string Name, string WebHost, string ApiHost, string Environment)
{
    public const string Server = "mysql23.unoeuro.com";
    public static HostedDatabase For(string environment) => environment switch
    {
        "Production" => new("ligacupfodbold_dk_db", "ligacupfodbold.dk", "api.ligacupfodbold.dk", environment),
        "Staging" => new("ligacupfodbold_dk_db_staging", "staging.ligacupfodbold.dk", "staging.api.ligacupfodbold.dk", environment),
        _ => throw new InvalidOperationException("Unknown release environment.")
    };

    public MySqlConnectionStringBuilder Validate(IConfiguration config)
    {
        if (DatabaseConfiguration.GetProvider(config) != DatabaseProvider.MySql || config["Database:ExpectedName"] != Name)
            throw new InvalidOperationException("Invalid hosted database selection.");
        var cs = new MySqlConnectionStringBuilder(DatabaseConfiguration.GetMySqlConnectionString(config));
        // The shared host's connection template may omit certificate verification.
        // Staging always opens its session with hostname and chain verification.
        if (Environment == "Staging") cs.SslMode = MySqlSslMode.VerifyFull;
        if (cs.Server != Server || cs.Port != 3306 || cs.SslMode != MySqlSslMode.VerifyFull || cs.Database != Name
            || cs.ConnectionProtocol != MySqlConnectionProtocol.Sockets)
            throw new InvalidOperationException("Hosted MySQL requires the expected TCP endpoint, database and verified TLS.");
        return cs;
    }

    public async Task CheckSession(MySqlLigaCupContext db)
    {
        await db.Database.OpenConnectionAsync();
        using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT DATABASE()";
        if (!Equals(await command.ExecuteScalarAsync(), Name) || !db.Database.GetDbConnection().ServerVersion.StartsWith("8.4.", StringComparison.Ordinal))
            throw new InvalidOperationException("Unexpected MySQL database or version.");
        command.CommandText = "SHOW SESSION STATUS LIKE 'Ssl_cipher'";
        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || string.IsNullOrWhiteSpace(reader.GetString(1)))
            throw new InvalidOperationException("MySQL TLS session missing.");
    }

    public static async Task<string[]> AppliedPrefix(MySqlLigaCupContext db)
    {
        var known = db.Database.GetMigrations().ToArray();
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        if (known.Length == 0 || !known.Take(applied.Length).SequenceEqual(applied))
            throw new InvalidOperationException("Unexpected migration history.");
        return applied;
    }

    public async Task<string> Ready(MySqlLigaCupContext db)
    {
        await CheckSession(db);
        var known = db.Database.GetMigrations().ToArray();
        if (!(await AppliedPrefix(db)).SequenceEqual(known)) throw new InvalidOperationException("Pending database migrations.");
        await db.Users.AsNoTracking().Select(u => u.Id).Take(1).ToListAsync();
        return known[^1];
    }
}
