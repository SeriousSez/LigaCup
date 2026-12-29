using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

// An invitation is also the assignment. No membership or account exists by implication.
public sealed class MatchDuty
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public Tournament Tournament { get; set; } = null!;
    [MaxLength(200)] public required string Email { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    [MaxLength(64)] public string? Digest { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? RevokedUtc { get; set; }
    public DateTime? AcceptedUtc { get; set; }
    public int Version { get; set; }
    public bool Entire { get; set; }
    [MaxLength(2)] public string Language { get; set; } = "da";
    public List<DutyPitch> Pitches { get; set; } = [];
    public List<DutyFixture> Fixtures { get; set; } = [];

    public string State(DateTime now) => RevokedUtc != null ? "Revoked" : AcceptedUtc != null ? "Accepted"
        : ExpiresUtc <= now ? "Expired" : "Pending";

    public static string? Pitch(Match m) => m.PitchLabel != null ? "L:" + m.PitchLabel :
        m.PitchNumber is int n ? "N:" + n : null;

    public bool Covers(Match m) => TournamentId == m.TournamentId &&
        (Entire || Fixtures.Any(f => f.MatchId == m.Id) || Pitches.Any(p => p.Code == Pitch(m)));
}

public sealed class DutyPitch
{
    public int MatchDutyId { get; set; }
    [MaxLength(62)] public required string Code { get; set; }
}

public sealed class DutyFixture
{
    public int MatchDutyId { get; set; }
    public int TournamentId { get; set; }
    public int MatchId { get; set; }
}

// Keep historical identifiers independent of deletable fixtures and regenerated schedules.
public sealed class SportingEntry
{
    public long Id { get; set; }
    public int OrganizationId { get; set; }
    public int TournamentId { get; set; }
    public int MatchId { get; set; }
    public int ActorId { get; set; }
    public int? DutyId { get; set; }
    public int? DutyVersion { get; set; }
    [MaxLength(100)] public required string Command { get; set; }
    [MaxLength(40)] public required string Operation { get; set; }
    public DateTime AtUtc { get; set; }
    public required string Before { get; set; }
    public required string After { get; set; }
}
