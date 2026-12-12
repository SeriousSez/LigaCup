using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace LigaCup.Infrastructure.Configuration;

public enum DatabaseProvider { Sqlite, MySql }

public static class DatabaseConfiguration
{
    public static DatabaseProvider GetProvider(IConfiguration configuration) =>
        configuration["Database:Provider"]?.Trim().ToLowerInvariant() switch
        {
            "mysql" => DatabaseProvider.MySql,
            "sqlite" => DatabaseProvider.Sqlite,
            _ => throw new InvalidOperationException("Set Database:Provider to MySql or Sqlite.")
        };

    public static string GetMySqlConnectionString(IConfiguration configuration, bool enforceVerifiedTls = false)
    {
        const string message = "Set ConnectionStrings:LigaCupMySql with an explicit server, database, user and password.";
        var value = configuration.GetConnectionString("LigaCupMySql");
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException(message);

        MySqlConnectionStringBuilder builder;
        try { builder = new(value); }
        catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidCastException or OverflowException or KeyNotFoundException or NotSupportedException)
        {
            // Parser messages can include the supplied option value.
            throw new InvalidOperationException(message);
        }
        if (!builder.ContainsKey("server") || string.IsNullOrWhiteSpace(builder.Server)
            || string.IsNullOrWhiteSpace(builder.Database) || string.IsNullOrWhiteSpace(builder.UserID)
            || string.IsNullOrEmpty(builder.Password) || builder.Server.Contains(',') || builder.DnsSrv)
            throw new InvalidOperationException(message);
        var loopback = string.Equals(builder.Server, "localhost", StringComparison.OrdinalIgnoreCase)
            || (System.Net.IPAddress.TryParse(builder.Server, out var address) && System.Net.IPAddress.IsLoopback(address));
        if (enforceVerifiedTls) builder.SslMode = MySqlSslMode.VerifyFull;
        if (!loopback && builder.SslMode != MySqlSslMode.VerifyFull)
            throw new InvalidOperationException("Set SslMode=VerifyFull for a remote MySQL server.");
        var expectedDatabase = configuration["Database:ExpectedName"];
        if (expectedDatabase is not null && !string.Equals(expectedDatabase, builder.Database, StringComparison.Ordinal))
            throw new InvalidOperationException("The selected MySQL database differs from Database:ExpectedName.");
        builder.CharacterSet = "utf8mb4";
        builder.PersistSecurityInfo = false;
        return builder.ConnectionString;
    }

    public static string GetSqliteConnectionString(IConfiguration configuration)
    {
        var builder = new SqliteConnectionStringBuilder(configuration.GetConnectionString("LigaCupSqlite"));
        if (string.IsNullOrWhiteSpace(builder.DataSource))
            throw new InvalidOperationException("Set ConnectionStrings:LigaCupSqlite with an explicit data source.");
        if (builder.DataSource == ":memory:" || builder.Mode == SqliteOpenMode.Memory) return builder.ToString();

        var path = Path.GetFullPath(builder.DataSource);
        if (!Path.IsPathRooted(builder.DataSource))
        {
            // Older versions also probed these locations. Require an explicit choice if data exists there.
            var fallbackRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(fallbackRoot)) fallbackRoot = Path.GetTempPath();
            string[] oldPaths = [Path.Combine(AppContext.BaseDirectory, builder.DataSource),
                Path.Combine(fallbackRoot, "LigaCup", Path.GetFileName(path))];
            if (oldPaths.Any(old => !Path.GetFullPath(old).Equals(path, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) && File.Exists(old)))
                throw new InvalidOperationException("A legacy SQLite database exists at another location. Set an absolute LigaCupSqlite data source.");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        builder.DataSource = path;
        return builder.ToString();
    }
}
