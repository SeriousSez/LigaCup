using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Domain.Scheduling;
using LigaCup.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class PlayingConditionsTests
{
    private const string Organizer = "/api/admin/organizer/";
    private const string Cups = "/api/admin/tournaments/";
    private static readonly VenuePitch[] Facilities = [
        new("G", "Grass", null, "7v7", true, PlayingEnvironment.Outdoor, PlayingSurface.NaturalGrass),
        new("A", "Turf", null, null, true, PlayingEnvironment.Outdoor, PlayingSurface.ArtificialGrass),
        new("H", "Hall", null, "4v4", true, PlayingEnvironment.Indoor, PlayingSurface.SportsFloor),
        new("T", "Covered", null, "5v5", true, PlayingEnvironment.Indoor, PlayingSurface.ArtificialGrass),
        new("U", "Indoor by name only", null, null, true),
        new("X", "Unavailable", null, null, false, PlayingEnvironment.Indoor, PlayingSurface.SportsFloor)
    ];
    private static VenueDetails Venue(VenuePitch[] pitches) =>
        new(null, "Arena 1", "8000", "Aarhus", "DK", null, null, null, null, "West", null, null, pitches, PlayingEnvironment.Mixed);

    private static async Task<JsonObject> Post(HttpClient client, string path, object input)
    {
        var r = await client.PostAsJsonAsync(path, input, Phase1ApiFactory.Json);
        Assert.True(r.IsSuccessStatusCode, path + " " + await r.Content.ReadAsStringAsync());
        return r.StatusCode == HttpStatusCode.NoContent ? new() : (await r.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static async Task<(int Id, string Read)> PrepareGroup(HttpClient owner, JsonObject state, int index = 0)
    {
        var category = state["offerings"]![index]!;
        var version = (int)state["version"]! + index;
        var eventUrl = Organizer + "events/" + state["preview"]!["id"];
        var prepare = await Post(owner, $"{eventUrl}/categories/{category["id"]}/prepare?version={version}", new { });
        var read = Cups + prepare["slug"];
        var cup = (await owner.GetFromJsonAsync<JsonObject>(read))!;
        var id = (int)cup["tournament"]!["id"]!;
        await Post(owner, Cups + id + "/teams/bulk", new { names = new[] { "One", "Two", "Three", "Four" }, existingTeamIds = Array.Empty<int>() });
        cup = (await owner.GetFromJsonAsync<JsonObject>(read))!;
        var teams = cup["teams"]!.AsArray().Select(t => (int)t!["id"]!).ToArray();
        await Post(owner, Cups + id + "/groups/allocate", new { count = 1, teamIds = teams, revision = (string)cup["tournament"]!["revision"]! });
        return (id, read);
    }

    [Fact]
    public async Task DedicatedTournamentsUseOnlySelectedFacilitiesAndRejectUnknownOrIncompatiblePitches()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var venue = await Post(owner, Organizer + "venues/0", new { details = Venue(Facilities) });

        async Task Check(string name, string environment, string[] pitches, string[] allowed, bool turf = false)
        {
            var state = await Post(owner, Organizer + "events/0", new
            {
                name, pitches, venueVersionId = (int)venue["versionId"]!, wizardStep = 5,
                defaultCurrency = "DKK", tournamentDateUtc = "2027-01-03T08:00:00Z",
                listing = new
                {
                    conditions = new { environment }, contactIds = Array.Empty<int>(),
                    offerings = new[] { new { name = "U9", playingFormat = "3v3", active = true, currency = "DKK",
                        conditions = new { surfaces = turf ? new[] { "ArtificialGrass" } : null, requireSurface = turf } } }
                }
            });
            var (id, read) = await PrepareGroup(owner, state);
            var result = await owner.PostAsJsonAsync(Cups + id + "/fixtures", new { includeGroupStage = true });
            var games = (await owner.GetFromJsonAsync<JsonObject>(read))!["matches"]!.AsArray();
            if (allowed.Length == 0)
            {
                Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
                Assert.Contains("facilities", await result.Content.ReadAsStringAsync());
                Assert.Empty(games);
                return;
            }
            result.EnsureSuccessStatusCode();
            Assert.Equal(6, games.Count);
            Assert.Equal(allowed.Order(), games.Select(m => (string)m!["pitchLabel"]!).Distinct().Order());
        }

        await Check("Two halls", "Indoor", ["H", "T"], ["H", "T"]);
        await Check("Turf only", "Outdoor", ["G", "A"], ["A"], true);
        await Check("No halls selected", "Indoor", ["G", "A"], []);
        await Check("Unknown environment", "Outdoor", ["U"], []);
        await Check("Unknown surface", "Mixed", ["U"], [], true);
        await Check("Unrestricted", "Unspecified", ["U"], ["U"]);
    }

    [Fact]
    public async Task MixedPlanUsesPinnedFacilitiesForAllThreeCategoriesAndProtectsExistingFixtures()
    {
        using var f = new Phase1ApiFactory();
        using var owner = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var venue = await Post(owner, Organizer + "venues/0", new { details = Venue(Facilities) });
        var categories = new[] {
            new { name="U9", playingFormat="4v4", conditions=new { environment=(string?)null, surfaces=(string[]?)null, requireSurface=false } },
            new { name="U11", playingFormat="7v7", conditions=new { environment=(string?)"Outdoor", surfaces=(string[]?)["ArtificialGrass"], requireSurface=true } },
            new { name="U13", playingFormat="5v5", conditions=new { environment=(string?)"Mixed", surfaces=(string[]?)["SportsFloor"], requireSurface=false } }
        };
        var state = await Post(owner, Organizer + "events/0", new
        {
            name = "Facilities Cup",
            wizardStep = 5,
            venueVersionId = (int)venue["versionId"]!,
            pitches = new[] { "G", "A", "H", "T", "U" },
            defaultCurrency = "DKK",
            tournamentDateUtc = "2027-01-03T08:00:00Z",
            listing = new
            {
                publication = "Draft",
                contactIds = Array.Empty<int>(),
                conditions = new { environment = "Indoor", surfaces = new[] { "ArtificialGrass", "SportsFloor" }, requireSurface = true },
                offerings = categories.Select((o, i) => new { o.name, o.playingFormat, o.conditions, sortOrder = i, active = true, currency = "DKK" })
            }
        });
        var id = (int)state["preview"]!["id"]!;
        Assert.Equal("Mixed", (string?)state["preview"]!["environment"]);
        Assert.Null(state["offerings"]![0]!["conditions"]!["environment"]);
        Assert.Equal("Indoor", (string?)state["preview"]!["offerings"]![0]!["conditions"]!["environment"]);
        Assert.True((bool)state["preview"]!["offerings"]![0]!["conditions"]!["requireSurface"]!);
        // A later reusable version removes every hall. The pinned tournament must still work.
        await Post(owner, Organizer + "venues/" + venue["id"], new { version = 1, details = Venue([Facilities[0]]) });
        var games = new List<JsonNode>();
        var generate = new { includeGroupStage = true };
        var outdoor = 0;
        for (var i = 0; i < 3; i++)
        {
            var (cid, read) = await PrepareGroup(owner, state, i);
            if (i == 1) outdoor = cid;
            var url = Cups + cid;
            var pitches = await owner.GetFromJsonAsync<JsonObject>($"{Organizer}competitions/{cid}/pitches");
            Assert.Equal(i switch { 0 => "3,4", 1 => "2", _ => "1,2,3,4,5" }, string.Join(",", pitches!["suitable"]!.AsArray()));
            Assert.Equal(6, (int)(await Post(owner, url + "/fixtures", generate))["generated"]!);
            var cup = (await owner.GetFromJsonAsync<JsonObject>(read))!;
            foreach (var m in cup["matches"]!.AsArray().OfType<JsonNode>())
            {
                var label = (string)m["pitchLabel"]!;
                Assert.Equal(Facilities[(int)m["pitchNumber"]! - 1].Identifier, label);
                if (i == 0) Assert.Contains(label, new[] { "H", "T" });
                if (i == 1) Assert.Equal("A", label);
                foreach (var prior in games.Where(g => Math.Abs(((DateTime)g["kickoffUtc"]! - (DateTime)m["kickoffUtc"]!).TotalMinutes) < 15))
                {
                    Assert.NotEqual(label, (string?)prior["pitchLabel"]);
                    foreach (var side in new[] { "homeTeamId", "awayTeamId" })
                        Assert.DoesNotContain((int)m[side]!, new[] { (int)prior["homeTeamId"]!, (int)prior["awayTeamId"]! });
                }
                games.Add(m);
            }
        }
        Assert.Equal(18, games.Count);
        var game = games[6].DeepClone().AsObject();
        var matchUrl = Cups + outdoor + "/matches";
        game["pitchNumber"] = 1;
        game.Remove("pitchLabel");
        game["kickoffUtc"] = "2027-01-03T14:00:00Z";
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(matchUrl + "/" + game["id"], game)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(matchUrl, game)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(matchUrl + "/bulk", new
        {
            matches = new[] { new { id = (int)game["id"]!, revision = (string)game["revision"]!, changes = game } }
        })).StatusCode);
        game["pitchNumber"] = 2;
        (await owner.PutAsJsonAsync(matchUrl + "/" + game["id"], game)).EnsureSuccessStatusCode();

        var edit = "/api/admin/commercial/" + id;
        var saved = (await owner.GetFromJsonAsync<JsonObject>(edit))!;
        saved["offerings"]![1]!["conditions"]!["surfaces"] = new JsonArray("SportsFloor");
        await Post(owner, edit, saved);
        var blocked = await owner.PostAsJsonAsync(Cups + outdoor + "/fixtures", new { includeGroupStage = true, replaceExisting = true });
        Assert.Equal(HttpStatusCode.BadRequest, blocked.StatusCode);
        Assert.Contains("facilities", await blocked.Content.ReadAsStringAsync());
        await f.InDb(async db =>
        {
            Assert.Equal(18, await db.Matches.CountAsync());
            var unchanged = await db.Matches.SingleAsync(m => m.Id == (int)game["id"]!);
            Assert.Equal("A", unchanged.PitchLabel);
            Assert.Equal(14, unchanged.KickoffUtc!.Value.Hour);
        });
    }

    [Fact]
    public async Task InvalidClassificationsAndInactiveSelectionsAreRejected()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        foreach (var details in new[]{
            Venue([Facilities[0] with { Environment=PlayingEnvironment.Mixed }]),
            Venue([Facilities[0] with { Surface=(PlayingSurface)3 }]),
            Venue([Facilities[0]]) with { Environment=(PlayingEnvironment)99 }
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Organizer + "venues/0", new { details })).StatusCode);
        var v = await Post(owner, Organizer + "venues/0", new { details = Venue(Facilities) });
        foreach (var (label, env, surfaces) in new[] { ("X", 1, new[] { 2 }), ("G", 99, new[] { 2 }), ("G", 2, new[] { 3 }), ("G", 2, Array.Empty<int>()) })
        {
            var result = await owner.PostAsJsonAsync(Organizer + "events/0", new
            {
                name = "Invalid",
                wizardStep = 1,
                defaultCurrency = "DKK",
                venueVersionId = (int)v["versionId"]!,
                pitches = new[] { label },
                listing = new { offerings = Array.Empty<object>(), contactIds = Array.Empty<int>(), conditions = new { environment = env, surfaces, requireSurface = true } }
            });
            Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        }
        await factory.InDb(async db => Assert.Empty(await db.Tournaments.ToArrayAsync()));
    }

    [Fact]
    public async Task PlayingConditionsUpgradeOfIsolatedR2ASqliteCopy()
    {
        using var original = new SqliteConnection("Data Source=:memory:");
        using var copy = new SqliteConnection("Data Source=:memory:");
        await original.OpenAsync();
        await copy.OpenAsync();
        await using var old = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite(original).Options);
        await SeedPreviousVersion(old);
        original.BackupDatabase(copy);
        await using var upgraded = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite(copy).Options);
        await VerifyUpgrade(upgraded);
        Assert.Equal("20261215121822_FlexibleParticipation", (await old.Database.GetAppliedMigrationsAsync()).Last());
    }

    private const string LegacyVenue = """{"Street":"Sportsvej 1","Pitches":[{"Identifier":"B","Name":"Hall","Active":true}]}""";

    internal static async Task SeedPreviousVersion(LigaCupContext db)
    {
        await db.Database.MigrateAsync();
        var cup = new Tournament
        {
            Id = 41,
            OrganizationId = 1,
            Name = "Indoor Cup",
            Slug = "indoor-cup",
            Format = TournamentFormat.GroupsOnly,
            TournamentDateUtc = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc)
        };
        db.Tournaments.Add(cup);
        var category = new ParticipationOffering { Id = 57, Name = "U9", PlayingFormat = "5v5", CompetitionId = 41, Currency = "DKK" };
        db.Listings.Add(new CommercialListing
        {
            Tournament = cup,
            WizardStep = 5,
            Publication = PublicationState.Published,
            SelectedPitches = """["B"]""",
            Offerings = [category],
            VenueVersion = new VenueVersion
            {
                Id = 39,
                Version = 1,
                Venue = new OrganizationVenue { Version = 1, OrganizationId = 1 },
                Content = LegacyVenue
            }
        });
        db.Groups.Add(new TournamentGroup { Id = 52, TournamentId = 41, Name = "A" });
        db.Teams.AddRange(new Team { Id = 61, TournamentId = 41, Name = "Home", GroupId = 52 },
            new Team { Id = 62, TournamentId = 41, Name = "Away", GroupId = 52 });
        await db.SaveChangesAsync();
        db.Matches.Add(new Match
        {
            Id = 77,
            TournamentId = 41,
            GroupId = 52,
            HomeTeamId = 61,
            AwayTeamId = 62,
            HomeScore = 3,
            AwayScore = 1,
            Status = MatchStatus.Finished,
            KickoffUtc = cup.TournamentDateUtc,
            PitchNumber = 1,
            PitchLabel = "B"
        });
        db.Registrations.Add(new TeamRegistration
        {
            OrganizationId = 1,
            TournamentId = 41,
            Reference = "R2AHISTORY",
            OperationHash = new string('A', 64),
            RequestHash = new string('B', 64),
            Club = "IF",
            Country = "DK",
            ContactName = "Coach",
            Email = "test@example.test",
            Phone = "12345678",
            EventSnapshot = "{}",
            CreatedUtc = DateTime.UtcNow,
            ModifiedUtc = DateTime.UtcNow,
            Source = RegistrationSource.Manual,
            Entries = [new RegisteredTeam { Name="Home", Category="U9", OfferingId=57,
                SportingTeamId=61, PricingModel=PricingModel.PerPlayer, PlayerCount=8, UnitPriceMinor=5000, FeeMinor=40000, Currency="DKK" }]
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.GetService<IMigrator>().MigrateAsync(db.Database.IsSqlite()
            ? "20261215121822_FlexibleParticipation" : "20261215121836_FlexibleParticipation");
    }

    internal static async Task VerifyUpgrade(LigaCupContext db)
    {
        Assert.EndsWith("_FlexibleParticipation", (await db.Database.GetAppliedMigrationsAsync()).Last());
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var listing = await db.Listings.Include(l => l.VenueVersion).Include(l => l.Offerings).SingleAsync();
        Assert.Equal((41, "indoor-cup", 1), await db.PublishedTournaments.Select(t => new ValueTuple<int, string, int>(t.Id, t.Slug, t.OrganizationId)).SingleAsync());
        Assert.Equal(39, listing.VenueVersionId);
        Assert.Equal(LegacyVenue, listing.VenueVersion!.Content);
        Assert.Equal(PlayingEnvironment.Unspecified, listing.Environment);
        var pitch = Assert.Single(listing.VenueVersion.Read().Pitches);
        Assert.Equal(PlayingEnvironment.Unspecified, pitch.Environment);
        Assert.Equal(PlayingSurface.Unspecified, pitch.Surface);
        var category = Assert.Single(listing.Offerings);
        Assert.Null(category.Environment);
        Assert.Null(category.Surfaces);
        Assert.Equal([1], new TournamentPitches(listing, 41).Suitable);
        var registration = await db.Registrations.Include(r => r.Entries).SingleAsync();
        Assert.Equal(("R2AHISTORY", RegistrationSource.Manual), (registration.Reference, registration.Source));
        var entry = Assert.Single(registration.Entries);
        Assert.Equal((57, 61, 8, 5000, 40000, "DKK"), (entry.OfferingId, entry.SportingTeamId, entry.PlayerCount, entry.UnitPriceMinor, entry.FeeMinor, entry.Currency));
        var match = await db.Matches.SingleAsync();
        Assert.Equal((77, 52, 61, 62, 3, 1, "B", MatchStatus.Finished),
            (match.Id, match.GroupId, match.HomeTeamId, match.AwayTeamId, match.HomeScore, match.AwayScore, match.PitchLabel, match.Status));
        Assert.Equal(2, await db.Teams.CountAsync(t => t.GroupId == 52));
        Assert.Equal(0, await new TournamentService(db).GenerateFixturesAsync(41, new(true, false, false, null, null)));
    }

    [Fact]
    public void EligiblePitchesKeepTheirNumbersAndRespectParallelStartsAndBreaks()
    {
        var start = new DateTime(2027, 2, 1, 9, 0, 0, DateTimeKind.Utc);
        var cup = new Tournament
        {
            Id = 5,
            TournamentDateUtc = start,
            MatchesPerTimeSlot = 1,
            PeriodCount = 2,
            PeriodDurationMinutes = 10,
            BreakDurationMinutes = 3,
            MatchIntervalMinutes = 5
        };
        var existing = new Match { TournamentId = 5, PitchLabel = "A", PitchNumber = 2, KickoffUtc = start };
        var sibling = new Match { TournamentId = 6, PitchLabel = "A", PitchNumber = 2, KickoffUtc = start.AddMinutes(28) };
        var games = new[] { new Match { TournamentId = 5 }, new Match { TournamentId = 5 } };
        FixtureSchedule.Assign(cup, games, ["G", "A", "H", "T"], [(existing, 28), (sibling, 28)], [2, 4]);
        Assert.Equal((start.AddMinutes(28), 4, "T"), (games[0].KickoffUtc, games[0].PitchNumber, games[0].PitchLabel));
        Assert.Equal((start.AddMinutes(56), 2, "A"), (games[1].KickoffUtc, games[1].PitchNumber, games[1].PitchLabel));
    }

    [Fact]
    public void PublicSummaryUsesOnlyWhatTheCategoriesSupport()
    {
        Assert.Equal(PlayingEnvironment.Mixed, PlayingConditions.Summary([PlayingEnvironment.Indoor, PlayingEnvironment.Outdoor]));
        Assert.Equal(PlayingEnvironment.Unspecified, PlayingConditions.Summary([PlayingEnvironment.Indoor, PlayingEnvironment.Unspecified]));
        Assert.Equal(PlayingEnvironment.Outdoor, PlayingConditions.Summary([PlayingEnvironment.Outdoor, PlayingEnvironment.Outdoor]));
    }

    [Fact]
    public void UnknownFacilitiesDoNotProveRequirementsAndExplicitNoneOverridesInheritance()
    {
        var listing = new CommercialListing
        {
            Environment = PlayingEnvironment.Indoor,
            RequireSurface = true,
            Surfaces = PlayingSurface.ArtificialGrass,
            SelectedPitches = """["U"]""",
            VenueVersion = new VenueVersion { Content = System.Text.Json.JsonSerializer.Serialize(Venue(Facilities)) }
        };
        var o = new ParticipationOffering { CompetitionId = 3 };
        listing.Offerings.Add(o);
        Assert.Empty(new TournamentPitches(listing, 3).Suitable);
        o.Environment = PlayingEnvironment.Unspecified;
        Assert.Empty(new TournamentPitches(listing, 3).Suitable);
        o.Surfaces = PlayingSurface.Unspecified;
        Assert.Equal([1], new TournamentPitches(listing, 3).Suitable);
        o.Environment = PlayingEnvironment.Indoor;
        Assert.Empty(new TournamentPitches(listing, 3).Suitable);
        listing.SelectedPitches = """["G"]""";
        Assert.Empty(new TournamentPitches(listing, 3).Suitable);
        listing.SelectedPitches = """["X"]""";
        Assert.Empty(new TournamentPitches(listing, 3).Suitable);
    }
}
