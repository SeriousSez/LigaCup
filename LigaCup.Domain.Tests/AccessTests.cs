using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string DirectoryRoot = "/api/admin/website-users";
    const string DirectorySearch = DirectoryRoot + "/search";
    const string Organization = "/api/admin/organization";
    const string CreateEvent = "/api/admin/organizer/events/0";

    [Fact]
    public async Task AccessMatrixChecksCurrentAuthorityBeforeCreatingOrReadingUsers()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var platform = f.CreateClient();
        using var participant = f.CreateClient();
        using var visitor = f.CreateClient();
        await Phase1ApiFactory.Login(platform);
        await Join(participant, mail);
        foreach (var route in new[] { DirectorySearch, CreateEvent, "/api/admin/tournaments", Organization + "/staff" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync(route, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync(DirectoryRoot + "/1")).StatusCode);

        async Task<HttpClient> Grant(string role)
        {
            (await platform.PostAsJsonAsync(Organization + "/staff", new { username = role, password = Secret, role })).EnsureSuccessStatusCode();
            var client = f.CreateClient();
            await Phase1ApiFactory.Login(client, role, Secret);
            return client;
        }
        using var owner = await Grant("Owner");
        using var editor = await Grant("Administrator");
        using var manager = await Grant("TournamentManager");
        using var viewer = await Grant("Viewer");
        var details = await JsonResult(await owner.PostAsJsonAsync(DirectorySearch, new {}));
        var user = (int)details["rows"]![0]!["id"]!;
        var url = DirectoryRoot + "/" + user;
        foreach (var actor in new[] { participant, viewer, manager, editor, owner })
        {
            var creates = actor == owner || actor == editor;
            var context = (await actor.GetFromJsonAsync<JsonArray>(Organization + "/context"))!;
            if (actor == participant) Assert.Empty(context);
            else
            {
                Assert.Equal(creates, (bool)context[0]!["canCreateTournament"]!);
                Assert.Equal(actor == owner, (bool)context[0]!["canViewWebsiteUsers"]!);
            }
            if (!creates)
            {
                foreach (var route in new[] { CreateEvent, CreateEvent + "0", "/api/admin/tournaments", Organization + "/staff" })
                    Assert.Equal(HttpStatusCode.Forbidden, (await actor.PostAsJsonAsync(route, new { organizationId = 1, role = "Owner" })).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.PutAsJsonAsync(Organization + "/members", new { username = "Owner", role = "Owner" })).StatusCode);
            }
            else
            {
                var response = await actor.PostAsJsonAsync("/api/admin/tournaments", new { name = actor == owner ? "Owners" : "Admins" });
                response.EnsureSuccessStatusCode();
            }
            if (actor != owner)
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.PostAsJsonAsync(DirectorySearch, new {})).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(url)).StatusCode);
            }
            Assert.Equal(HttpStatusCode.Forbidden, (await actor.PostAsJsonAsync("/api/admin/platform/organizations", new {})).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await actor.PutAsJsonAsync("/api/admin/users/" + user, new { role = "Admin", isActive = false })).StatusCode);
        }

        await f.InDb(async db =>
        {
            var second = new LigaCup.Domain.Entities.Organization { Name = "Separate", Slug = "separate" };
            db.Add(new OrganizationMembership { User = await db.Users.SingleAsync(u => u.Username == "Owner"),
                Role = OrganizationRole.Owner, Organization = second });
            await db.SaveChangesAsync();
            owner.DefaultRequestHeaders.Add("X-Organization-Id", second.Id.ToString());
        });
        var identity = (string)(await participant.GetFromJsonAsync<JsonObject>(Account))!["username"]!;
        (await owner.PutAsJsonAsync(Organization + "/members", new { username = identity, role = "Viewer", isActive = true })).EnsureSuccessStatusCode();
        var staff = await owner.GetStringAsync(Organization + "/members");
        Assert.Contains(identity, staff);
        Assert.DoesNotContain(Coach, staff);
        Assert.DoesNotContain("Test", staff);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(DirectorySearch, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(CreateEvent, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync("/api/admin/tournaments", new {})).StatusCode);
        owner.DefaultRequestHeaders.Remove("X-Organization-Id");
        owner.DefaultRequestHeaders.Add("X-Organization-Id", "1");
        (await owner.GetAsync(url)).EnsureSuccessStatusCode();
        var rows = await platform.GetFromJsonAsync<JsonArray>(Organization + "/members");
        var member = rows!.Single(m => (string?)m!["username"] == "Owner")!;
        (await platform.PutAsJsonAsync(Organization + "/members", new { username = "Owner", role = "Owner", isActive = false,
            revision = (string)member["revision"]! })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(CreateEvent, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PutAsJsonAsync(Organization + "/members", member)).StatusCode);
        await f.InDb(async db =>
        {
            var original = await db.OrganizationMemberships.SingleAsync(m => m.UserId == 1);
            original.IsActive = false;
            await db.SaveChangesAsync();
        });
        (await platform.GetAsync("/api/admin/users")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.PostAsJsonAsync(CreateEvent, new {})).StatusCode);
        Assert.Null((await JsonResult(await platform.GetAsync(url)))["registrations"]);
        Assert.Null((await JsonResult(await platform.PostAsJsonAsync(DirectorySearch, new {})))["rows"]![0]!["registrations"]);
    }

    [Fact]
    public async Task AccessManagerCanTransferOnlyAfterAuthorizedCompetitionPreparation()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var manager = f.CreateClient();
        using var guest = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        (await owner.PostAsJsonAsync(Organization + "/staff", new { username = "planner", password = Secret, role = "TournamentManager" })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(manager, "planner", Secret);
        (await Submit(guest, await Quote(guest, 92), Guid.NewGuid(), 92)).EnsureSuccessStatusCode();
        var version = 0;
        await f.InDb(async db => version = (await db.Listings.SingleAsync(l => l.TournamentId == 10)).Version);
        var prepare = "/api/admin/organizer/events/10/categories/92/prepare?version=" + version;
        const string transfer = Admin + "/conversion";
        async Task<HttpResponseMessage> Convert()
        {
            var result = await JsonResult(await manager.PostAsJsonAsync(transfer, new { category = 92 }));
            return await manager.PostAsJsonAsync(transfer, new { category = 92, preview = (string)result["token"]! });
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(prepare, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Convert()).StatusCode);
        (await owner.PostAsJsonAsync(prepare, new {})).EnsureSuccessStatusCode();
        (await manager.PostAsJsonAsync(prepare.Replace("version=" + version, "version=" + (version + 1)), new {})).EnsureSuccessStatusCode();
        (await Convert()).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task AccessDirectoryBindsPublicSignupAndBatchesOnlySitePayments()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        using var coach = f.CreateClient();
        await Join(coach, mail);
        (await coach.PostAsJsonAsync(Account + "/signup", SignupFor("second@example.test"))).EnsureSuccessStatusCode();
        var result = await JsonResult(await owner.PostAsJsonAsync(DirectorySearch, new { query = "TEST Coach", filter = "verified" }));
        Assert.Equal(2, (int)result["summary"]!["total"]!);
        Assert.Equal(1, (int)result["count"]!);
        var person = Assert.Single(result["rows"]!.AsArray())!;
        Assert.Equal(0, (int)person["registrations"]!);
        var id = (int)person["id"]!;
        var path = DirectoryRoot + "/" + id;
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(DirectoryRoot + "/1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(DirectorySearch, new { page = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(DirectorySearch, new { filter = "platform" })).StatusCode);
        var team = (int)(await coach.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var receipt = await JsonResult(await Linked(coach, team, 92, await Quote(coach, 92), Guid.NewGuid()));
        var payment = ParticipantPay + (string)receipt["reference"]!;
        var pending = await Pay(coach, payment, await Status(coach, payment), "Checkout", "Pending", "DKK");
        await Pay(coach, payment, pending, "Succeed", "Paid");
        var other = await JsonResult(await Linked(coach, team, 91, await Quote(coach, 91), Guid.NewGuid()));
        var foreign = (string)other["reference"]!;
        await f.InDb(async db =>
        {
            var org = new LigaCup.Domain.Entities.Organization { Name = "Remote", Slug = "remote" };
            db.Add(org);
            await db.SaveChangesAsync();
            var cup = new Tournament { Name = "Secret Event", Slug = "secret-event", OrganizationId = org.Id };
            db.Add(cup);
            await db.SaveChangesAsync();
            var registration = await db.Registrations.SingleAsync(r => r.Reference == foreign);
            registration.OrganizationId = org.Id;
            registration.TournamentId = cup.Id;
            db.Duties.Add(new MatchDuty { UserId = id, Email = Coach, TournamentId = cup.Id, AcceptedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        var response = await owner.GetAsync(path);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var detail = await JsonResult(response);
        Assert.Single(detail["teams"]!.AsArray());
        var line = Assert.Single(detail["registrations"]!.AsArray())!;
        Assert.Equal("Paid", (string?)line["payment"]!["state"]);
        Assert.Equal(12500, (int)line["payment"]!["capturedMinor"]!);
        Assert.Empty(detail["duties"]!.AsArray());
        foreach (var value in new[] { foreign, "Secret Event", "password", "token", "digest", "checkout", "merchant", "phone", "username" })
            Assert.DoesNotContain(value, detail.ToString(), StringComparison.OrdinalIgnoreCase);
        var searched = await JsonResult(await owner.PostAsJsonAsync(DirectorySearch, new { query = Coach }));
        Assert.Equal(1, (int)searched["rows"]![0]!["registrations"]!);
    }
}
