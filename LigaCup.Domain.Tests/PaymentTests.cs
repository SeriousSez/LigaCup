using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using LigaCup.API.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string Config = "/api/admin/payments/configuration";
    const string ParticipantPay = "/api/payments/";
    const string OrganizerPay = "/api/admin/payments/phase-one/";
    static async Task<JsonObject> JsonResult(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    static async Task ConfigurePayments(HttpClient owner)
    {
        await Phase1ApiFactory.Login(owner);
        await JsonResult(await owner.PostAsJsonAsync(Config, new { active = true, currencies = new[] { "DKK", "EUR" } }));
    }

    static async Task<string> GuestPayment(HttpClient guest, params int[] ids)
    {
        guest.DefaultRequestHeaders.Remove("X-Checkout-Access");
        guest.DefaultRequestHeaders.Add("X-Checkout-Access", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        var receipt = await JsonResult(await Send(guest, await Quote(guest, ids), Guid.NewGuid(), true, ids));
        return (string)receipt["reference"]!;
    }

    static async Task<JsonObject> Status(HttpClient c, string url) =>
        await JsonResult(await c.PostAsJsonAsync(url + "/status", new { }));

    static Task<HttpResponseMessage> PayRequest(HttpClient c, string url, JsonObject status, string action,
        Guid? key = null, string currency = "EUR", string provider = "simulation", int? entryId = null, long? refundMinor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url + "/command")
        {
            Content = JsonContent.Create(new PaymentCommand(action, (string)status["revision"]!,
                action == "Refund" ? (string?)status["receipts"]?[0]?["checkout"] : (string?)status["checkout"],
                action == "Checkout" ? currency : null, action == "Checkout" ? provider : null, entryId, refundMinor))
        };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString());
        return c.SendAsync(request);
    }

    static async Task<JsonObject> Pay(HttpClient c, string url, JsonObject status, string action, string expected, string currency = "EUR")
    {
        var result = await JsonResult(await PayRequest(c, url, status, action, currency: currency));
        Assert.Equal(expected, (string?)result["state"]);
        return result;
    }

    [Fact]
    public async Task PaymentGuestMixedCurrencyWaitlistAndFreeAreAllocatedExactlyOnce()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        await Settings(owner, 1, 2);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            db.Add(new ParticipationOffering { ListingId = listing.Id, Id = 93, Name = "Free", PricingModel = PricingModel.Free });
            await db.SaveChangesAsync();
        });
        var free = ParticipantPay + await GuestPayment(guest, 93);
        var zero = await Status(guest, free);
        Assert.Equal("Free", (string?)zero["state"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, free, zero, "Checkout")).StatusCode);
        var url = ParticipantPay + await GuestPayment(guest, 91, 91, 92, 93);
        using var stranger = f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        var initial = await Status(guest, url);
        Assert.Equal("Outstanding", (string?)initial["state"]);
        Assert.Equal(new long[] { 2500, 0, 12500, 0 }, initial["lines"]!.AsArray().Select(l => (long)l!["dueMinor"]!));
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, initial, "Checkout", provider: "another")).StatusCode);
        var key = Guid.NewGuid();
        var replies = await Task.WhenAll(Enumerable.Range(0, 5).Select(i =>
            PayRequest(guest, url, initial, "Checkout", i < 3 ? key : Guid.NewGuid())));
        Assert.Contains(replies, r => r.IsSuccessStatusCode);
        Assert.All(replies, r => Assert.True(r.IsSuccessStatusCode || r.StatusCode == HttpStatusCode.Conflict));
        var pending = await Status(guest, url);
        Assert.Equal("Pending", (string?)pending["state"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, pending, "Checkout", provider: "another")).StatusCode);
        var authorized = await Pay(guest, url, pending, "Authorize", "Authorized");
        Assert.Equal(0, (int)authorized["lines"]![0]!["capturedMinor"]!);
        var partial = await Pay(guest, url, authorized, "Capture", "PartiallyPaid");
        Assert.Equal(12500, (int)partial["lines"]![2]!["dueMinor"]!);
        var second = await Pay(guest, url, partial, "Checkout", "Pending", "DKK");
        var paid = await Pay(guest, url, second, "Succeed", "Paid");
        Assert.Equal(HttpStatusCode.Forbidden, (await PayRequest(guest, url, paid, "Refund")).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(2, await db.Set<PaymentObligation>().CountAsync());
            Assert.Equal(2, await db.Set<PaymentAttempt>().CountAsync());
            Assert.Equal(2, await db.Set<PaymentMovement>().CountAsync(m => m.Kind == MovementKind.Capture));
            Assert.Single(await db.RegisteredTeams.Where(e => e.Allocation == AllocationStatus.Waiting).ToArrayAsync());
        });
    }

    [Fact]
    public async Task PaymentRetriesAndRefundsUseDurableReceiptsAndSeparateLineBalances()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await ConfigurePayments(owner);
        await Settings(owner, 3);
        var reference = await GuestPayment(guest, 91, 91);
        var url = ParticipantPay + reference;
        var status = await Status(guest, url);
        foreach (var (action, state) in new[] { ("Fail", "Failed"), ("Cancel", "Cancelled") })
        {
            var checkout = await Pay(guest, url, status, "Checkout", "Pending");
            status = await Pay(guest, url, checkout, action, state);
        }
        var started = await Pay(guest, url, status, "Checkout", "Pending");
        var pending = await Pay(guest, url, started, "Pending", "Pending");
        var key = Guid.NewGuid();
        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => PayRequest(guest, url, pending, "Succeed", key)));
        Assert.All(responses, r => r.EnsureSuccessStatusCode());
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, pending, "Cancel", key)).StatusCode);
        var adminUrl = OrganizerPay + reference;
        var paid = await Status(owner, adminUrl);
        Assert.Equal("Paid", (string?)paid["state"]);
        int id = (int)paid["lines"]![1]!["entryId"]!;
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(owner, adminUrl, paid, "Refund", entryId: id, refundMinor: 2501)).StatusCode);
        var refundKey = Guid.NewGuid();
        var refunds = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            PayRequest(owner, adminUrl, paid, "Refund", refundKey, entryId: id, refundMinor: 1201)));
        Assert.All(refunds, r => r.EnsureSuccessStatusCode());
        var partial = await Status(owner, adminUrl);
        Assert.Equal("PartiallyRefunded", (string?)partial["state"]);
        Assert.Equal(1201, (int)partial["lines"]![1]!["refundedMinor"]!);
        Assert.Equal(0, (int)partial["lines"]![0]!["refundedMinor"]!);
        var complete = await Pay(owner, adminUrl, partial, "Refund", "Refunded");
        Assert.Equal(0, (int)complete["totals"]![0]!["dueMinor"]!);
        await f.InDb(async db =>
        {
            Assert.Equal(5000, await db.Set<PaymentMovement>().Where(m => m.Kind == MovementKind.Refund).SumAsync(m => m.AmountMinor));
            Assert.Equal(3, await db.Set<PaymentAttempt>().CountAsync());
            Assert.Equal(2, await db.Set<PaymentObligation>().CountAsync());
        });
    }

    [Fact]
    public async Task PaymentLostResponseSurvivesRestartWithoutReissuingAndLateMoneyNeverConsumesReassignedCapacity()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var clock = new Clock();
        using var host = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        using var waiting = host.CreateClient();
        await ConfigurePayments(owner);
        await Settings(owner, 1, 3);
        (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).EnsureSuccessStatusCode();
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var pending = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        var next = ParticipantPay + await GuestPayment(waiting, 91);
        var queued = await Status(waiting, next);
        Assert.Equal("NothingDue", (string?)queued["state"]);
        Assert.Equal(2500, (int)queued["lines"]![0]!["conditionalFeeMinor"]!);
        Assert.Equal(0, (int)queued["totals"]![0]!["dueMinor"]!);
        await Pay(guest, url, pending, "Uncertain", "ReconciliationRequired");
        clock.Now += TimeSpan.FromMinutes(16);
        await Board(owner);
        int id = 0;
        await f.InDb(async db => id = (await db.RegisteredTeams.SingleAsync(e => e.Allocation == AllocationStatus.Offered)).Id);
        var offered = await Status(waiting, next);
        Assert.Equal("Offered", (string?)offered["lines"]![0]!["allocation"]);
        Assert.Equal(2500, (int)offered["lines"]![0]!["conditionalFeeMinor"]!);
        Assert.Equal(0, (int)offered["totals"]![0]!["dueMinor"]!);
        (await Decide(waiting, await Access(owner, id), "accept")).EnsureSuccessStatusCode();
        var accepted = await Status(waiting, next);
        Assert.Equal("Outstanding", (string?)accepted["state"]);
        Assert.Null(accepted["lines"]![0]!["conditionalFeeMinor"]);
        Assert.Equal(2500, (int)accepted["totals"]![0]!["dueMinor"]!);
        using var restart = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var recovered = restart.CreateClient();
        recovered.DefaultRequestHeaders.Add("X-Checkout-Access", guest.DefaultRequestHeaders.GetValues("X-Checkout-Access"));
        var result = await Status(recovered, url);
        Assert.Equal("ReconciliationRequired", (string?)result["state"]);
        Assert.Equal(2500, (int)result["lines"]![0]!["capturedMinor"]!);
        Assert.Equal("Expired", (string?)result["lines"]![0]!["allocation"]);
        Assert.Equal(1, (int)(await Board(owner))["metrics"]!["occupied"]!);
        await f.InDb(async db =>
        {
            Assert.Single(await db.Set<PaymentMovement>().ToListAsync());
            Assert.Equal("lateCapture", (await db.Set<PaymentAttempt>().SingleAsync()).ReviewReason);
            Assert.Equal(2, await db.Set<SimulatedResult>().CountAsync());
        });
    }

    [Fact]
    public async Task PaymentParticipantScopeAndConfigurationAreIndependentFromSportPermissions()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        using var c = f.CreateClient();
        using var other = f.CreateClient();
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        await Join(c, mail);
        await Join(other, mail, "other@example.test");
        var id = (int)(await c.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var receipt = await JsonResult(await Linked(c, id, 92, await Quote(c, 92), Guid.NewGuid()));
        var reference = (string)receipt["reference"]!;
        var url = ParticipantPay + reference;
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        var pending = await Pay(c, url, await Status(c, url), "Checkout", "Pending", "DKK");
        await Pay(c, url, pending, "Succeed", "Paid");
        Assert.Equal("Paid", (string?)(await c.GetFromJsonAsync<JsonArray>(Account + "/entries"))![0]!["payment"]!["state"]);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync("/api/admin/payments/phase-one-other/" + reference + "/status", new { })).StatusCode);
        await f.InDb(async db =>
        {
            var membership = await db.OrganizationMemberships.SingleAsync();
            membership.Role = OrganizationRole.TournamentManager;
            var org = new Organization { Name = "Other", Slug = "other-finance" };
            db.Add(org);
            await db.SaveChangesAsync();
            db.OrganizationMemberships.Add(new() { OrganizationId = org.Id, UserId = 1, IsActive = true, Role = OrganizationRole.Owner });
            await db.SaveChangesAsync();
            owner.DefaultRequestHeaders.Add("X-Organization-Id", org.Id.ToString());
        });
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(OrganizerPay + reference + "/status", new { })).StatusCode);
        owner.DefaultRequestHeaders.Remove("X-Organization-Id");
        owner.DefaultRequestHeaders.Add("X-Organization-Id", "1");
        Assert.Null((await Management(owner, "/entries/search", new { }))["payments"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(Admin + "/entries/search", new { payment = "Paid" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(Admin + "/confirmation")).StatusCode);
        Assert.Null((await Board(owner))["confirmation"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(Config)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(Config, new { active = false, currencies = new[] { "DKK" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.PostAsJsonAsync(OrganizerPay + reference + "/status", new { })).StatusCode);
    }
}
