using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LigaCup.Infrastructure;

public class LigaCupContext : DbContext
{
    public LigaCupContext(DbContextOptions<LigaCupContext> options, TimeProvider? clock = null) : base(options) => CapacityClock = clock ?? TimeProvider.System;
    protected LigaCupContext(DbContextOptions options, TimeProvider? clock = null) : base(options) => CapacityClock = clock ?? TimeProvider.System;
    public TimeProvider CapacityClock { get; }
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PaymentModel.ProtectHistory(this);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PaymentModel.ProtectHistory(this);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// SQLite hands dates back with an unspecified kind, which JSON then serialises without a
    /// trailing Z. Browsers read that as local time, so the match clock would drift by the
    /// timezone offset. Tagging every date as UTC on read keeps the wire format unambiguous.
    /// </summary>
    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        value => AsUtc(value),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        value => value.HasValue ? AsUtc(value.Value) : value,
        value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);

    protected static DateTime AsUtc(DateTime value) => value.Kind == DateTimeKind.Local
        ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();

        base.ConfigureConventions(configurationBuilder);
    }

    // Set only by private HTTP authorization. Public reads and the offline importer use the full graph.
    public int? ActorId { get; set; }
    public int? OrganizationScope { get; set; }
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();
    public DbSet<CommandReceipt> CommandReceipts => Set<CommandReceipt>();
    public DbSet<MatchDuty> Duties => Set<MatchDuty>();
    public DbSet<SportingEntry> SportingEntries => Set<SportingEntry>();

    public DbSet<OrganizationVenue> Venues => Set<OrganizationVenue>();
    public DbSet<VenueVersion> VenueVersions => Set<VenueVersion>();
    public DbSet<TeamRegistration> Registrations => Set<TeamRegistration>();
    public DbSet<RegisteredTeam> RegisteredTeams => Set<RegisteredTeam>();
    public DbSet<CommercialListing> Listings => Set<CommercialListing>();
    public DbSet<OrganizationContact> Contacts => Set<OrganizationContact>();
    public DbSet<ClubEnquiry> Enquiries => Set<ClubEnquiry>();
    public IQueryable<Tournament> PublishedTournaments => Tournaments.Where(t => Listings.Any(l => l.TournamentId == t.Id && l.Publication == PublicationState.Published) && Organizations.Any(o => o.Id == t.OrganizationId && o.IsActive));

    public DbSet<Tournament> Tournaments => Set<Tournament>();
    public DbSet<TournamentGroup> Groups => Set<TournamentGroup>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<MatchEvent> MatchEvents => Set<MatchEvent>();
    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();
    public DbSet<ManagedTeam> ManagedTeams => Set<ManagedTeam>();
    public DbSet<TeamMembership> TeamMemberships => Set<TeamMembership>();
    public DbSet<ProfileRevision> ProfileRevisions => Set<ProfileRevision>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AccountAction> AccountActions => Set<AccountAction>();
    public IQueryable<User> AvailableUsers
    {
        get
        {
            var now = CapacityClock.GetUtcNow().UtcDateTime;
            return Users.Where(u => u.IsActive && u.BannedUtc == null && u.ClosedUtc == null &&
                (u.SuspendedUntilUtc == null || u.SuspendedUntilUtc <= now));
        }
    }
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        CommercialModel.Configure(modelBuilder);
        modelBuilder.Entity<AccountAction>().HasIndex(a => new { a.UserId, a.Id });
        var duty = modelBuilder.Entity<MatchDuty>();
        duty.HasIndex(d => new { d.TournamentId, d.Email }).IsUnique();
        duty.HasIndex(d => new { d.UserId, d.TournamentId }).IsUnique();
        duty.HasIndex(d => d.Digest).IsUnique();
        duty.HasOne(d => d.User).WithMany().OnDelete(DeleteBehavior.Restrict);
        duty.HasOne(d => d.Tournament).WithMany().OnDelete(DeleteBehavior.Cascade);
        duty.HasMany(d => d.Pitches).WithOne().HasForeignKey(p => p.MatchDutyId);
        modelBuilder.Entity<DutyPitch>().HasKey(p => new { p.MatchDutyId, p.Code });
        duty.HasMany(d => d.Fixtures).WithOne().HasForeignKey(f => new { f.MatchDutyId, f.TournamentId })
            .HasPrincipalKey(d => new { d.Id, d.TournamentId });
        var fixture = modelBuilder.Entity<DutyFixture>();
        fixture.HasKey(f => new { f.MatchDutyId, f.MatchId });
        fixture.HasOne<Match>().WithMany().HasForeignKey(f => new { f.MatchId, f.TournamentId })
            .HasPrincipalKey(m => new { m.Id, m.TournamentId }).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SportingEntry>().HasIndex(e => new { e.OrganizationId, e.TournamentId, e.Id });
        PaymentModel.Configure(modelBuilder);
        var enquiry = modelBuilder.Entity<ClubEnquiry>();
        enquiry.HasOne<Organization>().WithMany().HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        enquiry.HasIndex(e => new { e.OrganizationId, e.RequestDigest }).IsUnique();
        enquiry.HasIndex(e => new { e.OrganizationId, e.ContentDigest, e.CreatedUtc });
        enquiry.HasIndex(e => new { e.OrganizationId, e.Status, e.CreatedUtc });
        enquiry.HasIndex(e => new { e.OrganizationId, e.CreatedUtc });
        var mail = modelBuilder.Entity<Notification>();
        mail.HasIndex(n => n.EnquiryReference);
        mail.HasIndex(n => n.EventKey).IsUnique();
        mail.HasIndex(n => new { n.State, n.NextUtc });
        mail.HasIndex(n => new { n.OrganizationId, n.CreatedUtc });
        mail.HasIndex(n => new { n.UserId, n.Kind });
        mail.HasIndex(n => n.ExpiresUtc);
        modelBuilder.Entity<DeliveryAttempt>().HasOne<Notification>().WithMany()
            .HasForeignKey(a => a.NotificationId).OnDelete(DeleteBehavior.Cascade);
        var receipt = modelBuilder.Entity<PaymentReceipt>();
        receipt.HasIndex(r => r.FirstMovementId).IsUnique();
        receipt.HasOne<PaymentMovement>().WithMany().HasForeignKey(r => r.FirstMovementId).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<TeamRegistration>().WithMany().HasForeignKey(r => r.RegistrationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MailPreference>().HasKey(p => new { p.OrganizationId, p.TournamentId });
        modelBuilder.Entity<JobLease>();
        modelBuilder.Entity<ReconciliationCheck>().Property(c => c.AttemptId).ValueGeneratedNever();
        modelBuilder.Entity<AccountToken>().HasIndex(t => new { t.UserId, t.Purpose, t.IssuedUtc });
        modelBuilder.Entity<ManagedTeam>().HasIndex(t => t.CreationKey).IsUnique();
        var membership = modelBuilder.Entity<TeamMembership>();
        membership.HasKey(m => new { m.ManagedTeamId, m.UserId });
        membership.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
        membership.HasOne(m => m.Team).WithMany(t => t.Members).HasForeignKey(m => m.ManagedTeamId).OnDelete(DeleteBehavior.Restrict);
        var revision = modelBuilder.Entity<ProfileRevision>();
        revision.HasKey(r => new { r.ManagedTeamId, r.Version });
        revision.HasOne<ManagedTeam>().WithMany(t => t.History).HasForeignKey(r => r.ManagedTeamId).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<User>().WithMany().HasForeignKey(r => r.ActorId).OnDelete(DeleteBehavior.Restrict);
        var entry = modelBuilder.Entity<RegisteredTeam>();
        entry.HasOne<ManagedTeam>().WithMany().HasForeignKey(e => e.ManagedTeamId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<User>().WithMany().HasForeignKey(e => e.SubmittedById).OnDelete(DeleteBehavior.Restrict);
        entry.HasIndex(e => e.ActiveTeamCategory).IsUnique();
        modelBuilder.Entity<Organization>(entity =>
        {
            entity.Property(o => o.Name).HasMaxLength(120);
            entity.Property(o => o.Slug).HasMaxLength(120);
            entity.Property(o => o.ContactEmail).HasMaxLength(200);
            entity.Property(o => o.Description).HasMaxLength(2000);
            entity.HasIndex(o => o.Slug).IsUnique();
        });
        modelBuilder.Entity<OrganizationMembership>(entity =>
        {
            entity.HasIndex(m => new { m.OrganizationId, m.UserId }).IsUnique();
            entity.HasOne(m => m.Organization).WithMany().HasForeignKey(m => m.OrganizationId);
            entity.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId);
        });
        modelBuilder.Entity<Tournament>().HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CommandReceipt>().HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Tournament>().HasQueryFilter(t => OrganizationScope == null || t.OrganizationId == OrganizationScope);
        modelBuilder.Entity<TournamentGroup>().HasQueryFilter(g => OrganizationScope == null || g.Tournament!.OrganizationId == OrganizationScope);
        modelBuilder.Entity<Team>().HasQueryFilter(t => OrganizationScope == null || t.Tournament!.OrganizationId == OrganizationScope);
        modelBuilder.Entity<Player>().HasQueryFilter(p => OrganizationScope == null || p.Team!.Tournament!.OrganizationId == OrganizationScope);
        modelBuilder.Entity<Match>().HasQueryFilter(m => OrganizationScope == null || m.Tournament!.OrganizationId == OrganizationScope);
        modelBuilder.Entity<MatchEvent>().HasQueryFilter(e => OrganizationScope == null || e.Match!.Tournament!.OrganizationId == OrganizationScope);

        modelBuilder.Entity<Tournament>(entity =>
        {
            entity.Property(tournament => tournament.Id).ValueGeneratedOnAdd();
            entity.Property(tournament => tournament.Name).HasMaxLength(120).IsRequired();
            entity.Property(tournament => tournament.Slug).HasMaxLength(120).IsRequired();
            entity.Property(tournament => tournament.Description).HasMaxLength(2000);
            entity.Property(tournament => tournament.Rules).HasMaxLength(20000);
            entity.Property(tournament => tournament.Parking).HasMaxLength(20000);
            entity.Property(tournament => tournament.Location).HasMaxLength(160);
            entity.Property(tournament => tournament.TournamentDateUtc);
            entity.Property(tournament => tournament.TiebreakerOrder).HasMaxLength(400);
            entity.Property(tournament => tournament.MatchIntervalMinutes);
            entity.Property(tournament => tournament.PlayerRegistrationMode);
            entity.Property(tournament => tournament.MatchesPerTimeSlot);
            entity.Property(tournament => tournament.ShowMatchTimesOnly).HasDefaultValue(true);
            entity.Property(tournament => tournament.HideMatchAddresses).HasDefaultValue(false);
            entity.Property(tournament => tournament.FirstHomeTeamId);
            entity.HasIndex(tournament => tournament.Slug).IsUnique();
        });

        modelBuilder.Entity<TournamentGroup>(entity =>
        {
            entity.Property(group => group.Name).HasMaxLength(60).IsRequired();
            entity.HasOne(group => group.Tournament)
                .WithMany(tournament => tournament.Groups)
                .HasForeignKey(group => group.TournamentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.Property(team => team.Name).HasMaxLength(120).IsRequired();
            entity.Property(team => team.ShortName).HasMaxLength(10);
            entity.Property(team => team.ColorHex).HasMaxLength(9);
            entity.Property(team => team.LogoUrl).HasMaxLength(500);
            entity.Property(team => team.Manager).HasMaxLength(120);

            entity.HasOne(team => team.Tournament)
                .WithMany(tournament => tournament.Teams)
                .HasForeignKey(team => team.TournamentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(team => team.Group)
                .WithMany(group => group.Teams)
                .HasForeignKey(team => team.GroupId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(team => new { team.TournamentId, team.Name }).IsUnique();
        });

        modelBuilder.Entity<Player>(entity =>
        {
            entity.Property(player => player.Name).HasMaxLength(120).IsRequired();
            entity.Property(player => player.Position).HasMaxLength(40);

            entity.HasOne(player => player.Team)
                .WithMany(team => team.Players)
                .HasForeignKey(player => player.TeamId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Match>(entity =>
        {
            entity.Property(match => match.Venue).HasMaxLength(160);
            entity.Property(match => match.Notes).HasMaxLength(1000);
            entity.Property(match => match.HomePlaceholder).HasMaxLength(80);
            entity.Property(match => match.AwayPlaceholder).HasMaxLength(80);

            entity.HasOne(match => match.Tournament)
                .WithMany(tournament => tournament.Matches)
                .HasForeignKey(match => match.TournamentId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(match => match.Group)
                .WithMany(group => group.Matches)
                .HasForeignKey(match => match.GroupId)
                .OnDelete(DeleteBehavior.SetNull);

            // Restricted so deleting a team never silently wipes match history.
            entity.HasOne(match => match.HomeTeam)
                .WithMany()
                .HasForeignKey(match => new { match.HomeTeamId, match.TournamentId })
                .HasPrincipalKey(team => new { team.Id, team.TournamentId })
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(match => match.AwayTeam)
                .WithMany()
                .HasForeignKey(match => new { match.AwayTeamId, match.TournamentId })
                .HasPrincipalKey(team => new { team.Id, team.TournamentId })
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(match => new { match.TournamentId, match.Stage, match.Round });
        });

        modelBuilder.Entity<MatchEvent>(entity =>
        {
            entity.Property(matchEvent => matchEvent.Note).HasMaxLength(300);

            entity.HasOne(matchEvent => matchEvent.Match)
                .WithMany(match => match.Events)
                .HasForeignKey(e => new { e.MatchId, e.TournamentId })
                .HasPrincipalKey(m => new { m.Id, m.TournamentId })
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(matchEvent => matchEvent.Team)
                .WithMany()
                .HasForeignKey(e => new { e.TeamId, e.TournamentId })
                .HasPrincipalKey(t => new { t.Id, t.TournamentId })
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(matchEvent => matchEvent.Player)
                .WithMany()
                .HasForeignKey(matchEvent => matchEvent.PlayerId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Tournament>().HasOne<Team>().WithMany()
            .HasForeignKey(t => new { t.FirstHomeTeamId, t.Id }).HasPrincipalKey(t => new { t.Id, t.TournamentId })
            .OnDelete(DeleteBehavior.NoAction);

        // The original single-column group/player references retain ON DELETE SET NULL.
        // These additional keys reject relationships with an otherwise valid ID from a different tournament or team.
        modelBuilder.Entity<Team>().HasOne<TournamentGroup>().WithMany()
            .HasForeignKey(t => new { t.GroupId, t.TournamentId }).HasPrincipalKey(g => new { g.Id, g.TournamentId })
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<Match>().HasOne<TournamentGroup>().WithMany()
            .HasForeignKey(m => new { m.GroupId, m.TournamentId }).HasPrincipalKey(g => new { g.Id, g.TournamentId })
            .OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<MatchEvent>().HasOne<Player>().WithMany()
            .HasForeignKey(e => new { e.PlayerId, e.TeamId }).HasPrincipalKey(p => new { p.Id, p.TeamId })
            .OnDelete(DeleteBehavior.NoAction);

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(user => user.Username).HasMaxLength(80).IsRequired();
            entity.Property(u => u.FirstName).HasMaxLength(60);
            entity.Property(u => u.LastName).HasMaxLength(60);
            entity.Property(u => u.Phone).HasMaxLength(40);
            entity.Property(u => u.AppearanceMode).HasMaxLength(8);
            entity.Property(u => u.ColourTheme).HasMaxLength(16);
            entity.Property(u => u.EmailKey).HasMaxLength(200);
            entity.HasIndex(u => u.EmailKey).IsUnique();
            entity.Property(user => user.Email).HasMaxLength(200);
            entity.Property(user => user.PasswordHash).HasMaxLength(400).IsRequired();
            entity.HasIndex(user => user.Username).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.Property(token => token.TokenHash).HasMaxLength(200).IsRequired();
            entity.HasIndex(token => token.TokenHash).IsUnique();

            entity.HasOne(token => token.User)
                .WithMany(user => user.RefreshTokens)
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        base.OnModelCreating(modelBuilder);
    }
}

// Keep SQLite migration scaffolding independent of host settings and physical database files.
public sealed class SqliteDesignFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<LigaCupContext>
{
    public LigaCupContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite().Options);
}
