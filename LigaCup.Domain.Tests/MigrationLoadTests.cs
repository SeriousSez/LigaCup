using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Xunit.Abstractions;

namespace LigaCup.Domain.Tests;

public class MigrationLoadTests(ITestOutputHelper output)
{
    private sealed class BenchmarkFactAttribute : LocalMigrationFactAttribute
    {
        public BenchmarkFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("LIGACUP_BENCHMARK") != "1") Skip = "Opt in on a dedicated local server.";
        }
    }

    [BenchmarkFact, Trait("Category", "Benchmark")]
    public async Task ConcurrentScoresReadsAndSignIns()
    {
        using var fixture = new MigrationFixture();
        using var mysql = new LocalMySqlDatabase();
        await using (var db = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>()
            .UseMySQL(mysql.ConnectionString).Options))
            await fixture.SeedGraph(db);
        using var app = new MigrationHost("MySql", mysql.ConnectionString, fixture.Key);
        using var client = app.CreateClient();
        using var anonymous = app.CreateClient();
        await Phase1ApiFactory.Login(client, MigrationFixture.Username, fixture.Password);
        using var warm = await anonymous.GetAsync("/api/tournaments/cup-100");
        warm.EnsureSuccessStatusCode();
        var samples = new ConcurrentBag<(string Name, double Ms, bool Ok)>();
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Worker(string name, int count, Func<Task<HttpResponseMessage>> send)
        {
            await ready.Task;
            for (var i = 0; i < count; i++)
            {
                var timer = Stopwatch.StartNew();
                using var response = await send();
                samples.Add((name, timer.Elapsed.TotalMilliseconds, response.IsSuccessStatusCode));
            }
        }

        int[] ids = [100, 200, 300];
        var jobs = ids.SelectMany(id => new[]
        {
            Worker("score", 12, () => client.PostAsync($"/api/live/matches/{id}/score/home/1", null)),
            Worker("read", 12, () => anonymous.GetAsync($"/api/tournaments/cup-{id}"))
        }).Append(Worker("login", 8, () => anonymous.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(MigrationFixture.Username, fixture.Password)))).ToArray();
        var before = await LockStats(mysql);
        var clock = Stopwatch.StartNew();
        ready.SetResult();
        await Task.WhenAll(jobs);
        clock.Stop();
        var after = await LockStats(mysql);
        output.WriteLine($"Requests {samples.Count}, seconds {clock.Elapsed.TotalSeconds:F2}, requests/s {samples.Count / clock.Elapsed.TotalSeconds:F2}, failures {samples.Count(s => !s.Ok)}");
        output.WriteLine($"InnoDB row lock waits {after.Waits - before.Waits}, cumulative wait ms {after.Ms - before.Ms}");
        foreach (var group in samples.GroupBy(s => s.Name).OrderBy(g => g.Key))
        {
            var times = group.Select(s => s.Ms).Order().ToArray();
            double Percentile(double p) => times[(int)Math.Ceiling(p * times.Length) - 1];
            output.WriteLine($"{group.Key} n={times.Length} p50={Percentile(.5):F1}ms p95={Percentile(.95):F1}ms max={times[^1]:F1}ms");
        }
        Assert.All(samples, s => Assert.True(s.Ok, s.Name));
        foreach (var id in ids)
        {
            var cup = (await anonymous.GetFromJsonAsync<TournamentDetailDto>($"/api/tournaments/cup-{id}", Phase1ApiFactory.Json))!;
            Assert.Equal(2 + 12, cup.Matches.Single(m => m.Id == id).HomeScore);
        }
    }

    private static async Task<(long Waits, long Ms)> LockStats(LocalMySqlDatabase db)
    {
        using var connection = new MySqlConnection(db.ConnectionString);
        await connection.OpenAsync();
        using var command = new MySqlCommand("SHOW GLOBAL STATUS WHERE Variable_name IN ('Innodb_row_lock_waits','Innodb_row_lock_time')", connection);
        using var reader = await command.ExecuteReaderAsync();
        var stats = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync()) stats.Add(reader.GetString(0), long.Parse(reader.GetString(1)));
        return (stats["Innodb_row_lock_waits"], stats["Innodb_row_lock_time"]);
    }
}
