namespace LigaCup.Migration;

public enum ImportMode { DryRun, Import, Verify }
public sealed record ImportOptions(ImportMode Mode, string Source, string Database, string MediaSource,
    string MediaTarget, Uri? OldBase = null, Uri? NewBase = null)
{
    public static ImportOptions Parse(string[] args)
    {
        if (args.Length < 9 || args.Length % 2 == 0) throw new ArgumentException();
        var mode = args[0] switch { "dry-run" => ImportMode.DryRun, "import" => ImportMode.Import,
            "verify" => ImportMode.Verify, _ => throw new ArgumentException() };
        var pairs = new Dictionary<string, string>();
        for (var i = 1; i < args.Length; i += 2)
        {
            if (args[i] is not ("--source" or "--database" or "--media-source" or "--media-target" or "--old-base-url" or "--new-base-url")
                || string.IsNullOrWhiteSpace(args[i + 1]) || !pairs.TryAdd(args[i], args[i + 1])) throw new ArgumentException();
        }
        string Required(string key) => pairs.GetValueOrDefault(key) ?? throw new ArgumentException();
        static Uri? BaseUrl(string? value)
        {
            if (value is null) return null;
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
                || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != ""
                || uri.AbsolutePath.Contains('%') || value.Contains('\\') || value.Split('/').Any(s => s is "." or "..")) throw new ArgumentException();
            return uri;
        }
        var oldBase = BaseUrl(pairs.GetValueOrDefault("--old-base-url"));
        var newBase = BaseUrl(pairs.GetValueOrDefault("--new-base-url"));
        if (oldBase is null && newBase is not null) throw new ArgumentException();
        newBase ??= oldBase;
        return new(mode, Required("--source"), Required("--database"), Required("--media-source"), Required("--media-target"), oldBase, newBase);
    }
}

public sealed record Finding(string Severity, string Code, string Location);
internal sealed class ImportValidationException(string code) : Exception(code);
public sealed record TableResult(int Source, int Expected, int? Actual = null);
public sealed record MediaFile(string Path, string? Sha256, bool Referenced)
{
    public string? DestinationSha256 { get; set; }
    public string Status { get; set; } = "planned";
}
public sealed class ImportReport(ImportMode mode)
{
    public ImportMode Mode { get; } = mode;
    public string Stage { get; set; } = "source";
    public int ExitCode { get; set; }
    public bool Committed { get; set; }
    public List<Finding> Findings { get; } = [];
    public Dictionary<string, TableResult> Tables { get; } = [];
    public Dictionary<int, Dictionary<string, TableResult>> Tournaments { get; } = [];
    public List<MediaFile> Media { get; } = [];
    public int VerifiedTournamentResponses { get; set; }
    public int NormalizedTimestamps { get; set; }
    public int RewrittenUrls { get; set; }
    public void Block(string code, string location) { Findings.Add(new("error", code, location)); ExitCode = 3; }
    public void Warn(string code, string location) => Findings.Add(new("warning", code, location));
    public void Info(string code, string location) => Findings.Add(new("info", code, location));
}
