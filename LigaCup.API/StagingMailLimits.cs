using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LigaCup.API;

// Shared by the IIS processes for this staging site, including overlapping recycles.
// Reserve before each submission. Crashes, timeouts and rejected submissions still consume capacity.
internal sealed class StagingMailLimits(string directory, string root, TimeProvider clock)
{
    private readonly byte[] key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(root), "LigaCup/Staging/mail-limits/v1"u8);
    private readonly object sync = new();
    private sealed record Attempt(DateTimeOffset At, string User, string Recipient, string Client, string Id, string Result, string? Organization = null);
    private string Tag(string scope, string value) =>
        Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(scope + "/" + value)));

    public bool Reserve(string id, int userId, string address, string client) =>
        ReserveTagged(id, userId, address, Client(client), null);

    internal string Client(string client) => Tag("ip", client);
    internal bool ReserveTagged(string id, int? userId, string address, string? tag, int? org)
    {
        var now = clock.GetUtcNow();
        var user = Tag("user", userId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? id);
        var organization = org.HasValue ? Tag("org", org.ToString()!) : null;
        var recipient = Tag("recipient", address.Trim().ToLowerInvariant());
        var ip = tag ?? Client("unknown");
        return Update(entries =>
        {
            entries.RemoveAll(e => e.At <= now.AddDays(-1));
            var recent = entries.Where(e => e.At > now.AddHours(-1)).ToList();
            if (organization != null && recent.Count(e => e.Organization == organization) >= 16 ||
                entries.Count >= 60 || recent.Count >= 24 || recent.Count(e => e.Client == ip) >= 12 ||
                recent.Count(e => e.User == user) >= 8 || recent.Count(e => e.Recipient == recipient) >= 5)
                return false;
            entries.Add(new(now, user, recipient, ip, id, nameof(Submission.Queued), organization));
            return true;
        });
    }

    public void Complete(string id, Submission result) => Update(entries =>
    {
        var index = entries.FindIndex(row => row.Id == id);
        if (index < 0) return false;
        entries[index] = entries[index] with { Result = result.ToString() };
        return true;
    });

    private bool Update(Func<List<Attempt>, bool> change)
    {
        lock (sync)
        {
            Directory.CreateDirectory(directory);
            using var guard = File.Open(Path.Combine(directory, "limits.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            var file = Path.Combine(directory, "limits.json");
            var temp = file + ".new";
            List<Attempt> entries;
            try
            {
                var info = new FileInfo(file);
                if (info.Length > 65536) throw new InvalidDataException();
                entries = JsonSerializer.Deserialize<List<Attempt>>(File.ReadAllBytes(file)) ?? throw new InvalidDataException();
                if (entries.Count > 60 || entries.Any(e => e.At == default || e.Id?.Length != 32 ||
                    e.User?.Length != 64 || e.Client?.Length != 64 || e.Recipient?.Length != 64))
                    throw new InvalidDataException();
            }
            catch (FileNotFoundException) when (guard.Length == 0) { entries = []; }
            if (!change(entries)) return false;
            using (var stream = File.Open(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, entries);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, file, overwrite: true);
            if (guard.Length == 0)
            {
                guard.WriteByte(1);
                guard.Flush(flushToDisk: true);
            }
            return true;
        }
    }
}
