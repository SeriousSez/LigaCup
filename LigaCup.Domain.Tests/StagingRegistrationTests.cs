using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LigaCup.API;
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

    static ConfigurationManager StageConfiguration(int id) => new()
    {
        ["StagingRegistration:Enabled"] = "true",
        ["StagingRegistration:ApprovedRelease"] = TestRelease,
        ["StagingRegistration:TournamentIds:0"] = id.ToString(),
        ["AllowedHosts"] = StageHost,
        ["Cors:AllowedOrigins:0"] = StageOrigin,
        ["Database:Provider"] = "MySql",
        ["Database:ExpectedName"] = HostedDatabase.For("Staging").Name,
        ["ConnectionStrings:LigaCupMySql"] = $"Server={HostedDatabase.Server};Database={HostedDatabase.For("Staging").Name};User Id=synthetic;Password=fixture;SslMode=VerifyFull"
    };

    [Theory]
    [InlineData("Production", "StagingRegistration:Enabled", "true")]
    [InlineData("Staging", "StagingRegistration:ApprovedRelease", "another-release")]
    [InlineData("Staging", "StagingRegistration:TournamentIds:0", "0")]
    [InlineData("Staging", "AllowedHosts", "api.ligacupfodbold.dk")]
    [InlineData("Staging", "Cors:AllowedOrigins:0", "https://ligacupfodbold.dk")]
    [InlineData("Staging", "Database:ExpectedName", "ligacupfodbold_dk_db")]
    public void StagingOptInRejectsMismatchedTargets(string environment,string key,string value)
    {
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName=environment});
        var config=StageConfiguration(10);
        config[key]=value;
        Assert.Throws<InvalidOperationException>(()=>RegistrationLaunch.From(builder.Environment,config,TestRelease));
    }

    [Fact]
    public void ManagementOnlyScopeStillRequiresProtectedSwitchAndApprovedSyntheticEvent()
    {
        var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" }).Environment;
        var config = StageConfiguration(10);
        config["Registration:Public"] = "false";
        config["Registration:Offers"] = "false";
        var scoped = RegistrationLaunch.From(env, config, TestRelease);
        Assert.True(scoped.Restricted && scoped.Allows(10));
        Assert.False(scoped.Allows(18));
        Assert.False(scoped.AllowsPublic(10));
        Assert.False(scoped.OffersEnabled);
        config["StagingRegistration:Enabled"] = "false";
        config["Registration:Public"] = "true";
        config["Registration:Offers"] = "true";
        var closed = RegistrationLaunch.From(env, config, TestRelease);
        Assert.False(closed.Enabled || closed.PublicEnabled || closed.OffersEnabled);
    }

    [Theory]
    [InlineData("Registration:Public", "true")]
    [InlineData("Registration:Offers", "true")]
    [InlineData("StagingRegistration:TournamentIds:0", "18")]
    [InlineData("StagingRegistration:TournamentIds:1", "18")]
    [InlineData("StagingRegistration:ManagementOnly", "false")]
    [InlineData("StagingRegistration:ExpiresUtc", "2099-12-31T23:59:59Z")]
    [InlineData("Payments:Enabled", "true")]
    [InlineData("Email:ExternalDelivery", "true")]
    public void ManagementApprovalCannotBeBroadenedByHigherPrioritySettings(string path, string value)
    {
        using var fixture = new MigrationFixture();
        var env = WebApplication.CreateBuilder(new WebApplicationOptions
            { EnvironmentName = "Staging", ContentRootPath = fixture.Root }).Environment;
        var file = System.IO.Path.Combine(fixture.Root, "appsettings.Staging.json");
        var approval = new
        {
            StagingRegistration = new { Enabled = true, ManagementOnly = true, ApprovedRelease = TestRelease,
                TournamentIds = new[] { 10 }, ExpiresUtc = "2099-01-01T00:00:00Z" },
            Registration = new { Public = false, Offers = false }
        };
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(approval));
        using var config = StageConfiguration(10);
        config.AddJsonFile(file).AddInMemoryCollection();
        var launch = RegistrationLaunch.From(env, config, TestRelease);
        Assert.True(launch.Allows(10));
        Assert.False(launch.Allows(18) || launch.PublicEnabled || launch.OffersEnabled);
        config[path] = value;
        Assert.Throws<InvalidOperationException>(() => RegistrationLaunch.From(env, config, TestRelease));
    }

    // Exercise the real staging cookie and endpoint middleware on a disposable application database.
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

    static WebApplicationFactory<Program> StageFixture(Phase1ApiFactory f,int id,string release=TestRelease,TimeProvider? sessionClock=null, bool managementOnly=false)
    {
        var environment=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Staging"}).Environment;
        var gateConfig=StageConfiguration(id);
        gateConfig["StagingAccess:PasswordHash"]=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TestGatePassword)));
        gateConfig["Release:Id"]=release;
        gateConfig["StagingRegistration:ApprovedRelease"]=release;
        if (managementOnly)
        {
            gateConfig["Registration:Public"] = "false";
            gateConfig["Registration:Offers"] = "false";
        }
        var launch=RegistrationLaunch.From(environment,gateConfig,release);
        return f.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>{
            services.AddSingleton(launch);
            services.AddStagingAccess();
            if (sessionClock != null)
                services.PostConfigure<CookieAuthenticationOptions>("StagingTester", options => options.TimeProvider = sessionClock);
            services.AddSingleton<IStartupFilter>(new TesterGate(gateConfig));
        }));
    }

    static HttpClient Tester(WebApplicationFactory<Program> host)
    {
        var client=host.CreateClient(new WebApplicationFactoryClientOptions{BaseAddress=new Uri("https://"+StageHost),HandleCookies=false});
        client.DefaultRequestHeaders.Add("Origin",StageOrigin);
        return client;
    }

    static async Task Unlock(HttpClient client)
    {
        using var form=new FormUrlEncodedContent([new KeyValuePair<string,string>("password",TestGatePassword)]);
        _=form.Headers.ContentLength;
        var response=await client.PostAsync("/staging-access",form);
        response.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Cookie",Assert.Single(response.Headers.GetValues("Set-Cookie")).Split(';')[0]);
    }

    [Fact]
    public async Task ManagementOnlyRequiresTesterAndOrganizerAndBlocksPublicAndOfferRoutes()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var host = StageFixture(f, 10, managementOnly: true);
        using var client = Tester(host);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Admin + "/manual/")).StatusCode);
        await Unlock(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Admin + "/manual/")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(Path + "/review", new[] { 91 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/place-offers", new {})).StatusCode);
        await Phase1ApiFactory.Login(client);
        (await client.GetAsync(Admin + "/manual/")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Admin + "-other/manual/")).StatusCode);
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
        using var stage=StageFixture(f,10,sessionClock:sessionClock);
        using var guest=Tester(stage);
        Assert.Equal(HttpStatusCode.Forbidden,(await guest.PostAsJsonAsync(Path+"/review",new[]{91})).StatusCode);
        await Unlock(guest);
        Assert.True((bool)(await guest.GetFromJsonAsync<JsonObject>(Event))!["registrationEnabled"]!);
        Assert.False((bool)(await guest.GetFromJsonAsync<JsonObject>(Event+"-other"))!["registrationEnabled"]!);
        Assert.Equal(HttpStatusCode.NotFound,(await guest.PostAsJsonAsync(Event+"-other/registration/review",new[]{93})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.PostAsJsonAsync(Admin+"/capacity",new{})).StatusCode);

        using var owner=Tester(stage); await Unlock(owner); await Phase1ApiFactory.Login(owner);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PostAsJsonAsync(Admin+"-other/capacity",new{})).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PostAsJsonAsync(Admin+"-other/manual/review",new[]{93})).StatusCode);
        await Settings(owner,1);
        var quote=await Quote(guest,91,91);
        var key=Guid.NewGuid();
        (await Send(guest,quote,key,true,91,91)).EnsureSuccessStatusCode();
        await Settings(owner,2);
        var offered=Id((await Management(owner,"/entries/search",new {status="Offered"}))["rows"]![0]);
        var code=await Access(owner,offered);
        using var blocked=StageFixture(f,20);using var otherTester=Tester(blocked);await Unlock(otherTester);
        Assert.Equal(HttpStatusCode.NotFound,(await Decide(otherTester,code,"accept")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await Send(otherTester,quote,key,true,91,91)).StatusCode);
        using var later=StageFixture(f,10,"0123456789012345678901234567890123456789-5-6");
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
