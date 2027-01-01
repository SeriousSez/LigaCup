using System.Security.Cryptography;
using System.Text.Json;

namespace LigaCup.Domain.Entities;

/// <summary>Opaque content version. Checked while holding the database writer lock.</summary>
public static class EditRevision
{
    public static string For(object entity, bool live = false)
    {
        string[] schedule = ["Id", "TournamentId", "GroupId", "Stage", "Round", "SortOrder", "HomeTeamId", "AwayTeamId", "HomePlaceholder", "AwayPlaceholder", "KickoffUtc", "PitchNumber", "PitchLabel", "Venue"];
        var values = entity.GetType().GetProperties()
            .Where(p => p.CanWrite && (p.PropertyType.IsValueType || p.PropertyType == typeof(string)))
            // A personal display choice must not invalidate an administrator's confirmation.
            .Where(p => entity is not User || p.Name is not (nameof(User.AppearanceMode) or nameof(User.ColourTheme)))
            .Where(p => p.Name is not ("LastLoginUtc" or "PasswordHash") && (p.Name != "UpdatedUtc" || entity is Match && live))
            .Where(p => entity is not Match || live || schedule.Contains(p.Name))
            .OrderBy(p => p.Name).ToDictionary(p => p.Name, p => p.GetValue(entity));
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(values)));
    }
}
