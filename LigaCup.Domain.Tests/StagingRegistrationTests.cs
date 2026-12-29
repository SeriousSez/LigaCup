using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure.Configuration;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string StageOrigin = "https://staging.ligacupfodbold.dk";
    const string StageHost = "staging.api.ligacupfodbold.dk";
    const string TestGatePassword = "synthetic tester";
    const string TestRelease = "0123456789012345678901234567890123456789-5-5";

    internal static ConfigurationManager StageConfiguration() => new()
    {
        ["Release:Id"] = TestRelease,
        ["StagingAccess:PasswordHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TestGatePassword))),
        ["AllowedHosts"] = StageHost,
        ["Cors:AllowedOrigins:0"] = StageOrigin,
        ["Database:Provider"] = "MySql",
        ["Database:ExpectedName"] = HostedDatabase.For("Staging").Name,
        ["ConnectionStrings:LigaCupMySql"] = $"Server={HostedDatabase.Server};Database={HostedDatabase.For("Staging").Name};User Id=synthetic;Password=fixture;SslMode=VerifyFull"
    };

    [Theory]
    [InlineData("Release:Id", "another-release")]
    [InlineData("StagingAccess:PasswordHash", "")]
    [InlineData("AllowedHosts", "api.ligacupfodbold.dk")]
    [InlineData("Cors:AllowedOrigins:0", "https://ligacupfodbold.dk")]
    [InlineData("Cors:AllowedOrigins:1", "https://other.invalid")]
    [InlineData("Database:ExpectedName", "ligacupfodbold_dk_db")]
    [InlineData("Payments:Enabled", "true")]
    [InlineData("Email:ExternalDelivery", "true")]
    [InlineData("StagingRegistration:Enabled", "true")]
    [InlineData("Accounts:Acceptance:TournamentId", "18")]
    public void StagingRejectsMismatchedTargetsAndLegacyOverlays(string key, string value)
    {
        var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" }).Environment;
        using var config = StageConfiguration();
        config[key] = value;
        Assert.Throws<InvalidOperationException>(() => RegistrationLaunch.From(env, config, TestRelease));
        Assert.Throws<InvalidOperationException>(() => AccountLaunch.From(env, config, TestRelease));
    }

    [Fact]
    public void VerifiedStagingIsPersistentAndCannotEnableProduction()
    {
        var stage = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" }).Environment;
        var prod = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" }).Environment;
        using var config = StageConfiguration();
        var accounts = AccountLaunch.From(stage, config, TestRelease);
        Assert.True(accounts.Staging && accounts.Enabled);
        Assert.Equal(DateTimeOffset.MaxValue, accounts.Until);
        var registration = RegistrationLaunch.From(stage, config, TestRelease);
        Assert.True(registration.Enabled && registration.PublicEnabled && registration.OffersEnabled);
        Assert.False(AccountLaunch.From(prod, config, TestRelease).Enabled);
        Assert.False(RegistrationLaunch.From(prod, config, TestRelease).Enabled);
        Assert.Throws<InvalidOperationException>(() => AccountLaunch.From(stage, config, null));
    }

    // Hosted database identity and the release manifest are validated independently of this HTTP fixture.
    sealed class TesterGate(IConfiguration config) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.UseRouting();
            app.UseStagingAccess(config,requiredApiHost:StageHost);
            next(app);
        };
    }

    static WebApplicationFactory<Program> StageFixture(Phase1ApiFactory f,string release=TestRelease,TimeProvider? sessionClock=null,bool external=false)
    {
        var environment=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Staging"}).Environment;
        var gateConfig=StageConfiguration();
        gateConfig["Release:Id"]=release;
        var launch=RegistrationLaunch.From(environment,gateConfig,release);
        return f.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>{
            if (external) services.AddSingleton(new OrganizerPolicy(new PublicWebsite(1), External: true));
            services.AddSingleton(launch);
            services.AddSingleton(AccountLaunch.From(environment, gateConfig, release));
            services.AddSingleton(sp => new StagingCapture(
                sp.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), sessionClock ?? TimeProvider.System));
            services.AddStagingAccess();
            if (sessionClock != null)
            {
                services.PostConfigure<CookieAuthenticationOptions>("StagingTester", options => options.TimeProvider = sessionClock);
            }
            services.AddSingleton<IStartupFilter>(new TesterGate(gateConfig));
        }));
    }

    static HttpClient Tester(WebApplicationFactory<Program> host, bool cookies=false)
    {
        var client=host.CreateClient(new WebApplicationFactoryClientOptions{BaseAddress=new Uri("https://"+StageHost),HandleCookies=cookies});
        client.DefaultRequestHeaders.Add("Origin",StageOrigin);
        return client;
    }

    static async Task Unlock(HttpClient client, bool cookies=false)
    {
        using var form=new FormUrlEncodedContent([new KeyValuePair<string,string>("password",TestGatePassword)]);
        _=form.Headers.ContentLength;
        var response=await client.PostAsync("/staging-access",form);
        response.EnsureSuccessStatusCode();
        if (!cookies) client.DefaultRequestHeaders.Add("Cookie",Assert.Single(response.Headers.GetValues("Set-Cookie")).Split(';')[0]);
    }

    [Fact]
    public async Task OrganizerManagementStillRequiresTesterAndEditingPermissions()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var host = StageFixture(f);
        using var client = Tester(host);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Admin + "/manual/")).StatusCode);
        await Unlock(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Admin + "/manual/")).StatusCode);
        (await client.PostAsJsonAsync(Path + "/review", new[] { 91 })).EnsureSuccessStatusCode();
        await Phase1ApiFactory.Login(client);
        (await client.GetAsync(Admin + "/manual/")).EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("X-Organization-Id", "999");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Admin + "/manual/")).StatusCode);
    }

    [Fact]
    public async Task StagingTesterSessionScopesQuotesReplayOrganizerWritesAndOfferDecisions()
    {
        using var f=new Phase1ApiFactory(); await Seed(f);
        await f.InDb(async db=>{
            var other=await db.Listings.SingleAsync(l=>l.TournamentId==20);
            other.ResultsOnly=false;
            other.Offerings.Add(new(){Id=93,Name="Other category",Currency="DKK"});
            db.Add(other.Offerings.Single());
            await db.SaveChangesAsync();
        });
        var sessionClock = new Clock { Now = DateTimeOffset.UtcNow };
        using var stage=StageFixture(f,sessionClock:sessionClock);
        using var guest=Tester(stage);
        Assert.Equal(HttpStatusCode.Forbidden,(await guest.PostAsJsonAsync(Path+"/review",new[]{91})).StatusCode);
        await Unlock(guest);
        Assert.True((bool)(await guest.GetFromJsonAsync<JsonObject>(Event))!["registrationEnabled"]!);
        Assert.True((bool)(await guest.GetFromJsonAsync<JsonObject>(Event+"-other"))!["registrationEnabled"]!);
        Assert.Equal(HttpStatusCode.OK,(await guest.PostAsJsonAsync(Event+"-other/registration/review",new[]{93})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.PostAsJsonAsync(Admin+"/capacity",new{})).StatusCode);

        using var owner=Tester(stage); await Unlock(owner); await Phase1ApiFactory.Login(owner);
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(Admin+"-other/capacity",new{})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(Admin+"-other/manual/review",new[]{93})).StatusCode);
        await Settings(owner,1);
        var quote=await Quote(guest,91,91);
        var key=Guid.NewGuid();
        (await Send(guest,quote,key,true,91,91)).EnsureSuccessStatusCode();
        await Settings(owner,2);
        var offered=Id((await Management(owner,"/entries/search",new {status="Offered"}))["rows"]![0]);
        var code=await Access(owner,offered);
        using var otherTester=Tester(stage);await Unlock(otherTester);
        (await Decide(otherTester,code,"inspect")).EnsureSuccessStatusCode();
        (await Send(otherTester,quote,key,true,91,91)).EnsureSuccessStatusCode();
        using var later=StageFixture(f,"0123456789012345678901234567890123456789-5-6");
        using var oldSession=Tester(later);
        oldSession.DefaultRequestHeaders.Add("Cookie",guest.DefaultRequestHeaders.GetValues("Cookie").Single());
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(oldSession,code,"inspect")).StatusCode);
        using var fresh=Tester(stage);
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(fresh,code,"inspect")).StatusCode);
        await Unlock(fresh);
        foreach(var url in new[]{"http://"+StageHost,"https://api.ligacupfodbold.dk"})
        {
            var denied=await fresh.PostAsJsonAsync(url+"/api/place-offers",new {credential=code,action="accept"});
            Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        }
        fresh.DefaultRequestHeaders.Remove("Origin");
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(fresh,code,"accept")).StatusCode);
        fresh.DefaultRequestHeaders.Add("Origin","https://example.test");
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(fresh,code,"accept")).StatusCode);
        fresh.DefaultRequestHeaders.Remove("Origin");fresh.DefaultRequestHeaders.Add("Origin",StageOrigin);
        sessionClock.Now += TimeSpan.FromHours(9);
        Assert.Equal(HttpStatusCode.Forbidden,(await Decide(fresh,code,"accept")).StatusCode);
        fresh.DefaultRequestHeaders.Remove("Cookie");
        await Unlock(fresh);
        owner.DefaultRequestHeaders.Remove("Cookie");
        await Unlock(owner);
        (await Decide(fresh,code,"accept")).EnsureSuccessStatusCode();
        Assert.Equal("Accepted",(string?)(await Details(owner,offered))["allocation"]);
    }
}
