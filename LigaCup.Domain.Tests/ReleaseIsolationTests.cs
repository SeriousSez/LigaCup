using System.Net;
using LigaCup.API.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MySql.Data.MySqlClient;

namespace LigaCup.Domain.Tests;

public class ReleaseIsolationTests
{
    [Theory]
    [InlineData("Development",3)]
    [InlineData("Testing",3)]
    [InlineData("Staging",3)]
    [InlineData("Production",0)]
    public async Task PublicRegistrationRoutesFollowCommercialLaunchBoundary(string environment, int expected)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Services.AddDbContext<LigaCupContext>(o => o.UseSqlite("Data Source=:memory:"));
        var config = environment == "Staging" ? RegistrationTests.StageConfiguration() : builder.Configuration;
        builder.Services.AddSingleton(LigaCup.API.RegistrationLaunch.From(builder.Environment, config, config["Release:Id"]));
        await using var app = builder.Build();
        app.MapRegistrationEndpoints();
        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s=>s.Endpoints).OfType<RouteEndpoint>();
        Assert.Equal(expected, routes.Count(r=>r.RoutePattern.RawText!.StartsWith("/api/listings/")));
        Assert.Equal(expected != 0, routes.Any(r => r.RoutePattern.RawText == "/api/place-offers"));
        Assert.Equal(expected != 0, routes.Any(r => r.RoutePattern.RawText!.EndsWith("/offer-access")));
    }

    [LocalMigrationFact, Trait("Category", "DatabaseIntegration"), Trait("Provider", "MySQL")]
    public async Task ReadinessChecksConnectedDatabaseTlsAndExactMigrationHistory()
    {
        using var local = new LocalMySqlDatabase();
        var database = new MySqlConnectionStringBuilder(local.ConnectionString).Database;
        var selected = new HostedDatabase(database, "web.example.test", "api.example.test", "Testing");
        await using var db = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>()
            .UseMySQL(local.ConnectionString).Options);
        await Assert.ThrowsAsync<InvalidOperationException>(() => selected.Ready(db));
        await db.Database.MigrateAsync();
        Assert.Equal(db.Database.GetMigrations().Last(), await selected.Ready(db));
        await Assert.ThrowsAsync<InvalidOperationException>(() => (selected with { Name = "wrong" }).Ready(db));
        await db.Database.ExecuteSqlRawAsync("INSERT INTO __EFMigrationsHistory VALUES ('20990101000000_Unknown','10.0.12')");
        await Assert.ThrowsAsync<InvalidOperationException>(() => selected.Ready(db));
    }

    [Theory]
    [InlineData("Staging", "Production")]
    [InlineData("Production", "Staging")]
    public void SharedMySqlUsernameStillRequiresExactEnvironmentHostAndDatabase(string selected, string other)
    {
        var site = HostedDatabase.For(selected);
        var cs = new MySqlConnectionStringBuilder { Server = HostedDatabase.Server, Database = site.Name,
            UserID = "shared_test_user", Password = Guid.NewGuid().ToString(), SslMode = MySqlSslMode.VerifyFull };
        var config = new ConfigurationManager { ["Database:Provider"] = "MySql", ["Database:ExpectedName"] = site.Name };
        void Set() => config["ConnectionStrings:LigaCupMySql"] = cs.ConnectionString;
        Set();
        Assert.Equal(site.Name, site.Validate(config).Database);
        cs.Database = HostedDatabase.For(other).Name;
        Set();
        Assert.Throws<InvalidOperationException>(() => site.Validate(config));
        config["Database:ExpectedName"] = cs.Database;
        Assert.Throws<InvalidOperationException>(() => site.Validate(config));
        cs.Database = site.Name;
        config["Database:ExpectedName"] = site.Name;
        cs.Server = "127.0.0.1";
        Set();
        Assert.Throws<InvalidOperationException>(() => site.Validate(config));
        cs.Server = HostedDatabase.Server;
        cs.SslMode = MySqlSslMode.Required;
        Set();
        if (selected == "Staging")
            Assert.Equal(MySqlSslMode.VerifyFull, site.Validate(config).SslMode);
        else
            Assert.Throws<InvalidOperationException>(() => site.Validate(config));
    }

    [Fact]
    public async Task HostedIssuerAndAudienceRejectTheOtherEnvironmentsTokenInBothDirections()
    {
        using var shared = new Phase1ApiFactory();
        using var staging = shared.WithWebHostBuilder(b => b.UseSetting("Jwt:Issuer", "LigaCup.Staging")
            .UseSetting("Jwt:Audience", "LigaCup.Clients.Staging"));
        using var production = shared.WithWebHostBuilder(b => b.UseSetting("Jwt:Issuer", "LigaCup.Production")
            .UseSetting("Jwt:Audience", "LigaCup.Clients.Production"));
        using var a = staging.CreateClient();
        using var b = production.CreateClient();
        var stage = await Phase1ApiFactory.Login(a);
        var prod = await Phase1ApiFactory.Login(b);
        Assert.Equal(HttpStatusCode.OK, (await a.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await b.GetAsync("/api/admin/users")).StatusCode);
        a.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", prod.Token);
        b.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", stage.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await a.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await b.GetAsync("/api/admin/users")).StatusCode);
    }
}
