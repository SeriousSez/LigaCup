using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class ContactVisibilityTests
{
    [Fact]
    public async Task IndependentChannelsAndTournamentOverridesRespectOrganizationAndPublication()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        using var guest = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await factory.SeedTournament();
        const string editor = "/api/admin/commercial/10";
        const string organization = "/api/admin/organization/contacts";
        const string options = "/api/admin/organizer/contact-options";
        var foreignId = 0;
        await factory.InDb(async db =>
        {
            var other = new Organization { Name = "Visitors", Slug = "visitors" };
            db.Add(other);
            await db.SaveChangesAsync();
            var foreign = new OrganizationContact { OrganizationId = other.Id, Email = "foreign@example.test",
                IsPublic = true, Verified = true, TournamentEligible = true, TournamentDefault = true };
            db.Add(foreign);
            await db.SaveChangesAsync();
            foreignId = foreign.Id;
        });
        async Task<JsonObject> Contact(string name, bool website, bool eligible, bool inherited, bool active = true, bool verified = true)
        {
            var result = await owner.PostAsJsonAsync(organization, new { email = name + "@example.test", purpose = "Operational",
                active, verified, isPublic = website, primaryPublic = website, tournamentEligible = eligible, tournamentDefault = inherited });
            result.EnsureSuccessStatusCode();
            return (await result.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        var info = await Contact("info", true, true, true);
        var desk = await Contact("desk", false, true, true);
        var reserve = await Contact("reserve", false, true, false);
        var internalOnly = await Contact("internal", false, false, false);
        await Contact("inactive", false, true, true, active: false);
        await Contact("pending", false, true, true, verified: false);

        static string[] Addresses(JsonNode array) => array.AsArray()
            .Select(c => c!["email"]!.GetValue<string>()).Order().ToArray();
        Assert.Equal(["info@example.test"], Addresses((await guest.GetFromJsonAsync<JsonArray>("/api/contact"))!));
        Assert.Equal(["desk@example.test","info@example.test","reserve@example.test"],
            Addresses((await owner.GetFromJsonAsync<JsonArray>(options))!));
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(options)).StatusCode);

        var state = (await owner.GetFromJsonAsync<JsonObject>(editor))!;
        var slug = state["preview"]!["slug"]!.GetValue<string>();
        var detail = "/api/listings/" + slug;
        async Task<JsonObject> Save()
        {
            var response = await owner.PostAsJsonAsync(editor, state);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
        }
        state["resultsOnly"] = true;
        state["publication"] = "Draft";
        state = await Save();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(detail)).StatusCode);
        Assert.Equal(["desk@example.test","info@example.test"], Addresses(state["preview"]!["contacts"]!));
        Assert.Empty(state["contactIds"]!.AsArray());
        var invalid = await owner.PostAsJsonAsync(organization, new { email = "invalid@example.test", purpose = "General",
            active = true, verified = true, tournamentDefault = true, tournamentEligible = false });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        foreach (var forbidden in new[] { foreignId, internalOnly["id"]!.GetValue<int>() })
        {
            state["contactIds"] = new JsonArray(forbidden);
            Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(editor, state)).StatusCode);
        }
        var foreignEdit = desk.DeepClone();
        foreignEdit["id"] = foreignId;
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(organization, foreignEdit)).StatusCode);
        state["contactIds"] = new JsonArray(desk["id"]!.GetValue<int>());
        state["publication"] = "Published";
        state = await Save();
        async Task<string[]> PublicContacts() => Addresses((await guest.GetFromJsonAsync<JsonObject>(detail))!["contacts"]!);
        Assert.Equal(["desk@example.test"], await PublicContacts());
        foreach (var path in new[] { "/api/listings", "/api/contact", "/api/tournaments", "/api/tournaments/" + slug })
            Assert.DoesNotContain("desk@example.test", await guest.GetStringAsync(path));
        desk["tournamentEligible"] = false;
        desk["tournamentDefault"] = false;
        (await owner.PostAsJsonAsync(organization, desk)).EnsureSuccessStatusCode();
        Assert.Empty(await PublicContacts()); // An ineligible override must never fall back to another address.
        state["contactIds"] = new JsonArray();
        state = await Save();
        Assert.Equal(["info@example.test"], await PublicContacts());
        reserve["tournamentDefault"] = true;
        (await owner.PostAsJsonAsync(organization, reserve)).EnsureSuccessStatusCode();
        Assert.Equal(["info@example.test","reserve@example.test"], await PublicContacts());
        state["publication"] = "Unpublished";
        await Save();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(detail)).StatusCode);
    }

    [Fact]
    public async Task UpgradePreservesSqliteContactVisibilityAndAssignments()
    {
        await using var db = new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>().UseSqlite("Data Source=:memory:").Options);
        await AuditUpgrade(db, "20261212204051_TournamentVenueMap");
    }

    [LocalMigrationFact]
    public async Task UpgradePreservesMySqlContactVisibilityAndAssignments()
    {
        using var local = new LocalMySqlDatabase();
        await using var db = new MySqlLigaCupContext(new DbContextOptionsBuilder<MySqlLigaCupContext>().UseMySQL(local.ConnectionString).Options);
        await AuditUpgrade(db, "20261212204102_TournamentVenueMap");
    }

    private static async Task AuditUpgrade(LigaCupContext db, string prior)
    {
        await db.Database.OpenConnectionAsync();
        await db.GetService<IMigrator>().MigrateAsync(prior);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO Contacts (Id,OrganizationId,Email,Purpose,Active,Verified,IsPublic,PrimaryPublic) VALUES
            (11,1,'info@example.test',0,1,1,1,1), (12,1,'desk@example.test',1,1,1,1,1),
            (13,1,'pending@example.test',0,1,0,1,0), (14,1,'private@example.test',0,1,1,0,0),
            (15,1,'internal@example.test',4,0,0,0,0)
            """);
        var tournament = new Tournament { OrganizationId = 1, Name = "Contacts", Slug = "contacts-test" };
        db.Add(tournament);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Listings (Id,TournamentId,Publication,ResultsOnly,Version,DefaultFeeMinor,WizardStep,ShowVenueMap)
            VALUES (17,{tournament.Id},0,0,1,0,1,0)
            """);
        await db.Database.ExecuteSqlRawAsync("INSERT INTO ListingContact (ListingId,ContactId) VALUES (17,12)");
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync();
        var rows = await db.Contacts.OrderBy(c => c.Id).ToArrayAsync();
        Assert.Equal([11,12,13,14,15], rows.Select(c => c.Id).ToArray());
        Assert.Equal([11,13], rows.Where(c => c.IsPublic).Select(c => c.Id).ToArray());
        Assert.Equal([11], rows.Where(c => c.PrimaryPublic).Select(c => c.Id).ToArray());
        Assert.Equal([11,12,13], rows.Where(c => c.TournamentEligible && c.TournamentDefault).Select(c => c.Id).ToArray());
        Assert.Equal([11,12,14], rows.Where(c => c.Verified).Select(c => c.Id).ToArray());
        Assert.Equal(ContactPurpose.Tournament, rows[1].Purpose);
        Assert.Equal(ContactPurpose.Operational, rows[4].Purpose);
        Assert.False(rows[4].Active);
        Assert.Equal(12, (await db.Set<ListingContact>().SingleAsync()).ContactId);
    }
}
