using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Infrastructure;

internal static class CommercialModel
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<OrganizationVenue>().HasOne<Organization>().WithMany().HasForeignKey(v => v.OrganizationId);
        model.Entity<VenueVersion>().HasIndex(v => new { v.VenueId, v.Version }).IsUnique();
        model.Entity<CommercialListing>().HasOne(l => l.VenueVersion).WithMany().HasForeignKey(l => l.VenueVersionId).OnDelete(DeleteBehavior.Restrict);
        var listing = model.Entity<CommercialListing>();
        listing.HasOne(l => l.Tournament).WithOne().HasForeignKey<CommercialListing>(l => l.TournamentId);
        listing.HasMany(l => l.Offerings).WithOne().HasForeignKey(o => o.ListingId);
        listing.HasMany(l => l.Contacts).WithOne().HasForeignKey(c => c.ListingId);
        var offering = model.Entity<ParticipationOffering>();
        offering.HasOne(o => o.Competition).WithMany().HasForeignKey(o => o.CompetitionId).OnDelete(DeleteBehavior.Restrict);
        offering.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Offering_Price", "FeeMinor >= 0 AND length(Currency) = 3");
            t.HasCheckConstraint("CK_Offering_Capacity", "Capacity IS NULL OR Capacity >= 0");
            t.HasCheckConstraint("CK_Offering_Window", "ClosesUtc IS NULL OR OpensUtc IS NULL OR ClosesUtc > OpensUtc");
        });
        var registration = model.Entity<TeamRegistration>();
        registration.HasIndex(r => r.Reference).IsUnique();
        registration.HasIndex(r => r.OperationHash).IsUnique();
        registration.HasIndex(r => new { r.OrganizationId, r.TournamentId, r.CreatedUtc });
        registration.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        registration.HasOne<Tournament>().WithMany().HasForeignKey(r => r.TournamentId).OnDelete(DeleteBehavior.Restrict);
        registration.HasMany(r => r.Entries).WithOne(e => e.Registration).HasForeignKey(e => e.RegistrationId);
        model.Entity<RegisteredTeam>().HasOne<ParticipationOffering>().WithMany()
            .HasForeignKey(e => e.OfferingId).OnDelete(DeleteBehavior.SetNull);
        listing.Property(l => l.DefaultOfferMinutes).HasDefaultValue(1440);
        offering.Property(o => o.InheritWaitingLimit).HasDefaultValue(true);
        var entry = model.Entity<RegisteredTeam>();
        entry.HasOne<Team>().WithMany().HasForeignKey(e => e.SportingTeamId).OnDelete(DeleteBehavior.SetNull);
        entry.HasIndex(e => e.SportingTeamId).IsUnique();
        entry.HasIndex(e => e.QueueTicket);
        entry.HasIndex(e => e.OfferKeyHash).IsUnique();
        entry.HasIndex(e => new { e.OfferingId, e.Allocation, e.ExpiresUtc });
        entry.HasMany(e => e.History).WithOne().HasForeignKey(h => h.RegisteredTeamId);
        var contact = model.Entity<OrganizationContact>();
        contact.HasOne<Organization>().WithMany().HasForeignKey(c => c.OrganizationId);
        contact.HasIndex(c => new { c.OrganizationId, c.Email, c.Purpose }).IsUnique();
        var assignment = model.Entity<ListingContact>();
        assignment.HasOne<OrganizationContact>().WithMany().HasForeignKey(c => c.ContactId);
        assignment.HasIndex(c => new { c.ListingId, c.ContactId }).IsUnique();
    }
}
