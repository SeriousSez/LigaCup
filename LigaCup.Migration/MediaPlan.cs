using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using LigaCup.Domain.Entities;

namespace LigaCup.Migration;

internal sealed partial class MediaPlan
{
    private readonly string source;
    private readonly string destination;
    private readonly ImportOptions options;
    private readonly ImportReport report;
    private readonly HashSet<string> references = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MediaFile> expected = new(StringComparer.Ordinal);
    private readonly HtmlParser parser = new(new HtmlParserOptions { IsKeepingSourceReferences = true });

    internal MediaPlan(ImportOptions options, ImportReport report)
    {
        this.options = options;
        this.report = report;
        source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.MediaSource));
        destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.MediaTarget));
        SafeAncestors(source);
        SafeAncestors(destination);
        if (Under(source, destination) || Under(destination, source) || !Directory.Exists(source) || File.Exists(destination))
            throw new ImportValidationException("media-roots");
    }

    private static bool Under(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar);
    }

    internal static void SafeAncestors(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is not null && parent != path) SafeAncestors(parent);
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new ImportValidationException("linked-path");
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    internal void Inventory(DatabaseSnapshot data)
    {
        foreach (var t in data.Rows<Tournament>())
        {
            t.Rules = Html(t.Rules);
            t.Parking = Html(t.Parking);
        }
        foreach (var listing in data.Rows<CommercialListing>()) if (listing.CoverUrl != null) listing.CoverUrl = Url(listing.CoverUrl);
        foreach (var version in data.Rows<VenueVersion>())
        {
            var details = version.Read();
            if (details.ParkingMap != null && Url(details.ParkingMap) is string mapped && mapped != details.ParkingMap)
                version.Content = System.Text.Json.JsonSerializer.Serialize(details with { ParkingMap = mapped });
        }
        foreach (var t in data.Rows<Team>()) if (t.LogoUrl is not null) t.LogoUrl = Url(t.LogoUrl);
        Walk(source);
        foreach (var reference in references.Except(expected.Keys))
        {
            report.Media.Add(new(reference, null, true) { Status = "source-missing" });
            report.Block("missing-upload", reference);
        }
    }

    private void Walk(string directory)
    {
        foreach (var path in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            SafeAncestors(path);
            if (Directory.Exists(path)) { Walk(path); continue; }
            var key = Path.GetRelativePath(source, path).Replace('\\', '/');
            var hash = Hash(path);
            bool referenced = references.Contains(key);
            var file = new MediaFile(key, hash, referenced);
            report.Media.Add(file);
            if (!referenced) { file.Status = "orphan"; report.Warn("orphan-upload", key); continue; }
            expected.Add(key, file);
            var target = Path.Combine(destination, key);
            SafeAncestors(target);
            if (File.Exists(target)) file.DestinationSha256 = Hash(target);
            if (Directory.Exists(target) || file.DestinationSha256 != null && file.DestinationSha256 != hash)
            {
                file.Status = "conflict";
                report.Block("destination-media-conflict", key);
            }
        }
    }

    // The parser identifies actual attributes. Splice only changed values into the original
    // text, preserving surrounding HTML, external links, whitespace and quoting.
    [GeneratedRegex("""\G\s+([^\s=/>]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+)))?""")]
    private static partial Regex Attribute();
    private string? Html(string? html)
    {
        if (string.IsNullOrEmpty(html)) return html;
        using var document = parser.ParseDocument(html);
        var edits = new List<(int Start, int Length, string Value)>();
        foreach (var element in document.QuerySelectorAll("[src],[href]"))
        foreach (var attr in element.Attributes.Where(a => a.Name is "src" or "href"))
        {
            var next = Url(attr.Value);
            if (next == attr.Value) continue;
            var start = element.SourceReference?.Position.Index ?? -1;
            if (start < 0 || html[start] != '<') throw new ImportValidationException("ambiguous-html-attribute");
            var index = start + 1;
            while (index < html.Length && !char.IsWhiteSpace(html[index]) && html[index] != '>') index++;
            var found = false;
            for (var m = Attribute().Match(html, index); m.Success; m = Attribute().Match(html, m.Index + m.Length))
            {
                if (!m.Groups[1].Value.Equals(attr.Name, StringComparison.OrdinalIgnoreCase)) continue;
                var value = m.Groups.Cast<Group>().Skip(2).FirstOrDefault(g => g.Success);
                if (value is null || WebUtility.HtmlDecode(value.Value) != attr.Value) break;
                edits.Add((value.Index, value.Length, WebUtility.HtmlEncode(next)));
                found = true;
                break;
            }
            if (!found) throw new ImportValidationException("ambiguous-html-attribute");
        }
        foreach (var edit in edits.OrderByDescending(e => e.Start)) html = html.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Value);
        return html;
    }

    private string Url(string url)
    {
        var trimmed = url.Trim();
        var path = trimmed;
        string? origin = null;
        if (trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            trimmed = (options.OldBase?.Scheme ?? "https") + ":" + trimmed;
            path = trimmed;
        }
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            var end = trimmed.IndexOfAny(['/', '?', '#'], trimmed.IndexOf("://", StringComparison.Ordinal) + 3);
            if (end < 0 || !Uri.TryCreate(trimmed[..end], UriKind.Absolute, out var address) || address.UserInfo.Length != 0) return url;
            origin = address.GetLeftPart(UriPartial.Authority);
            if (options.OldBase is not null && origin != options.OldBase.GetLeftPart(UriPartial.Authority)
                && origin != options.NewBase?.GetLeftPart(UriPartial.Authority)) return url;
            path = trimmed[end..];
        }
        var encoded = path.Split('?', '#')[0];
        var decoded = Uri.UnescapeDataString(encoded).Replace('\\', '/');
        if (decoded.StartsWith("./", StringComparison.Ordinal)) decoded = decoded[2..];
        if (!decoded.StartsWith('/')) decoded = "/" + decoded;
        const string prefix = "/uploads/rules/";
        var marker = decoded.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (marker < 0) return url;
        if (origin != null && options.OldBase is null) throw new ImportValidationException("specify-owned-upload-base");
        var mount = decoded[..marker];
        bool Matches(Uri? app) => mount == (app?.AbsolutePath.TrimEnd('/') ?? "")
            && (origin is null || origin == app?.GetLeftPart(UriPartial.Authority));
        var wasOld = Matches(options.OldBase);
        if (!wasOld && !Matches(options.NewBase))
        {
            if (origin is not null || mount.Length != 0) throw new ImportValidationException("unclassified-upload-mount");
        }
        var relative = decoded[(marker + prefix.Length)..];
        if (relative.Split('/').Any(s => s.Length == 0 || s is "." or ".." || s.EndsWith('.') || s.EndsWith(' ')
            || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Contains(':') || s.Contains('%')
            || Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase)))
            throw new ImportValidationException("unsafe-upload-path");
        references.Add(relative);
        if (wasOld && options.NewBase is Uri next && options.OldBase != next
            && (origin is not null || mount != next.AbsolutePath.TrimEnd('/')))
        {
            report.RewrittenUrls++;
            var nextBase = origin is null ? next.AbsolutePath.TrimEnd('/') : next.GetLeftPart(UriPartial.Path).TrimEnd('/');
            return nextBase + prefix + string.Join('/', relative.Split('/').Select(Uri.EscapeDataString)) + path[encoded.Length..];
        }
        return url;
    }

    internal void Transfer(bool write)
    {
        foreach (var (key, file) in expected)
        {
            var target = Path.Combine(destination, key);
            SafeAncestors(target);
            if (write && !File.Exists(target))
            {
                var inputPath = Path.Combine(source, key);
                SafeAncestors(inputPath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var temp = Path.Combine(Path.GetDirectoryName(target)!, ".ligacup-" + Guid.NewGuid().ToString("N") + ".tmp");
                using var input = File.OpenRead(inputPath);
                var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                try
                {
                    using (output) { input.CopyTo(output); output.Flush(true); }
                    if (Hash(temp) != file.Sha256) throw new ImportValidationException("upload-changed");
                    File.Move(temp, target, overwrite: false);
                    file.Status = "copied";
                }
                finally { File.Delete(temp); }
            }
            file.DestinationSha256 = File.Exists(target) ? Hash(target) : null;
            if (file.DestinationSha256 != file.Sha256)
            {
                file.Status = "mismatch";
                report.Block("media-checksum-mismatch", key);
            }
            else if (file.Status != "copied") file.Status = "matched";
        }
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
