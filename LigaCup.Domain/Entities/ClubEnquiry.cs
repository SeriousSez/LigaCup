using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum EnquiryStatus { New, InProgress, Closed }

public sealed class ClubEnquiry
{
    [Key, MaxLength(24)] public required string Reference { get; set; }
    public int OrganizationId { get; set; }
    [MaxLength(64)] public required string RequestDigest { get; set; }
    [MaxLength(64)] public required string ContentDigest { get; set; }
    [MaxLength(12)] public required string Type { get; set; }
    [MaxLength(120)] public required string Club { get; set; }
    [MaxLength(120)] public required string Name { get; set; }
    [MaxLength(200)] public required string Email { get; set; }
    [MaxLength(32)] public string? Phone { get; set; }
    [MaxLength(100)] public string? Area { get; set; }
    public DateOnly? PreferredDate { get; set; }
    public int? Teams { get; set; }
    [MaxLength(160)] public string? Ages { get; set; }
    [MaxLength(8)] public string? Format { get; set; }
    [MaxLength(3000)] public string? Message { get; set; }
    [MaxLength(2)] public required string Language { get; set; }
    public DateTime CreatedUtc { get; set; }
    public EnquiryStatus Status { get; set; }
    public int Version { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedUtc { get; set; }
}
