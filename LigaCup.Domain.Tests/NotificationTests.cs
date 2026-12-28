using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using LigaCup.API;
using LigaCup.API.Endpoints;
using LigaCup.Domain.Entities;
using LigaCup.Domain.Enums;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace LigaCup.Domain.Tests;

public partial class RegistrationTests
{
    private const string MailAdmin = "/api/admin/organization/notifications/";

    [Fact]
    public async Task OutboxRegistrationDistinguishesOfflineFreeAndWaitingAndOmitsPrivateNotes()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        using var owner = f.CreateClient();
        guest.DefaultRequestHeaders.Add("X-LigaCup-Language", "en");
        await Phase1ApiFactory.Login(owner);
        await Settings(owner, 1, 3);
        await f.InDb(async db =>
        {
            var listing = await db.Listings.SingleAsync(l => l.TournamentId == 10);
            db.Add(new ParticipationOffering { ListingId = listing.Id, Id = 93, Name = "Free", PricingModel = PricingModel.Free });
            await db.SaveChangesAsync();
        });
        await GuestPayment(guest, 91);
        await GuestPayment(guest, 91);
        await GuestPayment(guest, 93);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
        var render = scope.ServiceProvider.GetRequiredService<MailRenderer>();
        var rows = await db.Set<Notification>().OrderBy(n => n.RegistrationId).AsNoTracking().ToListAsync();
        Assert.Equal(3, rows.Count);
        foreach (var n in rows)
        {
            Assert.Equal(MailKind.Registration, n.Kind);
            var message = await render.Render(n, default);
            Assert.NotNull(message);
            Assert.DoesNotContain("Test note", message.Body);
            Assert.DoesNotContain("Outstanding payment", message.Body);
            Assert.DoesNotContain("Place confirmed", message.Body);
            if (n == rows[0]) Assert.Contains("25.00 EUR", message.Body);
            if (n == rows[1]) Assert.Contains("does not guarantee participation", message.Body);
            if (n == rows[2]) Assert.DoesNotContain("TEST PAYMENT", message.Body);
        }
        var entries = await db.RegisteredTeams.OrderBy(t => t.Id).Select(t => t.Id).ToArrayAsync();
        foreach (var (id, action) in new[] { (entries[0], "confirm"), (entries[2], "reject") })
        {
            var detail = await Details(owner, id);
            var key = Guid.NewGuid();
            var decision = new { revision = (string)detail["revision"]!, action, reason = "Private assessment" };
            (await Command(owner, $"/entries/{id}/decision", decision, key)).EnsureSuccessStatusCode();
        }
        var notices = await db.Set<Notification>().AsNoTracking().ToListAsync();
        Assert.Single(notices, n => n.Kind == MailKind.Confirmed);
        var rejected = Assert.Single(notices, n => n.Kind == MailKind.Rejected);
        var rejection = await render.Render(rejected, default);
        Assert.NotNull(rejection);
        Assert.DoesNotContain("Private assessment", rejection.Body);
        Assert.Contains("assesses any refund separately", rejection.Body);
    }

    [Fact]
    public async Task OutboxLeaseFencesWorkersAndDistinguishesBeforeAndAfterSubmission()
    {
        using var f = new Phase1ApiFactory { AccountCapture = new Capture() };
        await Seed(f);
        using var guest = f.CreateClient();
        var key = Guid.NewGuid();
        var quote = await Quote(guest, 91);
        foreach (var _ in Enumerable.Range(0, 2)) (await Submit(guest, quote, key, 91)).EnsureSuccessStatusCode();
        await f.InDb(async db =>
        {
            var n = await db.Set<Notification>().SingleAsync();
            Assert.Equal(MailKind.Registration, n.Kind);
            n.State = MailState.Processing;
            n.Lease = Guid.NewGuid().ToString("N");
            n.LeaseUntilUtc = db.Now().AddMinutes(1);
            await db.SaveChangesAsync();
        });
        async Task<bool> Work()
        {
            using var scope = f.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<MailWorker>().One(default);
        }
        Assert.False(await Work());
        await f.InDb(db => db.Set<Notification>().ExecuteUpdateAsync(s => s.SetProperty(n => n.LeaseUntilUtc, db.Now().AddSeconds(-1))));
        var results = await Task.WhenAll(Work(), Work());
        Assert.Single(results, ran => ran);
        await f.InDb(async db =>
        {
            var n = await db.Set<Notification>().SingleAsync();
            Assert.Equal(MailState.Captured, n.State);
            var attempt = await db.Set<DeliveryAttempt>().SingleAsync();
            Assert.Equal("Capture", attempt.Outcome);
            n.State = MailState.Processing;
            n.Lease = attempt.Id;
            n.LeaseUntilUtc = db.Now().AddSeconds(-1);
            n.Submitting = true;
            attempt.Outcome = null;
            await db.SaveChangesAsync();
        });
        Assert.True(await Work());
        Assert.False(await Work());
        await f.InDb(async db =>
        {
            Assert.Equal(MailState.Uncertain, (await db.Set<Notification>().SingleAsync()).State);
            Assert.Equal("SubmissionInterrupted", (await db.Set<DeliveryAttempt>().SingleAsync()).Outcome);
        });
    }

    [Fact]
    public async Task OutboxPaymentReceiptSurvivesRefundAndIsOnlyVisibleWithCheckoutAuthority()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        (await Command(owner, "/confirmation", new { version = 0, afterPayment = true }, Guid.NewGuid())).EnsureSuccessStatusCode();
        var reference = await GuestPayment(guest, 91);
        var url = ParticipantPay + reference;
        var started = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        var auth = await Pay(guest, url, started, "Authorize", "Authorized");
        Assert.Empty(auth["history"]!.AsArray());
        await f.InDb(async db => Assert.Single(await db.Set<Notification>().ToListAsync()));
        var paid = await Pay(guest, url, auth, "Capture", "Paid");
        var document = paid["history"]![0]!["document"]!;
        Assert.True((bool)document["simulation"]!);
        Assert.Equal("Accepted", (string?)document["lines"]![0]!["status"]);
        var admin = OrganizerPay + reference;
        var state = await Status(owner, admin);
        var partial = await JsonResult(await PayRequest(owner, admin, state, "Refund",
            entryId: (int)state["lines"]![0]!["entryId"]!, refundMinor: 1300));
        Assert.Equal(1200, (int)partial["history"]![0]!["document"]!["netMinor"]!);
        await Pay(owner, admin, partial, "Refund", "Refunded");
        var history = (await Status(guest, url))["history"]!.AsArray();
        Assert.Equal(3, history.Count);
        Assert.True(JsonNode.DeepEquals(document, history.Single(i => !(bool)i!["refund"]!)!["document"]));
        Assert.All(history.Where(i => (bool)i!["refund"]!), i => Assert.Equal((string?)document["reference"], (string?)i!["document"]!["original"]));
        using var stranger = f.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsJsonAsync(url + "/status", new { })).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Equal(3, await db.Set<PaymentReceipt>().CountAsync());
            var messages = await db.Set<Notification>().ToListAsync();
            Assert.Single(messages, n => n.Kind == MailKind.Confirmed);
            Assert.Single(messages, n => n.Kind == MailKind.Payment);
            Assert.Equal(2, messages.Count(n => n.Kind == MailKind.Refund));
            var receipt = await db.Set<PaymentReceipt>().FirstAsync();
            receipt.Snapshot = "{}";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task OutboxProofIsBoundRotatableAndScrubbedOnSupersessionOrExpiry()
    {
        var clock = new Clock();
        using var f = new Phase1ApiFactory { AccountCapture = new Capture() };
        using var host = f.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var client = host.CreateClient();
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LigaCupContext>();
        var proofs = scope.ServiceProvider.GetRequiredService<MailProofs>();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var n = new Notification { Kind = MailKind.Verify, Language = "da", Recipient = Coach, EventKey = "proof-fixture" };
        proofs.Protect(n, token);
        Assert.DoesNotContain(token, n.SealedProof);
        n.Kind = MailKind.Reset;
        Assert.Throws<CryptographicException>(() => proofs.Open(n));
        n.Kind = MailKind.Verify;
        using var rotated = f.WithWebHostBuilder(b => b.UseSetting("MailKeys:Previous", "phase-one-tests-only-signing-key-never-used-outside-tests")
            .UseSetting("MailKeys:Current", Convert.ToHexString(RandomNumberGenerator.GetBytes(32))));
        Assert.True(token == rotated.Services.GetRequiredService<MailProofs>().Open(n));
        n.CreatedUtc = n.NextUtc = db.Now();
        n.ExpiresUtc = db.Now().AddSeconds(30);
        n.ProofDigest = "test-digest";
        db.Add(n);
        await db.SaveChangesAsync();
        await MailEvents.CancelProofs(db, db.Set<Notification>(), default);
        await db.Entry(n).ReloadAsync();
        Assert.Null(n.SealedProof);
        Assert.Equal(MailState.Cancelled, n.State);
        n.State = MailState.Queued;
        proofs.Protect(n, token);
        await db.SaveChangesAsync();
        clock.Now += TimeSpan.FromMinutes(1);
        Assert.True(await scope.ServiceProvider.GetRequiredService<MailWorker>().One(default));
        n = await db.Set<Notification>().AsNoTracking().SingleAsync();
        Assert.Null(n.SealedProof);
        Assert.Equal(MailState.Expired, n.State);
    }

    [Fact]
    public async Task OutboxOwnerRoutesOverrideAndRetryCannotReviveProofOrUncertainSubmission()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var owner = f.CreateClient();
        using var guest = f.CreateClient();
        await Phase1ApiFactory.Login(owner);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(MailAdmin)).StatusCode);
        async Task<int> Contact(string name, bool verified = true)
        {
            var row = await JsonResult(await owner.PostAsJsonAsync("/api/admin/organization/contacts",
                new { email = name + "@example.test", purpose = "Operational", active = true, verified }));
            return (int)row["id"]!;
        }
        Task<HttpResponseMessage> Set(int scope, params int[] ids) =>
            owner.PostAsJsonAsync(MailAdmin + "preferences/" + scope, new { version = 0, language = "en",
                routes = ids.Select(contactId => new { contactId, registrations = true, payments = true }) });
        var a = await Contact("first");
        var b = await Contact("second");
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(0, await Contact("invalid", false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Set(9000, a)).StatusCode);
        (await Set(0, a, b)).EnsureSuccessStatusCode();
        await GuestPayment(guest, 91);
        (await Set(10, b)).EnsureSuccessStatusCode();
        await GuestPayment(guest, 92);
        var history = (await owner.GetFromJsonAsync<JsonObject>(MailAdmin))!["history"]!.ToJsonString();
        Assert.DoesNotContain("@example.test", history);
        Assert.DoesNotContain("sealedProof", history);
        string id = "";
        await f.InDb(async db =>
        {
            var rows = await db.Set<Notification>().Where(n => n.ContactId != null).ToListAsync();
            Assert.Equal(3, rows.Count);
            var selected = Assert.Single(rows, n => n.ContactId == a);
            selected.State = MailState.Failed;
            selected.Failure = "ConnectionFailed";
            id = selected.Id;
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(MailAdmin + id + "/retry", new { })).StatusCode);
        await f.InDb(async db =>
        {
            var selected = await db.Set<Notification>().FirstAsync(n => n.ContactId == b);
            selected.State = MailState.Failed;
            selected.Failure = "Timeout";
            id = selected.Id;
            await db.SaveChangesAsync();
        });
        (await owner.PostAsJsonAsync(MailAdmin + id + "/retry", new { })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync(MailAdmin + id + "/retry", new { })).StatusCode);
    }

    [Fact]
    public async Task OutboxScheduledLookupSettlesInterruptedCaptureAndRejectsReplayAfterRestart()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var clock = new Clock();
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        void Configure(IWebHostBuilder b) => b.UseSetting("Notifications:TriggerKey", key)
            .ConfigureServices(s => s.AddSingleton<TimeProvider>(clock));
        using var host = f.WithWebHostBuilder(Configure);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ConfigurePayments(owner);
        var url = ParticipantPay + await GuestPayment(guest, 91);
        var start = await Pay(guest, url, await Status(guest, url), "Checkout", "Pending");
        await Pay(guest, url, start, "Uncertain", "ReconciliationRequired");
        clock.Now += TimeSpan.FromMinutes(1);
        using var restarted = f.WithWebHostBuilder(Configure);
        using var runner = restarted.CreateClient();
        const string path = "/api/internal/jobs/finance";
        var time = clock.Now.ToUnixTimeSeconds().ToString();
        Assert.Equal(HttpStatusCode.Forbidden, (await runner.PostAsync(path, new ByteArrayContent([]))).StatusCode);
        runner.DefaultRequestHeaders.Add("X-Job-Time", time);
        runner.DefaultRequestHeaders.Add("X-Job-Signature", Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(key), Encoding.ASCII.GetBytes($"LigaCup/jobs/v1\nPOST\n{path}\n{time}"))));
        (await runner.PostAsync(path, new ByteArrayContent([]))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await runner.PostAsync(path, new ByteArrayContent([]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await runner.PostAsync("/api/internal/jobs/mail", new ByteArrayContent([]))).StatusCode);
        await f.InDb(async db =>
        {
            Assert.Single(await db.Set<PaymentReceipt>().ToArrayAsync());
            Assert.Single(await db.Set<Notification>().Where(n => n.Kind == MailKind.Payment).ToArrayAsync());
        });
    }

    [Fact]
    public async Task OutboxRollbackAndPopulatedUpgradeNeverSynthesizeHistoricalMail()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        using var guest = f.CreateClient();
        using var owner = f.CreateClient();
        await ConfigurePayments(owner);
        var reference = await GuestPayment(guest, 91);
        await f.InDb(async db =>
        {
            var grant = (await db.Set<CheckoutRecovery>().SingleAsync()).ContactDigest;
            await db.GetService<IMigrator>().MigrateAsync(db is MySqlLigaCupContext ?
                "20261227153946_UnifiedCheckout" : "20261227153952_UnifiedCheckout");
            var jobs = f.Services.GetRequiredService<NotificationJobs>();
            Assert.False(await jobs.Run("mail", 0, default));
            Assert.False(await jobs.Run("finance", 0, default));
            await db.Database.MigrateAsync();
            Assert.Empty(await db.Set<Notification>().ToListAsync());
            Assert.Equal(grant, (await db.Set<CheckoutRecovery>().AsNoTracking().SingleAsync()).ContactDigest);
            Assert.Equal(reference, (await db.Registrations.SingleAsync()).Reference);
            await using (var tx = await db.BeginWriteAsync())
            {
                var team = await db.RegisteredTeams.Include(t => t.Registration).SingleAsync();
                team.Allocation = AllocationStatus.Accepted;
                await db.SaveChangesAsync();
                Assert.Single(await db.Set<Notification>().ToListAsync());
            }
            db.ChangeTracker.Clear();
            Assert.Empty(await db.Set<Notification>().ToListAsync());
            Assert.Equal(AllocationStatus.Submitted, (await db.RegisteredTeams.SingleAsync()).Allocation);
        });
    }

    [Fact]
    public async Task OutboxScheduledStripeLookupRecordsOneCaptureWithoutBrowserReturn()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new StripeFixture();
        var clock = new Clock();
        using var host = StripeHost(f, api, clock);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await Activate(owner);
        await StartStripe(guest, ParticipantPay + await GuestPayment(guest, 91));
        api.SessionState = "complete";
        api.Intent = "succeeded";
        clock.Now += TimeSpan.FromMinutes(1);
        var jobs = host.Services.GetRequiredService<NotificationJobs>();
        Assert.True(await jobs.Run("finance", 0, default));
        Assert.True(await jobs.Run("finance", 0, default));
        await f.InDb(async db => Assert.Single(await db.Set<PaymentReceipt>().ToArrayAsync()));
    }

    [Fact]
    public async Task OutboxScheduledVippsLookupBacksOffAndRecoversAfterOutage()
    {
        using var f = new Phase1ApiFactory();
        await Seed(f);
        var api = new MtFixture();
        using var host = MtHost(f, api);
        using var owner = host.CreateClient();
        using var guest = host.CreateClient();
        await ActivateMt(owner);
        await StartMt(guest, ParticipantPay + await GuestPayment(guest, 92));
        api.Add("AUTHORIZED");
        api.Offline = true;
        api.Clock.Now += TimeSpan.FromMinutes(1);
        var jobs = host.Services.GetRequiredService<NotificationJobs>();
        Assert.True(await jobs.Run("finance", 0, default));
        api.Offline = false;
        Assert.True(await jobs.Run("finance", 0, default));
        Assert.Empty(api.Captures);
        await f.InDb(async db => Assert.Single(await db.Set<ReconciliationCheck>().ToArrayAsync()));
        api.Clock.Now += TimeSpan.FromMinutes(2);
        Assert.True(await jobs.Run("finance", 0, default));
        Assert.Single(api.Captures);
        await f.InDb(async db => Assert.Single(await db.Set<PaymentReceipt>().ToArrayAsync()));
    }

    [Fact]
    public void OutboxRetriesAreBoundedJitteredAndExpiryAware()
    {
        var now = DateTime.UtcNow;
        var n = new Notification { Kind = MailKind.Reset, EventKey = "fixture", Language = "en", Recipient = Coach };
        for (var i = 1; i < MailWorker.MaximumAttempts; i++)
        {
            n.Attempts = i;
            MailWorker.Result(n, Submission.TemporaryRejection, now);
            Assert.Equal(MailState.RetryScheduled, n.State);
            var seconds = 30 << (i - 1);
            Assert.InRange((n.NextUtc - now).TotalSeconds, seconds, seconds * 1.3);
        }
        n.Attempts++;
        MailWorker.Result(n, Submission.Timeout, now);
        Assert.Equal(MailState.Failed, n.State);
        n.Attempts = 1;
        MailWorker.Result(n, Submission.RecipientRejected, now);
        Assert.Equal(MailState.Failed, n.State);
        n.ExpiresUtc = now.AddSeconds(10);
        MailWorker.Result(n, Submission.ConnectionFailed, now);
        Assert.Equal(MailState.Expired, n.State);
    }
}
