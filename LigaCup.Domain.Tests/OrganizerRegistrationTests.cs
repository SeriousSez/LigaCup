using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    static async Task<JsonObject> Management(HttpClient owner, string route, object body)
    {
        var res = await owner.PostAsJsonAsync(Admin + route, body);
        res.EnsureSuccessStatusCode();
        return JsonNode.Parse(await res.Content.ReadAsStringAsync())!.AsObject();
    }

    static Task<JsonObject> Details(HttpClient owner, int id) => Management(owner, $"/entries/{id}/detail", new { });
    static int Id(JsonNode? n) => (int)n!["id"]!;
    static async Task<HttpResponseMessage> Command(HttpClient owner, string route, object body, Guid key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Admin + route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await owner.SendAsync(request);
    }

    [Fact]
    public async Task ManualEntryPrivateSearchAndCorrectionKeepReceiptAndAuditAcrossRetries()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var owner = f.CreateClient(); using var guest = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync(Admin + "/manual/review", new[] { 92 })).StatusCode);
        await Phase1ApiFactory.Login(owner); await Settings(owner, 1);
        int[] cats = [91, 91, 92];
        var quote = (await Management(owner, "/manual/review", cats))["reviewToken"]!.GetValue<string>();
        var adult = new { name = "Test Adult", email = "adult@example.test", phone = "45678901" };
        var form = new
        {
            club = "Fjord IF",
            country = "DK",
            acknowledgeWaiting = true,
            contact = adult,
            notes = "Synthetic note",
            reviewToken = quote,
            teams = cats.Select((c, i) => new { offeringId = c, name = $"Fjord {i}", contact = i == 0 ? adult : null })
        };
        var key = Guid.NewGuid();
        var original = await Command(owner, "/manual", form, key); original.EnsureSuccessStatusCode();
        var receipt = await original.Content.ReadAsStringAsync();
        var reference = (string)JsonNode.Parse(receipt)!["reference"]!;
        foreach (var q in new[] { "Fjord", adult.email, adult.name, reference })
        {
            var page = await Management(owner, "/entries/search", new { q, sort = "name", desc = true, page = 2, size = 1 });
            Assert.Equal(3, (int)page["count"]!);
            Assert.Equal("Fjord 1", (string?)Assert.Single(page["rows"]!.AsArray())!["name"]);
            Assert.DoesNotContain(adult.email, page.ToString());
        }
        var waits = await Management(owner, "/entries/search", new { category = 91, status = "Waiting" });
        var wait = Assert.Single(waits["rows"]!.AsArray());
        var id = Id(wait);
        Assert.Equal(1, (int)waits["positions"]![id.ToString()]!);
        var d = await Details(owner, id);
        Assert.Equal("manual", (string?)d["history"]![0]!["action"]);
        Assert.Equal(1, (int)d["history"]![0]!["actorId"]!);
        var edit = new
        {
            revision = (string)d["revision"]!,
            name = "Corrected",
            club = "River IF",
            country = "DK",
            clubIdentifier = "IF-42",
            notes = "New note",
            contact = adult,
            teamContact = adult
        };
        var path = $"/entries/{id}/correct"; var write = Guid.NewGuid();
        (await Command(owner, path, edit, write)).EnsureSuccessStatusCode();
        (await Command(owner, path, edit, write)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Command(owner, path, edit, Guid.NewGuid())).StatusCode);
        d = await Details(owner, id);
        Assert.Equal(reference, (string?)d["reference"]); Assert.Equal(2500, (int)d["feeMinor"]!);
        Assert.Equal(2, d["history"]!.AsArray().Count); Assert.Equal("correct", (string?)d["history"]![0]!["action"]);
        Assert.Equal(adult.email, (string?)d["teamContact"]!["email"]);
        var sibling = await Details(owner, Id(d["siblings"]![0]));
        Assert.Equal("River IF", (string?)sibling["club"]); Assert.Equal("New note", (string?)sibling["notes"]);
        Assert.Equal(receipt, await (await Command(owner, "/manual", form, key)).Content.ReadAsStringAsync());
        await f.InDb(async db =>
        {
            var org = new Organization { Name = "Other", Slug = "unrelated" }; db.Add(org); await db.SaveChangesAsync();
            db.OrganizationMemberships.Add(new() { UserId = 1, OrganizationId = org.Id, IsActive = true, Role = OrganizationRole.Owner });
            await db.SaveChangesAsync(); owner.DefaultRequestHeaders.Add("X-Organization-Id", org.Id.ToString());
        });
        foreach (var (route, body) in new (string, object)[]{("/manual/review",cats),("/entries/search",new{}),
            ($"/entries/{id}/detail",new{}),(path,edit),($"/entries/{id}/transfer",new{destination=92,revision="x"}),
            ($"/entries/{id}/decision",new{revision="x",action="cancel"}),("/conversion",new{category=91}),
            ($"/entries/{id}/withdraw",new{revision="x",action="withdraw"})})
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(Admin + route, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Command(owner, "/manual", form, key)).StatusCode);
    }

    [Fact]
    public async Task TransferPreservesFeesAndQueuePriorityAndRequiresFreshExplicitConsent()
    {
        using var f = new Phase1ApiFactory(); await Seed(f); using var owner = f.CreateClient(); await Phase1ApiFactory.Login(owner);
        (await Submit(owner, await Quote(owner, 92, 91), Guid.NewGuid(), 92, 91)).EnsureSuccessStatusCode();
        var rows = (await Management(owner, "/entries/search", new { sort = "name", desc = false }))["rows"]!.AsArray();
        var id = Id(rows[0]); var occupant = Id(rows[1]); var d = await Details(owner, id);
        var path = $"/entries/{id}/transfer"; var rev = (string)d["revision"]!;
        var blocked = await Management(owner, path, new { destination = 91, revision = rev });
        Assert.Equal("Full", (string?)blocked["preview"]!["blocked"]);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + path, new { destination = 91, revision = rev, preview = (string)blocked["token"]! })).StatusCode);
        Assert.Equal(92, (int)(await Details(owner, id))["offeringId"]!);
        await Settings(owner, 1);
        (await Send(owner, await Quote(owner, 91), Guid.NewGuid(), true, 91)).EnsureSuccessStatusCode();
        var front = Id((await Management(owner, "/entries/search", new { status = "Waiting" }))["rows"]![0]);
        var preview = await Management(owner, path, new { destination = 91, revision = rev });
        Assert.Equal("Waiting", (string?)preview["preview"]!["result"]);
        var token = (string)preview["token"]!;
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + path, new { destination = 91, revision = rev, preview = token })).StatusCode);
        (await owner.PostAsJsonAsync(Admin + path, new { destination = 91, revision = rev, preview = token, acceptWaiting = true })).EnsureSuccessStatusCode();
        d = await Details(owner, id); Assert.Equal(2, (int)d["position"]!); Assert.Equal("DKK", (string?)d["currency"]); Assert.Equal(12500, (int)d["feeMinor"]!);
        var other = await Details(owner, occupant);
        (await owner.PostAsJsonAsync(Admin + $"/entries/{occupant}/decision", new { revision = (string)other["revision"]!, action = "reject", reason = "Released by organizer" })).EnsureSuccessStatusCode();
        var offered = await Details(owner, front);
        Assert.Equal("Offered", (string?)offered["allocation"]);
        var active = await Management(owner, $"/entries/{front}/transfer", new { destination = 92, revision = (string)offered["revision"]! });
        Assert.Equal("activeOffer", (string?)active["preview"]!["blocked"]);
        Assert.Equal(1, (int)(await Details(owner, id))["position"]!);
        rev = (string)(await Details(owner, id))["revision"]!;
        preview = await Management(owner, path, new { destination = 92, revision = rev });
        (await owner.PostAsJsonAsync(Admin + path, new { destination = 92, revision = rev, preview = (string)preview["token"]! })).EnsureSuccessStatusCode();
        d = await Details(owner, id); Assert.Equal("Submitted", (string?)d["allocation"]);
        var accept = await owner.PostAsJsonAsync(Admin + $"/entries/{id}/decision", new { revision = (string)d["revision"]!, action = "confirm" });
        accept.EnsureSuccessStatusCode(); d = await Details(owner, id); Assert.Equal("Accepted", (string?)d["allocation"]);
        (await owner.PostAsJsonAsync(Admin + $"/entries/{id}/decision", new { revision = (string)d["revision"]!, action = "cancelAll" })).EnsureSuccessStatusCode();
        Assert.Equal(1, (int)(await Board(owner))["metrics"]!["cancelled"]!);
    }

    [Fact]
    public async Task LastPlaceTakenAfterTransferPreviewPreservesSourceAndWholeRejectionReleasesIt()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var owner = f.CreateClient(); await Phase1ApiFactory.Login(owner);
        (await Submit(owner, await Quote(owner, 92, 92), Guid.NewGuid(), 92, 92)).EnsureSuccessStatusCode();
        var rows = (await Management(owner, "/entries/search", new { category = 92 }))["rows"]!.AsArray();
        var id = Id(rows[0]);
        var revision = (string)(await Details(owner, id))["revision"]!;
        var path = $"/entries/{id}/transfer";
        var preview = await Management(owner, path, new { destination = 91, revision });
        (await Submit(owner, await Quote(owner, 91), Guid.NewGuid(), 91)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + path, new { destination = 91, revision, preview = (string)preview["token"]! })).StatusCode);
        var unchanged = await Details(owner, id);
        Assert.Equal("Seven", (string?)unchanged["category"]);
        Assert.Equal(revision, (string?)unchanged["revision"]);
        var route = $"/entries/{id}/decision";
        var reject = new { revision, action = "rejectAll", reason = "Duplicate club submission" };
        var key = Guid.NewGuid();
        (await Command(owner,route,reject,key)).EnsureSuccessStatusCode();
        (await Command(owner,route,reject,key)).EnsureSuccessStatusCode();
        foreach (var row in rows) {
            var rejected = await Details(owner, Id(row));
            Assert.Equal("Declined", (string?)rejected["allocation"]);
            Assert.Equal(2, rejected["history"]!.AsArray().Count);
            Assert.Equal(reject.reason, (string?)rejected["history"]![0]!["detail"]);
        }
        Assert.Equal(0, (int)(await Board(owner))["categories"]![1]!["occupied"]!);
    }

    [Fact]
    public async Task ConversionIsAtomicIdempotentAndCannotRemoveSportingHistory()
    {
        using var f = new Phase1ApiFactory(); await Seed(f); using var owner = f.CreateClient(); await Phase1ApiFactory.Login(owner);
        await Settings(owner, 1);
        (await Send(owner, await Quote(owner, 92, 92, 91, 91), Guid.NewGuid(), true, 92, 92, 91, 91)).EnsureSuccessStatusCode();
        var rows = (await Management(owner, "/entries/search", new { sort = "name", desc = false }))["rows"]!.AsArray();
        int a = Id(rows[0]), b = Id(rows[1]), w = Id(rows[3]);
        var wait = await Management(owner, "/conversion", new { category = 91, entryId = w });
        Assert.Equal("ineligible", (string?)wait["preview"]!["lines"]![0]!["blocked"]);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + "/conversion", new { category = 91, entryId = w, preview = (string)wait["token"]! })).StatusCode);
        var p = await Management(owner, "/conversion", new { category = 92, entryId = a }); Assert.True((bool)p["preview"]!["create"]!);
        var input = new { category = 92, entryId = a, preview = (string)p["token"]! }; var key = Guid.NewGuid();
        var parallel = await Task.WhenAll(Command(owner, "/conversion", input, key), Command(owner, "/conversion", input, key), Command(owner, "/conversion", input, Guid.NewGuid()));
        Assert.All(parallel, r => r.EnsureSuccessStatusCode());
        var d = await Details(owner, a); var link = (int)d["sportingTeamId"]!; int cup = 0;
        await f.InDb(async db =>
        {
            cup = (await db.Teams.SingleAsync(t => t.Id == link)).TournamentId;
            db.Teams.Add(new() { TournamentId = cup, Name = "Test team 2" }); await db.SaveChangesAsync();
        });
        p = await Management(owner, "/conversion", new { category = 92 });
        Assert.Equal("nameConflict", (string?)p["preview"]!["lines"]![1]!["blocked"]);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + "/conversion", new { category = 92, preview = (string)p["token"]! })).StatusCode);
        await f.InDb(async db => { (await db.Teams.SingleAsync(t => t.TournamentId == cup && t.Id != link)).Name = "Manual IF"; await db.SaveChangesAsync(); });
        p = await Management(owner, "/conversion", new { category = 92 }); var bulk = new { category = 92, preview = (string)p["token"]! };
        var conversions = await Task.WhenAll(Management(owner, "/conversion", bulk), Management(owner, "/conversion", bulk));
        Assert.Equal(1, conversions.Sum(r => (int)r["added"]!));
        var bd = await Details(owner, b); var blink = (int)bd["sportingTeamId"]!;
        Assert.Equal(3, (int)(await Board(owner))["categories"]![1]!["occupied"]!);
        await f.InDb(async db =>
        {
            Assert.Equal(3, await db.Teams.CountAsync(t => t.TournamentId == cup));
            Assert.False(await db.Matches.AnyAsync(m => m.TournamentId == cup));
            Assert.False(await db.Groups.AnyAsync(g => g.TournamentId == cup));
        });
        var wd = await Details(owner, w);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + $"/entries/{w}/decision", new { revision = (string)wd["revision"]!, action = "cancelAll" })).StatusCode);
        Assert.Equal("Waiting", (string?)(await Details(owner, w))["allocation"]);
        Assert.Equal("withdrawFirst", (string?)(await Management(owner, $"/entries/{a}/transfer", new { destination = 91, revision = (string)(await Details(owner, a))["revision"]! }))["preview"]!["blocked"]);
        (await owner.PostAsJsonAsync(Admin + $"/entries/{b}/withdraw", new { revision = (string)bd["revision"]!, action = "withdraw" })).EnsureSuccessStatusCode();
        bd = await Details(owner, b);
        (await owner.PostAsJsonAsync(Admin + $"/entries/{b}/decision", new { revision = (string)bd["revision"]!, action = "cancel" })).EnsureSuccessStatusCode();
        Assert.Equal("ineligible", (string?)(await Management(owner, "/conversion", new { category = 92, entryId = b }))["preview"]!["lines"]![0]!["blocked"]);
        async Task Protected(string blocker)
        {
            var entry = await Details(owner, a); Assert.Equal(blocker, (string?)entry["sporting"]!["blocked"]);
            Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Admin + $"/entries/{a}/withdraw", new { revision = (string)entry["revision"]!, action = "withdraw" })).StatusCode);
        }
        foreach (var status in new[] { TournamentStatus.InProgress, TournamentStatus.Completed })
        {
            await f.InDb(db => db.Tournaments.Where(t => t.Id == cup).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, status)));
            await Protected("sportActive");
        }
        await f.InDb(async db =>
        {
            var t = await db.Tournaments.SingleAsync(t => t.Id == cup); t.Status = TournamentStatus.Draft;
            var team = await db.Teams.SingleAsync(t => t.Id == link); team.Group = new() { TournamentId = cup, Name = "Group A" };
            await db.SaveChangesAsync();
        });
        await Protected("sportGroup");
        await f.InDb(async db => { db.Matches.Add(new() { TournamentId = cup, HomeTeamId = link }); await db.SaveChangesAsync(); });
        await Protected("sportFixtures");
        await f.InDb(async db => { (await db.Matches.SingleAsync(m => m.TournamentId == cup)).HomeScore = 2; await db.SaveChangesAsync(); });
        await Protected("sportResults");
        await f.InDb(async db =>
        {
            Assert.True(await db.Teams.AnyAsync(t => t.Name == "Manual IF")); Assert.False(await db.Teams.AnyAsync(t => t.Id == blink));
            Assert.Equal(2, (await db.Matches.SingleAsync(m => m.TournamentId == cup)).HomeScore);
            Assert.Equal(1, await db.Set<AllocationChange>().CountAsync(h => h.RegisteredTeamId == a && h.Action == "convert"));
        });
    }

    [Fact]
    public async Task PopulatedAllocationSchemaUpgradesWithQueueOfferAndFeeIntact()
    {
        using var f = new Phase1ApiFactory(); await Seed(f); using var owner = f.CreateClient(); await Phase1ApiFactory.Login(owner);
        await Settings(owner, 1);
        (await Send(owner, await Quote(owner, 91, 91, 91), Guid.NewGuid(), true, 91, 91, 91)).EnsureSuccessStatusCode();
        await Settings(owner, 2);
        await f.InDb(async db =>
        {
            var old = db is MySqlLigaCupContext ? "20261213031016_CategoryAllocation" : "20261213030951_CategoryAllocation";
            var before = await db.RegisteredTeams.AsNoTracking().OrderBy(e => e.Id).ToArrayAsync();
            var history = await db.Set<AllocationChange>().CountAsync();
            await db.GetService<IMigrator>().MigrateAsync(old);
            var inventory = await HistoricalPublication.Inventory(db, "local", "https://example.test");
            await db.Database.MigrateAsync();
            Assert.Equal(inventory.Tournaments.ToArray(), (await HistoricalPublication.Inventory(db, "local", "https://example.test")).Tournaments.ToArray());
            var after = await db.RegisteredTeams.AsNoTracking().OrderBy(e => e.Id).ToArrayAsync();
            Assert.Equal(before.Select(e => (e.Id, e.Allocation, e.ExpiresUtc, e.Category, e.FeeMinor)), after.Select(e => (e.Id, e.Allocation, e.ExpiresUtc, e.Category, e.FeeMinor)));
            Assert.Equal(history, await db.Set<AllocationChange>().CountAsync());
            Assert.All(after, e => Assert.Null(e.QueueTicket));
        });
    }
}
