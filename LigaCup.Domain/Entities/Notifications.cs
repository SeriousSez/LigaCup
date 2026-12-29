using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum MailState
{
    Queued, Scheduled, Processing, RetryScheduled, Accepted, Failed, Expired, Cancelled, Uncertain, Captured
}

public enum MailKind
{
    Verify, Reset, ChangeEmail, PasswordChanged, AddressChanged, PreviousAddress, GuestRecovery,
    Registration, Confirmed, Waiting, Offer, OfferAccepted, OfferExpired, OfferDeclined,
    Cancelled, Rejected, CheckoutExpired, Payment, Refund, Review, ClubEnquiry, EnquiryAcknowledgement, HelperInvitation
}

public sealed class Notification
{
    [Key, MaxLength(32)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [MaxLength(64)] public required string EventKey { get; set; }
    public MailKind Kind { get; set; }
    public int TemplateVersion { get; set; } = 1;
    public int? OrganizationId { get; set; }
    public int? TournamentId { get; set; }
    public int? RegistrationId { get; set; }
    public int? EntryId { get; set; }
    public int? ContactId { get; set; }
    public int? UserId { get; set; }
    [MaxLength(32)] public string? Receipt { get; set; }
    [MaxLength(24)] public string? EnquiryReference { get; set; }
    [MaxLength(200)] public required string Recipient { get; set; }
    [MaxLength(2)] public required string Language { get; set; }
    [MaxLength(64)] public string? ClientTag { get; set; }
    [MaxLength(64)] public string? ProofDigest { get; set; }
    [MaxLength(512)] public string? SealedProof { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime NextUtc { get; set; }
    public DateTime? ExpiresUtc { get; set; }
    public MailState State { get; set; }
    public int Attempts { get; set; }
    public DateTime? LastUtc { get; set; }
    public DateTime? AcceptedUtc { get; set; }
    [MaxLength(48)] public string? Failure { get; set; }
    [MaxLength(32)] public string? Lease { get; set; }
    public DateTime? LeaseUntilUtc { get; set; }
    public bool Submitting { get; set; }
    public bool Retried { get; set; }
}

public sealed class DeliveryAttempt
{
    [Key, MaxLength(32)] public required string Id { get; set; }
    [MaxLength(32)] public required string NotificationId { get; set; }
    public DateTime StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    [MaxLength(48)] public string? Outcome { get; set; }
}

public sealed class PaymentReceipt
{
    [Key, MaxLength(32)] public required string Reference { get; set; }
    public int RegistrationId { get; set; }
    public int FirstMovementId { get; set; }
    public required string Snapshot { get; set; }
}

public sealed class MailPreference
{
    public int OrganizationId { get; set; }
    // Zero denotes the organization default. An empty override explicitly silences a tournament.
    public int TournamentId { get; set; }
    public int Version { get; set; }
    public bool Inherit { get; set; }
    [MaxLength(2)] public required string Language { get; set; }
    public required string Routes { get; set; }
}

public sealed class JobLease
{
    [Key, MaxLength(24)] public required string Job { get; set; }
    [MaxLength(32)] public string? Owner { get; set; }
    public DateTime? UntilUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public DateTime? StartedUtc { get; set; }
    public long LastTrigger { get; set; }
    public int Failures { get; set; }
}

public sealed class ReconciliationCheck
{
    [Key] public int AttemptId { get; set; }
    public int Failures { get; set; }
    public DateTime NextUtc { get; set; }
}
