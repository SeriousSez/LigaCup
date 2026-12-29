using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class SpectatorTests
{
    [Fact]
    public async Task PublicTableKeepsOrganizerOrderWhenAllSportingTiebreakersAreEqual()
    {
        using var factory = new Phase1ApiFactory();
        using var guest = factory.CreateClient();
        using var organizer = factory.CreateClient();
        await factory.SeedTournament();
        await Phase1ApiFactory.Login(organizer);
        await factory.InDb(async db =>
        {
            (await db.Teams.FindAsync(10))!.PointsAdjustment = 0;
            db.Teams.Add(new Team { Id = 13, TournamentId = 10, GroupId = 10, Name = "Amber" });
            await db.SaveChangesAsync();
        });

        async Task Compare(int played)
        {
            var admin = (await organizer.GetFromJsonAsync<JsonObject>("/api/admin/tournaments/phase-one"))!;
            var snapshot = (await guest.GetFromJsonAsync<JsonObject>("/api/tournaments/phase-one"))!;
            var rows = snapshot["tables"]![0]!["rows"]!.AsArray();
            Assert.Equal(3, rows.Count);
            Assert.All(rows, row =>
            {
                Assert.Equal(played, (int)row!["played"]!);
                Assert.Equal(0, (int)row["goalDifference"]!);
                Assert.Equal(played == 0 ? 0 : 3, (int)row["points"]!);
            });
            Assert.True(JsonNode.DeepEquals(admin["tables"], snapshot["tables"]));
            Assert.All(snapshot["teams"]!.AsArray(), team => Assert.Empty(team!["players"]!.AsArray()));
        }

        await Compare(0);
        await factory.InDb(async db =>
        {
            foreach (var (home, away) in new[] { (10, 11), (11, 13), (13, 10) })
                db.Matches.Add(new Match { TournamentId = 10, GroupId = 10, Stage = MatchStage.Group,
                    Round = 1, HomeTeamId = home, AwayTeamId = away, Status = MatchStatus.Finished, HomeScore = 1 });
            await db.SaveChangesAsync();
        });
        await Compare(2);
    }

    [Fact]
    public async Task StableLinkRequiresCurrentPublicationAndFollowsTheSameEventThroughRename()
    {
        using var factory = new Phase1ApiFactory();
        using var guest = factory.CreateClient();
        await factory.SeedTournament();
        const string stable = "/api/tournaments/public/10";
        foreach (var id in new[] { "0", "-1", "unknown", "1000" })
            Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/api/tournaments/public/" + id)).StatusCode);
        Assert.Equal("phase-one", (string?)(await guest.GetFromJsonAsync<JsonObject>(stable))!["slug"]);
        await factory.InDb(async db =>
        {
            var cup = (await db.Tournaments.FindAsync(10))!;
            cup.Slug = "winter-cup";
            cup.Status = TournamentStatus.Archived;
            (await db.Listings.SingleAsync(l => l.TournamentId == 10)).PublicTitle = "Winter";
            await db.SaveChangesAsync();
        });
        var link = (await guest.GetFromJsonAsync<JsonObject>(stable))!;
        Assert.Equal(3, link.Count);
        Assert.Equal("Winter", (string?)link["title"]);
        Assert.Equal("winter-cup", (string?)link["slug"]);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/api/tournaments/phase-one")).StatusCode);
        var listing = (await guest.GetFromJsonAsync<JsonObject>("/api/listings/winter-cup"))!;
        Assert.True((bool)listing["resultsOnly"]!);
        Assert.Empty(listing["offerings"]!.AsArray());
        foreach (var state in new[] { PublicationState.Unpublished, PublicationState.Draft, PublicationState.Published })
        {
            await factory.InDb(async db =>
            {
                (await db.Listings.SingleAsync(l => l.TournamentId == 10)).Publication = state;
                if (state == PublicationState.Published) (await db.Organizations.FindAsync(1))!.IsActive = false;
                await db.SaveChangesAsync();
            });
            foreach (var path in new[] { stable, "/api/listings/winter-cup", "/api/tournaments/winter-cup" })
                Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(path)).StatusCode);
        }
    }

    [Fact]
    public async Task SpectatorSnapshotExcludesInternalFieldsEvenInsideBracket()
    {
        using var factory = new Phase1ApiFactory();
        using var guest = factory.CreateClient();
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            var cup = (await db.Tournaments.FindAsync(10))!;
            cup.HideMatchAddresses = true;
            cup.Location = "Private site";
            var match = new Match { TournamentId = 10, HomeTeamId = 10, AwayTeamId = 11, Round = 1,
                Stage = MatchStage.Final, Notes = "Referee desk", Venue = "Private site",
                Status = MatchStatus.Finished, HomePenalties = 3, AwayPenalties = 4 };
            db.Matches.Add(match);
            await db.SaveChangesAsync();
            db.MatchEvents.Add(new MatchEvent { TournamentId = 10, TeamId = 10, MatchId = match.Id, Note = "Internal record" });
            await db.SaveChangesAsync();
        });
        var raw = await guest.GetStringAsync("/api/tournaments/phase-one");
        foreach (var text in new[] { "Private site", "Referee desk", "Internal record", "Home player", "Manager", "rosterCapacity" })
            Assert.DoesNotContain(text, raw);
        Assert.DoesNotContain("Private site", await guest.GetStringAsync("/api/tournaments"));
        var result = JsonNode.Parse(raw)!["bracket"]![0]!["match"]!;
        Assert.Equal(11, (int?)result["winnerTeamId"]);
        Assert.Null(result["pitchNumber"]);
        Assert.Null(result["venue"]);
    }
}
