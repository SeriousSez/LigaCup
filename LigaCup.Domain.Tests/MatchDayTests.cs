using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string Helpers = "/api/admin/helpers/10";
    const string Day = "/api/match-day/10";
    const string Accept = Account + "/helper/accept";
    const string HelperEmail = "ref@example.test";
    const string PickupDuty = Helpers + "/staging-mail";

    [Fact]
    public async Task StagingHelperPickupRequiresOriginalGateLoginRecipientAndDutyAndDoesNotPersistAReceipt()
    {
        using var f = new Phase1ApiFactory();
        using var local = await ArrangeDay(f);
        using var host = StageFixture(f);
        using var editor = Tester(host);
        using var second = Tester(host);
        var pickup = new { dutyId = 1, version = 1, address = HelperEmail };
        Assert.Equal(HttpStatusCode.NotFound, (await local.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await second.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        await Unlock(editor);
        await Unlock(second);
        await Phase1ApiFactory.Login(editor);
        await Invite(editor, new { action = "invite", email = HelperEmail, pitches = new[] { "N:1" }, language = "en" });
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        second.DefaultRequestHeaders.Authorization = editor.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        second.DefaultRequestHeaders.Authorization = null;
        using var alternate = Tester(host);
        alternate.DefaultRequestHeaders.Add("Cookie", editor.DefaultRequestHeaders.GetValues("Cookie"));
        await Phase1ApiFactory.Login(alternate);
        Assert.Equal(HttpStatusCode.NotFound, (await alternate.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        editor.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var reply = await editor.PostAsJsonAsync(PickupDuty, pickup);
        reply.EnsureSuccessStatusCode();
        Assert.True(reply.Headers.CacheControl!.NoStore);
        var mail = (await reply.Content.ReadFromJsonAsync<AccountMessage>())!;
        Assert.Contains(StageOrigin + "/match-day/invitation#", mail.Body);
        Assert.Equal(HelperEmail, mail.To);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        var token = mail.Body.Split('#')[1][..64];
        var input = new { token, person = new { firstName = "Ref", lastName = "Nord" }, password = Secret, confirmation = Secret };
        (await second.PostAsJsonAsync(Account + "/helper/inspect", input)).EnsureSuccessStatusCode();
        (await second.PostAsJsonAsync(Accept, input)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsJsonAsync(Accept, input)).StatusCode);
        await Phase1ApiFactory.Login(second, HelperEmail, Secret);
        Assert.Single(await Games(second));
        Assert.Equal(HttpStatusCode.Forbidden, (await second.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        await f.InDb(async db =>
        {
            var n = await db.Set<Notification>().SingleAsync();
            Assert.Equal(MailState.Captured, n.State);
            Assert.Null(n.SealedProof);
            Assert.Equal(0, n.Attempts);
            Assert.False(await db.CommandReceipts.AnyAsync(r => r.Body.Contains(token)));
            Assert.Empty(await db.TeamMemberships.ToListAsync());
            Assert.Single(await db.OrganizationMemberships.ToListAsync());
        });
    }

    [Fact]
    public async Task StagingHelperMailExpiresAndResendInvalidatesEarlierPickup()
    {
        using var f = new Phase1ApiFactory();
        using var local = await ArrangeDay(f);
        var clock = new Clock { Now = DateTimeOffset.UtcNow };
        using var host = StageFixture(f, sessionClock: clock);
        using var editor = Tester(host);
        await Unlock(editor);
        await Phase1ApiFactory.Login(editor);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PostAsJsonAsync(Helpers,
            new { action = "invite", email = "ref@ordinary.dk", entire = true })).StatusCode);
        await Invite(editor, new { action = "invite", email = HelperEmail, entire = true });
        var pickup = new { dutyId = 1, version = 1, address = HelperEmail };
        editor.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        editor.DefaultRequestHeaders.Add("Origin", StageOrigin);
        foreach (var other in new[] { pickup with { address = Coach }, pickup with { version = 2 }, pickup with { dutyId = 2 } })
            Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(PickupDuty, other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(Account + "/staging-mail",
            new { address = HelperEmail, purpose = "Verify" })).StatusCode);
        clock.Now += TimeSpan.FromMinutes(11);
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        clock.Now -= TimeSpan.FromMinutes(11);
        await Invite(editor, new { action = "resend", id = 1, version = 1 });
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(PickupDuty, pickup)).StatusCode);
        var mail = await (await editor.PostAsJsonAsync(PickupDuty, pickup with { version = 2 })).Content.ReadFromJsonAsync<AccountMessage>();
        await Invite(editor, new { action = "revoke", id = 1, version = 2 });
        Assert.Equal(HttpStatusCode.NotFound, (await editor.PostAsJsonAsync(Accept, new { token = mail!.Body.Split('#')[1][..64] })).StatusCode);
    }

    [Fact]
    public async Task DutyUpgradeLeavesPopulatedSportAndOrganizationIntactAndEnforcesKeys()
    {
        using var f = new Phase1ApiFactory();
        using var owner = await ArrangeDay(f);
        await f.InDb(async db =>
        {
            var mysql = db is MySqlLigaCupContext;
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(mysql ? "20261228124200_ClubEnquiries" : "20261228124203_ClubEnquiries");
            Assert.Equal(new[] { "MatchDuties", "AccountManagement", "PersonalAppearance" }, (await db.Database.GetPendingMigrationsAsync()).Select(m => m.Split('_')[1]));
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Equal(3, await db.Matches.CountAsync());
            Assert.Equal(2, await db.Listings.CountAsync());
            Assert.Equal(OrganizationRole.Owner, (await db.OrganizationMemberships.SingleAsync()).Role);
            Assert.Empty(await db.Duties.ToListAsync());
            Assert.Empty(await db.SportingEntries.ToListAsync());
            db.Add(new MatchDuty { Email = HelperEmail, TournamentId = 10, Entire = true });
            await db.SaveChangesAsync();
            db.Add(new MatchDuty { Email = HelperEmail, TournamentId = 10 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            db.Add(new MatchDuty { Email = HelperEmail, TournamentId = 20,
                Fixtures = [new DutyFixture { MatchId = 1, TournamentId = 20 }] });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            var columns = await db.Database.SqlQueryRaw<string>(mysql ?
                "SELECT INDEX_NAME AS Value FROM information_schema.statistics WHERE table_schema=DATABASE() AND table_name='Duties'" :
                "SELECT name AS Value FROM pragma_index_list('Duties')").ToArrayAsync();
            Assert.Contains("IX_Duties_Digest", columns);
            Assert.Contains("IX_Duties_UserId_TournamentId", columns);
        });
    }

    static async Task<HttpClient> ArrangeDay(Phase1ApiFactory f)
    {
        await f.SeedTournament();
        var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await f.InDb(async db =>
        {
            (await db.Tournaments.FindAsync(10))!.AllowTimeouts = true;
            foreach (var id in new[] { 1, 2, 3 })
                db.Add(new Match { Id = id, TournamentId = 10, HomeTeamId = 10, AwayTeamId = 11, PitchNumber = id,
                    Stage = id == 3 ? MatchStage.Final : MatchStage.Group, Notes = "internal" });
            await db.SaveChangesAsync();
        });
        return owner;
    }

    static async Task Invite(HttpClient owner, object body, string url = Helpers) =>
        (await owner.PostAsJsonAsync(url, body)).EnsureSuccessStatusCode();

    static async Task<HttpClient> NewHelper(Phase1ApiFactory f, HttpClient owner, Capture mail)
    {
        await Invite(owner, new { action = "invite", email = HelperEmail, pitches = new[] { "N:1" }, language = "en" });
        Assert.Contains("Match day invitation", mail.Messages.Last().Subject);
        var helper = f.CreateClient();
        var input = new { token = mail.Token, person = new { firstName = "Ref", lastName = "Nord" }, password = Secret, confirmation = Secret };
        (await helper.PostAsJsonAsync(Accept, input)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await helper.PostAsJsonAsync(Accept, input)).StatusCode);
        await Phase1ApiFactory.Login(helper, HelperEmail, Secret);
        return helper;
    }

    static async Task<JsonArray> Games(HttpClient h, string path = Day)
    {
        var data = await h.GetFromJsonAsync<JsonObject>(path);
        foreach (var hidden in new[] { "internal", "Manager", "player", "email", "Phone", "admin", "registration", "command", "actorId" })
            Assert.DoesNotContain(hidden, data!.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        return data!["matches"]!.AsArray();
    }

    static async Task<string> Revision(HttpClient h, int id = 1) =>
        (string)(await Games(h)).Single(m => (int)m!["id"]! == id)!["revision"]!;

    static Task<HttpResponseMessage> SendPlay(HttpClient h, object body, int id = 1, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Day + "/matches/" + id) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return h.SendAsync(request);
    }

    [Fact]
    public async Task HelperWithUnrelatedOrganizationCannotExtendDutyOrReadPrivateData()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var owner = await ArrangeDay(f);
        using var helper = await NewHelper(f, owner, mail);
        await f.InDb(async db =>
        {
            var actor = await db.Users.SingleAsync(u => u.EmailKey == HelperEmail);
            db.Add(new OrganizationMembership { User = actor, Role = OrganizationRole.Owner,
                Organization = new Organization { Name = "Unrelated", Slug = "unrelated" } });
            db.Add(new OrganizationMembership { User = actor, Role = OrganizationRole.Viewer, OrganizationId = 1 });
            await db.SaveChangesAsync();
        });
        helper.DefaultRequestHeaders.Add("X-Organization-Id", "1");
        Assert.Single(await Games(helper));
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.GetAsync(Helpers)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.GetAsync("/api/admin/payments/configuration")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.PostAsJsonAsync("/api/admin/registrations/phase-one/entries/search", new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.PostAsJsonAsync("/api/admin/tournaments/10/knockout/seed", new {})).StatusCode);
        helper.DefaultRequestHeaders.Remove("X-Organization-Id");
        helper.DefaultRequestHeaders.Add("X-Organization-Id", "2");
        Assert.Equal(HttpStatusCode.NotFound, (await helper.GetAsync(Helpers)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.GetAsync("/api/match-day/20")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Helpers,
            new { action = "invite", email = Coach, matches = new[] { 404 } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(Helpers,
            new { action = "invite", email = "helper@ordinary.dk", entire = true })).StatusCode);
    }

    [Fact]
    public async Task AnonymousTeamEventReversalAndAggregateCorrectionAreDifferentOperations()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var owner = await ArrangeDay(f);
        using var helper = await NewHelper(f, owner, mail);
        (await SendPlay(helper, new { action = "start", revision = await Revision(helper) })).EnsureSuccessStatusCode();
        var goal = new { action = "event", home = true, @event = "Goal", revision = await Revision(helper) };
        (await SendPlay(helper, goal)).EnsureSuccessStatusCode();
        var game = (await Games(helper))[0]!;
        var id = (int)game["events"]![0]!["id"]!;
        (await SendPlay(helper, new { action = "undo", eventId = id, revision = await Revision(helper) })).EnsureSuccessStatusCode();
        Assert.Equal(0, (int)(await Games(helper))[0]!["homeScore"]!);
        (await SendPlay(helper, new { action = "correct", homeScore = 1, awayScore = 0, revision = await Revision(helper) })).EnsureSuccessStatusCode();
        Assert.Empty((await Games(helper))[0]!["events"]!.AsArray());
        Assert.Equal(HttpStatusCode.Conflict, (await SendPlay(helper, goal)).StatusCode);
        Assert.False((await SendPlay(helper, new { action = "event", home = true, @event = "RedCard", revision = await Revision(helper) })).IsSuccessStatusCode);
    }

    [Fact]
    public async Task DutyLimitsAndReassignmentFollowCurrentPitchAndExplicitMatch()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var owner = await ArrangeDay(f);
        using var helper = await NewHelper(f, owner, mail);
        Assert.Single(await Games(helper));
        Assert.False((bool)(await helper.GetFromJsonAsync<JsonObject>("/api/match-day"))!["participant"]!);
        foreach (var url in new[] { Helpers, "/api/match-day/20", "/api/admin/organization/members",
            "/api/admin/organization/notifications/", "/api/admin/tournaments/phase-one", "/api/admin/commercial/10" })
            Assert.Equal(HttpStatusCode.Forbidden, (await helper.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.PostAsJsonAsync(Helpers, new { action = "invite" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.PostAsJsonAsync("/api/live/matches/1/score/home/1", new {})).StatusCode);
        var body = new { action = "start", revision = await Revision(helper) };
        Assert.Equal(HttpStatusCode.Forbidden, (await SendPlay(helper, body, 2)).StatusCode);
        var key = Guid.NewGuid().ToString();
        (await SendPlay(helper, body, 1, key)).EnsureSuccessStatusCode();
        await Invite(owner, new { action = "edit", id = 1, version = 2, pitches = new[] { "N:1", "N:2" }, matches = new[] { 3 } });
        Assert.Equal(3, (await Games(helper)).Count);
        await f.InDb(async db =>
        {
            (await db.Matches.FindAsync(1))!.PitchNumber = 3;
            (await db.Matches.FindAsync(3))!.PitchNumber = 4;
            (await db.Matches.FindAsync(3))!.PitchNumber = null;
            await db.SaveChangesAsync();
            Assert.Empty(await db.TeamMemberships.ToListAsync());
            Assert.Single(await db.OrganizationMemberships.ToListAsync());
        });
        Assert.Equal(2, (await Games(helper)).Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendPlay(helper, body, 1, key)).StatusCode);
        await Invite(owner, new { action = "edit", id = 1, version = 3, entire = true });
        Assert.Equal(3, (await Games(helper)).Count);
        await Invite(owner, new { action = "revoke", id = 1, version = 4 });
        Assert.Equal(HttpStatusCode.Forbidden, (await helper.GetAsync(Day)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendPlay(helper, body, 1, key)).StatusCode);
    }

    [Fact]
    public async Task ExistingParticipantMustSignInAndProveEachInvitation()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var owner = await ArrangeDay(f);
        using var participant = f.CreateClient();
        await Join(participant, mail);
        await Invite(owner, new { action = "invite", email = Coach, entire = true });
        var expired = new { token = mail.Token };
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(Accept, expired)).StatusCode);
        await f.InDb(async db => { (await db.Duties.SingleAsync()).ExpiresUtc = DateTime.UtcNow.AddSeconds(-1); await db.SaveChangesAsync(); });
        Assert.Equal(HttpStatusCode.NotFound, (await participant.PostAsJsonAsync(Accept, expired)).StatusCode);
        await Invite(owner, new { action = "resend", id = 1, version = 1 });
        var revoked = new { token = mail.Token };
        Assert.NotEqual(expired, revoked);
        Assert.Equal(HttpStatusCode.NotFound, (await participant.PostAsJsonAsync(Accept, expired)).StatusCode);
        await Invite(owner, new { action = "revoke", id = 1, version = 2 });
        Assert.Equal(HttpStatusCode.NotFound, (await participant.PostAsJsonAsync(Accept, revoked)).StatusCode);
        foreach (var id in new[] { 10, 20 })
        {
            await Invite(owner, new { action = "invite", email = Coach, entire = true }, "/api/admin/helpers/" + id);
            (await participant.PostAsJsonAsync(Accept, new { token = mail.Token })).EnsureSuccessStatusCode();
        }
        var state = await participant.GetFromJsonAsync<JsonObject>("/api/match-day");
        Assert.True((bool)state!["participant"]!);
        Assert.Equal(2, state["cups"]!.AsArray().Count);
        await f.InDb(async db =>
        {
            (await db.Tournaments.FindAsync(10))!.Status = TournamentStatus.Archived;
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await participant.GetAsync(Day)).StatusCode);
    }

    [Fact]
    public async Task SportingCommandsAreAtomicReplayableAndVersioned()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var owner = await ArrangeDay(f);
        using var helper = await NewHelper(f, owner, mail);
        var rev = await Revision(helper);
        (await SendPlay(helper, new { action = "start", revision = rev })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await SendPlay(owner, new { action = "start", revision = rev })).StatusCode);
        var goal = new { action = "event", home = true, @event = "Goal", revision = await Revision(helper) };
        Assert.Equal(HttpStatusCode.BadRequest, (await helper.PostAsJsonAsync(Day + "/matches/1", goal)).StatusCode);
        var key = Guid.NewGuid().ToString();
        for (int i = 0; i < 2; i++) (await SendPlay(helper, goal, 1, key)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await SendPlay(helper, goal with { home = false }, 1, key)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendPlay(owner, goal)).StatusCode);
        var stale = new HttpRequestMessage(HttpMethod.Post, "/api/live/matches/1/score/away/1");
        stale.Headers.Add("If-Match", $"\"{goal.revision}\"");
        stale.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.SendAsync(stale)).StatusCode);
        (await SendPlay(helper, goal with { home = false, revision = await Revision(helper) })).EnsureSuccessStatusCode();
        foreach (var action in new[] { "pause", "resume" })
            (await SendPlay(helper, new { action, revision = await Revision(helper) })).EnsureSuccessStatusCode();
        var correction = new { action = "correct", homeScore = -1, awayScore = 2, revision = await Revision(helper) };
        Assert.False((await SendPlay(helper, correction)).IsSuccessStatusCode);
        (await SendPlay(helper, correction with { homeScore = 2 })).EnsureSuccessStatusCode();
        var finish = new { action = "finish", revision = await Revision(helper) };
        var finishKey = Guid.NewGuid().ToString();
        for (int i = 0; i < 2; i++) (await SendPlay(helper, finish, 1, finishKey)).EnsureSuccessStatusCode();
        Assert.False((await SendPlay(helper, finish)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendPlay(helper, correction with { revision = await Revision(helper) })).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(7, await db.SportingEntries.CountAsync(e => e.DutyId == 1));
            Assert.Equal(2, await db.MatchEvents.CountAsync());
            Assert.Equal(2, (await db.Matches.FindAsync(1))!.HomeScore);
        });
        var correctionRequest = new HttpRequestMessage(HttpMethod.Post, "/api/live/matches/1/score/away/1");
        correctionRequest.Headers.Add("If-Match", $"\"{await Revision(owner)}\"");
        correctionRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        // The final in this fixture already has teams. A fresh organizer revision cannot bypass seeding.
        var locked = await owner.SendAsync(correctionRequest);
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        Assert.Contains("progressionLocked", await locked.Content.ReadAsStringAsync());
        Assert.Equal(2, (int)(await Games(helper))[0]!["awayScore"]!);
        var startFinal = new HttpRequestMessage(HttpMethod.Put, "/api/live/matches/3/status")
            { Content = JsonContent.Create(new { status = "Live" }) };
        startFinal.Headers.Add("If-Match", $"\"{await Revision(owner, 3)}\"");
        startFinal.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        (await owner.SendAsync(startFinal)).EnsureSuccessStatusCode();
        var draw = new { action = "finish", revision = await Revision(owner, 3) };
        Assert.Equal(HttpStatusCode.BadRequest, (await SendPlay(owner, draw, 3)).StatusCode);
        (await SendPlay(owner, new { draw.action, draw.revision, homePenalties = 4, awayPenalties = 3 }, 3)).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.Equal(10, (await db.Matches.FindAsync(3))!.GetWinnerTeamId()));
    }
}
