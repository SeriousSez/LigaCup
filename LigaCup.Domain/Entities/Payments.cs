using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum PaymentRealm { Development, Testing, Staging, Production }
public enum MerchantMode { Simulation, Sandbox, Live }
public enum MerchantStatus { Incomplete, Approved, Suspended }
public enum PaymentState { Pending, Authorized, Paid, Failed, Cancelled, Expired, Superseded, PartiallyRefunded, Refunded }
public enum MovementKind { Authorization, Capture, Refund, External, CreditSettlement }
public enum PaymentAction { Checkout, Pending, Authorize, Capture, Succeed, Fail, Cancel, Expire, Refund, Uncertain }

// Only new settlements consult this setting. Absence means manual review.
public sealed class RegistrationConfirmation
{
    [Key] public int TournamentId { get; set; }
    public bool AfterPayment { get; set; }
    public int Version { get; set; }
}

// Separate from the immutable enrollment. A successful exchange supersedes the original guest key.
public sealed class CheckoutRecovery
{
    [Key] public int RegistrationId { get; set; }
    [MaxLength(64)] public required string ContactDigest { get; set; }
    [MaxLength(64)] public string? LinkDigest { get; set; }
    public DateTime? LinkExpiresUtc { get; set; }
    [MaxLength(64)] public string? AccessDigest { get; set; }
    public DateTime? AccessExpiresUtc { get; set; }
}

// Each change appends a version. An attempt always retains the exact merchant used at initiation.
public sealed class MerchantConfiguration
{
    public int Id { get; set; }
    public int OrganizationId { get; set; }
    public PaymentRealm Realm { get; set; }
    public MerchantMode Mode { get; set; }
    public MerchantStatus Onboarding { get; set; }
    public bool Active { get; set; }
    [MaxLength(32)] public required string Provider { get; set; }
    [MaxLength(100)] public required string Merchant { get; set; }
    [MaxLength(120)] public required string Methods { get; set; }
    [MaxLength(120)] public required string Currencies { get; set; }
    [MaxLength(160)] public string? CredentialReference { get; set; }
    [MaxLength(160)] public string? SigningKeyReference { get; set; }
    [MaxLength(256)] public required string Callback { get; set; }
    public int ReservationMinutes { get; set; }
    public int ActorId { get; set; }
    public DateTime AtUtc { get; set; }
}

// The presence of this row records enrollment at submission. No retroactive enrollment.
public sealed class RegistrationFinance
{
    [Key] public int RegistrationId { get; set; }
    public TeamRegistration Registration { get; set; } = null!;
    public PaymentRealm Realm { get; set; }
    [MaxLength(64)] public string? GuestDigest { get; set; }
    public List<PaymentObligation> Obligations { get; set; } = [];
    public List<PaymentAttempt> Attempts { get; set; } = [];
}

public sealed class PaymentObligation
{
    public int Id { get; set; }
    public int RegistrationId { get; set; }
    public int RegisteredTeamId { get; set; }
    [MaxLength(3)] public required string Currency { get; set; }
    public int UnitPriceMinor { get; set; }
    public PricingModel PricingModel { get; set; }
    public List<ObligationChange> Changes { get; set; } = [];
    public long Amount => Changes.Sum(c => c.DeltaMinor);
}

// Includes the opening debit. Credits never edit a capture or instruct a provider to refund.
public sealed class ObligationChange
{
    public int Id { get; set; }
    public int ObligationId { get; set; }
    public int Version { get; set; }
    [MaxLength(64)] public required string Revision { get; set; }
    public int Quantity { get; set; }
    public long DeltaMinor { get; set; }
    public DateTime AtUtc { get; set; }
    public int? ActorId { get; set; }
}

public sealed class PaymentAttempt
{
    public int Id { get; set; }
    public int RegistrationId { get; set; }
    // Unique while in flight, shared across providers and browser tabs.
    public int? OpenRegistrationId { get; set; }
    public int ConfigurationId { get; set; }
    public MerchantConfiguration Configuration { get; set; } = null!;
    [MaxLength(128)] public required string ProviderReference { get; set; }
    [MaxLength(32)] public required string CheckoutToken { get; set; }
    [MaxLength(64)] public required string Revision { get; set; }
    [MaxLength(3)] public required string Currency { get; set; }
    public long AmountMinor { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public PaymentState State { get; set; }
    [MaxLength(48)] public string? ReviewReason { get; set; }
    public List<PaymentAllocation> Allocations { get; set; } = [];
    public List<PaymentOperation> Operations { get; set; } = [];
    public List<PaymentMovement> Movements { get; set; } = [];
    public List<PaymentEvent> Events { get; set; } = [];
    public bool Unresolved => Operations.Any(o => !o.CompletedUtc.HasValue);
}

// A plan only. Cash is recognized from the per-line movement journal.
public sealed class PaymentAllocation
{
    public int RegistrationId { get; set; }
    public int AttemptId { get; set; }
    public int ObligationId { get; set; }
    public long AmountMinor { get; set; }
    public bool HoldsPlace { get; set; }
}

public sealed class PaymentOperation
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public int RegistrationId { get; set; }
    [MaxLength(32)] public required string RequestKey { get; set; }
    [MaxLength(64)] public required string Fingerprint { get; set; }
    [MaxLength(128)] public required string ProviderKey { get; set; }
    public PaymentAction Action { get; set; }
    public int? ActorId { get; set; }
    public int? ObligationId { get; set; }
    public long AmountMinor { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
}

public sealed class PaymentMovement
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public int ObligationId { get; set; }
    public MovementKind Kind { get; set; }
    public long AmountMinor { get; set; }
    [MaxLength(160)] public required string TransactionReference { get; set; }
    public DateTime AtUtc { get; set; }
}

public sealed class PaymentEvent
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public PaymentState State { get; set; }
    [MaxLength(48)] public required string Outcome { get; set; }
    [MaxLength(160)] public string? EventKey { get; set; }
    public DateTime AtUtc { get; set; }
}

// Simulated gateway's independent, durable status store. Contains no request bodies or contact data.
public sealed class SimulatedResult
{
    [Key, MaxLength(128)] public required string ProviderKey { get; set; }
    [MaxLength(128)] public required string ProviderReference { get; set; }
    [MaxLength(100)] public required string Merchant { get; set; }
    public PaymentRealm Realm { get; set; }
    public PaymentState State { get; set; }
    public long AmountMinor { get; set; }
    [MaxLength(3)] public required string Currency { get; set; }
    public DateTime AtUtc { get; set; }
}
