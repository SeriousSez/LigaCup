using System.Security.Cryptography;
using System.Text.Json;
using AngleSharp.Html.Parser;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.ApplicationService.Services;

public sealed record PublicationRow(int OrganizationId, string Organization, bool ActiveOrganization, int Id, string Name,
    string Slug, string Url, DateTime? DateUtc, string Status, int TeamCount, int MatchCount, int CompletedMatchCount,
    int MediaCount, string Proposed, string CurrentPublication, string Fingerprint, string Decision = "Review");
public sealed record PublicationPlan(string Target, string ApprovedBy, List<PublicationRow> Tournaments);

public static class HistoricalPublication
{
    // The release inventory also runs before pending migrations have been applied.
    public static async Task<PublicationPlan> Inventory(LigaCupContext db, string target, string origin)
    {
        var migrations = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var migrated = migrations.Any(m => m.EndsWith("_CommercialFoundation", StringComparison.Ordinal));
        var hasOrganizations = migrations.Any(m => m.EndsWith("_OrganizationFoundation", StringComparison.Ordinal));
        var existing = migrated
            ? await db.Listings.AsNoTracking()
                .Select(l => new { l.TournamentId, l.Publication, l.CoverUrl })
                .ToDictionaryAsync(l => l.TournamentId)
            : [];
        // The organization migration assigns every older record to this baseline organization.
        var orgs = hasOrganizations ? await db.Organizations.AsNoTracking().ToDictionaryAsync(o => o.Id) :
            new Dictionary<int, Organization> { [1] = new() { Id = 1, Name = "LigaCup Fodbold", IsActive = true } };
        var teams = (await db.Teams.IgnoreQueryFilters().AsNoTracking().Select(t => new { t.TournamentId, t.Id, t.LogoUrl }).ToListAsync()).ToLookup(t => t.TournamentId);
        var matches = (await db.Matches.IgnoreQueryFilters().AsNoTracking().Select(m => new { m.TournamentId, m.Id, m.Status }).ToListAsync()).ToLookup(m => m.TournamentId);
        var rows = new List<PublicationRow>();
        var parser = new HtmlParser();
        var tournaments = await db.Tournaments.IgnoreQueryFilters().OrderBy(t => t.Id)
            .Select(t => new { t.Id, OrganizationId = hasOrganizations ? t.OrganizationId : 1, t.Name, t.Slug,
                t.TournamentDateUtc, t.Status, t.Rules, t.Parking, t.Format, t.Location }).ToListAsync();
        foreach (var t in tournaments)
        {
            var org = orgs[t.OrganizationId];
            var listing = existing.GetValueOrDefault(t.Id);
            var teamRows = teams[t.Id].OrderBy(a => a.Id).ToArray();
            var matchRows = matches[t.Id].OrderBy(a => a.Id).ToArray();
            var finished = matchRows.Count(m => m.Status == MatchStatus.Finished);
            var hasActiveMatch = matchRows.Any(m => m.Status is MatchStatus.Live or MatchStatus.Paused or MatchStatus.HalfTime);
            using var rules = parser.ParseDocument(t.Rules ?? "");
            using var parking = parser.ParseDocument(t.Parking ?? "");
            var media = rules.QuerySelectorAll("img[src]").Concat(parking.QuerySelectorAll("img[src]"))
                .Select(img => img.GetAttribute("src")).Concat(teamRows.Select(team => team.LogoUrl)).Append(listing?.CoverUrl)
                .Where(url => !string.IsNullOrWhiteSpace(url)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var proposed = !org.IsActive ? "OwnerReview" :
                t.Status == TournamentStatus.InProgress ? "ActiveCompetition" :
                hasActiveMatch ? "OwnerReview" :
                t.Status is TournamentStatus.Completed or TournamentStatus.Archived && finished > 0 ? "HistoricalResultsOnly" :
                t.Status == TournamentStatus.Draft && matchRows.Length == 0 ? "UnfinishedDraft" : "OwnerReview";
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { org.Id, org.Name, org.IsActive, tournament = t, teams = teamRows, matches = matchRows, media })));
            rows.Add(new(org.Id, org.Name, org.IsActive, t.Id, t.Name, t.Slug, origin + "/" + Uri.EscapeDataString(t.Slug),
                t.TournamentDateUtc, t.Status.ToString(), teamRows.Length, matchRows.Length, finished, media.Length,
                proposed, listing?.Publication.ToString() ?? "Unclassified", fingerprint));
        }
        return new(target, "", rows);
    }

    public static IReadOnlyList<PublicationRow> ApprovedResults(PublicationPlan approved, PublicationPlan inventory)
    {
        if (approved.Target != inventory.Target || string.IsNullOrWhiteSpace(approved.ApprovedBy) || approved.Tournaments == null)
            throw new InvalidOperationException("Expected a target-bound, owner-approved inventory.");
        var current = inventory.Tournaments.ToDictionary(r => r.Id);
        if (approved.Tournaments.Count != current.Count) throw new InvalidOperationException("Review the full inventory.");
        var selected = new List<PublicationRow>();
        foreach (var row in approved.Tournaments)
        {
            if (!current.Remove(row.Id, out var actual) || actual.OrganizationId != row.OrganizationId ||
                actual.Slug != row.Slug || actual.Fingerprint != row.Fingerprint || actual.Url != row.Url)
                throw new InvalidOperationException("Inventory has changed. Repeat the owner review.");
            if (row.Decision == "KeepExisting") continue;
            if (row.Decision != "PublishResultsOnly" || !actual.ActiveOrganization || string.IsNullOrWhiteSpace(actual.Name))
                throw new InvalidOperationException("Each submitted row requires an explicit eligible decision.");
            selected.Add(row);
        }
        return selected;
    }

    public static async Task<int> Reconcile(LigaCupContext db, PublicationPlan approved, string target, string origin)
    {
        await using var tx = await db.BeginWriteAsync();
        var inventory = await Inventory(db, target, origin);
        var additions = new List<CommercialListing>();
        foreach (var row in ApprovedResults(approved, inventory))
        {
            var listing = await db.Listings.SingleOrDefaultAsync(l => l.TournamentId == row.Id);
            if (listing is { Publication: PublicationState.Published, ResultsOnly: true }) continue;
            if (listing != null || row.CurrentPublication != "Unclassified")
                throw new InvalidOperationException("An organizer has configured this listing. Review it in the workspace.");
            additions.Add(new CommercialListing { TournamentId = row.Id, Publication = PublicationState.Published, ResultsOnly = true, Version = 1 });
        }
        db.Listings.AddRange(additions);
        await db.SaveChangesAsync();
        await tx.CommitOwnedAsync();
        return additions.Count;
    }
}
