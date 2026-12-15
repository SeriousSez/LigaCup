using MySql.Data.MySqlClient;

namespace LigaCup.Domain.Tests;

internal sealed class LocalMySqlDatabase : IDisposable
{
    internal static bool Enabled => Environment.GetEnvironmentVariable("LIGACUP_TEST_MYSQL") == "1";

    private readonly string schema = $"ligacup_it_{Guid.NewGuid():N}";
    private readonly string bootstrap;
    internal string ConnectionString { get; }

    internal LocalMySqlDatabase()
    {
        var password = Environment.GetEnvironmentVariable("LIGACUP_MYSQL_TEST_PASSWORD");
        if (string.IsNullOrEmpty(password)) throw new InvalidOperationException("Set LIGACUP_MYSQL_TEST_PASSWORD for the local Compose test server.");
        var builder = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Port = uint.Parse(Environment.GetEnvironmentVariable("LIGACUP_MYSQL_TEST_PORT") ?? "33385"),
            Database = "ligacup_test",
            UserID = "ligacup_test",
            Password = password,
            CharacterSet = "utf8mb4", // Match the API client even on legacy latin1 database defaults.
            Pooling = false,
            SslMode = MySqlSslMode.Required
        };
        bootstrap = builder.ConnectionString;
        using var connection = new MySqlConnection(bootstrap);
        connection.Open();
        Assert.StartsWith("8.4.", connection.ServerVersion);
        using var create = new MySqlCommand($"CREATE DATABASE `{schema}` CHARACTER SET latin1 COLLATE latin1_swedish_ci", connection);
        create.ExecuteNonQuery();
        builder.Database = schema;
        ConnectionString = builder.ConnectionString;
    }

    public void Dispose()
    {
        using var connection = new MySqlConnection(bootstrap);
        connection.Open();
        using var drop = new MySqlCommand($"DROP DATABASE IF EXISTS `{schema}`", connection);
        drop.ExecuteNonQuery();
    }
}
