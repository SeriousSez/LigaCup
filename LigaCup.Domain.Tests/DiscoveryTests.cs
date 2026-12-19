using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task DiscoveryMigrationPreservesLegacyProfileMembershipAndExactRevision()
    {
        using var f = new Phase1ApiFactory();
        using var c = f.CreateClient();
        await f.InDb(async db =>
        {
            var previous = db.Database.IsSqlite() ? "20261217010743_ParticipantAccounts" : "20261217010747_ParticipantAccounts";
            await db.GetService<IMigrator>().MigrateAsync(previous);
            var original = "{\"Club\":\"Nord\",\"BirthYear\":2018}";
            var now = new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO ManagedTeams (Id,Club,Name,Country,BirthYear,Version,CreatedUtc,ModifiedUtc,CreationKey)
                VALUES (77,'Nord','Blå','DK',2018,1,{now},{now},'legacy')
                """);
            await db.Database.ExecuteSqlAsync($"INSERT INTO TeamMemberships (ManagedTeamId,UserId,Role,JoinedUtc) VALUES (77,1,0,{now})");
            await db.Database.ExecuteSqlAsync($"INSERT INTO ProfileRevisions (ManagedTeamId,Version,ActorId,AtUtc,Snapshot) VALUES (77,1,1,{now},{original})");
            await db.Database.MigrateAsync();
            var team = await db.ManagedTeams.Include(t=>t.Members).Include(t=>t.History).SingleAsync();
            Assert.Equal((77,"Blå",2018),(team.Id,team.Name,team.BirthYear));
            Assert.Null(team.TeamType);
            Assert.Null(team.AgeGroup);
            Assert.Null(team.LocationName);
            Assert.Equal(original,Assert.Single(team.History).Snapshot);
            Assert.Equal((1, TeamRole.Owner),(Assert.Single(team.Members).UserId,team.Members[0].Role));
        });
    }

    private const string Discover = "/api/listings/discover";

    [Fact]
    public async Task OdenseRadiusRequiresCoordinatesEvenWithAnAddressAndPlaceId()
    {
        using var f = new Phase1ApiFactory();
        await f.SeedTournament();
        using var client = f.CreateClient();
        await f.InDb(async db =>
        {
            foreach (var (id, longitude) in new (int, decimal?)[] { (31, null), (32, 12m), (33, 17m) })
            {
                var snapshot = Pin(0);
                snapshot.Content = JsonSerializer.Serialize(snapshot.Read() with {
                    Name = "Test Stadion", Street = "Testvej 1", PlaceId = "test-place",
                    Latitude = longitude.HasValue ? 55.4m : null, Longitude = longitude
                });
                db.Listings.Add(new() {
                    Tournament = new() { Id = id, OrganizationId = 1, Name = "Cup " + id, Slug = "cup-" + id },
                    Publication = PublicationState.Published, VenueVersion = snapshot
                });
            }
            await db.SaveChangesAsync();
        });
        async Task<JsonObject> Search(DiscoveryFilter filter)
        {
            var response = await client.PostAsJsonAsync(Discover, filter);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        var odense = new DiscoveryFilter(55.39594, 10.38831, Nearest: true, Query: "stadion");
        var all = await Search(odense);
        Assert.Equal(3, (int)all["total"]!);
        Assert.Equal(31, (int)all["items"]![2]!["listing"]!["id"]!);
        Assert.Null(all["items"]![2]!["distanceKm"]);
        Assert.True((double)all["items"]![1]!["distanceKm"]! > 250);
        var nearby = await Search(odense with { Radius = 250, Size = 1 });
        Assert.Equal(1, (int)nearby["total"]!);
        Assert.Equal(32, (int)nearby["items"]![0]!["listing"]!["id"]!);
        Assert.InRange((double)nearby["items"]![0]!["distanceKm"]!, 100, 103);
    }

    [Fact]
    public async Task TeamClassificationAndLocationAreConditionalPrivateAndEditable()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        using var other = f.CreateClient();
        var place = new ClubLocation("Test IF", "Køge", "DK", 55.45802, 12.18214, null);
        var signup = SignupFor(Coach);
        (await c.PostAsJsonAsync(Account + "/signup", signup with { Team = Profile with { Location = place } })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync(Account + "/verify", new { token = mail.Token, password = Secret })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, Coach, Secret);
        async Task<JsonNode> Team() => Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))!)!;
        var team = await Team();
        Assert.Equal("Køge", (string?)team["location"]!["locality"]);
        Assert.Null(team["birthYear"]);
        var url = Account + "/teams/" + (int)team["id"]!;
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync(Account + "/teams")).StatusCode);
        await Join(other, mail, "private@example.test");
        Assert.Null(Assert.Single((await other.GetFromJsonAsync<JsonArray>(Account + "/teams"))!)!["location"]);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(url, Profile with { Version = 1 })).StatusCode);
        var edit = Profile with { Version = 1 };
        foreach (var bad in new[] {edit with { TeamType = null, AgeGroup = null }, edit with { TeamType = "Senior" },
            edit with { AgeGroup = null }, edit with { AgeGroup = "U0" }, edit with { TeamType = "unknown" },
            edit with { Location = place with { Country = "SE" } }, edit with { Location = place with { Latitude = 91 } },
            edit with { Location = place with { Longitude = -181 } }, edit with { Location = place with { Latitude = null } },
            edit with { Location = place with { PlaceId = "provider" } }})
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync(url, bad)).StatusCode);
        var senior = edit with { TeamType = "Senior", AgeGroup = null, Location = place with { Longitude = 15 } };
        (await c.PutAsJsonAsync(url, senior)).EnsureSuccessStatusCode();
        Assert.Equal(15, (double)(await Team())["location"]!["longitude"]!);
        Assert.Null((await Team())["ageGroup"]);
        (await c.PutAsJsonAsync(url, edit with { Version = 2, AgeGroup = "U5" })).EnsureSuccessStatusCode();
        Assert.Null((await Team())["location"]);
        Assert.Equal("U5", (string?)(await Team())["ageGroup"]);
        using var request = new HttpRequestMessage(HttpMethod.Post, Account + "/teams") { Content = JsonContent.Create(senior) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        (await c.SendAsync(request)).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.All(await db.ProfileRevisions.ToListAsync(), r => Assert.DoesNotContain("Køge", r.Snapshot)));
    }

    [Fact]
    public async Task UnclassifiedProfileCanRegisterEditAndClassifyWithoutLosingYearOrRewritingHistory()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        await Seed(f);
        await Join(c, mail);
        await f.InDb(db => db.ManagedTeams.ExecuteUpdateAsync(s => s.SetProperty(t => t.BirthYear, 2016)
            .SetProperty(t => t.TeamType, (string?)null).SetProperty(t => t.AgeGroup, (string?)null)));
        var team = Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))!)!;
        var id = (int)team["id"]!;
        Assert.Null(team["teamType"]);
        (await Linked(c,id,92,await Quote(c,92),Guid.NewGuid())).EnsureSuccessStatusCode();
        var url = Account + "/teams/" + id;
        (await c.PutAsJsonAsync(url, Profile with { Version = 1, TeamType = null, AgeGroup = null, Name = "Renamed" })).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync(url, Profile with { Version = 2, AgeGroup = "U19" })).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var saved = await db.ManagedTeams.SingleAsync();
            Assert.Equal((2016,"U19"),(saved.BirthYear,saved.AgeGroup));
            var original = JsonNode.Parse((await db.RegisteredTeams.SingleAsync()).ProfileSnapshot!)!;
            Assert.Null(original["AgeGroup"]);
            Assert.Equal(2016,(int)original["BirthYear"]!);
        });
    }

    private static VenueVersion Pin(decimal lng) => new()
    {
        Venue = new OrganizationVenue { OrganizationId = 1, Version = 1 }, Version = 1,
        Content = JsonSerializer.Serialize(new VenueDetails("Synthetic venue",null,null,null,null,0,lng,null,null,null,null,null,[]))
    };

    [Fact]
    public async Task AnonymousDiscoveryUsesOneCategoryAndItsOwnPublishedVenue()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var c = f.CreateClient();
        await f.InDb(async db =>
        {
            var l = await db.Listings.Include(l=>l.Offerings).SingleAsync(l=>l.TournamentId==10);
            l.VenueVersion=Pin(1);
            (await db.Listings.SingleAsync(l=>l.TournamentId==20)).VenueVersion=Pin(0);
            var a=l.Offerings.Single(o=>o.Id==91);
            a.Age="U9"; a.Level="B"; a.PlayingFormat="5v5"; a.Environment=PlayingEnvironment.Indoor;
            var b=l.Offerings.Single(o=>o.Id==92);
            b.Age="Senior"; b.Level="A"; b.PlayingFormat="7v7"; b.CompetitionId=20;
            l.Offerings.Add(new() {Name="Custom", Age="U9 / U10", Active=true});
            await db.SaveChangesAsync();
        });
        async Task<JsonArray> Search(DiscoveryFilter filter)
        {
            var r=await c.PostAsJsonAsync(Discover,filter);
            r.EnsureSuccessStatusCode();
            Assert.True(r.Headers.CacheControl!.NoStore);
            return (await r.Content.ReadFromJsonAsync<JsonObject>())!["items"]!.AsArray();
        }
        var youth = new DiscoveryFilter(0,0,TeamType:"Youth",Age:"U9",Level:"B",PlayingFormat:"5v5",Environment:"Indoor");
        var first=Assert.Single(await Search(youth))!;
        Assert.Equal(91,(int)Assert.Single(first["matchingIds"]!.AsArray())!);
        // One degree on the equator is 1/360 of a circumference, independent of the Haversine implementation.
        var km=2*Math.PI*6371.0088/360;
        Assert.Equal(km,(double)first["distanceKm"]!,9);
        Assert.Empty(await Search(youth with {Radius=km-0.000001}));
        Assert.Single(await Search(youth with {Radius=km+0.000001}));
        Assert.Empty(await Search(youth with {Level="A"}));
        Assert.Empty(await Search(youth with {PlayingFormat="7v7"}));
        Assert.Empty(await Search(youth with {Environment="Outdoor"}));
        Assert.Empty(await Search(youth with {Age="U9 / U10"}));
        Assert.Single(await Search(new(Age:"U9 / U10")));
        var senior=Assert.Single(await Search(new(0,0,0,TeamType:"Senior")))!;
        Assert.Equal(0,(double)senior["distanceKm"]!);
        var any=Assert.Single(await Search(new(0,0,Query:"Local cup")))!;
        Assert.Equal(3,any["matchingIds"]!.AsArray().Count);
        Assert.Equal(0,(double)any["distanceKm"]!);
        Assert.DoesNotContain("latitude",any.ToJsonString());
        await f.InDb(db=>db.Listings.Where(l=>l.TournamentId==20).ExecuteUpdateAsync(s=>s.SetProperty(l=>l.Address,"New address")));
        Assert.Empty(await Search(new(0,0,150,TeamType:"Senior")));
    }

    [Fact]
    public async Task NearestSearchFiltersBeforePagingBreaksTiesAndKeepsUnknownDistancesLast()
    {
        using var f=new Phase1ApiFactory();
        await f.SeedTournament();
        using var c=f.CreateClient();
        await f.InDb(async db=>
        {
            foreach(var (id,lng) in new[]{(30,2),(40,1),(50,1),(60,181)})
                db.Listings.Add(new() { Tournament=new() {Id=id,OrganizationId=1,Name="Cup "+id,Slug="cup-"+id},
                    Publication=PublicationState.Published, VenueVersion=Pin(lng) });
            await db.SaveChangesAsync();
        });
        async Task<JsonObject> Search(DiscoveryFilter filter)
        {
            var r=await c.PostAsJsonAsync(Discover,filter);
            r.EnsureSuccessStatusCode();
            return (await r.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        var nearby=new DiscoveryFilter(0,0,150,Nearest:true,Size:1);
        Assert.Equal(2,(int)(await Search(nearby))["total"]!);
        Assert.Equal(40,(int)(await Search(nearby))["items"]![0]!["listing"]!["id"]!);
        Assert.Equal(50,(int)(await Search(nearby with {Page=2}))["items"]![0]!["listing"]!["id"]!);
        var all=(await Search(new(0,0,Nearest:true)))["items"]!.AsArray();
        Assert.Equal(new[]{40,50,30,10,20,60},all.Select(x=>(int)x!["listing"]!["id"]!));
        Assert.All(all.Skip(3),x=>Assert.Null(x!["distanceKm"]));
        Assert.Equal(6,(int)(await Search(new()))["total"]!);
        foreach(var invalid in new DiscoveryFilter[]{ new(0,null),new(91,0),new(1,-181),new(Radius:25),new(0,0,-1),new(Page:0) })
            Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync(Discover,invalid)).StatusCode);
    }
}
