using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Infrastructure;

internal static class PaymentModel
{
    internal static void ProtectHistory(LigaCupContext db)
    {
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Deleted or EntityState.Modified))
        {
            if (e.Entity is PaymentOperation && e.State == EntityState.Modified &&
                e.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name == nameof(PaymentOperation.CompletedUtc)
                    && p.OriginalValue == null && p.CurrentValue != null)) continue;
            if (e.Entity is PaymentAttempt && e.State == EntityState.Modified &&
                e.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name is nameof(PaymentAttempt.State)
                    or nameof(PaymentAttempt.ReviewReason) or nameof(PaymentAttempt.OpenRegistrationId))) continue;
            if (e.Entity is MerchantConfiguration or RegistrationFinance or PaymentObligation or ObligationChange or
                PaymentAttempt or PaymentAllocation or PaymentOperation or PaymentMovement or PaymentEvent or PaymentReceipt or SimulatedResult)
                throw new InvalidOperationException("Financial history cannot be changed.");
        }
    }

    internal static void Configure(ModelBuilder model)
    {
        const DeleteBehavior keep = DeleteBehavior.Restrict;
        model.Entity<RegistrationConfirmation>().HasOne<Tournament>().WithOne()
            .HasForeignKey<RegistrationConfirmation>(p => p.TournamentId).OnDelete(keep);
        model.Entity<CheckoutRecovery>().HasOne<RegistrationFinance>().WithOne()
            .HasForeignKey<CheckoutRecovery>(r => r.RegistrationId).OnDelete(keep);

        var config = model.Entity<MerchantConfiguration>();
        config.HasOne<Organization>().WithMany().HasForeignKey(c => c.OrganizationId).OnDelete(keep);
        config.HasIndex(c => new { c.OrganizationId, c.Realm, c.Provider, c.Id });
        config.ToTable(t => t.HasCheckConstraint("CK_Merchant_Minutes", "ReservationMinutes BETWEEN 1 AND 1440"));

        var finance = model.Entity<RegistrationFinance>();
        finance.Property(f => f.RegistrationId).ValueGeneratedNever();
        finance.HasOne(f => f.Registration).WithOne().HasForeignKey<RegistrationFinance>(f => f.RegistrationId).OnDelete(keep);
        finance.HasMany(f => f.Obligations).WithOne().HasForeignKey(o => o.RegistrationId).OnDelete(keep);
        finance.HasMany(f => f.Attempts).WithOne().HasForeignKey(a => a.RegistrationId).OnDelete(keep);

        var obligation = model.Entity<PaymentObligation>();
        obligation.HasOne<RegisteredTeam>().WithMany().HasForeignKey(o => o.RegisteredTeamId).OnDelete(keep);
        obligation.HasIndex(o => o.RegisteredTeamId).IsUnique();
        obligation.HasMany(o => o.Changes).WithOne().HasForeignKey(c => c.ObligationId).OnDelete(keep);
        obligation.ToTable(t => t.HasCheckConstraint("CK_Obligation_Unit", "UnitPriceMinor > 0 AND length(Currency) = 3"));
        var changes = model.Entity<ObligationChange>();
        changes.HasIndex(c => new { c.ObligationId, c.Version }).IsUnique();
        changes.ToTable(t => t.HasCheckConstraint("CK_Change_Delta", "DeltaMinor <> 0 AND Quantity >= 0"));

        var attempt = model.Entity<PaymentAttempt>();
        attempt.HasIndex(a => a.ProviderReference).IsUnique();
        attempt.HasIndex(a => a.CheckoutToken).IsUnique();
        attempt.HasIndex(a => a.OpenRegistrationId).IsUnique();
        attempt.HasOne(a => a.Configuration).WithMany().HasForeignKey(a => a.ConfigurationId).OnDelete(keep);
        attempt.HasMany(a => a.Events).WithOne().HasForeignKey(e => e.AttemptId).OnDelete(keep);
        attempt.HasMany(a => a.Movements).WithOne().HasForeignKey(m => m.AttemptId).OnDelete(keep);
        attempt.HasMany(a => a.Allocations).WithOne().HasForeignKey(a => new { a.AttemptId, a.RegistrationId })
            .HasPrincipalKey(a => new { a.Id, a.RegistrationId }).OnDelete(keep);
        attempt.HasMany(a => a.Operations).WithOne().HasForeignKey(o => new { o.AttemptId, o.RegistrationId })
            .HasPrincipalKey(a => new { a.Id, a.RegistrationId }).OnDelete(keep);
        attempt.ToTable(t => t.HasCheckConstraint("CK_Attempt_Amount",
            "AmountMinor BETWEEN 1 AND 42949672940 AND length(Currency) = 3 AND (OpenRegistrationId IS NULL OR OpenRegistrationId = RegistrationId)"));

        var allocation = model.Entity<PaymentAllocation>();
        allocation.HasKey(a => new { a.AttemptId, a.ObligationId });
        allocation.HasOne<PaymentObligation>().WithMany().HasForeignKey(a => new { a.ObligationId, a.RegistrationId })
            .HasPrincipalKey(o => new { o.Id, o.RegistrationId }).OnDelete(keep);
        allocation.ToTable(t => t.HasCheckConstraint("CK_Allocation_Amount", "AmountMinor BETWEEN 1 AND 2147483647"));
        var movement = model.Entity<PaymentMovement>();
        movement.HasOne<PaymentAllocation>().WithMany().HasForeignKey(m => new { m.AttemptId, m.ObligationId }).OnDelete(keep);
        movement.HasIndex(m => new { m.TransactionReference, m.ObligationId, m.Kind }).IsUnique();
        movement.ToTable(t => t.HasCheckConstraint("CK_Movement_Amount", "AmountMinor BETWEEN 1 AND 2147483647"));
        var operation = model.Entity<PaymentOperation>();
        operation.HasIndex(o => new { o.RegistrationId, o.RequestKey }).IsUnique();
        operation.HasIndex(o => o.ProviderKey).IsUnique();
        operation.HasIndex(o => o.CompletedUtc);
        operation.ToTable(t => t.HasCheckConstraint("CK_Operation_Amount", "AmountMinor BETWEEN 1 AND 42949672940"));
        model.Entity<PaymentEvent>().HasIndex(e => e.EventKey).IsUnique();
        model.Entity<SimulatedResult>().HasIndex(r => r.ProviderReference);
    }
}
