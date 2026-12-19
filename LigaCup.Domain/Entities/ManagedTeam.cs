using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

public enum TeamRole { Owner, Manager }
public enum AccountPurpose { Verify, Reset, ChangeEmail, FirstSignIn }

public sealed class AccountToken
{
    [Key, MaxLength(64)] public required string Digest { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public AccountPurpose Purpose { get; set; }
    [MaxLength(200)] public required string Address { get; set; }
    public DateTime IssuedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
}

public sealed class ManagedTeam
{
    public int Id { get; set; }
    [MaxLength(120)] public string Club { get; set; } = "";
    [MaxLength(120)] public string Name { get; set; } = "";
    [MaxLength(2)] public string Country { get; set; } = "";
    // Legacy information only. Classification is selected explicitly and never season-derived.
    public int? BirthYear { get; set; }
    [MaxLength(10)] public string? TeamType { get; set; }
    [MaxLength(8)] public string? AgeGroup { get; set; }
    [MaxLength(120)] public string? LocationName { get; set; }
    [MaxLength(120)] public string? Locality { get; set; }
    [MaxLength(512)] public string? PlaceId { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    [MaxLength(40)] public string? PlayingFormat { get; set; }
    [MaxLength(60)] public string? Level { get; set; }
    public int? SquadSize { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime ModifiedUtc { get; set; }
    public DateTime? ArchivedUtc { get; set; }
    [ConcurrencyCheck] public int Version { get; set; }
    [MaxLength(64)] public required string CreationKey { get; set; }
    public List<TeamMembership> Members { get; set; } = [];
    public List<ProfileRevision> History { get; set; } = [];
}

public sealed class TeamMembership
{
    public int ManagedTeamId { get; set; }
    public ManagedTeam Team { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public TeamRole Role { get; set; }
    public DateTime JoinedUtc { get; set; }
}

public sealed class ProfileRevision
{
    public int ManagedTeamId { get; set; }
    public int Version { get; set; }
    public int ActorId { get; set; }
    public DateTime AtUtc { get; set; }
    public required string Snapshot { get; set; }
}
