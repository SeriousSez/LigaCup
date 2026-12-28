using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using LigaCup.API.Payments;
using LigaCup.Domain.Entities;
using Microsoft.AspNetCore.Hosting;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    [Fact]
    public async Task CheckoutQuoteRechecksMerchantAndAllocationBeforeCreatingOneRegistration()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        async Task<JsonObject> Review(params int[] ids) => await JsonResult(await guest.PostAsJsonAsync(
            Path + "/quote", ids.Select(offeringId => new { offeringId })));

        var initial = await Review(92);
        Assert.False((bool)initial["checkoutEligible"]!);
        await Phase1ApiFactory.Login(owner);
        await JsonResult(await owner.PostAsJsonAsync(Config, new { active = true, currencies = new[] { "DKK" } }));
        Assert.False((bool)(await Review(91))["checkoutEligible"]!); // EUR only
        Assert.False((bool)(await Management(owner, "/manual/review", new[] { 92 }))["checkoutEligible"]!);
        var key = Guid.NewGuid();
        var changed = await Submit(guest, (string)initial["reviewToken"]!, key, 92);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        var refreshed = (await changed.Content.ReadFromJsonAsync<JsonObject>())!["review"]!;
        Assert.True((bool)refreshed["checkoutEligible"]!);
        await f.InDb(async db => Assert.Empty(await db.Registrations.ToListAsync()));
        var token = (string)refreshed["reviewToken"]!;
        var receipt = await JsonResult(await Submit(guest, token, key, 92));
        Assert.True((bool)receipt["paymentEnabled"]!);
        Assert.Equal((string)receipt["reference"]!, (string)(await JsonResult(await Submit(guest, token, key, 92)))["reference"]!);
        await f.InDb(async db => Assert.Single(await db.Registrations.ToListAsync()));
    }

    [Fact]
    public async Task UnifiedCheckoutConfirmsNewlySettledLinesOnceAndFiltersByPaymentWithinTheSelectedCategory()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        await Settings(owner, 2);
        Assert.False((bool)(await Board(owner))["confirmation"]!["afterPayment"]!);
        Assert.False((bool)(await owner.GetFromJsonAsync<JsonObject>(Admin + "/confirmation"))!["afterPayment"]!);
        var original = ParticipantPay + await GuestPayment(guest, 91);
        var first = await Pay(guest, original, await Status(guest, original), "Checkout", "Pending");
        await Pay(guest, original, first, "Succeed", "Paid");
        (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).EnsureSuccessStatusCode();
        Assert.True((bool)(await owner.GetFromJsonAsync<JsonObject>(Admin + "/confirmation"))!["afterPayment"]!);
        Assert.Equal("Submitted", (string?)(await Status(guest, original))["lines"]![0]!["allocation"]);
        var url = ParticipantPay + await GuestPayment(guest, 91, 91, 92);
        var due = await Status(guest, url);
        Assert.Single(due["totals"]![0]!["providers"]![0]!["methods"]!.AsArray());
        Assert.Equal(2, due["totals"]![1]!["providers"]![0]!["methods"]!.AsArray().Count);
        var pending = await Pay(guest, url, due, "Checkout", "Pending");
        var authorized = await Pay(guest, url, pending, "Authorize", "Authorized");
        Assert.Equal("CheckoutReserved", (string?)authorized["lines"]![0]!["allocation"]);
        Assert.Empty(authorized["totals"]![1]!["providers"]!.AsArray());
        var key = Guid.NewGuid();
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var partial = await JsonResult(await PayRequest(guest, url, authorized, "Capture", key));
            Assert.Equal("PartiallyPaid", (string?)partial["state"]);
            Assert.Equal(new[] { "Accepted", "Waiting", "Submitted" },
                partial["lines"]!.AsArray().Select(l => (string?)l!["allocation"]));
        }
        var checkout = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending", "DKK");
        var lost = await Pay(guest, url, checkout, "Uncertain", "ReconciliationRequired");
        Assert.Equal("CheckoutReserved", (string?)lost["lines"]![2]!["allocation"]);
        var review = await Management(owner, "/entries/search", new { category = 92, payment = "ReconciliationRequired" });
        var reviewId = Id(Assert.Single(review["rows"]!.AsArray()));
        Assert.False((bool)review["payments"]![reviewId.ToString()]!["canPay"]!);
        using var restart = f.WithWebHostBuilder(_ => { });
        using var other = restart.CreateClient();
        other.DefaultRequestHeaders.Add("X-Checkout-Access", guest.DefaultRequestHeaders.GetValues("X-Checkout-Access"));
        var paid = await Status(other, url);
        Assert.Equal("Accepted", (string?)paid["lines"]![2]!["allocation"]);
        Assert.Equal(2, paid["history"]!.AsArray().Count);
        Assert.Equal(new[] { "DKK", "EUR" }, paid["history"]!.AsArray()
            .Select(h => (string)h!["document"]!["currency"]!).Order());
        var filtered = await Management(owner, "/entries/search", new { q = "Test IF", category = 91, status = "Accepted", payment = "Paid", size = 1 });
        Assert.Equal(1, (int)filtered["count"]!);
        var id = Id(filtered["rows"]![0]);
        Assert.Equal(2500, (int)filtered["payments"]![id.ToString()]!["capturedMinor"]!);
        var next = await Management(owner, "/entries/search", new { payment = "Paid", size = 1, page = 2 });
        Assert.Equal(3, (int)next["count"]!);
        Assert.Single(next["payments"]!.AsObject());
        await f.InDb(async db =>
        {
            Assert.Equal(2, await db.Set<AllocationChange>().CountAsync(h => h.Action == "confirmedAfterPayment"));
            Assert.Equal(2, await db.Set<Notification>().CountAsync(n => n.Kind == MailKind.Confirmed));
            Assert.Equal(3, await db.Set<Notification>().CountAsync(n => n.Kind == MailKind.Payment));
            Assert.Equal(3, await db.Set<PaymentReceipt>().CountAsync());
            Assert.False(await db.RegisteredTeams.AnyAsync(e => e.SportingTeamId != null));
        });
    }

    [Fact]
    public async Task UnifiedCheckoutSimulatorBindsMethodAndPreservesTheReservationOnReload()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).EnsureSuccessStatusCode();
        var url = ParticipantPay + await GuestPayment(guest, 92);
        var due = await Status(guest, url);
        Task<HttpResponseMessage> Start(string method)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, url + "/command")
            {
                Content = JsonContent.Create(new PaymentCommand("Checkout", (string)due["revision"]!,
                    Currency: "DKK", Provider: "simulation", SimulationMethod: method))
            };
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return guest.SendAsync(request);
        }
        Assert.Equal(HttpStatusCode.Conflict, (await Start("applepay")).StatusCode);
        var pending = await JsonResult(await Start("mobilepay"));
        var resumed = await Status(guest, url);
        Assert.Equal("mobilepay", (string?)resumed["method"]);
        Assert.Equal("simulation", (string?)resumed["provider"]);
        Assert.Equal((string?)pending["expiresUtc"], (string?)resumed["expiresUtc"]);
        var expired = await Pay(guest, url, resumed, "Expire", "Expired");
        Assert.Equal("Expired", (string?)expired["lines"]![0]!["allocation"]);
        Assert.Equal("Open", (string?)expired["lines"]![0]!["availability"]);
        Assert.Equal(0, (int)expired["lines"]![0]!["dueMinor"]!);
    }

    [Fact]
    public async Task UnifiedCheckoutUpgradePreservesAPaidEnrollmentAndStartsWithManualConfirmation()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var pending = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        var paid = await Pay(guest, url, pending, "Succeed", "Paid");
        await f.InDb(async db =>
        {
            // Recreate the previous populated release without the new policy and recovery tables.
            var prior = db is MySqlLigaCupContext ? "20261223152020_SharedPayments" : "20261223152025_SharedPayments";
            await db.GetService<IMigrator>().MigrateAsync(prior);
            var original = await db.Set<PaymentMovement>().AsNoTracking().SingleAsync();
            var digest = (await db.Set<RegistrationFinance>().AsNoTracking().SingleAsync()).GuestDigest;
            await db.Database.MigrateAsync();
            Assert.Equal(original.TransactionReference, (await db.Set<PaymentMovement>().SingleAsync()).TransactionReference);
            Assert.Equal(digest, (await db.Set<RegistrationFinance>().SingleAsync()).GuestDigest);
            Assert.False(await db.Set<RegistrationConfirmation>().AnyAsync());
            Assert.False(await db.Set<CheckoutRecovery>().AnyAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        });
        var after = await Status(guest, url);
        Assert.Equal((string?)paid["revision"], (string?)after["revision"]);
        Assert.Equal("Paid", (string?)after["state"]);
        Assert.Equal("Submitted", (string?)after["lines"]![0]!["allocation"]);
    }

    [Fact]
    public async Task UnifiedCheckoutCannotConfirmClosedCategoriesOrCancelledOrLateAllocations()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).EnsureSuccessStatusCode();
        var reference = await GuestPayment(guest, 91, 92);
        var url = ParticipantPay + reference;
        var pending = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        await f.InDb(db => db.Set<ParticipationOffering>().Where(c => c.Id == 91)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ManuallyClosed, true)));
        var partial = await Pay(guest, url, pending, "Succeed", "PartiallyPaid");
        Assert.Equal("Submitted", (string?)partial["lines"]![0]!["allocation"]);
        var second = await Pay(guest, url, partial, "Checkout", "Pending", "DKK");
        var id = (int)(await Status(owner, OrganizerPay + reference))["lines"]![1]!["entryId"]!;
        await Pay(guest, url, second, "Uncertain", "ReconciliationRequired");
        (await owner.PostAsJsonAsync(Admin + "/" + reference + $"/teams/{id}/cancel", new { })).EnsureSuccessStatusCode();
        var late = await Status(guest, url);
        Assert.Equal("ReconciliationRequired", (string?)late["state"]);
        Assert.Equal("Cancelled", (string?)late["lines"]![1]!["allocation"]);
        await f.InDb(async db => Assert.False(await db.Set<AllocationChange>().AnyAsync(h => h.Action == "confirmedAfterPayment")));
    }

    [Fact]
    public async Task GuestRecoveryIsPrivateScopedSingleUseAndRotatesOnlyOnExplicitExchange()
    {
        var mail = new Capture();
        var clock = new Clock();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var host = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        using var device = host.CreateClient();
        await ConfigurePayments(owner);
        var reference = await GuestPayment(guest, 91);
        var url = ParticipantPay + reference;
        var pending = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        const string recovery = ParticipantPay + "recovery/";
        const string email = "coach@example.test";
        async Task Issue(string code, string address)
        {
            var response = await device.PostAsJsonAsync(recovery + "request", new { reference = code, email = address });
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsStringAsync());
        }
        Task<HttpResponseMessage> Exchange(string code, string token) =>
            device.PostAsJsonAsync(recovery + "exchange", new { reference = code, token });
        await Issue(reference, "unknown@example.test");
        await Issue("LC-TEST-2233", email);
        Assert.Empty(mail.Messages);
        await Issue(reference, email);
        await Issue(reference, email);
        var link = new Uri(Assert.Single(mail.Messages).Action);
        Assert.Empty(link.Query);
        var token = link.Fragment.Split('.')[1];
        Assert.Equal(64, token.Length);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await device.GetAsync(recovery + "exchange")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Exchange("LC-TEST-2233", token)).StatusCode);
        Assert.DoesNotContain(token, (await Status(guest, url)).ToJsonString());
        var exchanged = await Task.WhenAll(Exchange(reference, token), Exchange(reference, token));
        var success = await JsonResult(Assert.Single(exchanged, r => r.IsSuccessStatusCode));
        Assert.Single(exchanged, r => r.StatusCode == HttpStatusCode.BadRequest);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        device.DefaultRequestHeaders.Add("X-Checkout-Access", (string)success["access"]!);
        var recovered = await Status(device, url);
        Assert.Equal((string?)pending["checkout"], (string?)recovered["checkout"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(device, url, recovered, "Checkout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await device.GetAsync(Account)).StatusCode);
        clock.Now += TimeSpan.FromMinutes(3);
        await Issue(reference, email);
        clock.Now += TimeSpan.FromMinutes(61);
        Assert.Equal(HttpStatusCode.BadRequest, (await Exchange(reference, mail.Messages.Last().Action.Split('.')[^1])).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await device.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        for (var i = 0; i < 13; i++)
            if ((await device.PostAsJsonAsync(recovery + "request", new { })).StatusCode == HttpStatusCode.TooManyRequests) return;
        Assert.Fail("Recovery throttling was bypassed.");
    }
}
