using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;

namespace LigaCup.Infrastructure;

public static class WriteTransaction
{
    public static async Task<IDbContextTransaction?> BeginWriteAsync(this LigaCupContext db, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is not null) return null;
        if (db is not MySqlLigaCupContext) return await db.Database.BeginTransactionAsync(ct);

        // A locked InnoDB row replaces SQLite's immediate writer reservation. Every app
        // instance takes it before reading a receipt, revision, score or refresh token.
        for (var attempt = 1; ; attempt++)
        {
            var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            try
            {
                var rows = await db.Database.SqlQueryRaw<int>(
                    "SELECT Id AS Value FROM LigaCupWriteLock WHERE Id = 1 FOR UPDATE").ToListAsync(ct);
                if (rows.Count != 1) throw new InvalidOperationException("The database write lock row is missing.");
                return transaction;
            }
            catch (Exception ex)
            {
                await transaction.DisposeAsync();
                if (attempt >= 3 || !IsLockFailure(ex)) throw;
                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt), ct);
            }
        }
    }

    public static bool IsLockFailure(Exception error) =>
        error.GetBaseException() is MySqlException { Number: 1205 or 1213 };

    public static Task CommitOwnedAsync(this IDbContextTransaction? transaction, CancellationToken ct = default) =>
        transaction?.CommitAsync(ct) ?? Task.CompletedTask;
}
