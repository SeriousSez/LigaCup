using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum PricingModel { Free, PerTeam, PerPlayer }
public enum PublicationState { Draft, Published, Unpublished }
public enum RegistrationAvailability { NotYetOpen, Open, Full, Closed, Unavailable }
public enum ContactPurpose { General, Tournament, Registration, Payment, Operational }

public sealed class CommercialListing
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = null!;
    public PublicationState Publication { get; set; }
    public bool ResultsOnly { get; set; }
    public int? VenueVersionId { get; set; }
    public VenueVersion? VenueVersion { get; set; }
    public string? SelectedPitches { get; set; }
    public PlayingEnvironment Environment { get; set; }
    public PlayingSurface Surfaces { get; set; }
    public bool RequireSurface { get; set; }
    public PricingModel DefaultPricingModel { get; set; }
    public int? DefaultSquadLimit { get; set; }
    public int DefaultFeeMinor { get; set; }
    [MaxLength(3)] public string? DefaultCurrency { get; set; }
    public int? DefaultCapacity { get; set; }
    public bool DefaultWaitingList { get; set; }
    public int? DefaultWaitingLimit { get; set; }
    public int DefaultOfferMinutes { get; set; } = 1440;
    public int WizardStep { get; set; }
    public int Version { get; set; }
    [MaxLength(120)] public string? PublicTitle { get; set; }
    [MaxLength(320)] public string? Summary { get; set; }
    [MaxLength(4000)] public string? Details { get; set; }
    [MaxLength(160)] public string? Venue { get; set; }
    [MaxLength(240)] public string? Address { get; set; }
    public bool ShowVenueMap { get; set; }
    [MaxLength(500)] public string? LocationUrl { get; set; }
    [MaxLength(500)] public string? CoverUrl { get; set; }
    public DateTime? EndsUtc { get; set; }
    public DateTime? OpensUtc { get; set; }
    public DateTime? ClosesUtc { get; set; }
    public List<ParticipationOffering> Offerings { get; set; } = [];
    public List<ListingContact> Contacts { get; set; } = [];
}

public sealed class ParticipationOffering
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public int? CompetitionId { get; set; }
    public Tournament? Competition { get; set; }
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(40)] public string? Age { get; set; }
    [MaxLength(60)] public string? Level { get; set; }
    [MaxLength(40)] public string? PlayingFormat { get; set; }
    // Null inherits. An explicit zero clears the corresponding tournament default.
    public PlayingEnvironment? Environment { get; set; }
    public PlayingSurface? Surfaces { get; set; }
    public bool RequireSurface { get; set; }
    public int? Capacity { get; set; }
    public bool InheritFee { get; set; }
    public bool InheritCapacity { get; set; }
    public bool? WaitingList { get; set; }
    public bool InheritWaitingLimit { get; set; } = true;
    public int? WaitingLimit { get; set; }
    public int? OfferMinutes { get; set; }
    public int? Limit(CommercialListing listing) => InheritCapacity ? listing.DefaultCapacity : Capacity;
    public int? QueueLimit(CommercialListing listing) => InheritWaitingLimit ? listing.DefaultWaitingLimit : WaitingLimit;
    public bool PreparedCompetition { get; set; }
    public PricingModel PricingModel { get; set; }
    public bool InheritSquadLimit { get; set; } = true;
    public int? SquadLimit { get; set; }
    public int? MaxPlayers(CommercialListing listing) => InheritSquadLimit ? listing.DefaultSquadLimit : SquadLimit;
    public PricingModel Pricing(CommercialListing listing) => InheritFee ? listing.DefaultPricingModel : PricingModel;
    public int FeeMinor { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "DKK";
    public DateTime? OpensUtc { get; set; }
    public DateTime? ClosesUtc { get; set; }
    public bool Active { get; set; } = true;
    public bool ManuallyClosed { get; set; }
    public int SortOrder { get; set; }

    public RegistrationAvailability Availability(CommercialListing listing, bool organizationActive, DateTime now, int occupied = 0, int requested = 1)
    {
        if (listing.ResultsOnly || !organizationActive || listing.Publication != PublicationState.Published || !Active || ManuallyClosed
            || now >= (ClosesUtc ?? listing.ClosesUtc)) return RegistrationAvailability.Closed;
        if (Limit(listing) == 0 && !(WaitingList ?? listing.DefaultWaitingList)) return RegistrationAvailability.Unavailable;
        if (now < (OpensUtc ?? listing.OpensUtc)) return RegistrationAvailability.NotYetOpen;
        if (Limit(listing) is int limit && requested > limit - occupied)
            return RegistrationAvailability.Full;
        return RegistrationAvailability.Open;
    }
}

public sealed class OrganizationContact
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    [MaxLength(200)] public string Email { get; set; } = "";
    [MaxLength(80)] public string? Label { get; set; }
    public ContactPurpose Purpose { get; set; }
    public bool IsPublic { get; set; }
    public bool TournamentEligible { get; set; }
    public bool TournamentDefault { get; set; }
    public bool PrimaryPublic { get; set; }
    public bool Active { get; set; } = true;
    public bool Verified { get; set; }
}

public sealed class ListingContact
{
    public int Id { get; set; }
    public int ListingId { get; set; }
    public int ContactId { get; set; }
}
