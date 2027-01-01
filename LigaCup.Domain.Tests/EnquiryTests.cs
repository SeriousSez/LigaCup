using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    private const string Intake = "/api/contact/enquiries";
    private const string Inbox = "/api/admin/organization/enquiries";
    private static JsonObject Ask(string type = "Tournament") => new()
    {
        ["requestId"] = Guid.NewGuid(), ["club"] = "West IF", ["name"] = "Kim",
        ["email"] = "kim@example.test", ["type"] = type, ["message"] = type == "Tournament" ? null : "A question"
    };

    [Theory]
    [InlineData("Tournament", "da")]
    [InlineData("General", "da")]
    [InlineData("Other", "en")]
    public async Task EnquiryTopicDeterminesRequiredFieldsAndIdentity(string type, string language)
    {
        var capture = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = capture };
        using var c = f.CreateClient();
        using var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var id = await EnquiryContact(f, "one@example.test");
        (await owner.PostAsJsonAsync(MailAdmin + "preferences/0", new { language,
            routes = new[] { new { contactId = id, enquiries = true } } })).EnsureSuccessStatusCode();
        var data = Ask(type);
        var tournament = type == "Tournament";
        if (!tournament) data.Remove("club");
        data["language"] = language;
        foreach (var field in new[] { "name", "email", tournament ? "club" : "message" })
        {
            var invalid = data.DeepClone();
            invalid[field] = "   ";
            var result = await c.PostAsJsonAsync(Intake, invalid);
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
            Assert.Contains(field, (await result.Content.ReadFromJsonAsync<JsonObject>())!["fields"]!.AsArray().Select(x => (string?)x));
        }
        var response = await c.PostAsJsonAsync(Intake, data);
        response.EnsureSuccessStatusCode();
        var reference = (string)(await response.Content.ReadFromJsonAsync<JsonObject>())!["reference"]!;
        if (!tournament) data["club"] = "  ";
        Assert.Equal(await response.Content.ReadAsStringAsync(), await (await c.PostAsJsonAsync(Intake, data)).Content.ReadAsStringAsync());
        var detail = await owner.GetFromJsonAsync<JsonObject>(Inbox + "/" + reference);
        Assert.Equal(tournament ? "West IF" : null, (string?)detail!["club"]);
        Assert.Equal(tournament ? null : "A question", (string?)detail["message"]);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(Inbox + "/" + RegistrationReference.Create())).StatusCode);
        foreach (var query in new[] { "KiM", "example.test", reference.ToLowerInvariant() })
        {
            var search = await owner.PostAsJsonAsync(Inbox + "/search", new { query, status = "New" });
            var row = Assert.Single((await search.Content.ReadFromJsonAsync<JsonObject>())!["items"]!.AsArray());
            Assert.Equal(reference, (string?)row!["reference"]);
            Assert.Equal("Kim", (string?)row["name"]);
        }
        using var scope = f.Services.CreateScope();
        var worker = scope.ServiceProvider.GetRequiredService<MailWorker>();
        Assert.True(await worker.One(default));
        Assert.True(await worker.One(default));
        Assert.False(await worker.One(default));
        var note = Assert.Single(capture.Messages, m => m.To == "one@example.test");
        Assert.Contains((tournament ? "West IF" : "Kim") + " · " + reference, note.Subject);
        if (tournament) Assert.Contains("Planlægning af fodboldstævne", note.Body);
        else Assert.All(capture.Messages, m => Assert.DoesNotContain(language == "da" ? "Klub" : "Club", m.Body));
        var history = (await owner.GetFromJsonAsync<JsonObject>(MailAdmin))!["history"]!.AsArray();
        Assert.Equal(2, history.Count);
        Assert.All(history, n => Assert.Equal(reference, (string?)n!["enquiryReference"]));
        Assert.DoesNotContain("A question", history.ToJsonString());
    }

    [Fact]
    public async Task EnquiryReferencesRetryCollisionsAndExhaustionLeavesNoPartialSubmission()
    {
        using var f = new Phase1ApiFactory();
        const string first = "LCQ-AAAA-2222", second = "LCQ-BBBB-3333", third = "LCQ-CCCC-4444";
        var refs = new Queue<string>(new[] { first, first, second }.Concat(Enumerable.Repeat(first, 8)).Append(third));
        using var app = f.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<NewEnquiryReference>(() => refs.Dequeue())));
        using var client = app.CreateClient();
        async Task<string?> Send(JsonObject p)
        {
            var result = await client.PostAsJsonAsync(Intake, p);
            result.EnsureSuccessStatusCode();
            return (string?)(await result.Content.ReadFromJsonAsync<JsonObject>())!["reference"];
        }
        Assert.Equal(first, await Send(Ask()));
        var general = Ask("General");
        Assert.Equal(second, await Send(general));
        Assert.Equal(second, await Send(general));
        var other = Ask("Other");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync(Intake, other)).StatusCode);
        await f.InDb(async db => Assert.Equal(2, await db.Enquiries.CountAsync()));
        Assert.Equal(third, await Send(other));
        Assert.Empty(refs);
    }

    [Fact]
    public async Task EnquiryRejectsInvalidOrInjectedFieldsAndLimitsRequests()
    {
        using var f = new Phase1ApiFactory();
        using var client = f.CreateClient();
        var invalid = new (string, string)[]
        {
            ("email", "kim@invalid"), ("name", " "), ("club", ""), ("message", new string('a',3001)),
            ("club", "IF\r\nBcc: other@example.test"), ("email","x@example.test\r\nTo: y@example.test"),
            ("phone", "javascript:alert(1)"), ("website","spam"), ("type","bad"), ("recipient","other@example.test"),
            ("organizationId","2"), ("ages", new string('b',161)), ("format","bad"), ("requestId","bad"),
        };
        foreach (var chunk in invalid.Chunk(7))
        {
            using var app = f.WithWebHostBuilder(_ => { });
            using var c = app.CreateClient();
            foreach (var (field, value) in chunk)
            {
                var p = Ask();
                p[field] = value;
                Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Intake, p)).StatusCode);
            }
        }
        var huge = Ask();
        huge["message"] = new string('a', 25000);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsJsonAsync(Intake, huge)).StatusCode);
        var wrong = Ask("General");
        wrong["teams"] = 4;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Intake, wrong)).StatusCode);
        for (var i = 0; i < 6; i++)
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", "192.0.2." + i);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Intake + "?organizationId=2", Ask())).StatusCode);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync(Intake, Ask())).StatusCode);
        await f.InDb(async db => Assert.Empty(await db.Enquiries.ToListAsync()));
    }

    [Fact]
    public async Task EnquiryRoutesOnlyToConfiguredSiteReplaysWithoutRecipientsAndProtectsPrivateData()
    {
        using var f = new Phase1ApiFactory();
        await f.InDb(async db =>
        {
            db.Add(new Organization { Id = 2, Name = "East", Slug = "east" });
            await db.SaveChangesAsync();
            db.Add(new OrganizationContact { OrganizationId = 2, Email = "public@example.test", Verified = true, IsPublic = true });
            await db.SaveChangesAsync();
        });
        using var app = f.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton(new PublicWebsite(2))));
        using var c = app.CreateClient();
        var input = Ask("General");
        c.DefaultRequestHeaders.Add("X-Organization-Id","1");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Intake, input)).StatusCode);
        c.DefaultRequestHeaders.Remove("X-Organization-Id");
        (await c.PostAsJsonAsync(Intake, input)).EnsureSuccessStatusCode(); // discard response
        var reply = await (await c.PostAsJsonAsync(Intake, input)).Content.ReadFromJsonAsync<JsonObject>();
        var reference = (string)Assert.Single(reply!).Value!;
        Assert.Matches("^LCQ-[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{4}-[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{4}$", reference);
        input["club"] = "Changed";
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync(Intake, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync(Intake, Ask("General"))).StatusCode);
        Assert.DoesNotContain("kim", await c.GetStringAsync("/api/contact"));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Intake + "/" + reference)).StatusCode);
        var uri = Inbox + "/" + reference;
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(uri)).StatusCode);
        await Phase1ApiFactory.Login(c);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(uri)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync(uri + "/status", new { status = "Closed" })).StatusCode);
        c.DefaultRequestHeaders.Add("X-Organization-Id","2");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(uri)).StatusCode); // platform admin
        await f.InDb(async db =>
        {
            var e = Assert.Single(await db.Enquiries.ToListAsync());
            Assert.Equal((2,"da",EnquiryStatus.New), (e.OrganizationId,e.Language,e.Status));
            Assert.Empty(await db.Set<Notification>().ToListAsync());
            db.Add(new OrganizationMembership { OrganizationId = 2, UserId = 1, Role = OrganizationRole.Viewer });
            await db.SaveChangesAsync();
        });
        foreach (var role in Enum.GetValues<OrganizationRole>().Where(r => r != OrganizationRole.Owner))
        {
            await f.InDb(db => db.OrganizationMemberships.Where(m => m.OrganizationId == 2).ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, role)));
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(uri)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync(Inbox + "/search", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync(uri + "/status", new { status = "Closed" })).StatusCode);
        }
        await f.InDb(db => db.OrganizationMemberships.Where(m => m.OrganizationId == 2)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Role, OrganizationRole.Owner)));
        var detail = await c.GetFromJsonAsync<JsonObject>(uri);
        Assert.Equal("kim@example.test", (string?)detail!["email"]);
        Assert.Null(detail["requestDigest"]);
        var change = new { version = 0, status = "InProgress" };
        (await c.PostAsJsonAsync(uri + "/status", change)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync(uri + "/status", change)).StatusCode);
        async Task<JsonArray> Search(string query, string status)
        {
            var response = await c.PostAsJsonAsync(Inbox + "/search", new { query, status });
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!["items"]!.AsArray();
        }
        Assert.Empty(await Search("", "New"));
        Assert.Empty(await Search("missing", "InProgress"));
        Assert.Single(await Search("WEST", "InProgress"));
        await f.InDb(async db => Assert.Equal(1, (await db.Enquiries.SingleAsync()).UpdatedById));
    }

    [Fact]
    public async Task EnquiryHourlyCeilingSurvivesFreshRequestScopesAndAllowsExistingRetry()
    {
        using var f = new Phase1ApiFactory();
        using var c = f.CreateClient();
        var p = Ask();
        var response = await c.PostAsJsonAsync(Intake, p);
        response.EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var sample = await db.Enquiries.AsNoTracking().SingleAsync();
            for (var i = 1; i < 60; i++)
            {
                var copy = (ClubEnquiry)db.Entry(sample).CurrentValues.ToObject();
                copy.Reference = i.ToString();
                copy.RequestDigest = copy.ContentDigest = "sample" + i;
                db.Add(copy);
            }
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync(Intake, Ask("General"))).StatusCode);
        var retry = await c.PostAsJsonAsync(Intake, p);
        Assert.Equal(await response.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
        await f.InDb(db => db.Enquiries.ExecuteUpdateAsync(s => s.SetProperty(e => e.CreatedUtc, db.Now().AddHours(-2))));
        (await c.PostAsJsonAsync(Intake, Ask("General"))).EnsureSuccessStatusCode();
    }

    private static async Task<int> EnquiryContact(Phase1ApiFactory f, string email, ContactPurpose purpose = ContactPurpose.Operational)
    {
        var c = new OrganizationContact { OrganizationId = 1, Purpose = purpose, Verified = true, Email = email };
        await f.InDb(async db => { db.Add(c); await db.SaveChangesAsync(); });
        return c.Id;
    }

    [Theory]
    [InlineData("da")]
    [InlineData("en")]
    public async Task EnquiryOutboxCapturesOnlyExplicitRoutesAndSafeBilingualTemplates(string language)
    {
        var capture = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = capture };
        using var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await f.SeedTournament();
        var a = await EnquiryContact(f, "one@example.test");
        var b = await EnquiryContact(f, "two@example.test");
        var payment = await EnquiryContact(f, "finance@example.test", ContactPurpose.Payment);
        Task<HttpResponseMessage> Set(int scope, params int[] ids) => owner.PostAsJsonAsync(MailAdmin + "preferences/" + scope,
            new { language, routes = ids.Select(contactId => new { contactId, enquiries = true }) });
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(10, a)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(0, payment)).StatusCode);
        (await Set(0, a, b)).EnsureSuccessStatusCode();
        var p = Ask();
        p["language"] = language;
        p["preferredDate"] = "2027-05-01";
        p["teams"] = 20;
        p["ages"] = "U12";
        p["format"] = "Outdoor";
        p["message"] = "<script>alert(1)</script>\nNew line";
        using var c = f.CreateClient();
        foreach (var _ in Enumerable.Range(0,2)) (await c.PostAsJsonAsync(Intake, p)).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            Assert.Equal(3, await db.Set<Notification>().CountAsync(n => n.State == MailState.Queued));
            Assert.Equal(new DateOnly(2027,5,1), (await db.Enquiries.SingleAsync()).PreferredDate);
            await db.Contacts.Where(x => x.Id == b).ExecuteUpdateAsync(s => s.SetProperty(x => x.Email, "changed@example.test"));
        });
        for (var i = 0; i < 3; i++)
        {
            using var scope = f.Services.CreateScope();
            Assert.True(await scope.ServiceProvider.GetRequiredService<MailWorker>().One(default));
        }
        Assert.Equal(2, capture.Messages.Count);
        var internalMail = Assert.Single(capture.Messages, m => m.To == "one@example.test");
        Assert.Contains(language == "da" ? "Ny henvendelse" : "New enquiry", internalMail.Subject);
        Assert.Contains("/admin/org/enquiries", internalMail.Html);
        Assert.DoesNotContain("<script>", internalMail.Html);
        Assert.Contains("&lt;script&gt;", internalMail.Html);
        Assert.Contains("> New line", internalMail.Body);
        Assert.Contains("U12", internalMail.Body);
        var ack = Assert.Single(capture.Messages, m => m.To == "kim@example.test");
        Assert.Contains(language == "da" ? "Tak for" : "Thank you", ack.Subject);
        Assert.DoesNotContain("alert", ack.Body);
        Assert.DoesNotContain("kim@", ack.Body);
        await f.InDb(async db =>
        {
            var reference = (await db.Enquiries.SingleAsync()).Reference;
            Assert.Contains(reference, ack.Body);
            Assert.Contains(reference, internalMail.Body);
            Assert.Single(await db.Set<Notification>().Where(n => n.Failure == "Superseded").ToListAsync());
        });
    }

    [Fact]
    public async Task EnquirySuppressionNeverHidesInboxOrRelaysVisitorMail()
    {
        using var f = new Phase1ApiFactory();
        using var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var a = await EnquiryContact(f, "one@example.test");
        var b = await EnquiryContact(f, "fixture@unrouted.dk");
        (await owner.PostAsJsonAsync(MailAdmin + "preferences/0", new { language = "da",
            routes = new[] { a,b }.Select(contactId => new { contactId, enquiries = true }) })).EnsureSuccessStatusCode();
        var p = Ask("Other");
        p["email"] = "visitor@unrouted.dk";
        (await owner.PostAsJsonAsync(Intake, p)).EnsureSuccessStatusCode();
        using var scope = f.Services.CreateScope();
        var services = scope.ServiceProvider;
        var worker = ActivatorUtilities.CreateInstance<MailWorker>(services,
            new AccountLaunch(false, StagingAccess.WebOrigin, DateTimeOffset.MaxValue, 10, null) { Staging = true });
        Assert.True(await worker.One(default));
        Assert.True(await worker.One(default));
        Assert.False(await worker.One(default));
        await f.InDb(async db =>
        {
            var notes = await db.Set<Notification>().ToListAsync();
            Assert.Single(notes, n => n.Failure == "SyntheticOnly");
            Assert.Single(notes, n => n.Failure == "PolicyBlocked");
            Assert.Empty(await db.Set<DeliveryAttempt>().ToListAsync());
            var e = await db.Enquiries.SingleAsync();
            Assert.Contains(e.Email, await owner.GetStringAsync(Inbox + "/" + e.Reference));
        });
    }

    [Fact]
    public async Task EnquiryUpgradePreservesMailAndRollbackRemovesBothIntentAndEnquiry()
    {
        using var f = new Phase1ApiFactory { AccountCapture = new Capture() };
        using var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var id = await EnquiryContact(f, "legacy@example.test");
        (await owner.PostAsJsonAsync(MailAdmin + "preferences/0", new { language = "en",
            routes = new[] { new { contactId = id, registrations = true } } })).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var previous = (await db.Set<MailPreference>().AsNoTracking().SingleAsync()).Routes;
            var legacy = new Notification { Recipient = Coach, Language = "da", Kind = MailKind.Registration,
                EventKey = "legacy", CreatedUtc = db.Now(), NextUtc = db.Now(), State = MailState.Captured };
            db.Add(legacy);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var mysql = db is MySqlLigaCupContext;
            await db.GetService<IMigrator>().MigrateAsync(mysql ? "20261228074949_TransactionalMail" : "20261228074959_TransactionalMail");
            Assert.Equal(new[] { "ClubEnquiries", "MatchDuties", "AccountManagement", "PersonalAppearance" },
                (await db.Database.GetPendingMigrationsAsync()).Select(m => m[15..]));
            await db.Database.MigrateAsync();
            Assert.Empty(await db.Enquiries.ToListAsync());
            var retained = await db.Set<Notification>().SingleAsync();
            Assert.Equal(legacy.Id, retained.Id);
            Assert.Null(retained.EnquiryReference);
            Assert.Equal(previous, (await db.Set<MailPreference>().AsNoTracking().SingleAsync()).Routes);
            Assert.Empty(await MailRoutes.Resolve(db, 1, 0, MailKind.ClubEnquiry, default));
            var indexes = await db.Database.SqlQueryRaw<string>(mysql ?
                "SELECT DISTINCT INDEX_NAME AS Value FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='Enquiries'" :
                "SELECT name AS Value FROM pragma_index_list('Enquiries')").ToListAsync();
            Assert.Equal(4, indexes.Count(i => i.StartsWith("IX_Enquiries_")));
            var fk = await db.Database.SqlQueryRaw<string>(mysql ?
                "SELECT REFERENCED_TABLE_NAME AS Value FROM information_schema.key_column_usage WHERE table_schema=DATABASE() AND table_name='Enquiries' AND referenced_table_name IS NOT NULL" :
                "SELECT \"table\" AS Value FROM pragma_foreign_key_list('Enquiries')").ToListAsync();
            Assert.Equal("Organizations", Assert.Single(fk));
            using var scope = f.Services.CreateScope();
            await using var tx = await db.BeginWriteAsync();
            var e = new ClubEnquiry { OrganizationId = 1, Reference = "ROLLBACK", Type = "Tournament", Club = "West",
                Name = "Kim", Email = Coach, Language = "da", RequestDigest = "test", ContentDigest = "test", CreatedUtc = db.Now() };
            db.Add(e);
            await scope.ServiceProvider.GetRequiredService<MailEvents>().Enquiry(db, e, default);
            await db.SaveChangesAsync();
            Assert.Single(await db.Set<Notification>().Where(n => n.EnquiryReference == e.Reference).ToListAsync());
            await tx!.RollbackAsync();
        });
        await f.InDb(async db =>
        {
            Assert.Empty(await db.Enquiries.ToListAsync());
            Assert.Equal("legacy", (await db.Set<Notification>().SingleAsync()).EventKey);
        });
    }
}
