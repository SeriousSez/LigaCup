using System.Data;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class MySqlTransactionTests
{
    private sealed class LocalMySqlFactAttribute : FactAttribute
    {
        public LocalMySqlFactAttribute()
        {
            if (!LocalMySqlDatabase.Enabled) Skip = "Requires the explicit local MySQL integration run.";
        }
    }

    [LocalMySqlFact]
    public async Task InnoDbDeadlockIsRecognizedAndVictimLosesAllItsWrites()
    {
        using var factory = new Phase1ApiFactory();
        await factory.SeedTournament();
        await factory.InDb(left => factory.InDb(async right =>
        {
            // Simulate two external writers that do not participate in the API writer lock.
            await using var a = await left.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using var b = await right.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await left.Database.ExecuteSqlRawAsync("UPDATE Teams SET Manager = 'left' WHERE Id = 10");
            await right.Database.ExecuteSqlRawAsync("UPDATE Teams SET Manager = 'right' WHERE Id = 11");
            var cross = await Task.WhenAll(
                Record.ExceptionAsync(() => left.Database.ExecuteSqlRawAsync("UPDATE Teams SET Manager = 'left' WHERE Id = 11")),
                Record.ExceptionAsync(() => right.Database.ExecuteSqlRawAsync("UPDATE Teams SET Manager = 'right' WHERE Id = 10")));
            var error = Assert.IsType<MySqlException>(Assert.Single(cross, ex => ex is not null));
            Assert.Equal(1213, error.Number);
            Assert.True(WriteTransaction.IsLockFailure(error));
            var survivor = cross[0] is null ? a : b;
            await survivor.CommitAsync();
            var winner = cross[0] is null ? "left" : "right";
            await factory.InDb(async reader => Assert.Equal(new[] { winner, winner },
                await reader.Teams.Where(t => t.Id == 10 || t.Id == 11).Select(t => t.Manager).ToArrayAsync()));
        }));
    }

    [LocalMySqlFact]
    public async Task LockTimeoutRollsBackBeforeBusinessWorkAndConnectionCanRetry()
    {
        using var factory = new Phase1ApiFactory();
        await factory.InDb(async holder =>
        {
            await using var held = await holder.BeginWriteAsync();
            await factory.InDb(async contender =>
            {
                await contender.Database.OpenConnectionAsync();
                await contender.Database.ExecuteSqlRawAsync("SET SESSION innodb_lock_wait_timeout = 1");
                var started = System.Diagnostics.Stopwatch.StartNew();
                var error = await Assert.ThrowsAsync<MySqlException>(() => contender.BeginWriteAsync());
                Assert.Equal(1205, error.Number);
                Assert.True(started.Elapsed >= TimeSpan.FromSeconds(2)); // More than one acquisition attempt
                Assert.Null(contender.Database.CurrentTransaction);
                await held!.RollbackAsync();
                await using var next = await contender.BeginWriteAsync();
                Assert.Empty(await contender.CommandReceipts.ToListAsync());
                await next!.CommitAsync();
            });
        });
    }
}
