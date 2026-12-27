using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.Domain.Tests;

[Trait("Category", "DatabaseIntegration")]
public class CommercialTests
{
    [Fact]
    public async Task DiscoveryPreviewPublicationContactsAndIsolationFollowCurrentConfiguration()
    {
        using var factory = new Phase1ApiFactory();
        using var owner = factory.CreateClient();
        using var guest = factory.CreateClient();
        await Phase1ApiFactory.Login(owner);
        await factory.SeedTournament();
        await factory.InDb(async db =>
        {
            var other = new Organization { Name = "Other", Slug = "other" };
            db.Add(other);
            db.Tournaments.Add(new Tournament { Id = 101, OrganizationId = 1, Slug = "local-event", Name = "Event", TournamentDateUtc = DateTime.UtcNow.AddDays(10) });
            await db.SaveChangesAsync();
            db.Tournaments.Add(new Tournament { Id = 201, OrganizationId = other.Id, Slug = "foreign", Name = "Foreign" });
            await db.SaveChangesAsync();
        });
        const string editor = "/api/admin/commercial/101";
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(editor)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync("/api/tournaments/local-event")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/admin/commercial/201")).StatusCode);
        var draft = (await owner.GetFromJsonAsync<JsonObject>(editor))!;
        Assert.Equal("Draft", (string?)draft["publication"]);
        Assert.Contains("offerings", draft["required"]!.ToString());
        async Task<int> Contact(string email, bool visible, bool verified)
        {
            var r = await owner.PostAsJsonAsync("/api/admin/organization/contacts", new { id = 0, email, purpose = "General", active = true, isPublic = visible, verified, tournamentEligible = visible, tournamentDefault = visible });
            r.EnsureSuccessStatusCode();
            return (int)(await r.Content.ReadFromJsonAsync<JsonObject>())!["id"]!;
        }
        await Contact("private@example.test", false, true);
        await Contact("pending@example.test", true, false);
        await Contact("general@example.test", true, true);
        int selected = await Contact("event@example.test", true, true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/admin/organization/contacts", new { id = 0, email = "bad@example.test", purpose = "General" })).StatusCode);
        draft["publication"] = "Published";
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(editor, draft)).StatusCode);
        JsonObject Offer(string name, int competition, int fee, int capacity) => new()
        {
            ["id"] = 0,
            ["name"] = name,
            ["competitionId"] = competition,
            ["feeMinor"] = fee,
            ["capacity"] = capacity,
            ["currency"] = "DKK",
            ["active"] = true
        };
        draft["venue"] = "Review pitch";
        draft["contactIds"] = new JsonArray(selected);
        draft["offerings"] = new JsonArray(Offer("Five", 101, 12500, 12), Offer("Eight", 201, 18000, 0));
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(editor, draft)).StatusCode);
        draft["offerings"]![1]!["competitionId"] = 10;
        draft["opensUtc"] = "2027-01-02T00:00:00Z"; draft["closesUtc"] = "2027-01-01T00:00:00Z";
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(editor, draft)).StatusCode);
        draft["opensUtc"] = null; draft["closesUtc"] = null;
        draft["offerings"]![1]!["capacity"] = -1;
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(editor, draft)).StatusCode);
        draft["offerings"]![1]!["capacity"] = 0;
        var inactive = Offer("Inactive", 10, 0, 9);
        inactive["active"] = false;
        draft["offerings"]!.AsArray().Add(inactive);
        using var publish = await owner.PostAsJsonAsync(editor, draft);
        publish.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(editor, draft)).StatusCode);
        var view = (await guest.GetFromJsonAsync<JsonObject>("/api/listings/local-event"))!;
        Assert.Equal(2, view["offerings"]!.AsArray().Count);
        Assert.Equal(12500, (int?)view["offerings"]![0]!["feeMinor"]);
        Assert.Equal(12, (int?)view["offerings"]![0]!["capacity"]);
        Assert.Equal("Open", (string?)view["offerings"]![0]!["availability"]);
        Assert.Equal(18000, (int?)view["offerings"]![1]!["feeMinor"]);
        Assert.Equal("Unavailable", (string?)view["offerings"]![1]!["availability"]);
        Assert.Equal("event@example.test", (string?)Assert.Single(view["contacts"]!.AsArray())!["email"]);
        foreach (var path in new[] { "/api/contact", "/api/listings", "/api/listings/local-event", "/api/tournaments/local-event" })
        {
            var json = await guest.GetStringAsync(path);
            Assert.DoesNotContain("private@example", json); Assert.DoesNotContain("pending@example", json);
        }
        var state = (await publish.Content.ReadFromJsonAsync<JsonObject>())!;
        state["publication"] = "Unpublished";
        (await owner.PostAsJsonAsync(editor, state)).EnsureSuccessStatusCode();
        Assert.DoesNotContain("local-event", await guest.GetStringAsync("/api/listings"));
        Assert.DoesNotContain("local-event", await guest.GetStringAsync("/api/tournaments"));
        foreach (var path in new[] { "/api/listings/local-event", "/api/tournaments/local-event" })
            Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(editor)).StatusCode);
        await factory.InDb(async db =>
        {
            db.Add(new RegistrationConfirmation { TournamentId = 10, Version = 1, AfterPayment = true });
            await db.SaveChangesAsync();
        });
        (await owner.DeleteAsync("/api/admin/tournaments/10")).EnsureSuccessStatusCode();
        await factory.InDb(async db => Assert.False(await db.Set<RegistrationConfirmation>().AnyAsync(p => p.TournamentId == 10)));
        var preserved = (await owner.GetFromJsonAsync<JsonObject>(editor))!;
        Assert.Null(preserved["offerings"]![1]!["competitionId"]);
        Assert.Equal(18000, (int?)preserved["offerings"]![1]!["feeMinor"]);
    }

    [Fact]
    public void RegistrationWindowsUseInclusiveOpeningAndExclusiveDeadline()
    {
        var start = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var listing = new CommercialListing { Publication = PublicationState.Published, OpensUtc = start, ClosesUtc = start.AddDays(1) };
        var offering = new ParticipationOffering { Capacity = 8 };
        Assert.Equal(RegistrationAvailability.NotYetOpen, offering.Availability(listing, true, start.AddTicks(-1)));
        Assert.Equal(RegistrationAvailability.Open, offering.Availability(listing, true, start));
        Assert.Equal(RegistrationAvailability.Closed, offering.Availability(listing, true, start.AddDays(1)));
        Assert.Equal(RegistrationAvailability.Closed, offering.Availability(listing, false, start));
        offering.OpensUtc = start.AddDays(-1); offering.Capacity = 0;
        Assert.Equal(RegistrationAvailability.Unavailable, offering.Availability(listing, true, start.AddHours(-2)));
        offering.Active = false;
        Assert.Equal(RegistrationAvailability.Closed, offering.Availability(listing, true, start));
    }
}
