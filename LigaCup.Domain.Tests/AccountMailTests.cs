using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure.Configuration;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace LigaCup.Domain.Tests;

public class AccountMailTests
{
    private const string Source = "owner@sample.dk", Change = "change@sample.dk";
    private const string Root = "fixture-only-root-in-memory-for-testing";
    private const string Release = "fixture-release";
    private const string Sensitive = "fixture-never-log-this";
    private static readonly AccountLaunch Launch = new(false, StagingAccess.WebOrigin, DateTimeOffset.MaxValue, 10, null) { Staging = true };
    private static readonly StagingMailSettings Settings = new()
        { Mode = "StagingSmtp", Password = Sensitive };

    [Fact]
    public void StagingConfigurationIsSealedToTheInstalledRelease()
    {
        var data = Settings.Seal(Root, Release);
        var text = Encoding.UTF8.GetString(data);
        Assert.DoesNotContain(Sensitive, text);
        Assert.DoesNotContain(Source, text);
        Assert.Equal(Sensitive, StagingMailSettings.Open(data, Root, Release).Password);
        Assert.ThrowsAny<CryptographicException>(() => StagingMailSettings.Open(data, Root, "other-release"));
        data[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => StagingMailSettings.Open(data, Root, Release));
        Assert.DoesNotContain(Sensitive, Settings.ToString());
    }

    [Fact]
    public void StagingKeysSurviveSealedReleaseReplacementAndRejectOtherRootsAndEnvironments()
    {
        var mail = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var trigger = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var n = new Notification { EventKey = "event", Recipient = "fixture@example.test", Language = "da" };
        using var config = new ConfigurationManager { ["Jwt:Key"] = Root };
        MailProofs Worker(string release, string proof, string realm = "Staging")
        {
            var settings = new StagingMailSettings { ProofKey = proof, TriggerKey = trigger, ExternalOnly = true };
            var bytes = settings.Seal(Root, release);
            var loaded = StagingMailSettings.Open(bytes, Root, release);
            Assert.True(loaded.TriggerKey == trigger && loaded.ExternalOnly);
            var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = realm }).Environment;
            return new MailProofs(env, config, new StagingMailPolicy(loaded, null));
        }
        Worker("first", mail).Protect(n, token);
        Assert.True(token == Worker("replacement", mail).Open(n));
        Assert.ThrowsAny<CryptographicException>(() => Worker("replacement", Root).Open(n));
        Assert.ThrowsAny<CryptographicException>(() => Worker("replacement", mail, "Testing").Open(n));
        Assert.Throws<InvalidOperationException>(() => Worker("replacement", trigger));
        Assert.Throws<InvalidOperationException>(new StagingMailSettings { ExternalOnly = true }.Validate);
    }

    [Fact]
    public void MissingSecretsInvalidDestinationsAndUnsafeOverridesFailClosed()
    {
        new StagingMailSettings().Validate();
        foreach (var bad in new [] { new StagingMailSettings { Mode = "StagingSmtp" },
            new() { Mode = "StagingSmtp", Password = "" },
            new() { Mode = "Smtp", Password = Sensitive },
            new() { Mode = "StagingSmtp", Password = Sensitive, Host = "smtp.simply.com" },
            new() { Mode = "StagingSmtp", Password = Sensitive, Tls = "Auto" },
            new() { Mode = "StagingSmtp", Password = Sensitive, Port = 25 },
            new() { Mode = "StagingSmtp", Password = Sensitive, TimeoutSeconds = 0 },
            new() { Mode = "StagingSmtp", Password = Sensitive, Sender = Change },
            new() { Mode = "StagingSmtp", Password = Sensitive, ReplyTo = Change },
            new() { Mode = "StagingSmtp", Password = Sensitive, User = Change } })
            Assert.Throws<InvalidOperationException>(bad.Validate);
        foreach (var invalid in new[] { "other@test.invalid", "person@example.org", "x@example.test",
            "x@localhost", "*@sample.dk", "Name <a@sample.dk>", Source+"\r\nBcc: "+Change, Source+","+Change, "x@host..dk",
            "x@ex.test.", "x@-abc.dk", "a..b@my.net", "x@ex。test" })
            Assert.False(AccountAddress.External(invalid));
        foreach (var address in new[] { "x@sub.EXAMPLE.net", "x@ordinary.invalid", "x@example.test", "x@ex。test" })
            Assert.True(AccountAddress.Synthetic(address));
        foreach (var address in new[] { Source, Change, "name+tag@my-domain.dk", "x@example.test.dk", "a@kløb.dk" })
            Assert.True(AccountAddress.External(address));
    }

    [Fact]
    public void NormalGatedRequestsRequireTheCorrectActionAndNoOperatorSignature()
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Path = "/api/account/signup";
        http.Request.Headers.Origin = StagingAccess.WebOrigin;
        bool Check(string address = Source, AccountPurpose purpose = AccountPurpose.Verify) =>
            StagingMailPolicy.AllowsProof(http, address, address, purpose, 3);
        Assert.False(Check());
        http.Items[StagingAccess.SessionClaim] = "session";
        Assert.False(Check("x@test.invalid"));
        Assert.False(Check(Source, AccountPurpose.Reset));
        Assert.False(StagingMailPolicy.AllowsProof(http, Source, Change, AccountPurpose.Verify, 3));
        Assert.True(Check());
        Assert.True(Check(Change));
        http.Request.Path = "/api/account/email";
        Assert.False(Check(Change, AccountPurpose.ChangeEmail));
        http.Request.Path = "/api/account/resend";
        http.Request.Headers.Origin = "https://other.invalid";
        Assert.False(Check());
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    public void NoExternalDeliveryOutsideVerifiedStaging(string name)
    {
        var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = name }).Environment;
        using var config = new ConfigurationManager { ["Accounts:Enabled"]="true", ["urls"]="http://localhost:5099",
            ["Email:ExternalDelivery"]="true", ["Email:Mode"]="StagingSmtp", ["Email:Password"]=Sensitive };
        var launch = AccountLaunch.From(env, config, Release);
        Assert.Equal(name != "Production", launch.Enabled);
        Assert.Equal(name == "Development", launch.Capture != null);
        Assert.Equal("Capture", StagingMailPolicy.Load(env, launch, config, Release).Settings.Mode);
    }

    [Theory]
    [InlineData(AccountPurpose.Verify, "verify", "Bekræft din e-mail hos LIGA CUP", "Verify your email address with LIGA CUP")]
    [InlineData(AccountPurpose.Reset, "reset", "Nulstil din adgangskode hos LIGA CUP", "Reset your LIGA CUP password")]
    [InlineData(AccountPurpose.ChangeEmail, "confirm-email", "Bekræft din nye e-mail hos LIGA CUP", "Confirm your new email address with LIGA CUP")]
    public void BilingualMimeHasMatchingTrustedLinksAndNoUserMarkup(AccountPurpose purpose, string route, string da, string en)
    {
        foreach (var lang in new[] { "da", "en" })
        {
            var token = new string('A', 64);
            var expected = $"{Launch.Origin}/account/{route}#{token}.{lang}";
            var message = AccountTemplate.Render(Launch, Source, purpose, lang, token,
                purpose == AccountPurpose.Reset ? 10 : 1440, "<img src=x onerror=alert(1)>");
            using var mail = AccountSmtp.Compose(Settings, message);
            Assert.Equal(lang == "da" ? da : en, mail.Subject);
            Assert.Equal("LIGA CUP", mail.From.Single().Name);
            Assert.Equal(Settings.User, mail.From.Mailboxes.Single().Address);
            Assert.Empty(mail.ReplyTo);
            Assert.Equal(Source, mail.To.Mailboxes.Single().Address);
            Assert.NotNull(mail.Body);
            Assert.NotNull(mail.HtmlBody);
            Assert.Equal("multipart/alternative", mail.Body.ContentType.MimeType);
            Assert.Contains(expected, mail.TextBody);
            Assert.Contains(purpose == AccountPurpose.Reset ? "10 " : "24 ", mail.TextBody);
            Assert.Equal(2, mail.HtmlBody.Split("href=\"" + expected + "\"").Length - 1);
            Assert.Contains("cid:crest@ligacupfodbold.dk", mail.HtmlBody);
            Assert.DoesNotContain("onerror", mail.HtmlBody);
            Assert.DoesNotContain("onerror", mail.TextBody);
            Assert.DoesNotContain(Sensitive, mail.ToString());
            Assert.DoesNotContain(token, message.ToString());
        }
    }

    private class Sink : ILogger<AccountSmtp>
    {
        public readonly List<string> Lines = [];
        public IDisposable? BeginScope<T>(T state) where T : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<T>(LogLevel level, EventId id, T state, Exception? ex, Func<T, Exception?, string> format)
            => Lines.Add(format(state, ex) + ex);
    }

    [Fact]
    public async Task SimulatedSubmissionIsBoundedClassifiedAndRedacted()
    {
        var sink = new Sink();
        var smtp = new AccountSmtp(sink);
        foreach (var (ex, result) in new (Exception, Submission)[] {
            (new MailKit.Security.AuthenticationException(Sensitive), Submission.AuthenticationFailed),
            (new IOException(Sensitive), Submission.ConnectionFailed),
            (new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)451, Sensitive), Submission.TemporaryRejection),
            (new SmtpCommandException(SmtpErrorCode.RecipientNotAccepted, (SmtpStatusCode)550, Sensitive), Submission.RecipientRejected),
            (new Exception(Sensitive), Submission.Failed) })
            Assert.Equal(result, await smtp.Attempt(_ => Task.FromException(ex), TimeSpan.FromSeconds(1), default));
        Assert.Equal(Submission.Uncertain, await smtp.Attempt(_ => Task.FromException(new IOException(Sensitive)),
            TimeSpan.FromSeconds(1), default, () => true));
        Assert.Equal(Submission.Timeout, await smtp.Attempt(ct => Task.Delay(-1, ct), TimeSpan.FromMilliseconds(20), default));
        Assert.Equal(Submission.Accepted, await smtp.Attempt(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), default));
        Assert.Equal(8, sink.Lines.Count);
        Assert.All(sink.Lines, line => Assert.DoesNotContain(Sensitive, line));
    }
}

public partial class RegistrationTests
{
    [Theory]
    [InlineData("recipient", 5)]
    [InlineData("account", 8)]
    [InlineData("ip", 12)]
    [InlineData("global", 24)]
    [InlineData("day", 60)]
    public void SendingBudgetsSurviveWorkerReplacementAndFailedSends(string scope, int maximum)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var clock = new Clock();
            StagingMailLimits Restart() => new(folder.FullName, "unit-test-key-for-budget-test-only", clock);
            bool Try(int i)
            {
                var id = Guid.NewGuid().ToString("N");
                var ok = Restart().Reserve(id, scope == "account" ? 1 : i + 1,
                    scope == "recipient" ? "fixed@sample.dk" : $"new{i}@sample.dk", scope == "ip" ? "fixed-client" : $"ip{i}");
                if (ok) Restart().Complete(id, Submission.AuthenticationFailed);
                return ok;
            }
            for (var i = 0; i < maximum; i++)
            {
                if (scope == "day" && i % 20 == 0) clock.Now += TimeSpan.FromMinutes(61);
                Assert.True(Try(i));
            }
            Assert.False(Try(maximum));
            var state = System.IO.Path.Combine(folder.FullName, "limits.json");
            var data = File.ReadAllText(state);
            Assert.DoesNotContain("sample.dk", data);
            Assert.DoesNotContain("fixed-client", data);
            clock.Now += TimeSpan.FromHours(scope == "day" ? 24 : 1);
            Assert.True(Try(maximum));
            File.Delete(state);
            Assert.Throws<FileNotFoundException>(() => Try(0));
            File.WriteAllText(state, "corrupt");
            Assert.Throws<System.Text.Json.JsonException>(() => Try(0));
        }
        finally { folder.Delete(true); }
    }

    private sealed class MailSink : IAccountSmtp
    {
        internal readonly System.Threading.Channels.Channel<AccountMessage> Messages =
            System.Threading.Channels.Channel.CreateUnbounded<AccountMessage>();
        public Task<Submission> Submit(StagingMailSettings settings, AccountMessage message, string reviewId, CancellationToken stopping)
        {
            Messages.Writer.TryWrite(message);
            return Task.FromResult(Submission.ConnectionFailed);
        }
        public Task<AccountMessage> Next() => Messages.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task RealAddressesNeverReachTestmailEvenOnFailureAndSyntheticNeverUsesSmtp()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var smtp = new MailSink();
            using var f = new Phase1ApiFactory();
            using var stage = StageFixture(f);
            using var app = stage.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddSingleton<IAccountSmtp>(smtp);
                services.AddSingleton(new StagingMailPolicy(new() { Mode = "StagingSmtp", Password = "unit-test-only" },
                    new StagingMailLimits(folder.FullName, "fixture-only-isolated-test-key-for-mail", TimeProvider.System)));
            }));
            using var c = Tester(app, true);
            using var other = Tester(app, true);
            await Unlock(c, true);
            await Unlock(other, true);
            const string address = "normal@sample.dk", changed = "new@sample.dk";
            async Task Sent(HttpClient client, string path, object payload)
            {
                var reply = await client.PostAsJsonAsync(Account + "/" + path, payload);
                Assert.Equal(HttpStatusCode.Accepted, reply.StatusCode);
                Assert.Empty(await reply.Content.ReadAsStringAsync());
                Assert.Matches("^[a-f0-9]{32}$", Assert.Single(reply.Headers.GetValues("X-LigaCup-Mail-Request")));
            }
            async Task NoPickup(HttpClient client, string target, string purpose)
            {
                var reply = await client.PostAsJsonAsync(Account + "/staging-mail", new { address = target, purpose });
                Assert.Equal(HttpStatusCode.NotFound, reply.StatusCode);
            }
            await Sent(c, "signup", SignupFor(address));
            var first = await smtp.Next();
            Assert.Equal(address, first.To);
            await NoPickup(c, address, "Verify");
            await NoPickup(other, address, "Verify");
            await Sent(c, "resend", new { email = address });
            await Sent(other, "forgot", new { email = "unknown@sample.dk" });
            Assert.False(smtp.Messages.Reader.TryRead(out _));
            using (var scope = app.Services.CreateScope())
                await scope.ServiceProvider.GetRequiredService<LigaCup.Infrastructure.LigaCupContext>().AccountTokens
                    .ExecuteUpdateAsync(update => update.SetProperty(t => t.IssuedUtc, DateTime.UtcNow.AddMinutes(-2)));
            await Sent(other, "resend", new { email = address, language = "da" });
            await Sent(c, "resend", new { email = address, language = "en" });
            var resend = await smtp.Next();
            Assert.Equal("Verify your email address with LIGA CUP", resend.Subject);
            Assert.NotEqual(first.Body.Split('#')[1][..64], resend.Body.Split('#')[1][..64]);
            (await c.PostAsJsonAsync(Account + "/verify", new { token = first.Body.Split('#')[1][..64] })).EnsureSuccessStatusCode();
            await Phase1ApiFactory.Login(c, address, Secret);
            await Sent(c, "forgot", new { email = address, language = "en" });
            var reset = await smtp.Next();
            Assert.Contains("Reset", reset.Subject);
            await NoPickup(c, address, "Reset");
            await Sent(c, "email", new { email = changed, password = Secret, language = "da" });
            var change = await smtp.Next();
            Assert.Equal(changed, change.To);
            await NoPickup(c, changed, "ChangeEmail");
            await Sent(other, "signup", SignupFor(Coach));
            await NoPickup(c, Coach, "Verify");
            var pickup = await other.PostAsJsonAsync(Account + "/staging-mail", new { address = Coach, purpose = "Verify" });
            Assert.Equal(HttpStatusCode.OK, pickup.StatusCode);
            Assert.False(smtp.Messages.Reader.TryRead(out _));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public async Task MissingSmtpDoesNotConvertRealAddressesIntoCapture()
    {
        using var f = new Phase1ApiFactory();
        using var stage = StageFixture(f);
        using var c = Tester(stage, true);
        await Unlock(c, true);
        const string address = "normal@sample.dk";
        var result = await c.PostAsJsonAsync(Account + "/signup", SignupFor(address));
        Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
        Assert.Empty(await result.Content.ReadAsStringAsync());
        var reply = await c.PostAsJsonAsync(Account + "/staging-mail", new { address, purpose = "Verify" });
        Assert.Equal(HttpStatusCode.NotFound, reply.StatusCode);
        Assert.True(reply.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task ExpiredRecoveryProofsStillCountAgainstHourlyLimit()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        using var c = f.CreateClient();
        await Join(c, mail);
        for (var i = 0; i < 6; i++)
        {
            var reply = await c.PostAsJsonAsync(Account + "/forgot", new { email = Coach, language = "da" });
            Assert.Equal(HttpStatusCode.Accepted, reply.StatusCode);
            Assert.Empty(await reply.Content.ReadAsStringAsync());
            await f.InDb(db => db.AccountTokens.ExecuteUpdateAsync(s => s
                .SetProperty(t => t.IssuedUtc, DateTime.UtcNow.AddMinutes(-31))
                .SetProperty(t => t.ExpiresUtc, DateTime.UtcNow.AddMinutes(-1))));
        }
        Assert.Equal(6, mail.Messages.Count); // signup + five resets
    }

    [Fact]
    public async Task ForwardedHeadersCannotChangeOriginOrAuthorizeSmtp()
    {
        using var f = new Phase1ApiFactory();
        using var stage = StageFixture(f);
        using var c = Tester(stage);
        await Unlock(c);
        c.DefaultRequestHeaders.Add("X-Forwarded-Host", "other.invalid");
        c.DefaultRequestHeaders.Add("X-Forwarded-Proto", "http");
        c.DefaultRequestHeaders.Add("X-LigaCup-Mail-Approval", new string('A', 64));
        (await c.PostAsJsonAsync(Account + "/signup", SignupFor(Coach))).EnsureSuccessStatusCode();
        var pickup = await c.PostAsJsonAsync(Account + "/staging-mail", new { address = Coach, purpose = "Verify" });
        var result = await pickup.Content.ReadFromJsonAsync<JsonObject>();
        Assert.Equal("Capture", (string?)result!["submission"]);
        Assert.Contains(StageOrigin + "/account/verify#", (string?)result["body"]);
        Assert.DoesNotContain("other.invalid", result.ToString());
        Assert.False(result.ContainsKey("html"));
    }
}
