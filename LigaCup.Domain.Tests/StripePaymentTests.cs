using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.API.Payments;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    const string StripeConfig = Config + "/stripe";
    const string Hook = "/api/payments/events/Testing/stripe";
    // Dummy keys never leave the controlled handler.
    static readonly StripeTestSettings TestKey = new() { Organization = 1, Version = 1,
        Account = "acct_fixture01", SecretKey = "sk_test_" + new string('x', 30), SigningSecret = "whsec_" + new string('y', 30) };
    static string FixtureConfig => JsonSerializer.Serialize(new[] { TestKey });

    sealed class StripeFixture : HttpMessageHandler
    {
        public string Account = TestKey.Account;
        public string AccountType = "standard";
        public bool? ChargesEnabled = true, DetailsSubmitted;
        public bool Live, LoseSession, LoseRefund, LiveResource, HideSession;
        public string? Intent, Redirect;
        public string SessionState = "open", RefundState = "succeeded", Currency = "eur";
        public int Amount = 2500;
        public int Expirations;
        public readonly List<string> Creates = [], Refunds = [];
        public string Form = "";
        public Dictionary<string, string> SessionMetadata = [], RefundMetadata = [];
        public string SessionId => "cs_test_checkout" + Creates.Distinct().Count();
        public string IntentId => "pi_charge" + Creates.Distinct().Count();
        public string RefundId => "re_refund" + Refunds.Distinct().Count();
        public int RefundAmount;
        public bool WrongAmount;
        public object Session() => new
        {
            id = SessionId, @object = "checkout.session", livemode = LiveResource, status = SessionState,
            payment_method_types = new[] { "card" }, mode = "payment", currency = Currency,
            amount_total = Amount, metadata = SessionMetadata, url = Redirect ?? "https://checkout.stripe.com/c/pay/" + SessionId + "#test",
            payment_intent = Intent == null ? null : new
            {
                @object = "payment_intent", id = IntentId, status = Intent, amount = WrongAmount ? 1 : Amount,
                amount_received = Intent == "succeeded" ? Amount : 0, amount_capturable = Intent == "requires_capture" ? Amount : 0,
                currency = Currency, livemode = false, metadata = SessionMetadata,
                last_payment_error = Intent == "requires_payment_method" ? new { code = "card_declined" } : null
            }
        };
        public object Refund() => new { @object = "refund", id = RefundId, payment_intent = IntentId, currency = Currency,
            amount = RefundAmount, status = RefundState, metadata = RefundMetadata };
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Assert.Equal("api.stripe.com", req.RequestUri!.Host);
            Assert.Equal(StripeProvider.Version, req.Headers.GetValues("Stripe-Version").Single());
            var path = req.RequestUri.AbsolutePath;
            var content = req.Content == null ? "" : await req.Content.ReadAsStringAsync(ct);
            var form = QueryHelpers.ParseQuery(content);
            string Key() => req.Headers.GetValues("Idempotency-Key").Single();
            Dictionary<string, string> Meta() => new()
            {
                ["lc_attempt"] = form["metadata[lc_attempt]"].ToString(), ["lc_operation"] = form["metadata[lc_operation]"].ToString()
            };
            HttpResponseMessage Ok(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };
            if (path == "/v1/account")
            {
                var account = new JsonObject { ["id"] = Account, ["object"] = "account", ["type"] = AccountType };
                if (ChargesEnabled is bool charges) account["charges_enabled"] = charges;
                if (DetailsSubmitted is bool submitted) account["details_submitted"] = submitted;
                return Ok(account);
            }
            if (path == "/v1/balance") return Ok(new { @object = "balance", livemode = Live });
            if (path == "/v1/checkout/sessions" && req.Method == HttpMethod.Post)
            {
                Creates.Add(Key());
                SessionMetadata = Meta();
                Form = content;
                if (LoseSession) { LoseSession = false; throw new HttpRequestException(); }
                return Ok(Session());
            }
            if (path == "/v1/checkout/sessions") return Ok(new { @object = "list", has_more = false,
                data = HideSession ? Array.Empty<object>() : new[] { Session() } });
            if (path == "/v1/checkout/sessions/" + SessionId + "/expire")
            {
                Expirations++;
                SessionState = "expired";
                return Ok(Session());
            }
            if (path == "/v1/checkout/sessions/" + SessionId) return Ok(Session());
            if (path == "/v1/refunds" && req.Method == HttpMethod.Post)
            {
                Assert.Equal(IntentId, form["payment_intent"].ToString());
                Refunds.Add(Key());
                RefundAmount = int.Parse(form["amount"].ToString());
                RefundMetadata = Meta();
                if (LoseRefund) { LoseRefund = false; throw new HttpRequestException(); }
                return Ok(Refund());
            }
            if (path == "/v1/refunds") return Ok(new { @object = "list", has_more = false, data = new[] { Refund() } });
            if (path == "/v1/refunds/" + RefundId) return Ok(Refund());
            throw new InvalidOperationException("Unexpected Stripe resource");
        }

        public HttpRequestMessage Event(string id = "evt_checkout", bool refund = false, bool live = false,
            bool alter = false, int offset = 0, string? merchant = null, string? attempt = null,
            string? type = null, string? signature = null, long? now = null, string? secret = null)
        {
            var meta = new Dictionary<string, string>(refund ? RefundMetadata : SessionMetadata);
            if (attempt != null) meta["lc_attempt"] = attempt;
            bool intent = type?.StartsWith("payment_intent.", StringComparison.Ordinal) == true;
            var body = JsonSerializer.Serialize(new { @object = "event", id, api_version = StripeProvider.Version, livemode = live,
                account = merchant ?? Account, type = type ?? (refund ? "refund.updated" : "checkout.session.completed"),
                data = new { @object = new { @object = refund ? "refund" : intent ? "payment_intent" : "checkout.session",
                    id = refund ? RefundId : intent ? IntentId : SessionId, metadata = meta, livemode = false } } });
            var ts = (now ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()) + offset;
            var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret ?? TestKey.SigningSecret), Encoding.UTF8.GetBytes($"{ts}.{body}"));
            var req = new HttpRequestMessage(HttpMethod.Post, Hook) { Content = new StringContent(body + (alter ? " " : ""), Encoding.UTF8, "application/json") };
            req.Headers.Add("Stripe-Signature", signature ?? $"t={ts},v1={Convert.ToHexStringLower(hash)}");
            return req;
        }
    }

    static WebApplicationFactory<Program> StripeHost(Phase1ApiFactory f, StripeFixture fixture, TimeProvider? clock = null) =>
        f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:StripeTest", FixtureConfig);
            b.ConfigureServices(s =>
            {
                s.AddSingleton(new StripeTransport(fixture));
                if (clock != null) s.AddSingleton(clock);
            });
        });

    static async Task<JsonObject> Activate(HttpClient owner)
    {
        await ConfigurePayments(owner);
        return await JsonResult(await owner.PostAsJsonAsync(StripeConfig, new { active = true, currencies = new[] { "DKK", "EUR" } }));
    }

    static async Task<JsonObject> StartStripe(HttpClient payer, string url, string currency = "EUR") =>
        await JsonResult(await PayRequest(payer, url, await Status(payer, url), "Checkout", provider: "stripe", currency: currency));

    private sealed class SandboxFactAttribute : FactAttribute
    {
        public SandboxFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("LIGACUP_STRIPE_ACCEPTANCE") != "1")
                Skip = "Opt-in only. Requires a dedicated Stripe test sandbox.";
        }
    }

    [SandboxFact, Trait("Provider", "SQLite"), Trait("Integration", "StripeSandbox")]
    public async Task StripeSandboxCreatesRetrievesAndExpiresOneHostedSession()
    {
        // The isolated factory uses organization 1. Never print keys or Checkout URLs.
        var local = new ConfigurationBuilder().AddUserSecrets<StripeProvider>().Build();
        var entries = StripeTestSettings.Parse(local["Payments:StripeTest"]);
        Assert.True(entries.Length == 1, "Use a single dedicated development sandbox.");
        var k = entries.Single();
        var test = JsonSerializer.Serialize(new[] { new StripeTestSettings { Organization = 1, Account = k.Account,
            SecretKey = k.SecretKey, SigningSecret = k.SigningSecret, Version = k.Version } });
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var host = f.WithWebHostBuilder(b => b.UseSetting("Payments:StripeTest", test));
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await Activate(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var created = await StartStripe(guest, url);
        Assert.True(created["redirect"] != null);
        var read = await Status(guest, url);
        Assert.True(read["redirect"] != null);
        await Pay(guest, url, read, "Cancel", "Cancelled");
    }

    [Fact]
    public void StripeConfigurationIsTestOnlyAndReleaseBound()
    {
        var root = new string('z', 40);
        var file = StripeTestSettings.Seal(FixtureConfig, root, "one");
        Assert.DoesNotContain(TestKey.SecretKey, Encoding.UTF8.GetString(file));
        Assert.ThrowsAny<CryptographicException>(() => StripeTestSettings.Open(file, root, "two"));
        Assert.Equal(TestKey.Account, StripeTestSettings.Open(file, root, "one").Single().Account);
        foreach (var invalid in new[] { "[]", "{}", FixtureConfig.Replace("sk_test_", "sk_live_"),
            FixtureConfig.Replace("whsec_", ""), FixtureConfig.Replace("acct_", "other_") })
            Assert.Throws<InvalidDataException>(() => StripeTestSettings.Parse(invalid));
        foreach (var realm in new[] { "Production", "Staging", "Testing", "Development" })
        {
            var env = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = realm }).Environment;
            using var config = new ConfigurationManager { ["Payments:StripeTest"] = FixtureConfig, ["urls"] = "http://localhost:5099" };
            if (realm is "Production" or "Staging")
            {
                Assert.Throws<InvalidOperationException>(() => PaymentPolicy.Load(env, config));
                continue;
            }
            var policy = PaymentPolicy.Load(env, config);
            if (realm == "Development")
            {
                config["urls"] = "http://0.0.0.0:5099";
                Assert.Throws<InvalidOperationException>(() => PaymentPolicy.Load(env, config));
            }
            var c = policy.CreateStripe(1, 1, new(true, ["EUR"]), DateTime.UtcNow);
            Assert.True(policy.Compatible(c, 1));
            Assert.False(policy.Compatible(c, 2));
            Assert.False(new PaymentPolicy(policy.Realm).Compatible(c, 1));
            c.Mode = MerchantMode.Live;
            Assert.False(policy.Compatible(c, 1));
        }
    }

    [Fact]
    public async Task StripeAbsentOnStagingLeavesOnlySimulationRegistered()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" });
        builder.Services.AddSingleton(new RegistrationLaunch(true, true, true, true));
        builder.Services.AddScoped(_ => new LigaCupContext(new DbContextOptionsBuilder<LigaCupContext>()
            .UseSqlite("Data Source=:memory:").Options));
        builder.AddPayments();
        await using var app = builder.Build();
        app.MapPayments();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var policy = services.GetRequiredService<PaymentPolicy>();
        Assert.Empty(policy.Sandboxes);
        Assert.IsType<SimulatedProvider>(Assert.Single(services.GetServices<IPaymentProvider>()));
        var routes = ((Microsoft.AspNetCore.Routing.IEndpointRouteBuilder)app).DataSources
            .SelectMany(s => s.Endpoints).OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText).ToArray();
        Assert.Contains(policy.Callback, routes);
        Assert.DoesNotContain(routes, path => path!.Contains("stripe", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(routes, path => path!.Contains("vipps", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StripeUnactivatedStandardSandboxRequiresExplicitFlagsAndLocalRealm()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture { ChargesEnabled = false, DetailsSubmitted = false };
        using var host = StripeHost(f, api);
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var policy = services.GetRequiredService<PaymentPolicy>();
        Task<bool> Available(PaymentRealm realm) => new StripeProvider(policy with { Realm = realm },
            services.GetRequiredService<LigaCupContext>(), services.GetRequiredService<StripeTransport>(), TimeProvider.System)
            .Available(policy.Sandboxes.Single(), default);

        Assert.True(await Available(PaymentRealm.Development));
        Assert.False(await Available(PaymentRealm.Staging));
        Assert.False(await Available(PaymentRealm.Production));
        api.ChargesEnabled = true;
        Assert.False(await Available(PaymentRealm.Staging));
        api.ChargesEnabled = null;
        Assert.False(await Available(PaymentRealm.Testing));
        api.ChargesEnabled = false;
        api.DetailsSubmitted = null;
        Assert.False(await Available(PaymentRealm.Testing));
        api.DetailsSubmitted = true;
        Assert.False(await Available(PaymentRealm.Testing));
        api.DetailsSubmitted = false;
        api.AccountType = "express";
        Assert.False(await Available(PaymentRealm.Testing));
        api.AccountType = "standard";
        api.Live = true;
        Assert.False(await Available(PaymentRealm.Testing));
        api.Live = false;
        Assert.Empty(api.Creates);

        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await Activate(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var started = await StartStripe(guest, url);
        Assert.Equal($"https://checkout.stripe.com/c/pay/{api.SessionId}#test", (string?)started["redirect"]);
        api.Redirect = $"https://checkout.stripe.com/g/pay/{api.SessionId}#test";
        Assert.Equal(api.Redirect, (string?)(await Status(guest, url))["redirect"]);
        foreach (var invalid in new[] { $"https://checkout.stripe.com.invalid/g/pay/{api.SessionId}",
            $"http://checkout.stripe.com/g/pay/{api.SessionId}", $"https://user@checkout.stripe.com/g/pay/{api.SessionId}",
            $"https://checkout.stripe.com:8080/g/pay/{api.SessionId}", $"https://checkout.stripe.com/x/pay/{api.SessionId}",
            $"https://checkout.stripe.com/other/../g/pay/{api.SessionId}", $"https://checkout.stripe.com/%67/pay/{api.SessionId}",
            $"https://checkout.stripe.com/g/pay/{api.SessionId}/more", "https://checkout.stripe.com/g/pay/cs_test_another" })
        {
            api.Redirect = invalid;
            Assert.Null((await Status(guest, url))["redirect"]);
        }
        Assert.Single(api.Creates);
    }

    [Fact]
    public async Task StripeIsolatedMerchantsFreeAndMixedFeesAndWrongSigner()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture();
        var other = new StripeTestSettings { Organization = 2, Version = 1, Account = "acct_fixture02",
            SecretKey = "sk_test_" + new string('b', 30), SigningSecret = "whsec_" + new string('c', 30) };
        using var host = f.WithWebHostBuilder(b =>
        {
            b.UseSetting("Payments:StripeTest", JsonSerializer.Serialize(new[] { TestKey, other }));
            b.ConfigureServices(s => s.AddSingleton(new StripeTransport(api)));
        });
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        await Activate(owner);
        await f.InDb(async db =>
        {
            var l = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            db.Add(new ParticipationOffering { ListingId = l.Id, Id = 93, Name = "Free", PricingModel = PricingModel.Free });
            await db.SaveChangesAsync();
        });
        var free = ParticipantPay + await GuestPayment(guest, 93);
        var zero = await Status(guest, free);
        Assert.Equal("Free", (string?)zero["state"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, free, zero, "Checkout", provider: "stripe")).StatusCode);
        Assert.Empty(api.Creates);
        var url = ParticipantPay + await GuestPayment(guest, 91, 92);
        api.Account = other.Account;
        var hidden = await Status(guest, url);
        Assert.Single(hidden["totals"]![0]!["providers"]!.AsArray());
        api.Account = TestKey.Account;
        var open = await StartStripe(guest, url);
        Assert.Equal(12500, (int)open["lines"]![1]!["dueMinor"]!);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, open, "Checkout", provider: "simulation")).StatusCode);
        api.SessionState = "complete";
        api.Intent = "succeeded";
        var wrong = api.Event(merchant: other.Account, secret: other.SigningSecret);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.SendAsync(wrong)).StatusCode);
        await f.InDb(async db => Assert.Empty(await db.Set<PaymentMovement>().ToListAsync()));
        (await guest.SendAsync(api.Event(type: "payment_intent.succeeded"))).EnsureSuccessStatusCode();
        Assert.Equal("PartiallyPaid", (string?)(await Status(guest, url))["state"]);
        Assert.Single(api.Creates);
    }

    [Fact]
    public async Task StripeGuestCheckoutPricesAuthWebhooksAndRefundsUseOneJournal()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture { Amount = 5000 };
        using var host = StripeHost(f, api);
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        using var stranger = host.CreateClient();
        await Activate(owner);
        await Settings(owner, 3);
        var reference = await GuestPayment(guest, 91, 91);
        var url = ParticipantPay + reference;
        var admin = OrganizerPay + reference;
        var due = await Status(guest, url);
        Assert.Equal(2, due["totals"]![0]!["providers"]!.AsArray().Count);
        var stale = due.DeepClone().AsObject();
        stale["revision"] = "invalid";
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, stale, "Checkout", provider: "stripe")).StatusCode);
        var uuid = Guid.NewGuid();
        var started = await JsonResult(await PayRequest(guest, url, due, "Checkout", uuid, provider: "stripe"));
        Assert.Equal("Pending", (string?)started["state"]);
        Assert.StartsWith("https://checkout.stripe.com/c/pay/", (string?)started["redirect"]);
        var form = QueryHelpers.ParseQuery(api.Form);
        Assert.Equal("payment", form["mode"].ToString());
        Assert.Equal("hosted_page", form["ui_mode"].ToString());
        Assert.Equal("hosted_web_0001", form["integration_identifier"].ToString());
        Assert.Equal("false", form["managed_payments[enabled]"].ToString());
        Assert.Equal("false", form["adaptive_pricing[enabled]"].ToString());
        Assert.Equal("card", form["allowed_payment_method_types[0]"].ToString());
        Assert.Equal("automatic", form["payment_intent_data[capture_method]"].ToString());
        Assert.Equal("2500", form["line_items[1][price_data][unit_amount]"].ToString());
        Assert.Equal("http://localhost:4200/payment/" + started["checkout"] + "/return", form["success_url"].ToString());
        Assert.EndsWith("/cancel", form["cancel_url"].ToString());
        Assert.DoesNotContain(reference, api.Form);
        Assert.DoesNotContain("coach", api.Form);
        Assert.DoesNotContain(guest.DefaultRequestHeaders.GetValues("X-Checkout-Access").Single(), api.Form);
        (await PayRequest(guest, url, due, "Checkout", uuid, provider: "stripe")).EnsureSuccessStatusCode();
        Assert.Single(api.Creates);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, due, "Checkout")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(guest, url, started, "Succeed")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        Assert.Null((await Status(owner, admin))["redirect"]);
        api.Intent = "requires_action";
        Assert.Equal("authentication", (string?)(await Status(guest, url))["detail"]);
        api.Intent = "requires_payment_method";
        Assert.Equal("declined", (string?)(await Status(guest, url))["detail"]);
        api.SessionState = "complete";
        api.Intent = "processing";
        Assert.Equal("Pending", (string?)(await Status(guest, url))["state"]);
        api.Intent = "succeeded";
        foreach (var invalid in new[] { api.Event(signature: "invalid"), api.Event(alter: true), api.Event(offset: -302),
            api.Event(offset: 500), api.Event(live: true), api.Event(merchant: "acct_other"), api.Event(type: "customer.created"),
            api.Event(attempt: Guid.NewGuid().ToString("N")) })
            Assert.Equal(HttpStatusCode.BadRequest, (await stranger.SendAsync(invalid)).StatusCode);
        api.LiveResource = true;
        Assert.Equal(HttpStatusCode.Conflict, (await stranger.SendAsync(api.Event())).StatusCode);
        api.LiveResource = false;
        api.WrongAmount = true;
        Assert.Equal(HttpStatusCode.Conflict, (await stranger.SendAsync(api.Event())).StatusCode);
        api.WrongAmount = false;
        await f.InDb(async db => Assert.Empty(await db.Set<PaymentMovement>().ToListAsync()));
        var replies = await Task.WhenAll(stranger.SendAsync(api.Event()), stranger.SendAsync(api.Event()));
        Assert.All(replies, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
        (await stranger.SendAsync(api.Event("evt_late", type: "checkout.session.expired"))).EnsureSuccessStatusCode();
        var paid = await Status(owner, admin);
        Assert.Equal("Paid", (string?)paid["state"]);
        Assert.Equal(5000, (int)paid["totals"]![0]!["capturedMinor"]!);
        var entry = (int)paid["lines"]![1]!["entryId"]!;
        Assert.Equal(HttpStatusCode.Conflict, (await PayRequest(owner, admin, paid, "Refund", entryId: entry, refundMinor: 2501)).StatusCode);
        api.RefundState = "pending";
        var key = Guid.NewGuid();
        var refunds = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => PayRequest(owner, admin, paid, "Refund", key, entryId: entry, refundMinor: 1050)));
        Assert.All(refunds, r => r.EnsureSuccessStatusCode());
        Assert.Single(api.Refunds);
        var pending = await Status(owner, admin);
        Assert.Equal("RefundPending", (string?)pending["state"]);
        Assert.Equal(0, (int)pending["totals"]![0]!["refundedMinor"]!);
        api.RefundState = "failed";
        (await stranger.SendAsync(api.Event("evt_failed", true))).EnsureSuccessStatusCode();
        var failed = await Status(owner, admin);
        Assert.True((bool)failed["refundFailed"]!);
        api.RefundState = "succeeded";
        api.LoseRefund = true;
        var lost = await JsonResult(await PayRequest(owner, admin, failed, "Refund", entryId: entry, refundMinor: 1051));
        Assert.Equal("ReconciliationRequired", (string?)lost["state"]);
        var partial = await Status(owner, admin);
        Assert.Equal(1051, (int)partial["lines"]![1]!["refundedMinor"]!);
        var more = await JsonResult(await PayRequest(owner, admin, partial, "Refund", entryId: entry, refundMinor: 200));
        var all = await Pay(owner, admin, more, "Refund", "Refunded");
        Assert.Equal(5000, (int)all["totals"]![0]!["refundedMinor"]!);
        Assert.Equal(4, api.Refunds.Count);
        await f.InDb(async db =>
        {
            Assert.Equal(2, await db.Set<PaymentMovement>().CountAsync(m => m.Kind == MovementKind.Capture));
            Assert.Equal(3, await db.Set<PaymentEvent>().CountAsync(e => e.EventKey != null && e.EventKey.StartsWith("webhook/")));
            Assert.Empty(await db.Set<SimulatedResult>().ToListAsync());
        });
    }

    [Fact]
    public async Task StripeLostResponseRestartCancellationAndLatePaymentDoNotReclaimCapacity()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture { LoseSession = true };
        var clock = new Clock();
        using var host = StripeHost(f, api, clock);
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        using var waiting = host.CreateClient();
        await Activate(owner);
        await Settings(owner, 1, 3);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        Assert.Equal("ReconciliationRequired", (string?)(await StartStripe(guest, url))["state"]);
        using var restart = StripeHost(f, api, clock);
        using var resumed = restart.CreateClient();
        resumed.DefaultRequestHeaders.Add("X-Checkout-Access", guest.DefaultRequestHeaders.GetValues("X-Checkout-Access"));
        var open = await Status(resumed, url);
        Assert.NotNull(open["redirect"]);
        Assert.Single(api.Creates);
        await Pay(resumed, url, open, "Cancel", "Cancelled");
        Assert.Equal(1, api.Expirations);
        api.SessionState = "open";
        await StartStripe(resumed, url);
        var next = ParticipantPay + await GuestPayment(waiting, 91);
        clock.Now += TimeSpan.FromMinutes(16);
        await Board(owner);
        var id = 0;
        await f.InDb(async db => id = (await db.RegisteredTeams.SingleAsync(e => e.Allocation == AllocationStatus.Offered)).Id);
        (await Decide(waiting, await Access(owner, id), "accept")).EnsureSuccessStatusCode();
        Assert.Equal("Outstanding", (string?)(await Status(waiting, next))["state"]);
        Assert.Equal("Expired", (string?)(await Status(resumed, url))["state"]);
        Assert.Equal(2, api.Expirations);
        api.SessionState = "complete";
        api.Intent = "succeeded";
        (await resumed.SendAsync(api.Event(now: clock.Now.ToUnixTimeSeconds()))).EnsureSuccessStatusCode();
        var late = await Status(resumed, url);
        Assert.Equal("ReconciliationRequired", (string?)late["state"]);
        Assert.Equal(2500, (int)late["lines"]![0]!["capturedMinor"]!);
        Assert.Equal("Expired", (string?)late["lines"]![0]!["allocation"]);
        Assert.Equal(1, (int)(await Board(owner))["metrics"]!["occupied"]!);
    }

    [Fact]
    public async Task StripeStagingGateExceptionRequiresExactCallbackAndStillReachesVerification()
    {
        const string callback = "/api/payments/events/Staging/stripe";
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Staging" });
        builder.WebHost.UseTestServer();
        builder.Services.AddStagingAccess();
        builder.Configuration["StagingAccess:PasswordHash"] = new string('A', 64);
        builder.Configuration["Release:Id"] = "mock";
        await using var app = builder.Build();
        app.UseRouting();
        app.UseStagingAccess(app.Configuration, requiredApiHost: "staging.api.ligacupfodbold.dk");
        app.MapPost(callback, () => Results.BadRequest()).WithMetadata(new PaymentEndpoints.StripeCallback(callback));
        app.MapPost("/api/payments/events/Staging/simulation", () => Results.Ok());
        await app.StartAsync();
        async Task<int> SendGate(string path, string method = "POST", string scheme = "https", string? raw = null)
        {
            var response = await app.GetTestServer().SendAsync(h =>
            {
                h.Request.Scheme = scheme;
                h.Request.Host = new HostString("staging.api.ligacupfodbold.dk");
                h.Request.Path = path;
                h.Request.Method = method;
                h.Features.Get<IHttpRequestFeature>()!.RawTarget = raw ?? path;
            });
            return response.Response.StatusCode;
        }
        Assert.Equal(400, await SendGate(callback));
        Assert.Equal(403, await SendGate(callback, "GET"));
        Assert.Equal(403, await SendGate(callback, scheme: "http"));
        Assert.Equal(403, await SendGate(callback, raw: callback + "?x"));
        foreach (var route in new[] { callback + "/", callback.ToLowerInvariant(), "/api/payments/events/Staging/simulation",
            "/api/admin/payments/configuration", "/", "/api/health" })
            Assert.Equal(403, await SendGate(route));
    }

    [Fact]
    public async Task StripeReplaysOnlyWithinSafeWindowAndNeverTreatsAuthorizationAsCash()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture { HideSession = true, LoseSession = true };
        var clock = new Clock();
        using var host = StripeHost(f, api, clock);
        using var guest = host.CreateClient();
        using var owner = host.CreateClient();
        await Activate(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var unknown = await StartStripe(guest, url);
        Assert.Equal("ReconciliationRequired", (string?)unknown["state"]);
        api.LoseSession = true;
        await Status(guest, url);
        Assert.Equal(2, api.Creates.Count);
        Assert.Single(api.Creates.Distinct());
        clock.Now += TimeSpan.FromHours(25);
        Assert.Equal("ReconciliationRequired", (string?)(await Status(guest, url))["state"]);
        Assert.Equal(2, api.Creates.Count);
        api.HideSession = false;
        api.SessionState = "complete";
        api.Intent = "requires_capture";
        var authorized = await Status(guest, url);
        Assert.Equal(0, (int)authorized["totals"]![0]!["capturedMinor"]!);
        api.Intent = "succeeded";
        Assert.Equal(2500, (int)(await Status(guest, url))["totals"]![0]!["capturedMinor"]!);
        await f.InDb(async db => Assert.Equal(2, await db.Set<PaymentMovement>().CountAsync()));
    }

    [Fact]
    public async Task StripeManualPlayerSnapshotAndFailedCheckoutAllowExplicitRetry()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture { Amount = 12008 };
        using var host = StripeHost(f, api);
        using var owner = host.CreateClient();
        await Activate(owner);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            listing.DefaultPricingModel = PricingModel.PerPlayer;
            listing.DefaultFeeMinor = 1501;
            listing.DefaultSquadLimit = 12;
            await db.SaveChangesAsync();
        });
        var quote = await Management(owner, "/manual/quote", new[] { new { offeringId = 91, playerCount = 8 } });
        var receipt = await JsonResult(await Command(owner, "/manual", new
        {
            contact = new { name = "Test Coach", phone = "12345678", email = "coach@example.test" },
            club = "Test IF", country = "DK", reviewToken = (string)quote["reviewToken"]!,
            teams = new[] { new { offeringId = 91, name = "Blue", playerCount = 8, feeMinor = 1 } }
        }, Guid.NewGuid()));
        await f.InDb(db => db.Listings.Where(l => l.TournamentId == 10).ExecuteUpdateAsync(s => s.SetProperty(l => l.DefaultFeeMinor, 99)));
        var url = OrganizerPay + (string)receipt["reference"]!;
        Assert.NotNull((await StartStripe(owner, url))["redirect"]);
        var form = QueryHelpers.ParseQuery(api.Form);
        Assert.Equal("8", form["line_items[0][quantity]"].ToString());
        Assert.Equal("1501", form["line_items[0][price_data][unit_amount]"].ToString());
        api.SessionState = "complete";
        api.Intent = "requires_payment_method";
        Assert.Equal("Failed", (string?)(await Status(owner, url))["state"]);
        api.SessionState = "open";
        api.Intent = null;
        Assert.NotNull((await StartStripe(owner, url))["redirect"]);
        Assert.Equal(2, api.Creates.Distinct().Count());
    }

    [Fact]
    public async Task StripeIdentityFailureSuspensionAndAuthenticatedReturn()
    {
        var mail = new Capture();
        using var f = new Phase1ApiFactory { AccountCapture = mail };
        await Seed(f);
        var api = new StripeFixture { Account = "acct_different", Currency = "dkk", Amount = 12500 };
        using var host = StripeHost(f, api);
        using var owner = host.CreateClient();
        using var team = host.CreateClient();
        using var other = host.CreateClient();
        await Phase1ApiFactory.Login(owner);
        var config = new { active = true, currencies = new[] { "DKK" } };
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(StripeConfig, config)).StatusCode);
        api.Account = TestKey.Account;
        api.Live = true;
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(StripeConfig, config)).StatusCode);
        api.Live = false;
        var version = (int)(await JsonResult(await owner.PostAsJsonAsync(StripeConfig, config)))["version"]!;
        await Join(team, mail);
        await Join(other, mail, "other@example.test");
        var id = (int)(await team.GetFromJsonAsync<JsonArray>(Account + "/teams"))![0]!["id"]!;
        var receipt = await JsonResult(await Linked(team, id, 92, await Quote(team, 92), Guid.NewGuid()));
        var url = ParticipantPay + (string)receipt["reference"]!;
        var start = await StartStripe(team, url, "DKK");
        Assert.NotNull(start["redirect"]);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        (await owner.PostAsJsonAsync(StripeConfig, new { active = false, config.currencies, version })).EnsureSuccessStatusCode();
        Assert.False((bool)(await Status(team, url))["canAct"]!);
        Assert.Equal(1, api.Expirations);
        api.SessionState = "complete";
        api.Intent = "succeeded";
        (await team.SendAsync(api.Event())).EnsureSuccessStatusCode();
        Assert.Equal(12500, (int)(await Status(team, url))["totals"]![0]!["capturedMinor"]!);
    }
}
