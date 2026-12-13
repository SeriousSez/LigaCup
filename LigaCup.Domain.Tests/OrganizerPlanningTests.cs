using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Scheduling;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class OrganizerPlanningTests
{
    [Fact]
    public async Task CommercialDataSurvivesDowngradeAndReupgradeOnPopulatedDatabase()
    {
        using var factory = new Phase1ApiFactory();
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            var listing = await db.Listings.Include(l=>l.Offerings).FirstAsync();
            var tournament = await db.Tournaments.FirstAsync(t=>t.Id==listing.TournamentId);
            listing.PublicTitle="Historical title";
            listing.Offerings.Add(new ParticipationOffering {Name="Legacy price",FeeMinor=15000,Currency="DKK"});
            await db.SaveChangesAsync();
            var identity=(tournament.Id,tournament.Slug,tournament.OrganizationId);
            var teamCount=await db.Teams.CountAsync();
            var matchCount=await db.Matches.CountAsync();
            db.ChangeTracker.Clear();
            var baseline=db is MySqlLigaCupContext ? "20261212064836_CommercialFoundation" : "20261212064814_CommercialFoundation";
            await db.GetService<IMigrator>().MigrateAsync(baseline);
            Assert.Equal(baseline,(await db.Database.GetAppliedMigrationsAsync()).Last());
            await db.Database.MigrateAsync();
            var saved=await db.Listings.Include(l=>l.Tournament).Include(l=>l.Offerings).SingleAsync(l=>l.Id==listing.Id);
            Assert.Equal(identity,(saved.TournamentId,saved.Tournament.Slug,saved.Tournament.OrganizationId));
            Assert.Equal("Historical title",saved.PublicTitle);
            var offer=saved.Offerings.Single(o=>o.Name=="Legacy price");
            Assert.Equal(15000,offer.FeeMinor);Assert.False(offer.InheritFee);
            Assert.Null(saved.VenueVersionId);Assert.Equal(teamCount,await db.Teams.CountAsync());Assert.Equal(matchCount,await db.Matches.CountAsync());
        });
    }

    [Fact]
    public async Task MapPreferenceDowngradePreservesOrganizerDataAndRestoresPrivateDefault()
    {
        using var factory = new Phase1ApiFactory();
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            var listing = await db.Listings.Include(l => l.Tournament).FirstAsync();
            var venue = new OrganizationVenue { OrganizationId = listing.Tournament.OrganizationId, Version = 1 };
            var version = new VenueVersion { Venue = venue, Version = 1, Content = """{"Name":"Club Park","Street":"Old Road 9","Pitches":[]}""" };
            listing.VenueVersion = version;
            listing.WizardStep = 3;
            listing.ShowVenueMap = true;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var previous = db is MySqlLigaCupContext ? "20261212184734_OrganizerPlanning" : "20261212184720_OrganizerPlanning";
            await db.GetService<IMigrator>().MigrateAsync(previous);
            await db.Database.MigrateAsync();
            var restored = await db.Listings.Include(l => l.VenueVersion).SingleAsync(l => l.Id == listing.Id);
            Assert.False(restored.ShowVenueMap);
            Assert.Equal(3, restored.WizardStep);
            Assert.Equal(version.Id, restored.VenueVersionId);
            Assert.Equal("Old Road 9", restored.VenueVersion!.Read().Street);
        });
    }

    [Fact]
    public void RoundsWithSeveralSlotsAndReservedFixturesNeverDoubleBookPitchOrTeam()
    {
        var start = new DateTime(2027, 5, 1, 8, 0, 0, DateTimeKind.Utc);
        var cup = new Tournament { TournamentDateUtc = start, PeriodCount = 1, PeriodDurationMinutes = 12,
            MatchIntervalMinutes = 3, MatchesPerTimeSlot = 2 };
        Match Game(int a, int b, int round) => new() { HomeTeamId = a, AwayTeamId = b, Round = round };
        var occupied = Game(1,9,1);
        occupied.KickoffUtc = start.AddMinutes(-3);
        occupied.PitchNumber = 1; occupied.PitchLabel = "6A";
        Match[] games = [Game(1,2,1),Game(3,4,1),Game(5,6,1),Game(1,3,2),Game(2,5,2),Game(4,6,2)];
        FixtureSchedule.Assign(cup, games, ["6A","6B"], [(occupied,12)]);
        Assert.All(games,m => Assert.Contains(m.PitchLabel,new[]{"6A","6B"}));
        foreach (var m in games)
        foreach (var other in games.Append(occupied).Where(o => o != m && Math.Abs((m.KickoffUtc!.Value-o.KickoffUtc!.Value).TotalMinutes)<12))
        {
            Assert.NotEqual(m.PitchLabel,other.PitchLabel);
            Assert.DoesNotContain(other.HomeTeamId,new[]{m.HomeTeamId,m.AwayTeamId});
            Assert.DoesNotContain(other.AwayTeamId,new[]{m.HomeTeamId,m.AwayTeamId});
        }
        Assert.Equal(start.AddMinutes(-3),occupied.KickoffUtc);
    }

    [Fact]
    public async Task ResumableEventPinsVenueAndResolvesDefaultsWithoutChangingExplicitTerms()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        using var guest = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        const string root = "/api/admin/organizer";
        async Task<JsonObject> Post(string url,object payload)
        {
            var response = await owner.PostAsJsonAsync(url,payload);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        var details = new VenueDetails("Fjord Park","Club Road","8000","Aarhus","DK",null,null,null,"https://club.example.test/arrival","North gate",
            null,null,[new VenuePitch("6A","Grass",null,null,true)]);
        var venue = await Post(root+"/venues/0",new {version=0,archived=false,details});
        var versionId=(int)venue["versionId"]!;
        var listing=new JsonObject {["version"]=0,["publication"]="Draft",["contactIds"]=new JsonArray(),["offerings"]=new JsonArray()};
        var plan=new JsonObject {["name"]="Review event",["venueVersionId"]=versionId,["pitches"]=new JsonArray("6A"),["wizardStep"]=2,
            ["defaultFeeMinor"]=15000,["defaultCurrency"]="DKK",["defaultCapacity"]=12,["listing"]=listing};
        owner.DefaultRequestHeaders.Add("Idempotency-Key","r2-create");
        var draft=await Post(root+"/events/0",plan);
        var replay=await Post(root+"/events/0",plan);
        Assert.True(JsonNode.DeepEquals(draft,replay));
        owner.DefaultRequestHeaders.Remove("Idempotency-Key");
        var id=(int)draft["preview"]!["id"]!;
        Assert.Equal(2,(int?)draft["planning"]!["wizardStep"]);
        Assert.Equal(HttpStatusCode.NotFound,(await guest.GetAsync("/api/listings/review-event")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.GetAsync("/api/admin/commercial/preview/review-event")).StatusCode);
        await Post("/api/admin/organization/contacts",new {email="cup@example.test",purpose="General",active=true,isPublic=true,verified=true,tournamentEligible=true,tournamentDefault=true});
        JsonObject Category(string name,bool inherit)=>new(){["name"]=name,["currency"]="DKK",["feeMinor"]=21000,
            ["inheritFee"]=inherit,["inheritCapacity"]=true,["active"]=true};
        plan["tournamentDateUtc"]="2027-05-01T08:00:00Z";
        plan["revision"]=draft["planning"]!["revision"]!.DeepClone(); listing["version"]=1;
        listing["offerings"]=new JsonArray(Category("U9",true),Category("U10",false));
        listing["showVenueMap"]=true;
        listing["publication"]="Published";listing["opensUtc"]="2027-01-01T08:00:00Z";
        var saved=await Post(root+"/events/"+id,plan);
        var publicEvent=(await guest.GetFromJsonAsync<JsonObject>("/api/listings/review-event"))!;
        Assert.True((bool?)publicEvent["showVenueMap"]);
        Assert.True(JsonNode.DeepEquals(saved["preview"]!["mapLocation"],publicEvent["mapLocation"]));
        Assert.Contains("Club Road",(string?)publicEvent["mapLocation"]!["query"]);
        Assert.Equal(15000,(int?)publicEvent["offerings"]![0]!["feeMinor"]);
        Assert.Equal(12,(int?)publicEvent["offerings"]![0]!["capacity"]);
        Assert.Equal(21000,(int?)publicEvent["offerings"]![1]!["feeMinor"]);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/events/"+id,plan)).StatusCode);
        await Post(root+"/venues/"+venue["id"],new {version=1,archived=true,details=details with {Name="Changed"}});
        publicEvent=(await guest.GetFromJsonAsync<JsonObject>("/api/listings/review-event"))!;
        Assert.Equal("Fjord Park",(string?)publicEvent["venue"]);
        plan["revision"]=saved["planning"]!["revision"]!.DeepClone();listing["version"]=saved["version"]!.DeepClone();
        listing["offerings"]=saved["offerings"]!.DeepClone();plan["defaultFeeMinor"]=18000;
        listing["showVenueMap"]=false;
        listing["address"]="Club Road, north gate";
        var updated=await Post(root+"/events/"+id,plan);
        Assert.Null(updated["preview"]!["mapLocation"]);
        Assert.Equal("https://club.example.test/arrival",(string?)updated["preview"]!["locationUrl"]);
        Assert.False((bool?)updated["preview"]!["showVenueMap"]);
        Assert.Equal(18000,(int?)updated["preview"]!["offerings"]![0]!["feeMinor"]);
        Assert.Equal(21000,(int?)updated["preview"]!["offerings"]![1]!["feeMinor"]);
        var category=(int)updated["offerings"]![0]!["id"]!;
        var sport=await Post($"{root}/events/{id}/categories/{category}/prepare?version={updated["version"]}",new {});
        Assert.NotEqual("review-event",(string?)sport["slug"]);
        plan["name"]="Retry";listing["version"]=0;
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/events/0",plan)).StatusCode);
        int foreignVersion=0,foreignVenue=0,foreignCup=0;
        await factory.InDb(async db=>{
            var org=new Organization {Name="Other",Slug="other-r2"};db.Add(org);await db.SaveChangesAsync();
            var cup=new Tournament {OrganizationId=org.Id,Name="Foreign booking",Slug="foreign-booking"};
            db.Add(cup);await db.SaveChangesAsync();foreignCup=cup.Id;
            var foreign=new VenueVersion {Venue=new OrganizationVenue{OrganizationId=org.Id,Version=1},Version=1,Content="{}"};
            db.Add(foreign);await db.SaveChangesAsync();foreignVersion=foreign.Id;foreignVenue=foreign.VenueId;
        });
        Assert.Equal(HttpStatusCode.NotFound,(await owner.GetAsync($"{root}/competitions/{foreignCup}/pitches")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.GetAsync($"{root}/competitions/{id}/pitches")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PostAsJsonAsync(root+"/venues/"+foreignVenue,
            new {version=1,archived=true,details})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.PostAsJsonAsync(root+"/venues/0",new {version=0,archived=false,details})).StatusCode);
        plan["venueVersionId"]=foreignVersion;
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/events/0",plan)).StatusCode);
        Assert.DoesNotContain("Other",await owner.GetStringAsync(root+"/venues"));
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.GetAsync(root+"/venues")).StatusCode);
    }
}
