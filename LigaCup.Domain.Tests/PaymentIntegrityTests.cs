using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task PaymentConfigurationSuspensionFencesOpenCheckoutsAndHistoryIsImmutable()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        var current = await owner.GetFromJsonAsync<JsonObject>(Config);
        var version = (int)current!["version"]!;
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var initial = await Status(guest, url);
        var pending = await Pay(guest, url, initial, "Checkout", "Pending");
        var change = new { active = false, currencies = new[] { "EUR" }, version };
        (await owner.PostAsJsonAsync(Config, change)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(Config, change)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, pending, "Succeed")).StatusCode);
        Assert.False((bool)(await Status(guest, url))["canAct"]!);
        await f.InDb(async db =>
        {
            Assert.Empty(await db.Set<PaymentMovement>().ToListAsync());
            Assert.Equal(2, await db.Set<MerchantConfiguration>().CountAsync());
            (await db.Set<ObligationChange>().SingleAsync()).DeltaMinor = 1;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
            db.Remove(await db.Set<SimulatedResult>().SingleAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task PaymentProductionMapsNoPaymentOrSimulationRoutes()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.Services.AddSingleton(new LigaCup.API.RegistrationLaunch(false, false, false, false));
        builder.AddPayments();
        await using var app = builder.Build();
        app.MapPayments();
        Assert.Empty(((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints));
        using var scope = app.Services.CreateScope();
        Assert.Empty(scope.ServiceProvider.GetServices<IPaymentProvider>());
    }

    [Theory]
    [InlineData("Production", "Payments:Provider", "simulation")]
    [InlineData("Production", "Payments:Mode", "Sandbox")]
    [InlineData("Staging", "Payments:Enabled", "true")]
    [InlineData("Staging", "Payments:Merchant", "live")]
    [InlineData("Staging", "Stripe:ApiKey", "forbidden")]
    [InlineData("Staging", "Vipps:ClientSecret", "forbidden")]
    [InlineData("Testing", "Payments:WebhookKey", "forbidden")]
    public void PaymentConfigurationRejectsOverrides(string host, string key, string value)
    {
        var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = host }).Environment;
        using var settings = new ConfigurationManager { [key] = value };
        Assert.Throws<InvalidOperationException>(() => PaymentPolicy.Load(env, settings));
    }

    [Fact]
    public async Task PaymentProductionHasNoSimulatorOrCheckoutAndRejectsCopiedStores()
    {
        var production = new PaymentPolicy(PaymentRealm.Production);
        var stage = new PaymentPolicy(PaymentRealm.Staging);
        var input = new SimulationSettings(true, ["DKK"]);
        Assert.Throws<RequestValidationException>(() => production.Create(1, 1, input, DateTime.UtcNow));
        var config = stage.Create(1, 1, input, DateTime.UtcNow);
        Assert.True(stage.Compatible(config, 1));
        Assert.False(stage.Compatible(config, 2));
        Assert.False(production.Compatible(config, 1));
        var attempt = new PaymentAttempt { Configuration = config, Currency = "DKK", Revision = "v",
            ProviderReference = config.Merchant + "/" + Guid.NewGuid().ToString("N"), CheckoutToken = "test" };
        Assert.Throws<RequestConflictException>(() => new PaymentProviders(production, []).Resolve(attempt, 1));
        config.Mode = MerchantMode.Live;
        Assert.False(stage.Compatible(config, 1));
        config.Mode = MerchantMode.Simulation;
        config.CredentialReference = "live/other";
        Assert.False(stage.Compatible(config, 1));
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        var reference = await GuestPayment(guest, 91);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.PostAsJsonAsync(ParticipantPay + reference + "/status", new { })).StatusCode);
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        await f.InDb(async db =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => production.ValidateStore(db));
            await Assert.ThrowsAsync<InvalidOperationException>(() => stage.ValidateStore(db));
            Assert.Empty(await db.Set<PaymentObligation>().ToListAsync());
        });
    }

    [Fact]
    public async Task PaymentWebhookChecksRawSignatureMerchantEnvironmentDeduplicationAndOrder()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        using var guest = f.CreateClient();
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var pending = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        await Pay(guest, url, pending, "Uncertain", "ReconciliationRequired");
        using var scope = f.Services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredService<SimulatedProvider>();
        var db = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
        var a = await db.Set<PaymentAttempt>().Include(a => a.Operations).Include(a => a.Configuration).SingleAsync();
        async Task<PaymentNotice> Notice(PaymentAction action) =>
            (await provider.Status(new(a.Configuration, a.ProviderReference, a.Operations.Single(o => o.Action == action).ProviderKey,
                a.Currency, a.AmountMinor, a.ExpiresUtc), default))!;
        var success = await Notice(PaymentAction.Uncertain);
        var early = await Notice(PaymentAction.Checkout);
        Task<HttpResponseMessage> Deliver(PaymentNotice? notice, bool corrupt = false)
        {
            var bytes = notice == null ? "{"u8.ToArray() : JsonSerializer.SerializeToUtf8Bytes(notice);
            var req = new HttpRequestMessage(HttpMethod.Post, a.Configuration.Callback) { Content = new ByteArrayContent(bytes) };
            req.Headers.Add("X-Simulation-Signature", corrupt ? "invalid" : provider.Sign(bytes));
            return guest.SendAsync(req);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(success, true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(success with { Realm = PaymentRealm.Production })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Deliver(success with { Merchant = "other" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Deliver(success with { AmountMinor = 1 })).StatusCode);
        Assert.Empty(await db.Set<PaymentMovement>().ToListAsync());
        var replies = await Task.WhenAll(Deliver(success), Deliver(success));
        Assert.All(replies, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        (await Deliver(early)).EnsureSuccessStatusCode();
        Assert.Equal("Paid", (string?)(await Status(guest, url))["state"]);
        Assert.Single(await db.Set<PaymentMovement>().ToListAsync());
        Assert.Equal(2, await db.Set<PaymentEvent>().CountAsync(e => e.EventKey != null && e.EventKey.StartsWith("webhook/")));
        Assert.Equal(1, await db.Set<PaymentEvent>().CountAsync(e => e.Outcome == "webhookAlreadyApplied"));
    }

    [Fact]
    public async Task PaymentManualPlayerRevisionInvalidatesCheckoutPreservesPriceAndCreatesCredits()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            listing.DefaultPricingModel = PricingModel.PerPlayer;
            listing.DefaultFeeMinor = 1501;
            listing.DefaultSquadLimit = 12;
            await db.SaveChangesAsync();
        });
        var quote = await Management(owner, "/manual/quote", new[] { new { offeringId = 91, playerCount = 8 } });
        var contact = new { name = "Test Coach", phone = "12345678", email = "coach@example.test" };
        var receipt = await JsonResult(await Command(owner, "/manual", new
        {
            contact, club = "Test IF", country = "DK", reviewToken = (string)quote["reviewToken"]!,
            teams = new[] { new { offeringId = 91, name = "Blue", playerCount = 8, feeMinor = 1 } }
        }, Guid.NewGuid()));
        var reference = (string)receipt["reference"]!;
        var url = OrganizerPay + reference;
        var started = await Pay(owner, url, await Status(owner, url), "Checkout", "Pending");
        var id = (int)started["lines"]![0]!["entryId"]!;
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10).ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultFeeMinor, 99)));
        async Task Edit(int count)
        {
            var revision = (string)(await Details(owner, id))["revision"]!;
            var edit = new { contact, club = "Test IF", country = "DK", revision, name = "Blue", playerCount = count };
            var key = Guid.NewGuid();
            (await Command(owner, $"/entries/{id}/correct", edit, key)).EnsureSuccessStatusCode();
            (await Command(owner, $"/entries/{id}/correct", edit, key)).EnsureSuccessStatusCode();
        }
        await Edit(9);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(owner, url, started, "Succeed")).StatusCode);
        var status = await Status(owner, url);
        Assert.Equal(13509, (int)status["lines"]![0]!["dueMinor"]!);
        var pending = await Pay(owner, url, status, "Checkout", "Pending");
        await Pay(owner, url, pending, "Succeed", "Paid");
        await Edit(11);
        Assert.Equal(3002, (int)(await Status(owner, url))["lines"]![0]!["dueMinor"]!);
        await Edit(7);
        var reduced = await Status(owner, url);
        Assert.Equal("ReconciliationRequired", (string?)reduced["state"]);
        Assert.Equal(3002, (int)reduced["lines"]![0]!["creditMinor"]!);
        await JsonResult(await PayRequest(owner, url, reduced, "Refund", entryId: id, refundMinor: 3002));
        await Edit(8);
        Assert.Equal(1501, (int)(await Status(owner, url))["lines"]![0]!["dueMinor"]!);
        (await owner.PostAsJsonAsync(Admin + "/" + reference + "/cancel", new { })).EnsureSuccessStatusCode();
        Assert.Equal(10507, (int)(await Status(owner, url))["lines"]![0]!["creditMinor"]!);
        await f.InDb(async db =>
        {
            Assert.Equal(13509, (await db.Set<PaymentMovement>().SingleAsync(m => m.Kind == MovementKind.Capture)).AmountMinor);
            Assert.Equal(new long[] { 12008, 1501, 3002, -6004, 1501, -12008 },
                await db.Set<ObligationChange>().OrderBy(c => c.Version).Select(c => c.DeltaMinor).ToArrayAsync());
        });
    }

    [Fact]
    public async Task PaymentExpirationAndIndividualCancellationReleaseOnlyTheAffectedPlaces()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        var reference = await GuestPayment(guest, 91, 92);
        var url = ParticipantPay + reference;
        var checkout = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        var expired = await Pay(guest, url, checkout, "Expire", "Expired");
        Assert.Equal("Expired", (string?)expired["lines"]![0]!["allocation"]);
        Assert.Equal("Submitted", (string?)expired["lines"]![1]!["allocation"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, checkout, "Succeed")).StatusCode);
        var next = await Pay(guest, url, expired, "Checkout", "Pending", "DKK");
        var id = (int)(await Status(owner, OrganizerPay + reference))["lines"]![1]!["entryId"]!;
        (await owner.PostAsJsonAsync(Admin + "/" + reference + $"/teams/{id}/cancel", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, next, "Succeed")).StatusCode);
        await f.InDb(async db => Assert.Empty(await db.Set<PaymentMovement>().ToListAsync()));
    }

    [Fact]
    public async Task PaymentUpgradeFromTeamDiscoveryDoesNotEnrollHistoricalRegistrations()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        var reference = await GuestPayment(guest, 91, 92);
        await f.InDb(async db =>
        {
            var prior = db is MySqlLigaCupContext ? "20261217052333_TeamDiscovery" : "20261217052330_TeamDiscovery";
            await db.GetService<IMigrator>().MigrateAsync(prior);
            var before = await db.RegisteredTeams.AsNoTracking().OrderBy(e => e.Id).Select(e => e.UnitPriceMinor).ToArrayAsync();
            var hash = await db.Users.AsNoTracking().Select(u => u.PasswordHash).SingleAsync();
            await db.Database.MigrateAsync();
            Assert.Equal(before, await db.RegisteredTeams.OrderBy(e => e.Id).Select(e => e.UnitPriceMinor).ToArrayAsync());
            Assert.Equal(hash, (await db.Users.SingleAsync()).PasswordHash);
            Assert.Equal(reference, (await db.Registrations.SingleAsync()).Reference);
            Assert.Empty(await db.Set<RegistrationFinance>().ToArrayAsync());
            Assert.Empty(await db.Set<PaymentMovement>().ToArrayAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        });
    }
}
