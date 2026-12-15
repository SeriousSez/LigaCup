using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task ManualEntryWhenPublicAndOffersDisabledPreservesQuotedAmountsAndRejectsTampering()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Offerings).SingleAsync(l => l.TournamentId == 10);
            listing.Publication = PublicationState.Draft;
            listing.DefaultCurrency = "DKK";
            listing.DefaultCapacity = 2;
            listing.DefaultFeeMinor = 5000;
            listing.DefaultPricingModel = PricingModel.PerPlayer;
            listing.DefaultSquadLimit = 12;
            listing.Offerings.Single(o => o.Id == 91).ManuallyClosed = true;
            await db.SaveChangesAsync();
        });
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Registration:Public", "false").UseSetting("Registration:Offers", "false"));
        using var owner = host.CreateClient();
        var lines = new[] { new { offeringId = 91, playerCount = 8 }, new { offeringId = 91, playerCount = 10 } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.GetAsync(Admin + "/manual")).StatusCode);
        await Phase1ApiFactory.Login(owner);
        foreach (var route in new[] { Path + "/quote", "/api/place-offers" })
            Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(route, lines)).StatusCode);
        foreach (var players in new int?[] { null, 0, -1, 13 })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Admin + "/manual/quote",
                new[] { new { offeringId = 91, playerCount = players } })).StatusCode);
        var quote = await Management(owner, "/manual/quote", lines);
        var contact = new { name = "Test Coach", phone = "12345678", email = "coach@example.test" };
        object Form(int count) => new
        {
            contact, club = "Test IF", country = "DK", reviewToken = (string)quote["reviewToken"]!, total = 1,
            teams = lines.Select((line, i) => new { line.offeringId, name = $"IF {i}", playerCount = i == 0 ? count : 10, feeMinor = 1 })
        };
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await Command(owner, "/manual", Form(9), key)).StatusCode);
        var response = await Command(owner, "/manual", Form(8), key);
        response.EnsureSuccessStatusCode();
        var receipt = await response.Content.ReadAsStringAsync();
        var original = JsonNode.Parse(receipt)!;
        Assert.Equal(90000, (int)original["totals"]![0]!["feeMinor"]!);
        Assert.Equal(new[] { 40000, 50000 }, original["teams"]!.AsArray().Select(t => (int)t!["feeMinor"]!));
        var page = await Management(owner, "/entries/search", new { q = "IF 0" });
        var id = Id(Assert.Single(page["rows"]!.AsArray()));
        var details = await Details(owner, id);
        Assert.Equal("Manual", (string?)details["source"]);
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10).ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultFeeMinor, 100)));
        var edit = new { contact, club = "Test IF", country = "DK", revision = (string)details["revision"]!, name = "IF 0", playerCount = 9 };
        (await Command(owner, $"/entries/{id}/correct", edit, Guid.NewGuid())).EnsureSuccessStatusCode();
        var changed = await Details(owner, id);
        Assert.Equal(45000, (int)changed["feeMinor"]!);
        Assert.Equal(40000, (int)changed["originalFeeMinor"]!);
        Assert.Equal(95000, (int)changed["totals"]![0]!["feeMinor"]!);
        Assert.Equal(90000, (int)changed["originalTotals"]![0]!["feeMinor"]!);
        Assert.Equal(receipt, await (await Command(owner, "/manual", Form(8), key)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FreeAndUnlimitedOverrideAndMixedOnlineQuoteUseIndependentCategoryRules()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Offerings).SingleAsync(l => l.TournamentId == 10);
            listing.DefaultPricingModel = PricingModel.PerPlayer;
            listing.DefaultSquadLimit = 12;
            db.Add(new ParticipationOffering { ListingId = listing.Id, Id = 93, Name = "Free", PricingModel = PricingModel.Free, InheritSquadLimit = false });
            await db.SaveChangesAsync();
        });
        using var client = f.CreateClient();
        var lines = new[] { new { offeringId = 91, playerCount = (int?)8 }, new { offeringId = 92, playerCount = (int?)10 },
            new { offeringId = 93, playerCount = (int?)null } };
        var response = await client.PostAsJsonAsync(Path + "/quote", lines);
        response.EnsureSuccessStatusCode();
        var quote = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(new[] { 20000, 12500, 0 }, quote!["lines"]!.AsArray().Select(t => (int)t!["feeMinor"]!));
        Assert.Equal(new[] { "PerPlayer", "PerTeam", "Free" }, quote["lines"]!.AsArray().Select(t => (string)t!["pricingModel"]!));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Path + "/review", new[] { 92 })).StatusCode);
        Assert.Throws<RequestValidationException>(() => ParticipationPricing.Total(PricingModel.PerPlayer, int.MaxValue, 2, null));
        Assert.Throws<RequestValidationException>(() => ParticipationPricing.Validate(PricingModel.PerPlayer, 0));
        Assert.Throws<RequestValidationException>(() => ParticipationPricing.Validate(PricingModel.Free, 1));
    }

    [Fact]
    public async Task BulkRosterIsAtomicAndValidatesKnownSquadsAndStalePreviews()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var client = f.CreateClient();
        await Phase1ApiFactory.Login(client);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Offerings).SingleAsync(l => l.TournamentId == 10);
            listing.DefaultCapacity = 5;
            listing.DefaultSquadLimit = 12;
            listing.Offerings.Single(o => o.Id == 91).CompetitionId = 10;
            await db.SaveChangesAsync();
        });
        const string teams = "/api/admin/tournaments/10/teams";
        Task<HttpResponseMessage> Add(params string[] names) => client.PostAsJsonAsync(teams + "/bulk", new { names, existingTeamIds = new[] { 10, 11, 12 } });
        Assert.Equal(HttpStatusCode.Conflict, (await Add("One", " one ")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Add(" Home ", "Second")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Add("One", "Two", "Three")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(teams, new { name = "Too many", squadSize = 13 })).StatusCode);
        var saved = await Add(" One ", "Two");
        saved.EnsureSuccessStatusCode();
        Assert.Equal(2, (int)(await saved.Content.ReadFromJsonAsync<JsonObject>())!["added"]!);
        var capacity = (await client.GetFromJsonAsync<JsonObject>("/api/admin/tournaments/phase-one"))!["rosterCapacity"]!;
        Assert.Equal(5, (int)capacity["occupied"]!);
        Assert.Equal(5, (int)capacity["limit"]!);
        Assert.Equal(0, (int)capacity["available"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await Add("Third")).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(5, await db.Teams.CountAsync(t => t.TournamentId == 10));
            Assert.Null((await db.Teams.SingleAsync(t => t.Name == "One")).SquadSize);
            Assert.Empty(await db.Registrations.ToArrayAsync());
        });
    }

    [Fact]
    public async Task TeamPageSharesPlacesWithRegistrationsAndKeepsReservationsOutOfAvailableCount()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Offerings).SingleAsync(l => l.TournamentId == 10);
            listing.DefaultCapacity = 5;
            listing.Offerings.Single(o => o.Id == 91).CompetitionId = 10;
            await db.SaveChangesAsync();
        });
        (await Submit(guest, await Quote(guest, 91), Guid.NewGuid(), 91)).EnsureSuccessStatusCode();
        const string url = "/api/admin/tournaments/phase-one";
        async Task AssertCapacity(int occupied, int reserved, int? available)
        {
            var places = (await owner.GetFromJsonAsync<JsonObject>(url))!["rosterCapacity"]!;
            Assert.Equal(occupied, (int)places["occupied"]!);
            Assert.Equal(reserved, (int)places["reserved"]!);
            Assert.Equal(available, (int?)places["available"]);
        }
        await AssertCapacity(4, 0, 1);
        await f.InDb(async db =>
        {
            var entry = await db.RegisteredTeams.SingleAsync();
            entry.SportingTeamId = 10;
            await db.SaveChangesAsync();
        });
        await AssertCapacity(3, 0, 2);
        await f.InDb(async db =>
        {
            var entry = await db.RegisteredTeams.SingleAsync();
            entry.SportingTeamId = null;
            entry.Allocation = AllocationStatus.Offered;
            entry.ReservedUtc = DateTime.UtcNow;
            entry.ExpiresUtc = DateTime.UtcNow.AddHours(1);
            await db.SaveChangesAsync();
        });
        await AssertCapacity(3, 1, 1);
        await f.InDb(db => db.RegisteredTeams.ExecuteUpdateAsync(s => s
            .SetProperty(e => e.Allocation, AllocationStatus.Waiting)
            .SetProperty(e => e.ReservedUtc, (DateTime?)null)
            .SetProperty(e => e.ExpiresUtc, (DateTime?)null)));
        await AssertCapacity(3, 0, 1);
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultCapacity, (int?)null)));
        await AssertCapacity(3, 0, null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(url)).StatusCode);
        Assert.DoesNotContain("rosterCapacity", await guest.GetStringAsync("/api/tournaments/phase-one"));
    }

    [Fact]
    public async Task PlannedMatchEditsProtectSharedPitchTeamDurationAndBreak()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var client = f.CreateClient();
        await Phase1ApiFactory.Login(client);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Offerings).SingleAsync(l => l.TournamentId == 10);
            listing.WizardStep = 5;
            listing.SelectedPitches = """["A","B"]""";
            var sibling = listing.Offerings.Single(o => o.Id == 91);
            sibling.CompetitionId = 20;
            sibling.PreparedCompetition = true;
            var cup = await db.Tournaments.SingleAsync(t => t.Id == 10);
            cup.PeriodCount = 2;
            cup.PeriodDurationMinutes = 10;
            cup.BreakDurationMinutes = 3;
            cup.MatchIntervalMinutes = 5;
            await db.SaveChangesAsync();
        });
        Task<HttpResponseMessage> Match(int id, int minute, int pitch) =>
            client.PostAsJsonAsync($"/api/admin/tournaments/{id}/matches", new {
                stage = "Group", round = 1, pitchNumber = pitch, homeTeamId = id,
                kickoffUtc = new DateTime(2027, 5, 1, 9, minute, 0, DateTimeKind.Utc)
            });
        (await Match(10, 0, 1)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Match(10, 20, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Match(20, 27, 1)).StatusCode);
        (await Match(20, 28, 1)).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.Equal(2, await db.Matches.CountAsync()));
    }

    [Fact]
    public async Task HistoricalTeamPricesAndManualSourceSurviveParticipationMigration()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var client = f.CreateClient();
        await Phase1ApiFactory.Login(client);
        var quote = await Management(client, "/manual/review", new[] { 91 });
        var form = new { contact = new { name = "Test Coach", phone = "12345678", email = "coach@example.test" },
            club = "Test IF", country = "DK", reviewToken = (string)quote["reviewToken"]!, teams = new[] { new { name = "A", offeringId = 91 } } };
        (await Command(client, "/manual", form, Guid.NewGuid())).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var old = db.Database.IsSqlite() ? "20261213034231_OrganizerRegistrationManagement" : "20261213034310_OrganizerRegistrationManagement";
            await db.GetService<IMigrator>().MigrateAsync(old);
            await db.Database.MigrateAsync();
            db.ChangeTracker.Clear();
            var reg = await db.Registrations.Include(r => r.Entries).SingleAsync();
            var entry = Assert.Single(reg.Entries);
            Assert.Equal(RegistrationSource.Manual, reg.Source);
            Assert.Equal((PricingModel.PerTeam, 2500, 2500, "EUR"), (entry.PricingModel, entry.UnitPriceMinor, entry.FeeMinor, entry.Currency));
            Assert.Null(entry.PlayerCount);
            Assert.Equal(PricingModel.PerTeam, (await db.Listings.SingleAsync(l => l.TournamentId == 10)).DefaultPricingModel);
        });
    }
}
