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
        { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, Change = Change };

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
    public void MissingSecretsInvalidDestinationsAndUnsafeOverridesFailClosed()
    {
        new StagingMailSettings().Validate();
        foreach (var bad in new [] { new StagingMailSettings { Mode = "ApprovedStaging" },
            new() { Mode = "ApprovedStaging", Signup = Source, Password = "" },
            new() { Mode = "Smtp", Password = Sensitive, Signup = Source },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, Host = "smtp.simply.com" },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, Tls = "Auto" },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, Port = 25 },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, TimeoutSeconds = 0 },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, Sender = Change },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, ReplyTo = Change },
            new() { Mode = "ApprovedStaging", Password = Sensitive, Signup = Source, User = Change } })
            Assert.Throws<InvalidOperationException>(bad.Validate);
        foreach (var invalid in new[] { "other@test.invalid", "person@example.org", "x@example.test", "*@sample.dk",
            "x@localhost", "Name <a@sample.dk>", Source+"\r\nBcc: "+Change, Source+","+Change })
            Assert.Throws<InvalidOperationException>(() =>
                new StagingMailSettings { Mode="ApprovedStaging", Password=Sensitive, Signup=invalid }.Validate());
    }

    private static DefaultHttpContext Request(string path, string destination)
    {
        var http = new DefaultHttpContext();
        http.Items[StagingAccess.SessionClaim] = "session";
        http.Request.Headers.Origin = StagingAccess.WebOrigin;
        http.Request.Path = "/api/account/" + path;
        http.Request.Headers.Cookie = "__Host-LigaCupStageApi=session-cookie";
        var key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Root), "LigaCup/Staging/mail-approval/v1"u8);
        var payload = Encoding.UTF8.GetBytes($"{Release}\nsession-cookie\n{http.Request.Path}\n{destination}");
        http.Request.Headers["X-LigaCup-Mail-Approval"] = Convert.ToHexString(HMACSHA256.HashData(key, payload));
        return http;
    }

    [Fact]
    public void OnlyAnApprovedBrowserAndExactPurposePairCanLeaveCapture()
    {
        var policy = new StagingMailPolicy(Settings, Release, Root, TimeProvider.System);
        var request = Request("signup", Source);
        Assert.Equal(Submission.Capture, new StagingMailPolicy(new(), null, null, TimeProvider.System)
            .Decide(request, Source, Source, AccountPurpose.Verify));
        Assert.Equal(Submission.Queued, policy.Decide(request, Source, Source, AccountPurpose.Verify));
        request.Request.Headers.Remove("X-LigaCup-Mail-Approval");
        Assert.Equal(Submission.PolicyBlocked, policy.Decide(request, Source, Source, AccountPurpose.Verify));
        var stolen = Request("resend", Source);
        stolen.Request.Headers.Cookie = "__Host-LigaCupStageApi=another";
        Assert.Equal(Submission.PolicyBlocked, policy.Decide(stolen, Source, Source, AccountPurpose.Verify));
        Assert.Equal(Submission.PolicyBlocked, policy.Decide(Request("forgot", Change), Change, Change, AccountPurpose.Reset));
        Assert.Equal(Submission.PolicyBlocked, policy.Decide(Request("email", Change), "test@x.invalid", Change, AccountPurpose.ChangeEmail));
        Assert.Equal(Submission.PolicyBlocked, policy.Decide(Request("email", "x@sample.dk"), Source, "x@sample.dk", AccountPurpose.ChangeEmail));
        Assert.Equal(Submission.Queued, policy.Decide(Request("email", Change), Source, Change, AccountPurpose.ChangeEmail));
        for (var i = 0; i < 4; i++)
            Assert.Equal(Submission.Queued, policy.Decide(Request("forgot", Source), Source, Source, AccountPurpose.Reset));
        Assert.Equal(Submission.Limited, policy.Decide(Request("resend", Source), Source, Source, AccountPurpose.Verify));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    public void NoExternalDeliveryOutsideVerifiedStaging(string name)
    {
        var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = name }).Environment;
        using var config = new ConfigurationManager { ["Accounts:Enabled"]="true", ["urls"]="http://localhost:5099",
            ["Email:ExternalDelivery"]="true", ["Email:Mode"]="ApprovedStaging", ["Email:Password"]=Sensitive };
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
            Assert.DoesNotContain("<img", mail.HtmlBody);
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
        Assert.Equal(Submission.Timeout, await smtp.Attempt(ct => Task.Delay(-1, ct), TimeSpan.FromMilliseconds(20), default));
        Assert.Equal(Submission.Accepted, await smtp.Attempt(_ => Task.CompletedTask, TimeSpan.FromSeconds(1), default));
        Assert.Equal(7, sink.Lines.Count);
        Assert.All(sink.Lines, line => Assert.DoesNotContain(Sensitive, line));
    }
}

public partial class RegistrationTests
{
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
