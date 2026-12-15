using LigaCup.API.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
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

[Trait("Category", "DatabaseIntegration")]
public partial class RegistrationTests
{
    const string Event = "/api/listings/phase-one";
    const string Path = Event + "/registration";
    const string Admin = "/api/admin/registrations/phase-one";

    static async Task Seed(Phase1ApiFactory f)
    {
        await f.SeedTournament();
        await f.InDb(async db =>
        {
            var l = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            l.ResultsOnly = false;
            l.DefaultCapacity = 1;
            l.DefaultCurrency = "EUR";
            l.DefaultFeeMinor = 2500;
            l.DefaultPricingModel = PricingModel.PerTeam;
            l.Offerings.AddRange([
                new() { Id = 91, Name = "Five", InheritCapacity = true, InheritFee = true },
                new() { Id = 92, Name = "Seven", PricingModel = PricingModel.PerTeam, FeeMinor = 12500, Currency = "DKK" }
            ]);
            db.AddRange(l.Offerings);
            await db.SaveChangesAsync();
        });
    }

    static async Task<string> Quote(HttpClient client, params int[] ids)
    {
        var reply = await client.PostAsJsonAsync(Path + "/review", ids);
        reply.EnsureSuccessStatusCode();
        return (string)(await reply.Content.ReadFromJsonAsync<JsonObject>())!["reviewToken"]!;
    }

    static Task<HttpResponseMessage> Submit(HttpClient client, string token, Guid key, params int[] ids)
    {
        return Send(client, token, key, false, ids);
    }

    static Task<HttpResponseMessage> Send(HttpClient client, string token, Guid key, bool acknowledgeWaiting, params int[] ids)
    {
        var contact = new { name = "Synthetic Coach", email = "coach@example.test", phone = "+45 1234 5678" };
        var body = new { club = "Test IF", country = "DK", acknowledgeWaiting, contact, notes = "Test note", reviewToken = token,
            teams = ids.Select((id,i) => new { name = $"Test team {i+1}", offeringId = id,
                contact = i == 0 ? null : contact, feeMinor = 1 }), total = 1 };
        var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return client.SendAsync(request);
    }

    [Fact]
    public async Task MixedCategoriesSnapshotServerFeesAndStayPrivateAcrossOrganizerEdits()
    {
        using var f = new Phase1ApiFactory();
        using var guest = f.CreateClient();
        using var owner = f.CreateClient();
        await Seed(f);
        await Phase1ApiFactory.Login(owner);
        var key = Guid.NewGuid();
        var old = await Quote(guest, 91, 92);
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultFeeMinor, 2600)));
        var changed = await Submit(guest, old, key, 91, 92);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        var token = (string)(await changed.Content.ReadFromJsonAsync<JsonObject>())!["review"]!["reviewToken"]!;
        Assert.NotEqual(old, token);
        await f.InDb(async db => Assert.Empty(await db.Registrations.ToArrayAsync()));
        var response = await Submit(guest, token, key, 91, 92);
        response.EnsureSuccessStatusCode();
        var receipt = await response.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal(new[] {2600,12500}, receipt!["totals"]!.AsArray().Select(p => (int)p!["feeMinor"]!));
        Assert.Equal(new[] {"EUR","DKK"}, receipt["totals"]!.AsArray().Select(p => (string)p!["currency"]!));
        Assert.Equal("Submitted", (string?)receipt["status"]);
        var reference = (string)receipt["reference"]!;
        Assert.Matches("^LC-[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{4}-[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{4}$", reference);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(Path + "/" + reference)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(Admin + "?reference=" + reference)).StatusCode);
        Assert.DoesNotContain("coach@example", receipt.ToString());
        var listing = (await guest.GetFromJsonAsync<JsonObject>(Event))!;
        Assert.Equal("Full", (string?)listing["offerings"]![0]!["availability"]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(Admin)).StatusCode);
        foreach (var path in new[] {Event, "/api/listings", "/api/tournaments", "/api/tournaments/phase-one", "/api/contact"})
        {
            var json = await guest.GetStringAsync(path);
            Assert.DoesNotContain("coach@example", json);
            Assert.DoesNotContain((string)receipt["reference"]!, json);
            Assert.DoesNotContain("Test team 1", json);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync("/api/admin/tournaments/10")).StatusCode);
        var rows = await owner.GetFromJsonAsync<JsonArray>(Admin);
        Assert.Equal("coach@example.test", (string?)Assert.Single(rows!)!["teams"]![1]!["email"]);
        await f.InDb(async db =>
        {
            var foreign = new Organization { Name = "Other", Slug = "other-reg" };
            db.Add(foreign); await db.SaveChangesAsync();
            db.OrganizationMemberships.Add(new() { OrganizationId = foreign.Id, UserId = 1, IsActive = true, Role = OrganizationRole.Owner });
            var l = await db.Listings.Include(l=>l.Offerings).SingleAsync(l=>l.TournamentId==10);
            l.Publication = PublicationState.Unpublished;
            l.Offerings.Remove(l.Offerings.Single(o=>o.Id==91));
            l.Offerings[0].FeeMinor = 50000;
            await db.SaveChangesAsync();
            owner.DefaultRequestHeaders.Add("X-Organization-Id", foreign.Id.ToString());
            Assert.Equal(4, await db.Teams.CountAsync());
        });
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Admin)).StatusCode);
        var replay = await Submit(guest, token, key, 91, 92);
        Assert.True(JsonNode.DeepEquals(receipt, await replay.Content.ReadFromJsonAsync<JsonObject>()));
        Assert.Equal(HttpStatusCode.Conflict, (await Submit(guest, token, key, 92)).StatusCode);
        await f.InDb(async db => {
            var entries = await db.RegisteredTeams.OrderBy(e=>e.Id).ToArrayAsync();
            Assert.Null(entries[0].OfferingId);
            Assert.Equal(("Five",2600), (entries[0].Category,entries[0].FeeMinor));
            Assert.Equal(12500, entries[1].FeeMinor);
        });
    }

    [Fact]
    public async Task LastPlaceIsSerializedAndIdenticalConcurrentRetriesCreateOneEntry()
    {
        using var f = new Phase1ApiFactory();
        using var client = f.CreateClient();
        await Seed(f);
        var token = await Quote(client,91);
        var keys = new[] {Guid.NewGuid(),Guid.NewGuid()};
        var replies = await Task.WhenAll(keys.Select(key=>Submit(client,token,key,91)));
        Assert.Single(replies, r=>r.StatusCode == HttpStatusCode.OK);
        Assert.Single(replies, r=>r.StatusCode == HttpStatusCode.Conflict);
        token = await Quote(client,92);
        var same = Guid.NewGuid();
        var duplicates = await Task.WhenAll(Submit(client,token,same,92),Submit(client,token,same,92));
        Assert.All(duplicates, r=>r.EnsureSuccessStatusCode());
        Assert.Equal(await duplicates[0].Content.ReadAsStringAsync(), await duplicates[1].Content.ReadAsStringAsync());
        await f.InDb(async db => {
            Assert.Equal(2, await db.Registrations.CountAsync());
            Assert.Equal(2, await db.RegisteredTeams.CountAsync());
            foreach (var status in Enum.GetValues<RegistrationStatus>())
            {
                await db.Registrations.ExecuteUpdateAsync(s=>s.SetProperty(r=>r.Status,status));
                Assert.Equal(status is RegistrationStatus.Accepted or RegistrationStatus.Submitted ? 2 : 0, (await CategoryCapacity.Read(db, [91,92], DateTime.UtcNow, default)).Values.Sum(c => c.Occupied));
            }
        });
    }

    [Theory]
    [InlineData("inactive-org",404)] [InlineData("draft",404)] [InlineData("withdrawn",404)] [InlineData("results",404)]
    [InlineData("closed",409)] [InlineData("later",409)] [InlineData("inactive",409)] [InlineData("manual",409)]
    [InlineData("foreign",409)] [InlineData("over-limit",409)]
    public async Task IneligibleSelectionRejectsTheEntireRegistration(string condition, int code)
    {
        using var f = new Phase1ApiFactory();
        using var client = f.CreateClient();
        await Seed(f);
        int[] ids = [92,91];
        var token = await Quote(client,ids);
        await f.InDb(async db => {
            var listing = await db.Listings.Include(l=>l.Offerings).SingleAsync(l=>l.TournamentId==10);
            var offer = listing.Offerings.Single(o=>o.Id==91);
            switch(condition)
            {
                case "inactive-org": (await db.Organizations.SingleAsync()).IsActive = false; break;
                case "draft": listing.Publication = PublicationState.Draft; break;
                case "withdrawn": listing.Publication = PublicationState.Unpublished; break;
                case "results": listing.ResultsOnly = true; break;
                case "closed": listing.ClosesUtc = DateTime.UtcNow.AddSeconds(-1); break;
                case "later": offer.OpensUtc = DateTime.UtcNow.AddDays(1); break;
                case "manual": offer.ManuallyClosed = true; break;
                case "inactive": offer.Active = false; break;
                case "foreign": offer.ListingId = (await db.Listings.SingleAsync(l=>l.TournamentId==20)).Id; break;
                case "over-limit": ids = [92,91,91]; break;
            }
            await db.SaveChangesAsync();
        });
        Assert.Equal(code, (int)(await Submit(client,token,Guid.NewGuid(),ids)).StatusCode);
        Assert.Equal(code, (int)(await client.PostAsJsonAsync(Path+"/review",ids)).StatusCode);
        await f.InDb(async db => { Assert.Empty(await db.Registrations.ToListAsync()); Assert.Empty(await db.RegisteredTeams.ToListAsync()); });
    }

    [Fact]
    public async Task ReferenceCollisionsRetryUnderTheWriteLockAndExhaustionRollsBack()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        const string first = "LC-AAAA-2222", second = "LC-BBBB-3333", third = "LC-CCCC-4444";
        var candidates = new Queue<string>(new[] { first, first, second }.Concat(Enumerable.Repeat(first, 8)).Append(third));
        using var app = f.WithWebHostBuilder(b => b.ConfigureServices(services =>
            services.AddSingleton<NewRegistrationReference>(() => candidates.Dequeue())));
        using var client = app.CreateClient();
        var token = await Quote(client, 92);
        async Task<string?> Reference(Guid key)
        {
            var result = await Submit(client, token, key, 92);
            result.EnsureSuccessStatusCode();
            return (string?)(await result.Content.ReadFromJsonAsync<JsonObject>())!["reference"];
        }

        Assert.Equal(first, await Reference(Guid.NewGuid()));
        var key = Guid.NewGuid();
        Assert.Equal(second, await Reference(key));
        Assert.Equal(second, await Reference(key));
        var retry = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Submit(client, token, retry, 92)).StatusCode);
        await f.InDb(async db => Assert.Equal(2, await db.RegisteredTeams.CountAsync()));
        Assert.Equal(third, await Reference(retry));
        Assert.Empty(candidates);
    }

    [Fact]
    public async Task CountryUsesAssignedUppercaseCodesAndRejectsFreeTextBeforeWriting()
    {
        using var f = new Phase1ApiFactory();
        using var client = f.CreateClient();
        await Seed(f);
        var token = await Quote(client, 92);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Task<HttpResponseMessage> Register(string country) => client.PostAsJsonAsync(Path, new {
            club = "Test IF", country, reviewToken = token,
            contact = new { name = "Test Coach", email = "coach@example.test", phone = "12345678" },
            teams = new[] { new { name = "Test team", offeringId = 92 } }
        });
        foreach (var invalid in new[] { "", "Denmark", "ZZ", "EU", "D1" })
        {
            var response = await Register(invalid);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("country", await response.Content.ReadAsStringAsync());
        }
        (await Register(" se ")).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.Equal("SE", (await db.Registrations.SingleAsync()).Country));
    }

    [Fact]
    public async Task InvalidContactOperationAndExcessRequestsAreRejected()
    {
        using var f = new Phase1ApiFactory();
        using var client = f.CreateClient();
        await Seed(f);
        var quote = await Quote(client, 91);
        var body = new { club="Test IF", country="DK", contact=new { name="Coach", email="invalid", phone="12345678" },
            teams=new[] { new {name="Test team", offeringId=91} }, reviewToken=quote };
        var noKey = await client.PostAsJsonAsync(Path, body);
        Assert.Equal(HttpStatusCode.BadRequest,noKey.StatusCode);
        client.DefaultRequestHeaders.Add("Idempotency-Key",Guid.NewGuid().ToString());
        var invalid = await client.PostAsJsonAsync(Path,body);
        Assert.Equal(HttpStatusCode.BadRequest,invalid.StatusCode);
        Assert.Contains("email",(await invalid.Content.ReadAsStringAsync()));
        await f.InDb(async db=>Assert.Empty(await db.Registrations.ToArrayAsync()));
        for (int i=0; i<37; i++)
            Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsJsonAsync(Path+"/review",Array.Empty<int>())).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests,(await client.PostAsJsonAsync(Path+"/review",new[]{91})).StatusCode);
    }

    [Fact]
    public async Task CandidateInventoryRunsOnAcceptedSchemaBeforeAndAfterUpgrade()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        await f.InDb(async db => {
            db.Contacts.Add(new() { OrganizationId=1, Email="desk@example.test", TournamentEligible=true, Verified=true });
            await db.SaveChangesAsync();
            var prior = db is MySqlLigaCupContext ? "20261213003352_IndependentTournamentContacts" : "20261213003340_IndependentTournamentContacts";
            await db.GetService<IMigrator>().MigrateAsync(prior);
            var before = await HistoricalPublication.Inventory(db,"local","https://example.test");
            Assert.Equal(2,before.Tournaments.Count);
            await db.Database.MigrateAsync();
            var after = await HistoricalPublication.Inventory(db,"local","https://example.test");
            Assert.Equal(before.Tournaments.ToArray(),after.Tournaments.ToArray());
            Assert.Equal(2,await db.Set<ParticipationOffering>().CountAsync());
            Assert.True((await db.Contacts.AsNoTracking().SingleAsync()).TournamentEligible);
            Assert.Empty(await db.Registrations.ToArrayAsync());
        });
    }
}
