using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LigaCup.Infrastructure;

public sealed class MySqlLigaCupContext(DbContextOptions<MySqlLigaCupContext> options, TimeProvider? clock = null) : LigaCupContext(options, clock)
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        foreach (var type in model.Model.GetEntityTypes())
        {
            var table = model.Entity(type.ClrType);
            foreach (var property in type.GetProperties().Where(p => p.ClrType == typeof(string)))
                table.Property(property.Name).UseCollation("utf8mb4_0900_bin");
            foreach (var property in type.GetProperties().Where(p => (Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType) == typeof(DateTime)))
                table.Property(property.Name).HasColumnType("datetime(6)");
        }

        // Connector/NET reads DATE as DateTime. Preserve the submitted calendar day without timezone conversion.
        model.Entity<ClubEnquiry>().Property(e => e.PreferredDate)
            .HasConversion(d => d!.Value.ToDateTime(TimeOnly.MinValue), d => DateOnly.FromDateTime(d))
            .HasColumnType("date");
        model.Entity<Tournament>().Property(t => t.Rules).HasColumnType("longtext");
        model.Entity<Tournament>().Property(t => t.Parking).HasColumnType("longtext");
        model.Entity<CommandReceipt>().Property(r => r.Id).HasMaxLength(112);
        model.Entity<CommandReceipt>().Property(r => r.RequestHash).HasMaxLength(64);
        model.Entity<CommandReceipt>().Property(r => r.ContentType).HasMaxLength(255);
    }

    // Keep revisions in immediate write responses identical to the next database read.
    private void NormalizeTimestamps()
    {
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            foreach (var property in entry.Properties)
            {
                if ((entry.State == EntityState.Added || property.IsModified) && property.CurrentValue is DateTime value)
                {
                    var utc = AsUtc(value);
                    property.CurrentValue = utc.AddTicks(-(utc.Ticks % 10));
                }
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        NormalizeTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        NormalizeTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }
}

// Scaffolding and SQL script generation require no server or secrets.
public sealed class MySqlDesignFactory : IDesignTimeDbContextFactory<MySqlLigaCupContext>
{
    public MySqlLigaCupContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL().Options);
}
