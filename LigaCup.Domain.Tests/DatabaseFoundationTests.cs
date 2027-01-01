using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LigaCup.ApplicationService.Contracts;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

// These HTTP scenarios run unchanged in the SQLite and MySQL test commands.
[Trait("Category", "DatabaseIntegration")]
public class DatabaseFoundationTests
{
    private static readonly SaveMatchRequest Fixture = new(10, MatchStage.Group, 1, 0, 10, 11,
        null, null, null, 1, "København");

    private static async Task<MatchDto> CreateMatch(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/admin/tournaments/10/matches", Fixture);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<MatchDto>(Phase1ApiFactory.Json))!;
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, object? body, string key)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null) request.Content = JsonContent.Create(body);
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task SimultaneousGoalsAndDuplicateDeletesApplyExactlyOnce()
    {
        using var factory = new Phase1ApiFactory();
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        await factory.SeedTournament();
        var match = await CreateMatch(client);
        var path = $"/api/live/matches/{match.Id}/events";
        var goal = new SaveMatchEventRequest(10, 10, MatchEventType.Goal, 4, null);
        var requests = new[] { "one", "two", "three", "shared", "shared", "shared" };
        var responses = await Task.WhenAll(requests.Select(key => Send(client, HttpMethod.Post, path, goal, key)));
        Assert.All(responses, response => response.EnsureSuccessStatusCode());
        var shared = await Task.WhenAll(responses.Skip(3).Select(r => r.Content.ReadAsStringAsync()));
        Assert.Single(shared.Distinct());
        var eventId = 0;
        await factory.InDb(async db =>
        {
            Assert.Equal(4, await db.MatchEvents.CountAsync());
            Assert.Equal(4, (await db.Matches.SingleAsync()).HomeScore);
            eventId = await db.MatchEvents.Select(e => e.Id).MinAsync();
        });
        var deletes = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            Send(client, HttpMethod.Delete, $"{path}/{eventId}", null, "delete-goal")));
        Assert.All(deletes, r => r.EnsureSuccessStatusCode());
        await factory.InDb(async db =>
        {
            Assert.Equal(3, (await db.Matches.SingleAsync()).HomeScore);
            Assert.Equal(3, await db.MatchEvents.CountAsync());
            Assert.Equal(5, await db.CommandReceipts.CountAsync());
        });
    }

    [Fact]
    public async Task NotificationsSeeCommittedReceiptsAndRolledBackBulkPublishesNothing()
    {
        var seen = new ConcurrentQueue<(int Match, bool Committed)>();
        Phase1ApiFactory? observer = null;
        using var factory = new Phase1ApiFactory
        {
            ObserveNotification = update => observer!.InDb(async db =>
                seen.Enqueue((update.Match.Id, await db.CommandReceipts.AnyAsync(r => r.Id.EndsWith(":created")))))
        };
        observer = factory;
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        await factory.SeedTournament();
        const string path = "/api/admin/tournaments/10/matches";
        var response = await Send(client, HttpMethod.Post, path, Fixture, "created");
        response.EnsureSuccessStatusCode();
        var first = (await response.Content.ReadFromJsonAsync<MatchDto>(Phase1ApiFactory.Json))!;
        Assert.Equal((first.Id, true), Assert.Single(seen));
        (await Send(client, HttpMethod.Post, path, Fixture, "created")).EnsureSuccessStatusCode();
        Assert.Single(seen);
        var second = await CreateMatch(client);
        seen.Clear();
        var invalid = new BulkMatchRequest([new(first.Id, first.Revision, Fixture with { PitchNumber = 7 }),
            new(second.Id, second.Revision, Fixture with { PitchNumber = -1 })]);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(client, HttpMethod.Put, path + "/bulk", invalid, "invalid")).StatusCode);
        Assert.Empty(seen);
        await factory.InDb(async db =>
        {
            Assert.All(await db.Matches.ToListAsync(), m => Assert.Equal(1, m.PitchNumber));
            Assert.Single(await db.CommandReceipts.ToListAsync());
        });
    }

    [Fact]
    public async Task RacingSchedulesAndSettingsEachAcceptOneBaseline()
    {
        using var factory = new Phase1ApiFactory();
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        await factory.SeedTournament();
        var match = await CreateMatch(client);
        const string path = "/api/admin/tournaments/10";
        var detail = (await client.GetFromJsonAsync<TournamentDetailDto>("/api/tournaments/phase-one", Phase1ApiFactory.Json))!;
        var settings = JsonSerializer.Deserialize<SaveTournamentRequest>(JsonSerializer.Serialize(detail.Tournament, Phase1ApiFactory.Json), Phase1ApiFactory.Json)!;
        var edits = await Task.WhenAll(new[] { "A", "B" }.Select(name => client.PutAsJsonAsync(path, settings with { Name = name, Revision = detail.Tournament.Revision })));
        Assert.Single(edits, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(edits, r => r.StatusCode == HttpStatusCode.Conflict);
        var schedules = await Task.WhenAll(new[] { 2, 3 }.Select(pitch => client.PutAsJsonAsync(
            $"{path}/matches/{match.Id}", Fixture with { PitchNumber = pitch, Revision = match.Revision })));
        Assert.Single(schedules, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(schedules, r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task MigrationsPreserveUnicodeKeysAndEnforceReferentialActions()
    {
        using var factory = new Phase1ApiFactory();
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            Assert.Equal(LocalMySqlDatabase.Enabled, db is MySqlLigaCupContext);
            var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            if (LocalMySqlDatabase.Enabled)
            {
                Assert.Equal(new[] { "20261211222458_InitialMySql", "20261212025453_OrganizationFoundation", "20261212064836_CommercialFoundation", "20261212184734_OrganizerPlanning", "20261212204102_TournamentVenueMap", "20261213003352_IndependentTournamentContacts", "20261213021155_PublicTeamRegistration", "20261213031016_CategoryAllocation", "20261213034310_OrganizerRegistrationManagement", "20261215121836_FlexibleParticipation", "20261215133607_PlayingConditions", "20261217010747_ParticipantAccounts", "20261217052333_TeamDiscovery", "20261223152020_SharedPayments", "20261227153946_UnifiedCheckout", "20261228074949_TransactionalMail", "20261228124200_ClubEnquiries", "20261229093616_MatchDuties", "20261231184403_AccountManagement", "20270101000011_PersonalAppearance" }, history);
                var collations = await db.Database.SqlQueryRaw<string>(
                    "SELECT DISTINCT COLLATION_NAME AS Value FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'Teams' AND DATA_TYPE = 'varchar'").ToListAsync();
                Assert.Equal("utf8mb4_0900_bin", Assert.Single(collations));
            }
            else Assert.Contains("20261113000000_CommandReceipts", history);
            Assert.False(db.Database.HasPendingModelChanges());
            db.Teams.AddRange(new Team { Name = "Århus Malmö Köln ⚽🏆", TournamentId = 10, GroupId = 10 },
                new Team { Name = "århus Malmö Köln ⚽🏆", TournamentId = 10 });
            await db.SaveChangesAsync();
        });
        await factory.InDb(async db =>
        {
            var team = await db.Teams.SingleAsync(t => t.Name == "Århus Malmö Köln ⚽🏆");
            Assert.Equal("Århus Malmö Köln ⚽🏆", team.Name);
            Assert.True(team.Id > 0);
            Assert.Null(team.Manager);
            db.Teams.Add(new Team { TournamentId = 10, Name = team.Name });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
        await factory.InDb(async db =>
        {
            db.Players.Add(new Player { Name = "Invalid", TeamId = -1 });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        var match = await CreateMatch(client);
        if (LocalMySqlDatabase.Enabled)
        {
            var duplicate = await client.PostAsJsonAsync("/api/admin/tournaments/10/teams", new SaveTeamRequest("Home", null, null, null, null, 10, 0));
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.DoesNotContain("MySqlException", await duplicate.Content.ReadAsStringAsync());
        }
        await factory.InDb(async db =>
        {
            db.Teams.Remove((await db.Teams.FindAsync(10))!);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
        await factory.InDb(async db =>
        {
            db.MatchEvents.Add(new MatchEvent { TournamentId = 10, MatchId = match.Id, TeamId = 10, PlayerId = 10 });
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            db.Players.Remove((await db.Players.FindAsync(10))!);
            db.Groups.Remove((await db.Groups.FindAsync(10))!);
            await db.SaveChangesAsync();
            Assert.Null((await db.MatchEvents.AsNoTracking().SingleAsync()).PlayerId);
            Assert.Null((await db.Matches.AsNoTracking().SingleAsync()).GroupId);
            Assert.Null((await db.Teams.AsNoTracking().SingleAsync(t => t.Id == 10)).GroupId);
            db.Matches.Remove((await db.Matches.FindAsync(match.Id))!);
            await db.SaveChangesAsync();
            Assert.Empty(await db.MatchEvents.ToListAsync());
        });
    }

    [Fact]
    public async Task NewTournamentRevisionRoleBoundariesAndExpiredSessionsSurviveReload()
    {
        using var factory = new Phase1ApiFactory();
        using var admin = factory.CreateClient();
        await Phase1ApiFactory.Login(admin);
        await factory.SeedTournament();
        var template = (await admin.GetFromJsonAsync<TournamentDetailDto>("/api/tournaments/phase-one", Phase1ApiFactory.Json))!;
        var create = JsonSerializer.Deserialize<SaveTournamentRequest>(JsonSerializer.Serialize(template.Tournament, Phase1ApiFactory.Json), Phase1ApiFactory.Json)!;
        var response = await admin.PostAsJsonAsync("/api/admin/tournaments", create with { Name = "Øresund", Slug = "oresund" });
        response.EnsureSuccessStatusCode();
        var stored = (await admin.GetFromJsonAsync<TournamentDetailDto>("/api/admin/tournaments/oresund", Phase1ApiFactory.Json))!;
        Assert.Equal("Øresund", stored.Tournament.Name);
        Assert.True(stored.Tournament.Id > 0);
        foreach (var role in new[] { UserRole.Viewer, UserRole.Editor })
        {
            var name = role.ToString();
            var password = Guid.NewGuid().ToString("N");
            (await admin.PostAsJsonAsync("/api/admin/users", new CreateUserRequest(name, null, password, role))).EnsureSuccessStatusCode();
            (await admin.PutAsJsonAsync("/api/admin/organization/members", new { username = name,
                role = role == UserRole.Editor ? "TournamentManager" : "Viewer", isActive = true })).EnsureSuccessStatusCode();
            using var client = factory.CreateClient();
            var auth = await Phase1ApiFactory.Login(client, name, password);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
            var group = await client.PostAsJsonAsync($"/api/admin/tournaments/{stored.Tournament.Id}/groups", new SaveGroupRequest(name, 1));
            Assert.Equal(role == UserRole.Editor ? HttpStatusCode.OK : HttpStatusCode.Forbidden, group.StatusCode);
            await factory.InDb(async db =>
            {
                var token = await db.RefreshTokens.SingleAsync(t => t.User!.Username.ToLower() == name.ToLower());
                Assert.Equal(DateTimeKind.Utc, token.ExpiresUtc.Kind);
                token.ExpiresUtc = DateTime.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            });
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken))).StatusCode);
        }
    }
    [Theory]
    [InlineData("2026-03-29T01:59:59.123456+01:00", "2026-03-29T03:00:00.123456+02:00")]
    [InlineData("2026-10-25T02:30:00.123456+02:00", "2026-10-25T02:30:00.123456+01:00")]
    public async Task TournamentAndKickoffRetainDistinctUtcInstantsAcrossDanishClockChanges(string first, string second)
    {
        using var factory = new Phase1ApiFactory();
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        await factory.SeedTournament();
        var date = DateTimeOffset.Parse(first).UtcDateTime;
        var kickoff = DateTimeOffset.Parse(second).UtcDateTime;
        var draft = (await client.GetFromJsonAsync<TournamentDetailDto>("/api/tournaments/phase-one", Phase1ApiFactory.Json))!;
        var settings = JsonSerializer.SerializeToNode(draft.Tournament, Phase1ApiFactory.Json)!.AsObject();
        settings["tournamentDateUtc"] = first;
        (await client.PutAsJsonAsync("/api/admin/tournaments/10", settings)).EnsureSuccessStatusCode();
        var schedule = JsonSerializer.SerializeToNode(Fixture, Phase1ApiFactory.Json)!.AsObject();
        schedule["kickoffUtc"] = second;
        var saved = await client.PostAsJsonAsync("/api/admin/tournaments/10/matches", schedule);
        saved.EnsureSuccessStatusCode();
        var raw = await client.GetStringAsync("/api/tournaments/phase-one");
        var detail = JsonSerializer.Deserialize<TournamentDetailDto>(raw, Phase1ApiFactory.Json)!;
        Assert.Contains(date.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"), raw);
        Assert.Contains(kickoff.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"), raw);
        Assert.Equal(date, detail.Tournament.TournamentDateUtc);
        Assert.Equal(kickoff, Assert.Single(detail.Matches).KickoffUtc);
        Assert.Equal(DateTimeKind.Utc, detail.Matches[0].KickoffUtc!.Value.Kind);
    }

    [Fact]
    public async Task GroupAndKnockoutFixturesPersistWithClockAndStandings()
    {
        using var factory = new Phase1ApiFactory();
        using var client = factory.CreateClient();
        await Phase1ApiFactory.Login(client);
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            var cup = (await db.Tournaments.FindAsync(10))!;
            cup.Format = TournamentFormat.GroupsThenKnockout;
            cup.AllowTimeouts = true;
            db.Teams.Add(new Team { TournamentId = 10, GroupId = 11, Name = "B2" });
            await db.SaveChangesAsync();
        });
        (await client.PostAsJsonAsync("/api/admin/tournaments/10/fixtures", new GenerateFixturesRequest(true, true, true, null, null))).EnsureSuccessStatusCode();
        Task<TournamentDetailDto?> Detail() => client.GetFromJsonAsync<TournamentDetailDto>("/api/tournaments/phase-one", Phase1ApiFactory.Json);
        var detail = (await Detail())!;
        Assert.Equal(2, detail.Matches.Count(m => m.Stage == MatchStage.Group));
        Assert.Equal(2, detail.Bracket.Count(b => b.Stage == MatchStage.SemiFinal));
        Assert.Single(detail.Bracket, b => b.Stage == MatchStage.Final);
        var match = detail.Matches.First(m => m.Stage == MatchStage.Group && m.GroupId == 11);
        var live = $"/api/live/matches/{match.Id}";
        foreach (var status in new[] { MatchStatus.Live, MatchStatus.Paused, MatchStatus.Live })
        {
            (await client.PutAsJsonAsync(live + "/status", new UpdateMatchStatusRequest(status))).EnsureSuccessStatusCode();
            var clock = (await Detail())!.Matches.Single(m => m.Id == match.Id).Clock;
            Assert.Equal(status == MatchStatus.Live, clock.IsRunning);
            if (clock.IsRunning) Assert.Equal(DateTimeKind.Utc, clock.ClockStartedUtc!.Value.Kind);
        }
        (await client.PutAsJsonAsync(live + "/stoppage", new UpdateStoppageRequest(3))).EnsureSuccessStatusCode();
        Assert.Equal(3, (await Detail())!.Matches.Single(m => m.Id == match.Id).Clock.StoppageMinutes);
        (await client.PostAsync(live + "/score/home/1", null)).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(live + "/status", new UpdateMatchStatusRequest(MatchStatus.Finished))).EnsureSuccessStatusCode();
        var table = (await Detail())!.Tables.Single(t => t.GroupId == 11);
        var winner = table.Rows.Single(r => r.TeamId == match.HomeTeamId);
        Assert.Equal(1, winner.Won);
        Assert.Equal(3, winner.Points);
        (await client.DeleteAsync("/api/admin/tournaments/10")).EnsureSuccessStatusCode();
        await factory.InDb(async db =>
        {
            Assert.Empty(await db.Matches.ToListAsync());
            Assert.False(await db.Teams.AnyAsync(t => t.TournamentId == 10));
            Assert.True(await db.Teams.AnyAsync(t => t.TournamentId == 20));
        });
    }
}
