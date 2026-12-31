using System.Net;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.ApplicationService.Security;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    private const string Account = "/api/account";
    private const string Secret = "synthetic-passphrase";
    private const string Coach = "participant@example.test";
    private static readonly TeamProfile Profile = new("North IF", "Green", "Youth", "DK", "5v5", "B", 8, AgeGroup: "U9");
    private static Signup SignupFor(string email) => new(new("Test", "Coach", null), email, Secret, Secret, Profile, "da");

    private sealed class Capture : IAccountMail
    {
        public readonly List<AccountMessage> Messages = [];
        public void Enqueue(AccountMessage message) => Messages.Add(message);
        public string Token => Messages.Last().Body.Split('#')[1][..64];
    }

    private static async Task Join(HttpClient client, Capture capture, string email = Coach)
    {
        var created = await client.PostAsJsonAsync(Account + "/signup", SignupFor(email));
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Empty(await created.Content.ReadAsStringAsync());
        var proof = new { token = capture.Token };
        (await client.PostAsJsonAsync(Account + "/verify", proof)).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(client, email, Secret);
    }

    [Fact]
    public async Task StagingMailRequiresWebOriginAndExpiresEvenInTheSameSession()
    {
        using var f = new Phase1ApiFactory();
        var clock = new Clock { Now = DateTimeOffset.UtcNow };
        using var host = StageFixture(f, sessionClock: clock);
        using var c = Tester(host);
        await Unlock(c);
        const string endpoint = Account + "/staging-mail";
        var pickup = new { address = Coach, purpose = "Verify" };
        (await c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        c.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        c.DefaultRequestHeaders.Add("Origin", StageOrigin);
        clock.Now += TimeSpan.FromMinutes(11);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        using var local = new Phase1ApiFactory { AccountCapture = new Capture() };
        using var client = local.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Account + "/staging-organization", new {})).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StagingVerificationAndRecoveryAreIndependentOfExplicitExternalOnboarding(bool external)
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var host = StageFixture(f, external: external);
        using var c = Tester(host, true);
        using var other = Tester(host, true);
        const string address = "coach+12@ordinary.invalid";
        const string endpoint = Account + "/staging-mail";
        const string org = Account + "/staging-organization";
        var pickup = new { address, purpose = "Verify" };
        Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        await Unlock(c, true);
        await Unlock(other, true);
        Assert.True((bool)(await c.GetFromJsonAsync<JsonObject>(Account + "/availability"))!["enabled"]!);
        var created = await c.PostAsJsonAsync(Account + "/signup", SignupFor(address));
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Empty(await created.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        Assert.Equal(external ? HttpStatusCode.Unauthorized : HttpStatusCode.NotFound, (await c.PostAsJsonAsync(org, new {})).StatusCode);
        await Phase1ApiFactory.Login(c, address, Secret);
        Assert.Equal(external ? HttpStatusCode.Forbidden : HttpStatusCode.NotFound, (await c.PostAsJsonAsync(org, new {})).StatusCode);
        var payload = await c.PostAsJsonAsync(endpoint, pickup);
        Assert.True(payload.Headers.CacheControl!.NoStore);
        var message = await payload.Content.ReadFromJsonAsync<AccountMessage>();
        Assert.Contains(StageOrigin + "/account/verify#", message!.Body);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync(endpoint, pickup)).StatusCode);
        var proof = new { token = message.Body.Split('#')[1][..64] };
        var verify = await c.PostAsJsonAsync(Account + "/verify", proof);
        verify.EnsureSuccessStatusCode();
        var cookie = Assert.Single(verify.Headers.GetValues("Set-Cookie"), value => value.StartsWith("__Host-LigaCupRecovery-"));
        foreach (var flag in new[] { "__Host-LigaCupRecovery-", "secure", "httponly", "samesite=strict" })
            Assert.Contains(flag, cookie, StringComparison.OrdinalIgnoreCase);
        await Phase1ApiFactory.Login(c, address, Secret);
        Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(Admin + "/manual/")).StatusCode);
        if (external)
        {
            (await c.PostAsJsonAsync(org, new { organizationId = 1, role = "Admin" })).EnsureSuccessStatusCode();
            var membership = Assert.Single((await c.GetFromJsonAsync<JsonArray>("/api/admin/organization/context"))!);
            Assert.NotEqual(1, (int)membership!["id"]!);
            Assert.Equal("Owner", (string?)membership["role"]);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(Admin + "/manual/")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/admin/platform/organizations")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync(org, new {})).StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync(org, new { organizationId = 1, role = "Owner" })).StatusCode);
            Assert.Empty((await c.GetFromJsonAsync<JsonArray>("/api/admin/organization/context"))!);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsJsonAsync("/api/admin/organizer/events/0", new {})).StatusCode);
        }
        var forgot = new { email = address, language = "en" };
        var reset = pickup with { purpose = "Reset" };
        (await other.PostAsJsonAsync(Account + "/forgot", forgot)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(endpoint, reset)).StatusCode);
        c.DefaultRequestHeaders.Authorization = null;
        (await c.PostAsJsonAsync(Account + "/forgot", forgot)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(endpoint, reset)).StatusCode);
        var reply = await c.PostAsJsonAsync(endpoint, reset);
        var body = (await reply.Content.ReadFromJsonAsync<AccountMessage>())!.Body;
        Assert.Contains(StageOrigin + "/account/reset#", body);
        var next = Secret + "-new";
        (await c.PostAsJsonAsync(Account + "/reset", new { token = body.Split('#')[1][..64],
            password = next, confirmation = next })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, address, next);
    }

    [Fact, Trait("Provider", "SQLite")]
    public async Task InitialProvisioningEnforcesPolicyOnlyOnEmptyDatabase()
    {
        await using var db = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.MigrateAsync();
        var log = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        await Assert.ThrowsAsync<InvalidOperationException>(() => InitialAccount.CreateAsync(db, "owner", "abcdefghijk", null, log));
        Assert.False(await db.Users.AnyAsync());
        await InitialAccount.CreateAsync(db, "owner", "abcdefghijkl", null, log);
        await InitialAccount.CreateAsync(db, "owner", "too short", null, log);
        Assert.True(PasswordHasher.Verify("abcdefghijkl", (await db.Users.AsNoTracking().SingleAsync()).PasswordHash));
    }

    [Fact]
    public async Task NewPasswordsProtectEveryWriteAndStillAllowLegacyLogin()
    {
        const string shortValue = "abcdefghijk";
        const string minimum = shortValue + "l";
        var longValue = new string('a', 254) + "🔑 ";
        Assert.True(NewPasswordPolicy.Accepts(minimum));
        Assert.False(NewPasswordPolicy.Accepts(new string(' ', 12)));
        Assert.False(NewPasswordPolicy.Accepts(shortValue[..10] + "🔑"));
        Assert.True(NewPasswordPolicy.Accepts(shortValue + "🔑"));
        Assert.True(NewPasswordPolicy.Accepts(longValue));
        Assert.False(NewPasswordPolicy.Accepts(longValue + "a"));

        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var admin = f.CreateClient();
        using var c = f.CreateClient();
        await Phase1ApiFactory.Login(admin);
        var signup = SignupFor(Coach);
        foreach (var password in new[] { shortValue, longValue + "a" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/signup",
                signup with { Password = password, Confirmation = password })).StatusCode);
            var staff = new { username = "agent", password, role = "Viewer" };
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/users", staff)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/organization/staff", staff)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/admin/users/1/password", new { password })).StatusCode);
        }
        Assert.Empty(mail.Messages);
        var staffAccount = new { username = "agent", password = minimum, role = "Viewer" };
        (await admin.PostAsJsonAsync("/api/admin/organization/staff", staffAccount)).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, "agent", minimum);
        var created = await admin.PostAsJsonAsync("/api/admin/users", staffAccount with { username = "helper" });
        created.EnsureSuccessStatusCode();
        var id = (int)(await created.Content.ReadFromJsonAsync<JsonObject>())!["id"]!;
        await Phase1ApiFactory.Login(c, "helper", minimum);
        (await admin.PutAsJsonAsync($"/api/admin/users/{id}/password", new { password = "mnopqrstuvwx" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        await Phase1ApiFactory.Login(c, "helper", "mnopqrstuvwx");
        c.DefaultRequestHeaders.Authorization = null;
        (await c.PostAsJsonAsync(Account + "/signup", signup with { Password = minimum, Confirmation = minimum })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync(Account + "/verify", new { token = mail.Token })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, Coach, minimum);
        (await c.PostAsJsonAsync(Account + "/forgot", new { email = Coach, language = "en" })).EnsureSuccessStatusCode();
        var reset = new { token = mail.Token, password = shortValue, confirmation = shortValue };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/reset", reset)).StatusCode);
        const string recovered = "resetaccount";
        (await c.PostAsJsonAsync(Account + "/reset", reset with { password = recovered, confirmation = recovered })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, Coach, recovered);
        var change = new { password = recovered, newPassword = shortValue, confirmation = shortValue };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/password", change)).StatusCode);
        (await c.PostAsJsonAsync(Account + "/password", change with { newPassword = minimum, confirmation = minimum })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, Coach, minimum);
        (await c.PostAsJsonAsync(Account + "/password", change with { password = minimum, newPassword = longValue, confirmation = longValue })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(c, Coach, longValue);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login",
            new { username = Coach, password = longValue.TrimEnd() })).StatusCode);

        var legacyHash = PasswordHasher.Hash(shortValue);
        await f.InDb(db => db.Users.Where(u => u.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, legacyHash)));
        await Phase1ApiFactory.Login(admin, "phase1-admin", shortValue);
        await f.InDb(async db => Assert.Equal(legacyHash, (await db.Users.SingleAsync(u => u.Id == 1)).PasswordHash));
    }

    [Fact]
    public async Task TeamOptionsAreOptionalAndOnlyExistingCustomValuesSurviveEdits()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        var signup = SignupFor(Coach);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/signup",
            signup with { Team = Profile with { PlayingFormat = "custom" } })).StatusCode);
        await Join(c, mail);
        var teams = Account + "/teams";
        c.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var custom = Profile with { PlayingFormat = "Old format", Level = "Old level", Version = 1 };
        foreach (var bad in new[] { Profile with { Level = "custom" }, Profile with { SquadSize = 0 }, custom })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(teams, bad)).StatusCode);
        await f.InDb(db => db.ManagedTeams.ExecuteUpdateAsync(s => s.SetProperty(t => t.Level, custom.Level)
            .SetProperty(t => t.PlayingFormat, custom.PlayingFormat)));
        var path = teams + "/" + (int)(await c.GetFromJsonAsync<JsonArray>(teams))![0]!["id"]!;
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync(path, custom with { Level = "other" })).StatusCode);
        (await c.PutAsJsonAsync(path, custom with { Name = "Renamed" })).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var original = await db.ManagedTeams.SingleAsync();
            Assert.Equal(("Old format", "Old level"), (original.PlayingFormat, original.Level));
        });
        var optional = Profile with { PlayingFormat = null, Level = "", SquadSize = null, Version = 2 };
        (await c.PutAsJsonAsync(path, optional)).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync(teams, optional with { Name = "Second" })).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.Equal(2, await db.ManagedTeams.CountAsync(t =>
            t.PlayingFormat == null && t.Level == null && t.SquadSize == null)));
    }

    [Fact]
    public async Task AdditionalTeamRetriesAndArchivePreserveOwnerAndHistory()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        await Join(c, mail);
        c.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            c.PostAsJsonAsync(Account + "/teams", Profile with { Name = "Second" })));
        Assert.All(results, r => r.EnsureSuccessStatusCode());
        Assert.Equal(await results[0].Content.ReadAsStringAsync(), await results[1].Content.ReadAsStringAsync());
        var id = (int)(await results[0].Content.ReadFromJsonAsync<JsonObject>())!["id"]!;
        (await c.PostAsJsonAsync(Account + "/teams/" + id + "/archive", new {version=1})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await c.PutAsJsonAsync(Account + "/teams/" + id, Profile with {Version=2})).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(2, await db.ManagedTeams.CountAsync());
            Assert.Equal(2, await db.TeamMemberships.CountAsync(m => m.Role == TeamRole.Owner));
            Assert.Equal(2, await db.ProfileRevisions.CountAsync(r => r.ManagedTeamId == id));
            var owner = (await db.TeamMemberships.SingleAsync(m => m.ManagedTeamId == id)).UserId;
            var users = new LigaCup.ApplicationService.Security.UserService(db);
            await Assert.ThrowsAsync<InvalidOperationException>(() => users.DeleteAsync(owner, 1));
        });
    }

    [Fact]
    public async Task PublicSignupIsClosedByDefaultAndCannotSkipOrDuplicateFirstTeam()
    {
        using var closed = new Phase1ApiFactory();
        Assert.Equal(HttpStatusCode.NotFound, (await closed.CreateClient().PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).StatusCode);
        var capture = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = capture };
        using var c = f.CreateClient();
        var signup = SignupFor(Coach);
        foreach (var bad in new[] { signup with { Team = null! }, signup with { Team = Profile with { AgeGroup = null } },
            signup with { Confirmation = "different" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/signup", bad)).StatusCode);
        var attempts = await Task.WhenAll(c.PostAsJsonAsync(Account + "/signup", signup),
            c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach.ToUpperInvariant())));
        Assert.All(attempts, r => Assert.Equal(HttpStatusCode.Accepted, r.StatusCode));
        await Phase1ApiFactory.Login(c, Coach, Secret);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(Account + "/teams")).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(2, await db.Users.CountAsync());
            Assert.Single(await db.ManagedTeams.ToListAsync());
            Assert.Equal(TeamRole.Owner, (await db.TeamMemberships.SingleAsync()).Role);
            Assert.NotEqual(capture.Token, (await db.AccountTokens.SingleAsync()).Digest);
            Assert.Single(await db.OrganizationMemberships.ToListAsync());
        });
        foreach (var email in new[] { Coach, "absent@example.test" })
        {
            var r = await c.PostAsJsonAsync(Account + "/resend", new { email, language = "da" });
            Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
            Assert.Empty(await r.Content.ReadAsStringAsync());
        }
        Assert.Contains("Bekræft", Assert.Single(capture.Messages).Subject);
        var proof = new { token = capture.Token, password = Secret, confirmation = Secret };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/reset", proof)).StatusCode);
        var replies = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => c.PostAsJsonAsync(Account + "/verify", new { proof.token })));
        Assert.Single(replies, r => r.IsSuccessStatusCode);
        Assert.Single(replies, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        for (int i = 0; i < 6; i++) await c.PostAsJsonAsync(Account + "/forgot", new { email = Coach });
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsJsonAsync(Account + "/forgot", new { email = Coach })).StatusCode);
    }

    [Fact]
    public async Task RecoveryExpiryReplayEmailChangeAndAuthenticatedChangeRevokeAllSessions()
    {
        var capture = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = capture };
        using var c = f.CreateClient();
        using var second = f.CreateClient();
        await Join(c, capture);
        var session = await Phase1ApiFactory.Login(second, Coach, Secret);
        async Task Forgot(string email)
        {
            var r = await c.PostAsJsonAsync(Account + "/forgot", new { email, language = "en" });
            Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
            Assert.Empty(await r.Content.ReadAsStringAsync());
        }
        await Forgot("absent@example.test");
        Assert.Single(capture.Messages);
        await Forgot(Coach);
        Assert.Contains("Reset", capture.Messages.Last().Subject);
        const string changed = "another-synthetic-password";
        var first = new { token = capture.Token, password = changed, confirmation = changed };
        await f.InDb(async db =>
        {
            var token = await db.AccountTokens.SingleAsync();
            Assert.Equal(TimeSpan.FromMinutes(30), token.ExpiresUtc - token.IssuedUtc);
            token.ExpiresUtc = DateTime.UtcNow.AddMinutes(-1);
            token.IssuedUtc = DateTime.UtcNow.AddMinutes(-31);
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/reset", first)).StatusCode);
        await Forgot(Coach);
        var reset = first with { token = capture.Token };
        (await c.PostAsJsonAsync(Account + "/reset", reset)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/reset", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.PostAsJsonAsync("/api/auth/refresh", new { session.RefreshToken })).StatusCode);
        await Phase1ApiFactory.Login(c, Coach, changed);
        const string address = "new-address@example.test";
        var change = new { email = address, password = changed, language = "en" };
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/email", change with { password = Secret })).StatusCode);
        (await c.PostAsJsonAsync(Account + "/email", change)).EnsureSuccessStatusCode();
        Assert.Equal(Coach, (string?)(await c.GetFromJsonAsync<JsonObject>(Account))!["email"]);
        var confirm = new { token = capture.Token, password = changed };
        (await c.PostAsJsonAsync(Account + "/confirm-email", confirm)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/confirm-email", confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        await Phase1ApiFactory.Login(c, address, changed);
        var body = new { password = changed, newPassword = Secret, confirmation = Secret };
        (await c.PostAsJsonAsync(Account + "/password", body)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        await Phase1ApiFactory.Login(c, address, Secret);
        await f.InDb(async db =>
        {
            var alerts = await db.Set<Notification>().Where(n => n.Kind == MailKind.PasswordChanged ||
                n.Kind == MailKind.AddressChanged || n.Kind == MailKind.PreviousAddress).ToListAsync();
            Assert.Equal(4, alerts.Count);
            Assert.Equal(2, alerts.Count(n => n.Kind == MailKind.PasswordChanged));
            Assert.Equal(Coach, alerts.Single(n => n.Kind == MailKind.PreviousAddress).Recipient);
            Assert.Equal(address, alerts.Single(n => n.Kind == MailKind.AddressChanged).Recipient);
            Assert.All(alerts, n => Assert.Null(n.SealedProof));
        });
    }

    [Fact]
    public async Task TeamAuthorityIsIndependentOfOrganizationAndManagerRemovalIsSerialized()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        using var org = f.CreateClient();
        await Join(c, mail);
        await Phase1ApiFactory.Login(org);
        Assert.Equal(HttpStatusCode.OK, (await org.GetAsync("/api/admin/tournaments")).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Empty(await db.TeamMemberships.Where(m => m.UserId == 1).ToListAsync());
            await db.Users.Where(u => u.Id == 1).ExecuteUpdateAsync(s => s.SetProperty(u => u.VerifiedUtc, DateTime.UtcNow));
        });
        var teamId = (int)(await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var endpoint = Account + "/teams/" + teamId;
        Assert.Empty((await org.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/admin/tournaments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await org.PutAsJsonAsync(endpoint, Profile with { Version = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await org.PostAsJsonAsync(endpoint+"/members", new { userId = 1, role = "Owner" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await org.PostAsJsonAsync(endpoint+"/invite", new { email = Coach })).StatusCode);
        await f.InDb(async db =>
        {
            db.TeamMemberships.Add(new() { UserId = 1, ManagedTeamId = teamId, Role = TeamRole.Manager, JoinedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        Assert.Single((await org.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        Assert.Equal(HttpStatusCode.NotFound,(await org.PostAsJsonAsync(endpoint + "/archive",new {version=1})).StatusCode);
        var updated = Profile with { Name = "Updated", Version = 1, TeamType = "Senior", AgeGroup = null };
        (await org.PutAsJsonAsync(endpoint, updated)).EnsureSuccessStatusCode();
        var owner = (int)(await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["members"]!.AsArray()
            .Single(m => (string?)m!["role"] == "Owner")!["userId"]!;
        Assert.Equal(HttpStatusCode.NotFound,(await c.PostAsJsonAsync(endpoint+$"/members/{owner}/remove",new {version=2})).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0,2).Select(_ => c.PostAsJsonAsync(endpoint+"/members/1/remove",new {version=2})));
        Assert.Single(results, r=>r.IsSuccessStatusCode);
        Assert.Single(results, r=>r.StatusCode==HttpStatusCode.Conflict);
        Assert.Empty((await org.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        Assert.Equal(HttpStatusCode.OK, (await org.GetAsync("/api/admin/tournaments")).StatusCode);
        await f.InDb(async db=>Assert.Equal(TeamRole.Owner,(await db.TeamMemberships.SingleAsync()).Role));
    }

    private static Task<HttpResponseMessage> Linked(HttpClient c, int id, int category, string reviewToken, Guid key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post,Path) { Content = JsonContent.Create(new {
            club = Profile.Club, country = "DK", reviewToken, acknowledgeWaiting = true,
            contact = new { name="Coach", email=Coach, phone="+45 12345678" },
            teams=new[]{new {name=Profile.Name,offeringId=category,managedTeamId=id,profileVersion=1}}
        })};
        request.Headers.Add("Idempotency-Key", key.ToString());
        return c.SendAsync(request);
    }

    [Fact]
    public async Task LinkedRegistrationProtectsSnapshotAndRejectsCrossAccountClaimsAndDuplicates()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var c = f.CreateClient();
        using var other = f.CreateClient();
        using var guest = f.CreateClient();
        using var org = f.CreateClient();
        await Phase1ApiFactory.Login(org);
        await Join(c, mail);
        await Join(other, mail, "other@example.test");
        var id = (int)(await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var quote = await Quote(c,92);
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized,(await Linked(guest,id,92,quote,key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await Linked(other,id,92,quote,key)).StatusCode);
        var replies=await Task.WhenAll(Linked(c,id,92,quote,key),Linked(c,id,92,quote,Guid.NewGuid()));
        Assert.Single(replies,r=>r.IsSuccessStatusCode);
        Assert.Single(replies,r=>r.StatusCode==HttpStatusCode.Conflict);
        var row=Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account+"/entries"))!)!;
        var entry=(int)row["id"]!;
        Assert.Equal(12500,(int)row["feeMinor"]!);
        Assert.Empty((await other.GetFromJsonAsync<JsonArray>(Account+"/entries"))!);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsJsonAsync(Account+"/entries/"+entry,
            new {action="cancel",expected="Submitted"})).StatusCode);
        (await Linked(c,id,91,await Quote(c,91),Guid.NewGuid())).EnsureSuccessStatusCode();
        var convert = new { category=92, entryId=entry };
        var preview = await org.PostAsJsonAsync(Admin+"/conversion",convert);
        preview.EnsureSuccessStatusCode();
        var token = (string)(await preview.Content.ReadFromJsonAsync<JsonObject>())!["token"]!;
        (await org.PostAsJsonAsync(Admin+"/conversion",new {category=92,entryId=entry,preview=token})).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync(Account+"/teams/"+id,Profile with {Version=1,Name="Blue",Club="South",TeamType="Senior",AgeGroup=null})).EnsureSuccessStatusCode();
        await f.InDb(async db=>{
            var saved=await db.RegisteredTeams.Include(t=>t.Registration).SingleAsync(t=>t.Id==entry);
            Assert.Equal(("Green","North IF",12500),(saved.Name,saved.Registration.Club,saved.FeeMinor));
            Assert.Contains("Green",saved.ProfileSnapshot!);
            var snapshot = JsonNode.Parse(saved.ProfileSnapshot!)!;
            Assert.Equal("Youth", (string?)snapshot["TeamType"]);
            Assert.Equal("U9", (string?)snapshot["AgeGroup"]);
            Assert.Equal("Senior", (await db.ManagedTeams.FindAsync(id))!.TeamType);
            Assert.Equal("Green",(await db.Teams.SingleAsync(t=>t.Id==saved.SportingTeamId)).Name);
            Assert.Equal(2,await db.RegisteredTeams.CountAsync());
            Assert.Equal("Blue",(await db.ManagedTeams.FindAsync(id))!.Name);
        });
    }

    [Fact]
    public async Task TeamManagerCanEditSharedTeamWithoutOrganizationOrPaymentAuthority()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var player = f.CreateClient();
        using var manager = f.CreateClient();
        await Join(player, mail);
        await Join(manager, mail, "manager@example.test");
        var team = (int)(await player.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        (await Linked(player, team, 92, await Quote(player, 92), Guid.NewGuid())).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            db.TeamMemberships.Add(new() { User = await db.Users.SingleAsync(u => u.EmailKey == "manager@example.test"),
                ManagedTeamId = team, Role = TeamRole.Manager, JoinedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        });
        (await manager.PutAsJsonAsync(Account + "/teams/" + team, Profile with { Version = 1, Name = "Updated" })).EnsureSuccessStatusCode();
        var entry = Assert.Single((await manager.GetFromJsonAsync<JsonArray>(Account + "/entries"))!)!;
        Assert.False((bool)entry["paymentEnabled"]!);
        Assert.Null(entry["payment"]);
        foreach (var actor in new[] { player, manager })
        {
            actor.DefaultRequestHeaders.Add("X-Organization-Id", "1");
            Assert.Empty((await actor.GetFromJsonAsync<JsonArray>(Organization + "/context"))!);
            foreach (var path in new[] { "/api/admin/tournaments", Organization + "/members", "/api/admin/users", "/api/match-day/10" })
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(path)).StatusCode);
            foreach (var path in new[] { DirectorySearch, CreateEvent, Organization + "/staff", "/api/admin/tournaments" })
                Assert.Equal(HttpStatusCode.Forbidden, (await actor.PostAsJsonAsync(path, new { role = "Owner" })).StatusCode);
        }
    }

    [Fact]
    public async Task MatchingGuestContactDoesNotClaimHistoryAndParticipantCanAcceptThenCancel()
    {
        var mail=new Capture();
        using var f=new Phase1ApiFactory { AccountCapture=mail };
        await Seed(f);
        using var c=f.CreateClient();
        using var guest=f.CreateClient();
        using var org=f.CreateClient();
        await Phase1ApiFactory.Login(org);
        await f.InDb(db=>db.Listings.ExecuteUpdateAsync(s=>s.SetProperty(l=>l.DefaultWaitingList,true)));
        var original=await Submit(guest,await Quote(guest,91),Guid.NewGuid(),91);
        var reference=(string)(await original.Content.ReadFromJsonAsync<JsonObject>())!["reference"]!;
        await Join(c,mail,"coach@example.test");
        Assert.Empty((await c.GetFromJsonAsync<JsonArray>(Account+"/entries"))!);
        int id=(int)(await c.GetFromJsonAsync<JsonArray>(Account+"/teams"))![0]!["id"]!;
        var waiting=await Linked(c,id,91,await Quote(c,91),Guid.NewGuid());
        waiting.EnsureSuccessStatusCode();
        Assert.Empty((await waiting.Content.ReadFromJsonAsync<JsonObject>())!["totals"]!.AsArray());
        var row=Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account+"/entries"))!)!;
        Assert.Equal("Waiting",(string?)row["status"]);
        Assert.Equal(1, (int)row["waitingPosition"]!);
        Assert.Equal(2500,(int)row["feeMinor"]!);
        using var next = f.CreateClient();
        await Join(next, mail, "next@example.test");
        var team = (int)(await next.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        (await Linked(next,team,91,await Quote(next,91),Guid.NewGuid())).EnsureSuccessStatusCode();
        async Task<JsonNode> OnlyEntry(HttpClient actor) =>
            Assert.Single((await actor.GetFromJsonAsync<JsonArray>(Account + "/entries"))!)!;
        var second = await OnlyEntry(next);
        Assert.Equal(2, (int)second["waitingPosition"]!);
        Assert.NotEqual((string?)row["reference"], (string?)second["reference"]);
        (await org.PostAsync(Admin+"/"+reference+"/cancel",null)).EnsureSuccessStatusCode();
        Assert.Null((await OnlyEntry(c))["waitingPosition"]);
        Assert.Equal(1, (int)(await OnlyEntry(next))["waitingPosition"]!);
        string url=Account+"/entries/"+(int)row["id"]!;
        (await c.PostAsJsonAsync(url,new {action="accept",expected="Offered"})).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync(url,new {action="cancel",expected="Accepted"})).EnsureSuccessStatusCode();
        await f.InDb(async db=>{
            var e=await db.RegisteredTeams.SingleAsync(t=>t.ManagedTeamId==id);
            Assert.Equal(AllocationStatus.Cancelled,e.Allocation);
            Assert.Null(e.ActiveTeamCategory);
        });
    }
}
