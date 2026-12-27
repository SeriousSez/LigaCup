using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LigaCup.API.Payments;
using LigaCup.Domain.Entities;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string VippsConfig = Config + "/vipps";
    const string VippsHook = "/api/payments/events/Testing/vipps";
    const string MtUrl = "https://pay-mt.mobilepay.dk/?token=fixture";
    static VippsTestSettings MtKey(int org = 1, int version = 1) => new()
    {
        Organization = org, Version = version, Country = "DK", Environment = "MT", Msn = $"1000{org}",
        ClientId = $"synthetic-client-{org}-{version}", ClientSecret = $"synthetic-secret-{org}-{version}",
        SubscriptionKey = $"synthetic-subscription-{org}-{version}", WebhookSecret = $"synthetic-signing-{org}-{version}"
    };

    sealed class MtFixture : HttpMessageHandler
    {
        public readonly Clock Clock = new();
        public readonly ConcurrentQueue<string> Tokens = new(), Creates = new(), Captures = new(), Refunds = new();
        public string Reference = "", Redirect = MtUrl, State = "CREATED", ReturnUrl = "";
        public string? Lose, Reject, Delay, Unauthorized;
        public bool WrongAmount, Offline, InvalidGrant;
        public long Amount, Captured, Refunded, Cancelled;
        public int Cancels;
        readonly List<VippsEvent> history = [];
        public VippsEvent Add(string name, string? key = null, long? value = null, bool success = true)
        {
            lock (history)
            {
                var e = new VippsEvent(Reference, Guid.NewGuid().ToString("N"), name,
                    new("DKK", value ?? Amount), Clock.Now, success, key, MtKey().Msn);
                history.Add(e);
                if (success)
                {
                    if (name == "CAPTURED") Captured = Amount;
                    if (name == "REFUNDED") Refunded += e.Amount.Value;
                    if (name == "CANCELLED") Cancelled = Amount;
                    if (name is "AUTHORIZED" or "ABORTED" or "TERMINATED" or "EXPIRED") State = name;
                }
                return e;
            }
        }
        public VippsEvent Created => history.First();
        public VippsEvent Last => history.Last();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Assert.Equal("https://apitest.vipps.no", req.RequestUri!.GetLeftPart(UriPartial.Authority));
            string Header(string name) => req.Headers.GetValues(name).Single();
            Assert.Equal("ligacup", Header("Vipps-System-Name"));
            Assert.NotEmpty(Header("Vipps-System-Version"));
            var msn = Header("Merchant-Serial-Number");
            var sub = Header("Ocp-Apim-Subscription-Key");
            var unit = MtKey(msn[^1] - '0', sub[^1] - '0');
            Assert.Equal(unit.SubscriptionKey, sub);
            var path = req.RequestUri.AbsolutePath;
            HttpResponseMessage Ok(object response) => new(HttpStatusCode.OK) { Content = JsonContent.Create(response) };
            if (Offline) throw new HttpRequestException();
            if (path == "/accesstoken/get")
            {
                Assert.Equal(HttpMethod.Post, req.Method);
                Assert.Equal(unit.ClientId, Header("client_id"));
                Assert.Equal(unit.ClientSecret, Header("client_secret"));
                Tokens.Enqueue(unit.ClientId);
                await Task.Yield();
                return Ok(new { token_type = "Bearer", access_token = "token-" + unit.ClientId, expires_in = "3600",
                    expires_on = Clock.Now.AddHours(1).ToUnixTimeSeconds().ToString() });
            }
            Assert.False(req.Headers.Contains("client_secret"));
            Assert.Equal("Bearer token-" + unit.ClientId, Header("Authorization"));
            if (path == "/webhooks/v1/webhooks")
                return InvalidGrant ? new(HttpStatusCode.Forbidden) : Ok(new { webhooks = Array.Empty<object>() });
            var json = req.Content == null ? null : JsonNode.Parse(await req.Content.ReadAsStringAsync(ct))!;
            VippsAmount Money(long n) => new("DKK", n);
            var action = path.Split('/').Last();
            const string root = "/epayment/v1/payments";
            lock (history)
            {
                if (req.Method == HttpMethod.Get)
                {
                    if (path == root + "/" + Reference + "/events") return Ok(history.ToArray());
                    Assert.Equal(root + "/" + Reference, path);
                    return Ok(new VippsDetails(Reference, State, Money(WrongAmount ? 1 : Amount), new("WALLET"),
                        State == "AUTHORIZED" ? new(Money(Amount), Money(Captured), Money(Cancelled), Money(Refunded)) : null, Redirect));
                }
                var key = action == "cancel" ? null : Header("Idempotency-Key");
                if (key != null) Assert.Matches("^[a-f0-9]{32}$", key);
                if (action == "payments")
                {
                    Assert.Equal(root, path);
                    Assert.Equal(6, json!.AsObject().Count);
                    Assert.Equal("WALLET", (string?)json["paymentMethod"]!["type"]);
                    Assert.Equal("WEB_REDIRECT", (string?)json["userFlow"]);
                    Assert.Equal("LIGA CUP", (string?)json["paymentDescription"]);
                    Assert.Equal("DKK", (string?)json["amount"]!["currency"]);
                    Reference = (string)json["reference"]!;
                    Assert.Matches("^[a-f0-9]{32}$", Reference);
                    ReturnUrl = (string)json["returnUrl"]!;
                    Assert.Matches(@"^https://localhost:4200/payment/[a-f0-9]{32}/return$", ReturnUrl);
                    Amount = (long)json["amount"]!["value"]!;
                    Creates.Enqueue(key!);
                }
                else
                {
                    Assert.Equal(root + "/" + Reference + "/" + action, path);
                    if (action == "capture") Captures.Enqueue(key!);
                    else if (action == "refund") Refunds.Enqueue(key!);
                    else { Assert.Equal("cancel", action); Cancels++; }
                }
                if (Unauthorized == action) { Unauthorized = null; return new(HttpStatusCode.Unauthorized); }
                if (Reject == action) return new(HttpStatusCode.BadRequest);
                if (action == "payments")
                {
                    history.Clear();
                    State = "CREATED";
                    Add("CREATED", key);
                }
                else if (action == "cancel")
                {
                    Assert.False(req.Headers.Contains("Idempotency-Key"));
                    Assert.False((bool)json!["cancelTransactionOnly"]!);
                    Add(State == "AUTHORIZED" ? "CANCELLED" : "TERMINATED");
                }
                else
                {
                    Assert.Equal("DKK", (string?)json!["modificationAmount"]!["currency"]);
                    var amount = (long)json["modificationAmount"]!["value"]!;
                    if (action == "capture") Assert.Equal(Amount, amount);
                    if (Delay != action) Add(action == "capture" ? "CAPTURED" : "REFUNDED", key, amount);
                }
                if (Lose == action) { Lose = null; throw new HttpRequestException(); }
                return action == "payments" ? Ok(new VippsCreated(Reference, Redirect)) : Ok(new { });
            }
        }

        public HttpRequestMessage HookRequest(VippsEvent e, string? secret = null, string path = VippsHook,
            int age = 0, bool alter = false, string host = "localhost")
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(e, JsonSerializerOptions.Web);
            var hash = Convert.ToBase64String(SHA256.HashData(bytes));
            var date = Clock.Now.AddMinutes(-age).ToString("r");
            var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret ?? MtKey().WebhookSecret!),
                Encoding.UTF8.GetBytes($"POST\n{path}\n{date};localhost;{hash}"));
            var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(alter ? [..bytes, 32] : bytes) };
            request.Headers.Host = host;
            request.Headers.Add("x-ms-date", date);
            request.Headers.Add("x-ms-content-sha256", hash);
            request.Headers.TryAddWithoutValidation("Authorization",
                "HMAC-SHA256 SignedHeaders=x-ms-date;host;x-ms-content-sha256&Signature=" + Convert.ToBase64String(signature));
            return request;
        }
    }

    static WebApplicationFactory<Program> MtHost(Phase1ApiFactory f, MtFixture api, params VippsTestSettings[] keys) =>
        f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:VippsTest", JsonSerializer.Serialize(keys.Length == 0 ? [MtKey()] : keys));
            b.UseSetting("Cors:AllowedOrigins:0", "https://localhost:4200");
            b.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(api.Clock);
                s.AddSingleton(sp => new VippsClient(sp.GetRequiredService<PaymentPolicy>(), api.Clock, api));
            });
        });

    static async Task<int> ActivateMt(HttpClient owner)
    {
        await ConfigurePayments(owner);
        return (int)(await JsonResult(await owner.PostAsJsonAsync(VippsConfig, new { active = true, currencies = new[] { "DKK" } })))["version"]!;
    }

    static async Task<JsonObject> StartMt(HttpClient c, string url) =>
        await JsonResult(await PayRequest(c, url, await Status(c, url), "Checkout", currency: "DKK", provider: "vipps"));
    static void IsState(JsonObject view, string expected) => Assert.Equal(expected, (string?)view["state"]);

    [Fact]
    public void VippsRejectsIncompatibleRealmsKeysAndCurrency()
    {
        var config = JsonSerializer.Serialize(new[] { MtKey() });
        using var settings = new ConfigurationManager { ["Payments:VippsTest"] = config,
            ["urls"] = "http://localhost:5000", ["Cors:AllowedOrigins:0"] = "https://localhost:4200" };
        foreach (var realm in new[] { "Production", "Staging", "Development", "Testing" })
        {
            var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = realm }).Environment;
            if (realm is "Production" or "Staging")
            {
                Assert.Throws<InvalidOperationException>(() => PaymentPolicy.Load(env, settings));
                continue;
            }
            var p = PaymentPolicy.Load(env, settings);
            var c = p.CreateVipps(1, 1, new(true, ["DKK"]), DateTime.UtcNow);
            Assert.True(p.Compatible(c, 1));
            Assert.False(p.Compatible(c, 2));
            c.Merchant += "1";
            Assert.False(p.Compatible(c, 1));
            settings["Cors:AllowedOrigins:0"] = "http://localhost:4200";
            Assert.Throws<InvalidOperationException>(() => PaymentPolicy.Load(env, settings));
            settings["Cors:AllowedOrigins:0"] = "https://localhost:4200";
        }
        foreach (var invalid in new[] { "[]", "{}", config.Replace("MT", "live"), config.Replace("DK", "SE"),
            config.Replace("10001", "xyz"), config.Replace(MtKey().ClientSecret, ""), config.Replace(MtKey().SubscriptionKey, ""),
            JsonSerializer.Serialize(new[] { MtKey(), MtKey(2) }).Replace("10002", "10001") })
            Assert.Throws<InvalidDataException>(() => VippsTestSettings.Parse(invalid));
        Assert.False(VippsProvider.SupportsAmount("DKK", 0));
        Assert.True(VippsProvider.SupportsAmount("DKK", 1));
        Assert.True(VippsProvider.SupportsAmount("DKK", 65000000));
        Assert.False(VippsProvider.SupportsAmount("DKK", 65000001));
        Assert.False(VippsProvider.SupportsAmount("EUR", 100));
        Assert.False(VippsProvider.SupportsAmount("SEK", 100));
        foreach (var bad in new[] { "http://pay-mt.mobilepay.dk", "https://pay.mobilepay.dk", "https://pay-mt.mobilepay.dk:8443",
            "https://pay-mt.mobilepay.dk.invalid/", "https://x@pay-mt.mobilepay.dk/", "https://pay-mt.mobilepay.dk\\@evil/" })
            Assert.False(VippsProvider.SafeRedirect(bad));
    }

    [Fact]
    public async Task VippsTokensSingleFlightPerOrganizationAndVersionAndRenewOnExpiry()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture();
        using var host = MtHost(f, api, MtKey(), MtKey(1, 2), MtKey(2));
        var client = host.Services.GetRequiredService<VippsClient>();
        var units = host.Services.GetRequiredService<PaymentPolicy>().SalesUnits;
        async Task Probe() => Assert.All(await Task.WhenAll(Enumerable.Range(0, 30)
            .Select(i => client.Available(units[i % 3], default))), Assert.True);
        await Probe();
        Assert.Equal(3, api.Tokens.Count);
        Assert.Equal(3, api.Tokens.Distinct().Count());
        api.Clock.Now += TimeSpan.FromMinutes(59);
        await Probe();
        Assert.Equal(6, api.Tokens.Count);
        api.InvalidGrant = true;
        Assert.False(await client.Available(units[0], default));
    }

    [Fact]
    public async Task VippsFreeUnsupportedAndUnavailableNeverStartCheckout()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            db.Add(new ParticipationOffering { ListingId = listing.Id, Id = 93, Name = "Free", PricingModel = PricingModel.Free });
            await db.SaveChangesAsync();
        });
        var api = new MtFixture { InvalidGrant = true };
        using var host = MtHost(f, api);
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        await Phase1ApiFactory.Login(owner);
        Task<HttpResponseMessage> Enable(string currency) =>
            owner.PostAsJsonAsync(VippsConfig, new { active = true, currencies = new[] { currency } });
        Assert.Equal(HttpStatusCode.Conflict, (await Enable("DKK")).StatusCode);
        api.InvalidGrant = false;
        Assert.Equal(HttpStatusCode.BadRequest, (await Enable("EUR")).StatusCode);
        (await Enable("DKK")).EnsureSuccessStatusCode();
        var url = ParticipantPay + await GuestPayment(guest, 93);
        var free = await Status(guest, url);
        IsState(free, "Free");
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, free, "Checkout", currency:"DKK", provider:"vipps")).StatusCode);
        url = ParticipantPay + await GuestPayment(guest, 92);
        api.Offline = true;
        Assert.Empty((await Status(guest, url))["totals"]![0]!["providers"]!.AsArray());
        Assert.Empty(api.Creates);
    }

    [Fact]
    public async Task VippsRegistrationQuotesAndCreationStayPrivateAndExactlyOnce()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture { Unauthorized = "payments" };
        using var host = MtHost(f, api);
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        await ActivateMt(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91, 92);
        var quote = await Status(guest, url);
        Assert.DoesNotContain("vipps", quote["totals"]![0]!["providers"]!.ToJsonString());
        Assert.Contains("vipps", quote["totals"]![1]!["providers"]!.ToJsonString());
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, quote, "Checkout", provider: "vipps")).StatusCode);
        var stale = quote.DeepClone().AsObject();
        stale["revision"] = "stale";
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, stale, "Checkout", currency: "DKK", provider: "vipps")).StatusCode);
        var key = Guid.NewGuid();
        var result = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            PayRequest(guest, url, quote, "Checkout", key, "DKK", "vipps")));
        Assert.All(result, response => Assert.True(response.IsSuccessStatusCode));
        Assert.Single(api.Creates.Distinct());
        Assert.Equal(2, api.Creates.Count);
        Assert.Equal(2, api.Tokens.Count);
        Assert.Equal(12500, api.Amount);
        var pending = await Status(guest, url);
        Assert.Equal(MtUrl, (string?)pending["redirect"]);
        Assert.EndsWith("/" + (string?)pending["checkout"] + "/return", api.ReturnUrl);
        Assert.DoesNotContain(MtKey().ClientSecret, pending.ToJsonString());
        Assert.DoesNotContain(api.Reference, pending.ToJsonString());
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        api.WrongAmount = true;
        IsState(await Status(guest, url), "ReconciliationRequired");
        api.WrongAmount = false;
        api.Add("AUTHORIZED", success: false);
        Assert.Equal("declined", (string?)(await Status(guest, url))["detail"]);
        api.Add("AUTHORIZED");
        IsState(await Status(guest, url), "PartiallyPaid");
        Assert.Single(api.Captures);
    }

    [Fact]
    public async Task VippsConcurrentSignedEventsAndStatusesPostOneCapture()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture();
        using var host = MtHost(f, api, MtKey(), MtKey(2));
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ActivateMt(owner);
        var url = ParticipantPay + await GuestPayment(guest, 92);
        await StartMt(guest, url);
        var approved = api.Add("AUTHORIZED");
        foreach (var bad in new[] { api.HookRequest(approved, alter:true), api.HookRequest(approved, age:7),
            api.HookRequest(approved, host:"other.invalid"), api.HookRequest(approved, secret:MtKey(2).WebhookSecret),
            api.HookRequest(approved, path:VippsHook + "?test"), api.HookRequest(approved, path:VippsHook + "/"),
            api.HookRequest(approved with { Msn = "99999" }), api.HookRequest(approved with { Msn = "10002" }, MtKey(2).WebhookSecret),
            api.HookRequest(approved with { Reference = Guid.NewGuid().ToString("N") }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await guest.SendAsync(bad)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.SendAsync(api.HookRequest(approved, path:VippsHook.Replace("Testing","Staging")))).StatusCode);
        Assert.Empty(api.Captures);
        api.Offline = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await guest.SendAsync(api.HookRequest(approved))).StatusCode);
        api.Offline = false;
        var replies = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => i % 2 == 0
            ? guest.SendAsync(api.HookRequest(approved)) : guest.PostAsJsonAsync(url + "/status", new { })));
        Assert.All(replies, r => r.EnsureSuccessStatusCode());
        foreach (var evt in new[] { api.Last, approved, api.Created })
            Assert.Equal(HttpStatusCode.NoContent, (await guest.SendAsync(api.HookRequest(evt))).StatusCode);
        IsState(await Status(guest, url), "Paid");
        Assert.Single(api.Captures);
        await f.InDb(async db =>
        {
            Assert.Equal(3, await db.Set<PaymentEvent>().CountAsync(e => e.EventKey!.StartsWith("webhook/")));
            Assert.Equal(1, await db.Set<PaymentOperation>().CountAsync(o => o.Action == PaymentAction.Capture && o.CompletedUtc != null));
            Assert.Equal(1, await db.Set<PaymentMovement>().CountAsync(m => m.Kind == MovementKind.Authorization));
            Assert.Equal(1, await db.Set<PaymentMovement>().CountAsync(m => m.Kind == MovementKind.Capture));
        });
    }

    [Theory]
    [InlineData("ABORTED", "Cancelled")]
    [InlineData("EXPIRED", "Expired")]
    [InlineData("cancel", "Cancelled")]
    [InlineData("reject", "Failed")]
    public async Task VippsNoCashOnTerminalStates(string outcome, string state)
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture { Reject = outcome == "reject" ? "payments" : null };
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ActivateMt(owner);
        var url = ParticipantPay + await GuestPayment(guest, 92);
        var created = await StartMt(guest, url);
        if (outcome == "cancel")
        {
            api.Lose = "cancel";
            await Pay(guest, url, created, "Cancel", "ReconciliationRequired");
            Assert.Equal(1, api.Cancels);
        }
        else if (outcome != "reject") api.Add(outcome);
        IsState(await Status(guest, url), state);
        Assert.Empty(api.Captures);
        await f.InDb(async db => Assert.Empty(await db.Set<PaymentMovement>().ToArrayAsync()));
    }

    [Fact]
    public async Task VippsInterruptedWritesRecoverAfterRestartAndRefundIndividualLines()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture { Lose = "payments" };
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ActivateMt(owner);
        var reference = await GuestPayment(guest, 92, 92);
        var url = ParticipantPay + reference;
        IsState(await StartMt(guest, url), "ReconciliationRequired");
        IsState(await Status(guest, url), "Pending");
        Assert.Single(api.Creates);
        api.Lose = "capture";
        api.Add("AUTHORIZED");
        var unknown = await Status(guest, url);
        IsState(unknown, "ReconciliationRequired");
        Assert.Equal(0, (int)unknown["totals"]![0]!["capturedMinor"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, unknown, "Checkout", currency:"DKK")).StatusCode);
        using var restarted = MtHost(f, api);
        using var admin = restarted.CreateClient();
        await Phase1ApiFactory.Login(admin);
        var adminUrl = OrganizerPay + reference;
        var paid = await Status(admin, adminUrl);
        IsState(paid, "Paid");
        Assert.Single(api.Captures);
        var entry = (int)paid["lines"]![1]!["entryId"]!;
        api.Delay = "refund";
        var key = Guid.NewGuid();
        var replies = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => PayRequest(admin, adminUrl, paid, "Refund", key, entryId:entry, refundMinor:1234)));
        Assert.All(replies, r => r.EnsureSuccessStatusCode());
        IsState(await Status(admin, adminUrl), "RefundPending");
        Assert.Single(api.Refunds);
        var refunded = api.Add("REFUNDED", api.Refunds.Single(), 1234);
        (await guest.SendAsync(api.HookRequest(refunded))).EnsureSuccessStatusCode();
        var partial = await Status(admin, adminUrl);
        IsState(partial, "PartiallyRefunded");
        Assert.Equal(1234, (int)partial["lines"]![1]!["refundedMinor"]!);
        Assert.Equal(0, (int)partial["lines"]![0]!["refundedMinor"]!);
        api.Delay = null;
        api.Reject = "refund";
        var failed = await Pay(admin, adminUrl, partial, "Refund", "PartiallyRefunded");
        Assert.True((bool)failed["refundFailed"]!);
        api.Reject = null;
        api.Lose = "refund";
        await Pay(admin, adminUrl, failed, "Refund", "ReconciliationRequired");
        var full = await Status(owner, adminUrl);
        IsState(full, "Refunded");
        Assert.Equal(25000, (int)full["totals"]![0]!["refundedMinor"]!);
        Assert.Equal(3, api.Refunds.Distinct().Count());
        Assert.Equal(3, api.Refunds.Count);
        await f.InDb(async db =>
        {
            Assert.Equal(25000, await db.Set<PaymentMovement>().Where(m => m.Kind == MovementKind.Capture).SumAsync(m => m.AmountMinor));
            Assert.Equal(25000, await db.Set<PaymentMovement>().Where(m => m.Kind == MovementKind.Refund).SumAsync(m => m.AmountMinor));
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task VippsUncapturedReservationBlocksSwitchAndLateAuthorizationCancels(bool failed)
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture { Reject = failed ? "capture" : null };
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ActivateMt(owner);
        var url = ParticipantPay + await GuestPayment(guest, 92);
        var start = await StartMt(guest, url);
        api.Add("AUTHORIZED");
        if (failed)
        {
            var blocked = await Status(guest, url);
            IsState(blocked, "ReconciliationRequired");
            Assert.Equal(0, (int)blocked["totals"]![0]!["capturedMinor"]!);
            Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, blocked, "Checkout", currency:"DKK")).StatusCode);
            await Status(guest, url);
            Assert.Single(api.Captures);
        }
        else
        {
            api.Clock.Now += TimeSpan.FromMinutes(16);
            await Status(guest, url);
            Assert.Equal(1, api.Cancels);
            Assert.Empty(api.Captures);
            Assert.Equal(api.Amount, api.Cancelled);
        }
    }

    [Fact]
    public async Task VippsDelayedCaptureAfterWaitingListReassignmentRetainsCashAndOnePlace()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultCurrency, "DKK")));
        var api = new MtFixture { Delay = "capture" };
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        using var waiting = host.CreateClient();
        await ActivateMt(owner);
        await Settings(owner, 1, 3);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        await StartMt(guest, url);
        var next = ParticipantPay + await GuestPayment(waiting, 91);
        api.Add("AUTHORIZED");
        var reserved = await Status(guest, url);
        IsState(reserved, "Authorized");
        Assert.Equal(0, (int)reserved["totals"]![0]!["capturedMinor"]!);
        api.Clock.Now += TimeSpan.FromMinutes(16);
        await Board(owner);
        int id = 0;
        await f.InDb(async db => id = (await db.RegisteredTeams.SingleAsync(e => e.Allocation == AllocationStatus.Offered)).Id);
        (await Decide(waiting, await Access(owner, id), "accept")).EnsureSuccessStatusCode();
        IsState(await Status(waiting, next), "Outstanding");
        api.Add("CAPTURED", api.Captures.Single());
        var late = await Status(guest, url);
        IsState(late, "ReconciliationRequired");
        Assert.Equal("Expired", (string?)late["lines"]![0]!["allocation"]);
        Assert.Equal(2500, (int)late["totals"]![0]!["capturedMinor"]!);
        Assert.Equal(1, (int)(await Board(owner))["metrics"]!["occupied"]!);
        Assert.Empty(api.Refunds);
        Assert.Single(api.Captures);
    }

    [Fact]
    public async Task VippsManualUsesMixedHistoricalPlayerAndTeamPrices()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture();
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        await ActivateMt(owner);
        await f.InDb(async db =>
        {
            var l = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            l.DefaultPricingModel = PricingModel.PerPlayer;
            l.DefaultCurrency = "DKK";
            l.DefaultFeeMinor = 1501;
            l.DefaultSquadLimit = 12;
            await db.SaveChangesAsync();
        });
        var teams = new[] { new { offeringId = 91, name = "Blue", playerCount = (int?)8 },
            new { offeringId = 92, name = "Red", playerCount = (int?)10 } };
        var quote = await Management(owner, "/manual/quote", teams.Select(t => new { t.offeringId, t.playerCount }));
        var receipt = await JsonResult(await Command(owner, "/manual", new
        {
            contact = new { name = "Test Coach", phone = "12345678", email = "coach@example.test" },
            club = "Test IF", country = "DK", reviewToken = (string)quote["reviewToken"]!, teams
        }, Guid.NewGuid()));
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10).ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultFeeMinor, 99)));
        var url = OrganizerPay + (string)receipt["reference"]!;
        IsState(await StartMt(owner, url), "Pending");
        Assert.Equal(24508, api.Amount);
        api.Add("AUTHORIZED");
        IsState(await Status(owner, url), "Paid");
    }

    [Fact]
    public async Task VippsAuthenticatedPaymentUsesPinnedVersionAfterSuspension()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        var api = new MtFixture();
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var team = host.CreateClient();
        var version = await ActivateMt(owner);
        await Join(team, mail);
        var id = (int)(await team.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var receipt = await JsonResult(await Linked(team, id, 92, await Quote(team, 92), Guid.NewGuid()));
        var url = ParticipantPay + (string)receipt["reference"]!;
        IsState(await StartMt(team, url), "Pending");
        (await owner.PostAsJsonAsync(VippsConfig, new { active = false, currencies = new[] { "DKK" }, version })).EnsureSuccessStatusCode();
        var approval = api.Add("AUTHORIZED");
        Assert.False((bool)(await Status(team, url))["canAct"]!);
        Assert.Empty(api.Captures);
        using var rotated = MtHost(f, api, MtKey(), MtKey(1, 2));
        using var webhook = rotated.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await webhook.SendAsync(api.HookRequest(approval, MtKey(1, 2).WebhookSecret))).StatusCode);
        api.Add("CAPTURED");
        (await webhook.SendAsync(api.HookRequest(api.Last))).EnsureSuccessStatusCode();
        IsState(await Status(team, url), "Paid");
        Assert.Empty(api.Captures);
    }
}
