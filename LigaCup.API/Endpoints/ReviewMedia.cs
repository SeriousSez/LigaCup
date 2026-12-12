namespace LigaCup.API.Endpoints;

public static class ReviewMedia
{
    private static readonly string[] Names = ["hero.mp4", "hero.jpg", "june.mp4", "june.jpg", "august.mp4", "august.jpg"];

    internal static void MapReviewMedia(this WebApplication app, string? configuredRoot)
    {
        if (string.IsNullOrWhiteSpace(configuredRoot)) return;
        if (!app.Environment.IsStaging() && !(app.Environment.IsDevelopment() && (app.Configuration.GetValue<bool>("ReviewMedia:SyntheticLocalReview") || app.Configuration.GetValue<bool>("ReviewMedia:PrivateLocalReview")))) return;
        if (!Path.IsPathFullyQualified(configuredRoot)) throw new InvalidOperationException("An absolute review media path is required.");
        var root = new DirectoryInfo(configuredRoot);
        if (!root.Exists || root.Name != "private-media" || Under(root.FullName, app.Environment.ContentRootPath)
            || Under(root.FullName, app.Environment.WebRootPath) || Under(root.FullName, AppContext.BaseDirectory))
            throw new InvalidOperationException("Review media requires an independent private-media directory.");
        for (var dir = root; dir != null; dir = dir.Parent)
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidOperationException("Linked media directories are unsupported.");
        bool Available(string name)
        {
            var f = new FileInfo(Path.Combine(root.FullName, name));
            return f.Exists && !f.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        app.MapGet("/api/review-media", () => Results.Ok(Names.Where(Available).ToArray()));
        app.MapMethods("/api/review-media/{name}", ["GET", "HEAD"], (string name) =>
            Names.Contains(name, StringComparer.Ordinal) && Available(name)
                ? Results.File(Path.Combine(root.FullName, name), name.EndsWith(".mp4") ? "video/mp4" : "image/jpeg", enableRangeProcessing: true)
                : Results.NotFound());
    }

    private static bool Under(string path, string root)
    {
        var relative = Path.GetRelativePath(root, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar);
    }
}
