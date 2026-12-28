using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static async Task<JsonObject> Board(HttpClient owner)
    {
        var res = await owner.PostAsJsonAsync(Admin + "/capacity", new {});
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task Settings(HttpClient owner, int? limit, int? waitLimit = null)
    {
        var b = await Board(owner);
        (await owner.PostAsJsonAsync(Admin + "/settings", new { version = (int)b["version"]!, capacity = limit,
            waitingList = true, waitingLimit = waitLimit, offerMinutes = 10 })).EnsureSuccessStatusCode();
    }

    private static async Task<string> Access(HttpClient owner, int id)
    {
        var reply = await owner.PostAsJsonAsync(Admin + $"/teams/{id}/offer-access", new {});
        reply.EnsureSuccessStatusCode();
        Assert.Contains("no-store", reply.Headers.CacheControl!.ToString());
        return (string)(await reply.Content.ReadFromJsonAsync<JsonObject>())!["credential"]!;
    }

    private static Task<HttpResponseMessage> Decide(HttpClient guest, string key, string action) =>
        guest.PostAsJsonAsync("/api/place-offers", new { credential = key, action });

    [Fact]
    public async Task MixedSubmissionRequiresConsentAndReservesFifoWithStableRetryAndNoDuplicateAcceptance()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var clock = new Clock();
        using var host = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await Settings(owner, 1, 2);
        int[] ids = [91,91,92,91];
        var token = await Quote(guest, ids);
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Submit(guest, token, key, ids)).StatusCode);
        var response = await Send(guest, token, key, true, ids);
        response.EnsureSuccessStatusCode();
        var original = await response.Content.ReadAsStringAsync();
        var receipt = JsonNode.Parse(original)!;
        Assert.Equal(["Submitted","Waiting","Submitted","Waiting"],receipt["teams"]!.AsArray().Select(e => (string?)e!["allocation"]));
        Assert.Equal(2500, (int)receipt["totals"]![0]!["feeMinor"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await guest.PostAsJsonAsync(Path + "/review", new[]{91})).StatusCode);
        var rows = await owner.GetFromJsonAsync<JsonArray>(Admin);
        var teams = rows![0]!["teams"]!.AsArray();
        int Id(int i) => (int)teams[i]!["id"]!;
        var prefix = Admin + "/" + (string)receipt["reference"]!;
        var category = (await Board(owner))["categories"]![0]!;
        Assert.Equal([Id(1), Id(3)], category["queue"]!.AsArray().Select(e => (int)e!));
        Assert.Equal(1, (int)category["occupied"]!);
        foreach (var _ in Enumerable.Range(0,2))
            (await owner.PostAsJsonAsync(prefix+$"/teams/{Id(0)}/cancel",new {})).EnsureSuccessStatusCode();
        category = (await Board(owner))["categories"]![0]!;
        Assert.Equal((0,1,1), ((int)category["occupied"]!, (int)category["reserved"]!, (int)category["waiting"]!));
        var rotated = await Access(owner,Id(1));
        var credential = await Access(owner,Id(1));
        Assert.Equal(HttpStatusCode.NotFound, (await Decide(guest,rotated,"accept")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Decide(guest,(string)receipt["reference"]!,"accept")).StatusCode);
        var replies = await Task.WhenAll(Decide(guest,credential,"accept"), Decide(guest,credential,"accept"));
        Assert.Single(replies,r=>r.IsSuccessStatusCode);
        Assert.Single(replies,r=>r.StatusCode == HttpStatusCode.NotFound);
        Assert.Equal(original,await (await Send(guest,token,key,true,ids)).Content.ReadAsStringAsync());
        Assert.DoesNotContain(credential,await guest.GetStringAsync(Event));
        Assert.DoesNotContain(credential,await owner.GetStringAsync(Admin));
        await Settings(owner,0);
        Assert.Equal(1,(int)(await Board(owner))["categories"]![0]!["over"]!);
        await Settings(owner,2);
        var offered = await Access(owner,Id(3));
        (await Decide(guest,offered,"decline")).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync(prefix+"/cancel",new {})).EnsureSuccessStatusCode();
        (await owner.PostAsJsonAsync(prefix+"/cancel",new {})).EnsureSuccessStatusCode();
        await f.InDb(async db => {
            var entries = await db.RegisteredTeams.Include(e=>e.History).OrderBy(e=>e.Id).ToArrayAsync();
            Assert.Equal(4,entries.Length);
            Assert.Equal([AllocationStatus.Waiting,AllocationStatus.Offered,AllocationStatus.Accepted,AllocationStatus.Cancelled],
                entries[1].History.OrderBy(h=>h.Id).Select(h=>h.Status));
            Assert.All(entries,e=>Assert.Null(e.OfferKeyHash));
            Assert.Equal(AllocationStatus.Declined,entries[3].Allocation);
            Assert.Equal(2500,entries[1].FeeMinor);
            var mail = await db.Set<Notification>().ToListAsync();
            Assert.Single(mail, n => n.Kind == MailKind.Registration);
            Assert.DoesNotContain(mail, n => n.Kind is MailKind.Waiting or MailKind.Confirmed);
            Assert.Equal(2, mail.Count(n => n.Kind == MailKind.Offer && n.State == MailState.Cancelled && n.SealedProof == null));
            Assert.Single(mail, n => n.Kind == MailKind.OfferAccepted);
            Assert.Single(mail, n => n.Kind == MailKind.OfferDeclined);
            Assert.Equal(3, mail.Count(n => n.Kind == MailKind.Cancelled));
        });
    }

    [Fact]
    public async Task IdleExpiryAndRestartCannotLetAnArrivalBypassTheQueue()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var clock = new Clock();
        int first, second;
        string credential;
        using (var app = f.WithWebHostBuilder(b=>b.ConfigureServices(s=>s.AddSingleton<TimeProvider>(clock))))
        using (var client = app.CreateClient())
        {
            await Phase1ApiFactory.Login(client);
            await Settings(client,1);
            var token = await Quote(client,91,91,91);
            (await Send(client,token,Guid.NewGuid(),true,91,91,91)).EnsureSuccessStatusCode();
            await Settings(client,2);
            var row = (await client.GetFromJsonAsync<JsonArray>(Admin))![0]!;
            first = (int)row["teams"]![1]!["id"]!;
            second = (int)row["teams"]![2]!["id"]!;
            credential = await Access(client,first);
        }
        clock.Now = clock.Now.AddMinutes(10);
        using var restart = f.WithWebHostBuilder(b=>b.ConfigureServices(s=>s.AddSingleton<TimeProvider>(clock)));
        using var guest = restart.CreateClient();
        var listing = (await guest.GetFromJsonAsync<JsonObject>(Event))!["offerings"]![0]!;
        Assert.Equal(0,(int)listing["reserved"]!);
        Assert.True((bool)listing["canWait"]!);
        var quote = (await (await guest.PostAsJsonAsync(Path+"/review",new[]{91})).Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("Waiting",(string?)quote["lines"]![0]!["allocation"]);
        Assert.Equal(HttpStatusCode.Gone,(await Decide(guest,credential,"accept")).StatusCode);
        var newcomer = await Send(guest,(string)quote["reviewToken"]!,Guid.NewGuid(),true,91);
        newcomer.EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(guest);
        await Task.WhenAll(Board(guest),Board(guest));
        await f.InDb(async db=>{
            Assert.Equal(AllocationStatus.Expired,(await db.RegisteredTeams.FindAsync(first))!.Allocation);
            Assert.Single(await db.Set<Notification>().Where(n => n.EntryId == first && n.Kind == MailKind.OfferExpired).ToListAsync());
            var next = await db.RegisteredTeams.Include(e=>e.History).SingleAsync(e=>e.Id==second);
            Assert.Equal(AllocationStatus.Offered,next.Allocation);
            Assert.Single(next.History,h=>h.Status==AllocationStatus.Offered);
            Assert.Equal(clock.Now.UtcDateTime.AddMinutes(10),next.ExpiresUtc);
        });
    }

    [Fact]
    public async Task LinkedSportingTeamCountsOnceAndTemporaryCheckoutExpiresWithoutAWorker()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        (await Submit(guest,await Quote(guest,91),Guid.NewGuid(),91)).EnsureSuccessStatusCode();
        await f.InDb(async db=>{
            var o = await db.Set<ParticipationOffering>().SingleAsync(o=>o.Id==91);
            o.CompetitionId = 10;
            var entry = await db.RegisteredTeams.SingleAsync();
            var teams = await db.Teams.Where(t=>t.TournamentId==10).ToArrayAsync();
            await db.SaveChangesAsync();
            var now = DateTime.UtcNow;
            async Task<PlaceCounts> Counts(DateTime at) => (await CategoryCapacity.Read(db,[91],at,default))[91];
            Assert.Equal(teams.Length+1,(await Counts(now)).Occupied);
            entry.SportingTeamId = teams[0].Id;
            await db.SaveChangesAsync();
            Assert.Equal(teams.Length,(await Counts(now)).Occupied);
            entry.Allocation = AllocationStatus.CheckoutReserved;
            entry.ReservedUtc = now; entry.ExpiresUtc = now.AddMinutes(15);
            await db.SaveChangesAsync();
            Assert.Equal(new PlaceCounts(teams.Length-1,1,0),await Counts(now));
            Assert.Equal(new PlaceCounts(teams.Length-1,0,0),await Counts(now.AddMinutes(15)));
        });
    }

    [Fact]
    public async Task ZeroCapacityOptInHonorsQueueLimitAndCancellationWithoutReleasingAPlace()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var client = f.CreateClient();
        await Phase1ApiFactory.Login(client);
        await Settings(client,0,1);
        var token = await Quote(client,91);
        var replies = await Task.WhenAll(Enumerable.Range(0,2).Select(i => Send(client,token,Guid.NewGuid(),true,91)));
        var success = Assert.Single(replies,r=>r.IsSuccessStatusCode);
        Assert.Single(replies,r=>r.StatusCode == HttpStatusCode.Conflict);
        var receipt = await success.Content.ReadFromJsonAsync<JsonObject>();
        var path = Admin + "/" + (string)receipt!["reference"]! + "/cancel";
        (await client.PostAsJsonAsync(path,new {})).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(path,new {})).EnsureSuccessStatusCode();
        var c = (await Board(client))["categories"]![0]!;
        Assert.Equal((0,0,0,0), ((int)c["occupied"]!, (int)c["reserved"]!, (int)c["remaining"]!, (int)c["waiting"]!));
        var again = await Quote(client,91);
        (await Send(client,again,Guid.NewGuid(),true,91)).EnsureSuccessStatusCode();
        await Settings(client,null);
        var unlimited = (await Board(client))["categories"]![0]!;
        Assert.Null(unlimited["limit"]); Assert.Null(unlimited["remaining"]);
        Assert.Equal(1,(int)unlimited["reserved"]!);
    }

    [Fact]
    public async Task SharedCompetitionAttributesRosterOnceAndManualWritesRespectItsLastPlace()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var client = f.CreateClient();
        await Phase1ApiFactory.Login(client);
        await f.InDb(async db=>{
            var offers = await db.Set<ParticipationOffering>().OrderBy(o=>o.Id).ToArrayAsync();
            var roster = await db.Teams.CountAsync(t=>t.TournamentId==10);
            foreach(var o in offers) { o.CompetitionId=10; o.InheritCapacity=false; o.Capacity=roster+1; }
            await db.SaveChangesAsync();
            var counts = await CategoryCapacity.Read(db, [91,92], DateTime.UtcNow, default);
            Assert.Equal(roster,counts[91].Occupied);
            Assert.Equal(0,counts.GetValueOrDefault(92).Occupied);
        });
        var quote = await Quote(client,91);
        var sport = client.PostAsJsonAsync("/api/admin/tournaments/10/teams",new {name="New roster team"});
        var commercial = Submit(client,quote,Guid.NewGuid(),91);
        var replies = await Task.WhenAll(sport,commercial);
        Assert.Single(replies,r=>r.IsSuccessStatusCode);
        Assert.Single(replies,r=>r.StatusCode==HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ForeignOrganizerCannotInspectCancelOrIssueAccess()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var client = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsJsonAsync(Admin+"/capacity",new {})).StatusCode);
        await Phase1ApiFactory.Login(client);
        await f.InDb(async db=>{
            var org = new Organization {Name="Other",Slug="other-capacity"};
            db.Add(org); await db.SaveChangesAsync();
            db.OrganizationMemberships.Add(new(){OrganizationId=org.Id,UserId=1,IsActive=true,Role=LigaCup.Domain.Enums.OrganizationRole.Owner});
            await db.SaveChangesAsync();
            client.DefaultRequestHeaders.Add("X-Organization-Id",org.Id.ToString());
        });
        foreach(var path in new[]{"/capacity","/teams/1/offer-access","/LC-AAAA-2222/cancel","/LC-AAAA-2222/teams/1/cancel"})
            Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsJsonAsync(Admin+path,new {})).StatusCode);
    }

    [Fact]
    public async Task UpgradeFromRegistrationSchemaRestoresAllocationFromHistoricalStatus()
    {
        using var f = new Phase1ApiFactory(); await Seed(f);
        using var guest = f.CreateClient();
        for(int i=0;i<4;i++) (await Submit(guest,await Quote(guest,92),Guid.NewGuid(),92)).EnsureSuccessStatusCode();
        await f.InDb(async db=>{
            var rows = await db.Registrations.OrderBy(r=>r.Id).ToArrayAsync();
            for(int i=0;i<4;i++) rows[i].Status=(RegistrationStatus)i;
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            var prior = db is MySqlLigaCupContext ? "20261213021155_PublicTeamRegistration" : "20261213021043_PublicTeamRegistration";
            await db.GetService<IMigrator>().MigrateAsync(prior);
            var before = await HistoricalPublication.Inventory(db,"local","https://example.test");
            await db.Database.MigrateAsync();
            var after = await HistoricalPublication.Inventory(db,"local","https://example.test");
            Assert.Equal(before.Tournaments.ToArray(),after.Tournaments.ToArray());
            var entries = await db.RegisteredTeams.Include(e=>e.History).OrderBy(e=>e.Id).ToArrayAsync();
            Assert.Equal([AllocationStatus.Submitted,AllocationStatus.Accepted,AllocationStatus.Cancelled,AllocationStatus.Declined],entries.Select(e=>e.Allocation));
            Assert.All(entries,e=>Assert.Equal(e.Allocation,Assert.Single(e.History).Status));
            Assert.Equal(rows.Select(r=>r.Reference),(await db.Registrations.OrderBy(r=>r.Id).ToArrayAsync()).Select(r=>r.Reference));
        });
    }
}
