using Microsoft.AspNetCore.Hosting;
using System.Net.WebSockets;
using System.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class OrganizationTests
{
    private const string Members = "/api/admin/organization/members";
    private const string Password = "synthetic-staff-password";

    private static async Task<HttpClient> Staff(Phase1ApiFactory factory, HttpClient owner, string name, string role)
    {
        (await owner.PostAsJsonAsync("/api/admin/organization/staff", new { username = name, password = Password, role }))
            .EnsureSuccessStatusCode();
        var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client, name, Password);
        return client;
    }

    private static async Task<HttpResponseMessage> SetMember(HttpClient owner, string name, string role, bool active)
    {
        var rows = await owner.GetFromJsonAsync<JsonElement[]>(Members);
        var row = rows!.Single(m => m.GetProperty("username").GetString() == name);
        return await owner.PutAsJsonAsync(Members, new { username = name, role, isActive = active, revision = row.GetProperty("revision").GetString() });
    }

    [Fact]
    public async Task PrivateQueriesWritesReceiptsAndStaleSessionsRespectOrganizationBoundaries()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await factory.SeedTournament();
        using var manager = await Staff(factory, owner, "manager", "TournamentManager");
        using var viewer = await Staff(factory, owner, "viewer", "Viewer");
        using var administrator = await Staff(factory, owner, "administrator", "Administrator");
        // Give a different user ownership of a second organization through the platform endpoint.
        var users = await owner.GetFromJsonAsync<UserDto[]>("/api/admin/users", Phase1ApiFactory.Json);
        var ownerId = users!.Single(u => u.Username == "viewer").Id;
        var created = await owner.PostAsJsonAsync("/api/admin/platform/organizations",
            new { name = "Other club", slug = "other-club", ownerUserId = ownerId });
        created.EnsureSuccessStatusCode();
        var other = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        await factory.InDb(async db =>
        {
            db.Tournaments.Add(new Tournament { OrganizationId = other, Id = 300, Name = "Other", Slug = "other-cup",
                Teams = [new Team { Id = 301, Name = "Team" }, new Team { Id = 302, Name = "Opponent" }] });
            await db.SaveChangesAsync();
            db.Listings.Add(new CommercialListing { TournamentId = 300, ResultsOnly = true, Publication = PublicationState.Published });
            db.Matches.Add(new Match { Id = 300, TournamentId = 300, HomeTeamId = 301, AwayTeamId = 302 });
            await db.SaveChangesAsync();
            db.Matches.Add(new Match { TournamentId = 300, HomeTeamId = 10 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/admin/tournaments")).StatusCode);
        viewer.DefaultRequestHeaders.Add("X-Organization-Id", "1");
        const string tournament = "/api/admin/tournaments/phase-one";
        Assert.DoesNotContain("rosterCapacity", await viewer.GetStringAsync(tournament));
        Assert.Contains("rosterCapacity", await manager.GetStringAsync(tournament));
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.DeleteAsync("/api/admin/tournaments/10")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await administrator.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetMember(administrator, "administrator", "Owner", true)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SetMember(administrator, "phase1-admin", "Viewer", false)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync(Members)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.GetAsync("/api/admin/tournaments/other-cup")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.DeleteAsync("/api/admin/tournaments/300")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await manager.PostAsync("/api/live/matches/300/score/home/1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsJsonAsync("/api/admin/tournaments/players",
            new SavePlayerRequest(301, "Player", null, null, true))).StatusCode);
        using var publicClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await publicClient.GetAsync("/api/tournaments/other-cup")).StatusCode);
        await factory.InDb(async db =>
        {
            db.MatchEvents.Add(new MatchEvent { TournamentId = 300, MatchId = 300, TeamId = 10, PlayerId = 10 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
        await factory.InDb(async db =>
        {
            db.Teams.Add(new Team { Name = "Invalid group", TournamentId = 300, GroupId = 10 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
        var group = new SaveGroupRequest("Training", 2);
        manager.DefaultRequestHeaders.Add("Idempotency-Key", "training");
        (await manager.PostAsJsonAsync("/api/admin/tournaments/10/groups", group)).EnsureSuccessStatusCode();
        (await SetMember(administrator, "manager", "Viewer", true)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync("/api/admin/tournaments/10/groups", group)).StatusCode);
        (await SetMember(administrator, "manager", "Viewer", false)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/admin/tournaments")).StatusCode);
        viewer.DefaultRequestHeaders.Remove("X-Organization-Id");
        viewer.DefaultRequestHeaders.Add("X-Organization-Id", other.ToString());
        (await viewer.GetAsync(Members)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync("/api/admin/users")).StatusCode);
        (await viewer.PutAsJsonAsync(Members, new { username = "manager", role = "TournamentManager", isActive = true })).EnsureSuccessStatusCode();
        manager.DefaultRequestHeaders.Add("X-Organization-Id", other.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await manager.PostAsJsonAsync("/api/admin/tournaments/10/groups", group)).StatusCode);
        (await owner.PutAsync($"/api/admin/platform/organizations/{other}/active/false", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.GetAsync(Members)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await publicClient.GetAsync("/api/tournaments/other-cup")).StatusCode);
    }

    [Fact]
    public async Task PublicFeedAndImagesRemainAvailableAfterStaffMembershipRevocation()
    {
        var root = Directory.CreateTempSubdirectory("ligacup-test-media-");
        try
        {
            using var factory = new Phase1ApiFactory();
            using var hosted = factory.WithWebHostBuilder(b => b.UseWebRoot(root.FullName));
            using var owner = hosted.CreateClient();
            await Phase1ApiFactory.Login(owner);
            await factory.SeedTournament();
            using var staff = await Staff(factory, owner, "scorer", "TournamentManager");
            var image = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
            async Task<HttpResponseMessage> Upload(HttpClient browser)
            {
                using var form = new MultipartFormDataContent();
                var data = new ByteArrayContent(image);
                data.Headers.ContentType = new("image/png");
                form.Add(data, "file", "map.png");
                return await browser.PostAsync("/api/admin/tournaments/10/rules/images", form);
            }
            // Use the host with the isolated static file root for the upload as well as the GET.
            using var scorer = hosted.CreateClient();
            await Phase1ApiFactory.Login(scorer, "scorer", Password);
            using var upload = await Upload(scorer);
            upload.EnsureSuccessStatusCode();
            var url = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("url").GetString();
            Assert.Contains("/uploads/rules/1/", url);
            using var anonymous = hosted.CreateClient();
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url)).StatusCode);
            await factory.InDb(async db => {
                (await db.Tournaments.FindAsync(10))!.Rules = $"<img src='{url}'>";
                await db.SaveChangesAsync();
            });
            Assert.Equal(image, await anonymous.GetByteArrayAsync(url));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var socket = await hosted.Server.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/hubs/live"), timeout.Token);
            async Task Send(object value) => await socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value) + (char)30),
                WebSocketMessageType.Text, true, timeout.Token);
            async Task<string> Receive()
            {
                var chunk = new byte[16384];
                using var data = new MemoryStream();
                WebSocketReceiveResult response;
                do
                {
                    response = await socket.ReceiveAsync(new ArraySegment<byte>(chunk), timeout.Token);
                    data.Write(chunk, 0, response.Count);
                } while (!response.EndOfMessage);
                return Encoding.UTF8.GetString(data.ToArray());
            }
            await Send(new { protocol = "json", version = 1 });
            Assert.Contains("{}", await Receive());
            await Send(new { type = 1, invocationId = "join", target = "JoinTournament", arguments = new[] { "phase-one" } });
            Assert.Contains("join", await Receive());
            (await SetMember(owner, "scorer", "TournamentManager", false)).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.Forbidden, (await Upload(scorer)).StatusCode);
            Assert.Equal(image, await anonymous.GetByteArrayAsync(url));
            var request = new SaveMatchRequest(10, MatchStage.Group, 1, 0, 10, 11, null, null, null, 1, null);
            var match = await (await owner.PostAsJsonAsync("/api/admin/tournaments/10/matches", request))
                .Content.ReadFromJsonAsync<MatchDto>(Phase1ApiFactory.Json);
            (await owner.PostAsync($"/api/live/matches/{match!.Id}/score/home/1", null)).EnsureSuccessStatusCode();
            string message;
            do { message = await Receive(); } while (!message.Contains("\"homeScore\":1"));
            Assert.Contains("liveUpdate", message);
            Assert.DoesNotContain("organization", message, StringComparison.OrdinalIgnoreCase);
            await factory.InDb(async db => {
                (await db.Listings.SingleAsync(l => l.TournamentId == 10)).Publication = PublicationState.Unpublished;
                await db.SaveChangesAsync();
            });
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(url)).StatusCode);
            (await owner.PostAsync($"/api/live/matches/{match.Id}/score/home/1", null)).EnsureSuccessStatusCode();
            await Send(new { type = 1, invocationId = "denied", target = "JoinTournament", arguments = new[] { "phase-one" } });
            do {
                message = await Receive();
                Assert.DoesNotContain("liveUpdate", message);
            } while (!message.Contains("denied"));
            Assert.Contains("error", message);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task ConcurrentOwnersCannotDeactivateTheFinalActiveOwner()
    {
        using var factory = new Phase1ApiFactory();
        using var first = factory.CreateClient();
        await Phase1ApiFactory.Login(first);
        using var second = await Staff(factory, first, "co-owner", "Owner");
        var results = await Task.WhenAll(SetMember(first, "phase1-admin", "Viewer", false),
            SetMember(second, "co-owner", "Viewer", false));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        await factory.InDb(async db => Assert.Equal(1, await db.OrganizationMemberships.CountAsync(m =>
            m.Role == OrganizationRole.Owner && m.IsActive && m.User.IsActive)));
    }
}
