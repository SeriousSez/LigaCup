using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum RegistrationSource { Online, Manual }
public enum RegistrationStatus { Submitted, Accepted, Cancelled, Declined }

public enum AllocationStatus { Submitted, Waiting, Offered, Accepted, Cancelled, Declined, Expired, CheckoutReserved }

public sealed class AllocationChange
{
    public int Id { get; set; }
    public int? ActorId { get; set; }
    [MaxLength(32)] public string? Action { get; set; }
    [MaxLength(1000)] public string? Detail { get; set; }
    public int RegisteredTeamId { get; set; }
    public AllocationStatus Status { get; set; }
    public DateTime AtUtc { get; set; }
}

public sealed class TeamRegistration
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public int TournamentId { get; set; }
    [MaxLength(32)] public required string Reference { get; set; }
    [MaxLength(64)] public required string OperationHash { get; set; }
    [MaxLength(64)] public required string RequestHash { get; set; }
    [MaxLength(120)] public required string Club { get; set; }
    [MaxLength(80)] public required string Country { get; set; }
    [MaxLength(80)] public string? ClubIdentifier { get; set; }
    [MaxLength(120)] public required string ContactName { get; set; }
    [MaxLength(200)] public required string Email { get; set; }
    [MaxLength(40)] public required string Phone { get; set; }
    [MaxLength(1000)] public string? Notes { get; set; }
    // Immutable public event information and organizer contact addresses shown at submission.
    public required string EventSnapshot { get; set; }
    [MaxLength(2)] public string? Language { get; set; }
    public RegistrationSource Source { get; set; }
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Submitted;
    public DateTime CreatedUtc { get; set; }
    public DateTime ModifiedUtc { get; set; }
    public List<RegisteredTeam> Entries { get; set; } = [];
}

public sealed class RegisteredTeam
{
    public int Id { get; set; }
    public int? ManagedTeamId { get; set; }
    public int? SubmittedById { get; set; }
    public string? ProfileSnapshot { get; set; }
    // Null on terminal entries so a new application can follow cancellation.
    [MaxLength(48)] public string? ActiveTeamCategory { get; set; }
    public int RegistrationId { get; set; }
    public TeamRegistration Registration { get; set; } = null!;
    public AllocationStatus Allocation { get; set; }
    public bool InitiallyWaiting { get; set; }
    public long? QueueTicket { get; set; }
    [MaxLength(120)] public string? OriginalName { get; set; }
    [MaxLength(120)] public string? OriginalCategory { get; set; }
    public int? SportingTeamId { get; set; }
    public DateTime? ReservedUtc { get; set; }
    public DateTime? ExpiresUtc { get; set; }
    [MaxLength(64)] public string? OfferKeyHash { get; set; }
    public List<AllocationChange> History { get; set; } = [];
    public int? OfferingId { get; set; }
    [MaxLength(120)] public required string Category { get; set; }
    [MaxLength(120)] public required string Name { get; set; }
    // Original receipt fields remain immutable, including on correction and transfer.
    public PricingModel PricingModel { get; set; }
    public int UnitPriceMinor { get; set; }
    public int? PlayerCount { get; set; }
    public int? CorrectedPlayerCount { get; set; }
    public int? CurrentPlayers => CorrectedPlayerCount ?? PlayerCount;
    public int CurrentFeeMinor => PricingModel == PricingModel.PerPlayer
        ? checked(UnitPriceMinor * CurrentPlayers!.Value) : FeeMinor;
    public int FeeMinor { get; set; }
    [MaxLength(3)] public required string Currency { get; set; }
    [MaxLength(120)] public string? ContactName { get; set; }
    [MaxLength(200)] public string? Email { get; set; }
    [MaxLength(40)] public string? Phone { get; set; }
}
