using System.ComponentModel.DataAnnotations;

namespace LigaCup.Domain.Entities;

// Keep numeric attribution independent of profile data and the lifetime of the login.
public sealed class AccountAction
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public int ActorId { get; set; }
    [MaxLength(32)] public required string Action { get; set; }
    [MaxLength(400)] public string? Reason { get; set; }
    public DateTime AtUtc { get; set; }
    public DateTime? UntilUtc { get; set; }
}
