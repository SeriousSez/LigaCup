using System.Text.Json;
using LigaCup.ApplicationService.Services;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

internal static class PublicationCommand
{
    // inventory sqlite FILE | reconcile sqlite FILE APPROVED.json
    // inventory Staging | reconcile Staging APPROVED.json
    public static async Task<int> Run(string[] args)
    {
        bool apply = args[0] == "reconcile";
        bool sqlite = args.Length >= 2 && args[1] == "sqlite";
        int expected = (sqlite ? 3 : 2) + (apply ? 1 : 0);
        if (args.Length != expected || (!sqlite && args[1] != "Staging")) return 2;
        var site = HostedDatabase.For("Staging");
        string target, origin;
        LigaCupContext db;
        if (sqlite)
        {
            var file = Path.GetFullPath(args[2]);
            target = "sqlite:" + file;
            origin = "http://localhost:4200";
            var connection = new SqliteConnectionStringBuilder { DataSource = file, Mode = apply ? SqliteOpenMode.ReadWrite : SqliteOpenMode.ReadOnly };
            db = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite(connection.ToString()).Options);
        }
        else
        {
            var config = new ConfigurationManager { ["Database:Provider"] = "MySql", ["Database:ExpectedName"] = site.Name,
                ["ConnectionStrings:LigaCupMySql"] = Environment.GetEnvironmentVariable("DB_CONNECTION") };
            var cs = site.Validate(config);
            target = site.Name;
            origin = "https://" + site.WebHost;
            db = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(cs.ConnectionString).Options);
        }
        await using (db)
        {
            if (db is MySqlLigaCupContext mysql)
            {
                await site.CheckSession(mysql);
                if (apply && Environment.GetEnvironmentVariable("APPROVED_MIGRATION") != await site.Ready(mysql))
                    throw new InvalidOperationException("Staging migration approval is required.");
            }
            var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
            if (!apply)
                Console.WriteLine(JsonSerializer.Serialize(await HistoricalPublication.Inventory(db, target, origin), json));
            else
            {
                var approval = JsonSerializer.Deserialize<PublicationPlan>(await File.ReadAllTextAsync(args[^1]), json)
                    ?? throw new InvalidOperationException("Empty approval.");
                Console.WriteLine(JsonSerializer.Serialize(new { published = await HistoricalPublication.Reconcile(db, approval, target, origin) }));
            }
        }
        return 0;
    }
}
