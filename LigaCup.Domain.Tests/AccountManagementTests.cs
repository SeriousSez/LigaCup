using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task ManagementDoesNotCountSuspendedAdministratorsOrAllowLegacyBypass()
    {
        using var f = new Phase1ApiFactory();
        using var first = f.CreateEditingClient();
        await Phase1ApiFactory.Login(first);
        const string accounts = "/api/admin/users";
        var created = await JsonResult(await first.PostAsJsonAsync(accounts, new CreateUserRequest("second", null, Secret, UserRole.Admin)));
        var id = (int)created["id"]!;
        using var second = f.CreateClient();
        await Phase1ApiFactory.Login(second, "second", Secret);
        // Even a second platform administrator cannot remove the only website owner.
        Assert.Equal(HttpStatusCode.Conflict, (await Manage(second, accounts + "/1/management", "ban")).StatusCode);
        var path = accounts + "/" + id;
        var url = path + "/management";
        var revision = (string)(await first.GetFromJsonAsync<JsonObject>(url))!["revision"]!;
        var action = new { action = "suspend", untilUtc = DateTimeOffset.UtcNow.AddDays(1), revision, confirmed = true, reason = "Case 17" };
        first.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        (await first.PostAsJsonAsync(url, action)).EnsureSuccessStatusCode();
        (await first.PostAsJsonAsync(url, action)).EnsureSuccessStatusCode();
        first.DefaultRequestHeaders.Remove("Idempotency-Key");
        Assert.Single((await first.GetFromJsonAsync<JsonObject>(url))!["history"]!.AsArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(accounts)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await first.PutAsJsonAsync(accounts + "/1", new UpdateUserRequest(null, UserRole.Viewer, true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await first.PutAsJsonAsync(path, new UpdateUserRequest(null, UserRole.Admin, true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await first.DeleteAsync(path)).StatusCode);
        (await Manage(first, url, "reactivate")).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(second, "second", Secret);
    }

    static async Task<HttpResponseMessage> Manage(HttpClient actor, string url, string action,
        DateTimeOffset? untilUtc = null, string reason = "Case 42", bool confirmed = true, int? confirmId = null)
    {
        var current = await actor.GetFromJsonAsync<JsonObject>(url);
        return await actor.PostAsJsonAsync(url, new { action, revision = (string)current!["revision"]!, confirmed, reason, untilUtc, confirmId });
    }

    [Fact]
    public async Task ManagementExpiresWithoutRevivingSessionsAndProtectsPrivilegedAccounts()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        var clock = new Clock { Now = DateTimeOffset.UtcNow };
        using var host = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var platform = host.CreateClient();
        using var owner = host.CreateClient();
        using var coach = host.CreateClient();
        await Phase1ApiFactory.Login(platform);
        (await platform.PostAsJsonAsync(Organization + "/staff", new { username = "director", password = Secret, role = "Owner" })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(owner, "director", Secret);
        await Join(coach, mail);
        var auth = await Phase1ApiFactory.Login(coach, Coach, Secret);
        var row = (await JsonResult(await owner.PostAsJsonAsync(DirectorySearch, new {})))["rows"]![0]!;
        var id = (int)row["id"]!;
        var url = $"{DirectoryRoot}/{id}/management";
        var old = await owner.GetFromJsonAsync<JsonObject>(url);
        Assert.Equal(HttpStatusCode.Forbidden, (await coach.PostAsJsonAsync(url, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync($"/api/admin/users/{id}/management")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(DirectoryRoot + "/1/management")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Manage(owner, url, "ban", reason:"   ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Manage(owner, url, "ban", confirmed:false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Manage(owner, url, "suspend", clock.Now)).StatusCode);
        (await Manage(owner, url, "suspend", clock.Now.AddHours(1))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(url,
            new { action = "reactivate", confirmed = true, revision = (string)old!["revision"]! })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken))).StatusCode);
        await Phase1ApiFactory.Login(coach, Coach, Secret);
        (await Manage(owner, url, "revoke")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.GetAsync(Account)).StatusCode);
        await Phase1ApiFactory.Login(coach, Coach, Secret);
        (await Manage(owner, url, "ban")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.GetAsync(Account)).StatusCode);
        clock.Now += TimeSpan.FromDays(90);
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        (await Manage(owner, url, "reactivate")).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(coach, Coach, Secret);
        var log = (await owner.GetFromJsonAsync<JsonObject>(url))!["history"]!.AsArray();
        Assert.Equal(new[] { "reactivate", "ban", "revoke", "suspend" }, log.Select(a => (string)a!["action"]!));
        Assert.Equal("Case 42", (string?)log[1]!["reason"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await Manage(platform, "/api/admin/users/1/management", "ban")).StatusCode);
        var identity = (string)(await coach.GetFromJsonAsync<JsonObject>(Account))!["username"]!;
        (await platform.PutAsJsonAsync(Organization + "/members", new { username = identity, role = "Owner", isActive = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(url, new {})).StatusCode);
    }

    [Fact]
    public async Task ManagementClosureKeepsPaidHistoryScrubsProfileAndRetiresProofs()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        using var coach = f.CreateClient();
        await Join(coach, mail);
        var team = (int)(await coach.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var receipt = await JsonResult(await Linked(coach, team, 92, await Quote(coach, 92), Guid.NewGuid()));
        var payment = ParticipantPay + (string)receipt["reference"]!;
        var pending = await Pay(coach, payment, await Status(coach, payment), "Checkout", "Pending", "DKK");
        await Pay(coach, payment, pending, "Succeed", "Paid");
        var id = (int)(await JsonResult(await owner.PostAsJsonAsync(DirectorySearch, new {})))["rows"]![0]!["id"]!;
        var url = $"{DirectoryRoot}/{id}/management";
        (await Manage(owner, url, "reset")).EnsureSuccessStatusCode();
        var token = mail.Token;
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Manage(owner, url, "reset")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Manage(owner, url, "close")).StatusCode);
        (await Manage(owner, url, "close", confirmId:id)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Manage(owner, url, "reactivate")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await coach.GetAsync(Account)).StatusCode);
        Assert.False((await coach.PostAsJsonAsync(Account + "/reset", new { token, password = Secret, confirmation = Secret })).IsSuccessStatusCode);
        var detail = await owner.GetFromJsonAsync<JsonObject>($"{DirectoryRoot}/{id}");
        Assert.Equal("Paid", (string?)detail!["registrations"]![0]!["payment"]!["state"]);
        Assert.Equal(12500, (int)detail["registrations"]![0]!["payment"]!["capturedMinor"]!);
        await f.InDb(async db =>
        {
            var u = await db.Users.SingleAsync(u => u.Id == id);
            Assert.False(u.IsActive);
            Assert.NotNull(u.ClosedUtc);
            Assert.Null(u.FirstName);
            Assert.Null(u.LastName);
            Assert.Null(u.Phone);
            Assert.Null(u.Email);
            Assert.Null(u.EmailKey);
            Assert.Empty(u.PasswordHash);
            Assert.False(await db.AccountTokens.AnyAsync(t => t.UserId == id));
            Assert.False(await db.Set<Notification>().AnyAsync(n => n.UserId == id && (n.Recipient == Coach || n.SealedProof != null)));
            Assert.NotNull((await db.ManagedTeams.SingleAsync(t => t.Id == team)).ArchivedUtc);
        });
        (await coach.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        await f.InDb(async db => Assert.True(await db.Users.AnyAsync(u => u.Id != id && u.EmailKey == Coach)));
    }

    [Fact]
    public async Task ManagementResendsOnlyToStoredAddressAndPreservesFirstSignInHold()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var admin = f.CreateClient();
        using var coach = f.CreateClient();
        await Phase1ApiFactory.Login(admin);
        (await coach.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        var id = (int)(await JsonResult(await admin.PostAsJsonAsync(DirectorySearch, new {})))["rows"]![0]!["id"]!;
        var url = $"{DirectoryRoot}/{id}/management";
        Assert.Equal(HttpStatusCode.Conflict, (await Manage(admin, url, "reset")).StatusCode);
        await f.InDb(async db => await db.AccountTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.IssuedUtc, DateTime.UtcNow.AddMinutes(-2))));
        var result = await Manage(admin, url, "verify");
        Assert.Equal(HttpStatusCode.NoContent, result.StatusCode);
        Assert.Equal(2, mail.Messages.Count);
        Assert.Equal(Coach, mail.Messages.Last().To);
        (await coach.PostAsJsonAsync(Account + "/verify", new { token = mail.Token })).EnsureSuccessStatusCode();
        (await Manage(admin, url, "ban")).EnsureSuccessStatusCode();
        (await Manage(admin, url, "reactivate")).EnsureSuccessStatusCode();
        using var stranger = f.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        await Phase1ApiFactory.Login(coach, Coach, Secret);
    }
}
