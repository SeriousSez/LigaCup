using System.Net;
using System.Security.Cryptography;
using System.Text;
using LigaCup.API;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public class StagingAccessTests
{
    [Fact]
    public async Task BrowserCookieAllowsPrivateReadsAndPreflightsWhileAdminStillRequiresBearer()
    {
        const string origin = "https://staging.ligacupfodbold.dk";
        const string password = "synthetic browser test";
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Release:Id"] = "synthetic-release";
        builder.Configuration["StagingAccess:PasswordHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origin).AllowCredentials().AllowAnyMethod().AllowAnyHeader()));
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddAuthorization();
        builder.Services.AddStagingAccess();
        await using var app = builder.Build();
        app.UseCors();
        app.UseStagingAccess(app.Configuration);
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/private", () => Results.Ok());
        app.MapGet("/admin", () => Results.Ok()).RequireAuthorization();
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://staging.api.ligacupfodbold.dk");
        client.DefaultRequestHeaders.Add("Origin", origin);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/private")).StatusCode);
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/admin");
        preflight.Headers.Add("Access-Control-Request-Method", "GET");
        preflight.Headers.Add("Access-Control-Request-Headers", "Authorization");
        using var cors = await client.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.NoContent, cors.StatusCode);
        Assert.Equal(origin, cors.Headers.GetValues("Access-Control-Allow-Origin").Single());
        async Task<HttpResponseMessage> Login(string value)
        {
            using var form = new FormUrlEncodedContent([new KeyValuePair<string,string>("password", value)]);
            _ = form.Headers.ContentLength;
            return await client.PostAsync("/staging-access", form);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await Login("incorrect")).StatusCode);
        using var login = await Login(password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-LigaCupStageApi=", cookie);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        foreach (var attribute in new[] { "httponly", "secure", "samesite=strict", "path=/" })
            Assert.Contains(attribute, cookie, StringComparison.OrdinalIgnoreCase);
        client.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/private")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/admin")).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://ligacupfodbold.dk");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/private")).StatusCode);
    }
}
