using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task InitialVerificationRequiresAnExplicitLiveSingleUseProofAndKeepsThePasswordHash()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        (await c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        var proof = new { token = mail.Token };
        string? original = null;
        await f.InDb(async db => original = (await db.Users.SingleAsync(u => u.Email == Coach)).PasswordHash);
        Assert.False((await c.GetAsync(Account + "/verify")).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/verify", new { token = new string('0',64) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/confirm-email", new { proof.token, password = Secret })).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Null((await db.Users.SingleAsync(u => u.Email == Coach)).VerifiedUtc);
            var pending = await db.AccountTokens.SingleAsync();
            Assert.Equal(TimeSpan.FromHours(24), pending.ExpiresUtc - pending.IssuedUtc);
            pending.ExpiresUtc = DateTime.UtcNow.AddSeconds(-1);
            pending.IssuedUtc = pending.ExpiresUtc.AddHours(-24);
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/verify", proof)).StatusCode);
        (await c.PostAsJsonAsync(Account + "/resend", new { email = Coach, language = "en" })).EnsureSuccessStatusCode();
        var fresh = new { token = mail.Token };
        Assert.NotEqual(proof.token, fresh.token);
        var reply = await c.PostAsJsonAsync(Account + "/verify", fresh);
        Assert.Equal(HttpStatusCode.NoContent, reply.StatusCode);
        Assert.Empty(await reply.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/verify", fresh)).StatusCode);
        await Phase1ApiFactory.Login(c, Coach, Secret);
        await f.InDb(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Email == Coach);
            Assert.NotNull(user.VerifiedUtc);
            Assert.Equal(original, user.PasswordHash);
            Assert.Empty(await db.AccountTokens.ToListAsync());
        });
    }

    [Fact]
    public async Task OnlyTheMatchingAuthenticatedSessionCanRotateThroughVerification()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        using var old = f.CreateClient();
        (await c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        var first = await Phase1ApiFactory.Login(old, Coach, Secret);
        var current = await Phase1ApiFactory.Login(c, Coach, Secret);
        var confirmation = new { token = mail.Token, current.RefreshToken };
        var reply = await c.PostAsJsonAsync(Account + "/verify", confirmation);
        reply.EnsureSuccessStatusCode();
        var result = (await reply.Content.ReadFromJsonAsync<JsonObject>())!["session"]!;
        Assert.Equal(current.Username, (string?)result["username"]);
        Assert.NotEqual(current.RefreshToken, (string?)result["refreshToken"]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync(Account)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(Account)).StatusCode);
        foreach (var previous in new[] { first, current })
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { previous.RefreshToken })).StatusCode);
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string?)result["token"]);
        Assert.Single((await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync(Account + "/verify", confirmation)).StatusCode);
        await f.InDb(async db => Assert.Empty(await db.AccountTokens.ToListAsync()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnsolicitedVerificationCannotActivatePriorCredentialsOrTransferSessions(bool signedInElsewhere)
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var creator = f.CreateClient();
        using var recipient = f.CreateClient();
        (await creator.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        var earlier = await Phase1ApiFactory.Login(creator, Coach, Secret);
        var unrelated = signedInElsewhere ? await Phase1ApiFactory.Login(recipient) : null;
        var response = await recipient.PostAsJsonAsync(Account + "/verify",
            new { token = mail.Token, refreshToken = unrelated?.RefreshToken ?? earlier.RefreshToken });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        if (unrelated == null) Assert.Equal(HttpStatusCode.Unauthorized, (await recipient.GetAsync(Account)).StatusCode);
        else Assert.Equal(unrelated.Username, (string?)(await recipient.GetFromJsonAsync<JsonObject>(Account))!["username"]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await creator.GetAsync(Account + "/teams")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await creator.PostAsJsonAsync("/api/auth/refresh", new { earlier.RefreshToken })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await creator.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await recipient.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, "wrong"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await creator.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        await Phase1ApiFactory.Login(recipient, Coach, Secret);
        Assert.Single((await recipient.GetFromJsonAsync<JsonArray>(Account + "/teams"))!);
        await Phase1ApiFactory.Login(creator, Coach, Secret);
    }

    [Fact]
    public async Task StagingRecoveryAfterUnsolicitedConfirmationBelongsOnlyToTheMailboxBrowser()
    {
        using var f = new Phase1ApiFactory();
        using var host = StageFixture(f);
        using var creator = Tester(host, true);
        using var recipient = Tester(host, true);
        await Unlock(creator, true);
        await Unlock(recipient, true);
        (await creator.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(creator, Coach, Secret);
        var pickup = new { address = Coach, purpose = "Verify" };
        var captured = await creator.PostAsJsonAsync(Account + "/staging-mail", pickup);
        var token = ((string)(await captured.Content.ReadFromJsonAsync<JsonObject>())!["body"]!).Split('#')[1][..64];
        var reply = await recipient.PostAsJsonAsync(Account + "/verify", new { token });
        Assert.Equal(HttpStatusCode.NoContent, reply.StatusCode);
        var cookie = Assert.Single(reply.Headers.GetValues("Set-Cookie"), value => value.StartsWith("__Host-LigaCupFirstSignIn-"));
        foreach (var flag in new[] { "httponly", "secure", "samesite=strict", "path=/" })
            Assert.Contains(flag, cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(token, cookie);
        var forgot = new { email = Coach, language = "en" };
        var reset = pickup with { purpose = "Reset" };
        (await creator.PostAsJsonAsync(Account + "/forgot", forgot)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await creator.PostAsJsonAsync(Account + "/staging-mail", reset)).StatusCode);
        (await recipient.PostAsJsonAsync(Account + "/forgot", forgot)).EnsureSuccessStatusCode();
        var recovery = await recipient.PostAsJsonAsync(Account + "/staging-mail", reset);
        var proof = ((string)(await recovery.Content.ReadFromJsonAsync<JsonObject>())!["body"]!).Split('#')[1][..64];
        const string replacement = "owner-chosen-passphrase";
        (await recipient.PostAsJsonAsync(Account + "/reset", new { token = proof, password = replacement, confirmation = replacement })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await creator.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        await Phase1ApiFactory.Login(recipient, Coach, replacement);
    }

    [Fact]
    public async Task FirstSignInExpiryFailsClosedUntilCredentialRecovery()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        (await c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync(Account + "/verify", new { token = mail.Token })).EnsureSuccessStatusCode();
        await f.InDb(db => db.AccountTokens.Where(t => t.Purpose == AccountPurpose.FirstSignIn)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresUtc, DateTime.UtcNow.AddDays(-1))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        (await c.PostAsJsonAsync(Account + "/forgot", new { email = Coach, language = "da" })).EnsureSuccessStatusCode();
        const string replacement = "replacement-password";
        (await c.PostAsJsonAsync(Account + "/reset", new { token = mail.Token, password = replacement, confirmation = replacement })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/login", new LoginRequest(Coach, Secret))).StatusCode);
        await Phase1ApiFactory.Login(c, Coach, replacement);
    }
}
