using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Security;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record PaymentCommand(string Action, string Revision, string? Checkout = null, string? Currency = null,
    string? Provider = null, int? EntryId = null, long? RefundMinor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SimulationMethod = null);

internal sealed class PaymentWorkflow(LigaCupContext db, PaymentPolicy policy, PaymentProviders providers, AuthService auth,
    AccountLaunch accounts, MailEvents eventsWriter)
{
    private sealed record Dispatch(IPaymentProvider Provider, PaymentAction Action, ProviderRequest Request);
    private static RequestConflictException Conflict() => new("paymentUnavailable");

    internal static string HashAccess(string access) =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("checkout/v1/" + access)));

    private static string? GuestDigest(HttpContext context)
    {
        var access = context.Request.Headers["X-Checkout-Access"].ToString();
        return access.Length == 64 && access.All(char.IsAsciiHexDigit)
            ? HashAccess(access) : null;
    }

    public async Task Enroll(TeamRegistration r, HttpContext h, CancellationToken ct)
    {
        if ((await policy.Active(db, r.OrganizationId, ct)).Length == 0) return;
        var f = new RegistrationFinance { Registration = r, RegistrationId = r.Id, Realm = policy.Realm,
            GuestDigest = r.Source == RegistrationSource.Online && r.Entries.All(e => e.SubmittedById == null) ? GuestDigest(h) : null };
        PaymentLedger.Synchronize(f, db.Now(), db.ActorId);
        db.Add(f);
        if (f.GuestDigest != null)
            db.Add(new CheckoutRecovery { RegistrationId = r.Id, ContactDigest = GuestRecovery.Contact(r) });
        await db.SaveChangesAsync(ct);
    }

    private async Task<RegistrationFinance> Access(HttpContext h, string reference, string? slug, CancellationToken ct)
    {
        if (!policy.CanSimulate) throw new KeyNotFoundException();
        var query = PaymentLedger.Books(db).Where(f => f.Realm == policy.Realm && f.Registration.Reference == reference &&
            db.Tournaments.Any(t => t.Id == f.Registration.TournamentId && t.OrganizationId == f.Registration.OrganizationId) &&
            db.Organizations.Any(o => o.Id == f.Registration.OrganizationId && o.IsActive));
        if (slug != null)
        {
            // The editing middleware holds a transaction until the response. Authorize here under
            // each local lock instead so the provider call never runs under that transaction.
            if (!await auth.IsSessionValidAsync(h.User, ct) ||
                !await AuthorizationPolicies.AuthorizeAsync(h, db, Permission.Settings)) throw new UnauthorizedAccessException();
            query = query.Where(f => f.Registration.OrganizationId == db.OrganizationScope &&
                db.Tournaments.Any(t => t.Slug == slug && t.Id == f.Registration.TournamentId));
        }
        else
        {
            query = query.Where(f => f.Registration.Source == RegistrationSource.Online);
            if (GuestDigest(h) is string digest)
            {
                var now = db.Now();
                var grants = db.Set<CheckoutRecovery>();
                query = query.Where(f => f.GuestDigest != null && !f.Registration.Entries.Any(e => e.SubmittedById != null) &&
                    (f.GuestDigest == digest && !grants.Any(g => g.RegistrationId == f.RegistrationId && g.AccessDigest != null) ||
                     grants.Any(g => g.RegistrationId == f.RegistrationId && g.AccessDigest == digest && g.AccessExpiresUtc > now)));
            }
            else
            {
                if (!accounts.Allows(h) || h.User.Identity?.IsAuthenticated != true ||
                    !await auth.IsSessionValidAsync(h.User, ct)) throw new KeyNotFoundException();
                var actor = h.AccountId();
                var memberships = ManagedTeams.Memberships(db, actor).Where(m => m.User.VerifiedUtc != null);
                query = query.Where(f => f.Registration.Entries.Any() && f.Registration.Entries.All(e =>
                    e.SubmittedById == actor && memberships.Any(m => m.ManagedTeamId == e.ManagedTeamId)));
            }
        }
        var book = await query.SingleOrDefaultAsync(ct) ?? throw new KeyNotFoundException();
        if (slug == null && book.GuestDigest != null && GuestDigest(h) != book.GuestDigest)
        {
            var grant = await db.Set<CheckoutRecovery>().FindAsync([book.RegistrationId], ct);
            if (grant?.ContactDigest != GuestRecovery.Contact(book.Registration)) throw new KeyNotFoundException();
        }
        foreach (var a in book.Attempts) providers.Resolve(a, book.Registration.OrganizationId);
        return book;
    }

    private async Task Refresh(RegistrationFinance f, CancellationToken ct)
    {
        var now = db.Now();
        var l = await CommercialEndpoints.Listings(db).SingleAsync(l => l.TournamentId == f.Registration.TournamentId
            && l.Tournament.OrganizationId == f.Registration.OrganizationId, ct);
        await CategoryCapacity.Reconcile(db, l, now, ct);
        PaymentLedger.Synchronize(f, now, db.ActorId);
        await db.SaveChangesAsync(ct);
    }

    private Dispatch Work(RegistrationFinance f, PaymentAttempt a, PaymentOperation op,
        MerchantConfiguration? current, string? eventResource = null)
    {
        var provider = providers.Resolve(a, f.Registration.OrganizationId);
        var action = op.Action;
        var hosted = a.Configuration.Mode == MerchantMode.Sandbox;
        var cancel = hosted ? a.Operations.SingleOrDefault(o => o.Action == PaymentAction.Cancel) : null;
        // Expiring a hosted session is a separate idempotent request. Its response,
        // including a concurrent capture, always settles the original checkout.
        if (hosted && action is PaymentAction.Cancel or PaymentAction.Capture)
            op = a.Operations.Single(o => o.Action == PaymentAction.Checkout);
        var close = cancel != null || a.OpenRegistrationId == null || current?.Id != a.ConfigurationId;
        var lines = a.Allocations.OrderBy(p => p.ObligationId).Select((p, index) =>
        {
            var o = f.Obligations.Single(o => o.Id == p.ObligationId);
            var whole = p.AmountMinor == o.Amount && p.AmountMinor % o.UnitPriceMinor == 0;
            var label = whole ? o.PricingModel == PricingModel.PerPlayer ? "player fee" : "team fee" : "balance";
            return new CheckoutLine($"LIGA CUP · Team {index + 1} · {label}",
                whole ? o.UnitPriceMinor : p.AmountMinor, whole ? checked((int)(p.AmountMinor / o.UnitPriceMinor)) : 1);
        }).ToArray();
        return new(provider, action, new(a.Configuration, a.ProviderReference, op.ProviderKey, a.Currency, op.AmountMinor, a.ExpiresUtc)
        {
            Action = op.Action, CreatedUtc = op.CreatedUtc, Resource = a.Resource(op), EventResource = eventResource,
            CheckoutToken = a.CheckoutToken, Lines = lines, CloseSession = close, CancelKey = cancel?.ProviderKey,
            CaptureKey = hosted ? a.Operations.SingleOrDefault(o => o.Action == PaymentAction.Capture)?.ProviderKey : null,
            PaymentAmountMinor = a.AmountMinor,
            RefundedMinor = a.Movements.Where(m => m.Kind == MovementKind.Refund).Sum(m => m.AmountMinor),
            AllowRetry = eventResource == null && current?.Merchant == a.Configuration.Merchant &&
                (op.Action == PaymentAction.Refund || !close),
            Capture = hosted && op.Action == PaymentAction.Refund
                ? a.Movements.First(m => m.Kind == MovementKind.Capture).TransactionReference : null
        });
    }

    private async Task<Dispatch?> Prepare(HttpContext h, string reference,
        string? slug, PaymentCommand? command, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.BeginWriteAsync(ct);
        var f = await Access(h, reference, slug, ct);
        await Refresh(f, ct);
        var configs = await policy.Active(db, f.Registration.OrganizationId, ct);
        var pending = f.Attempts.SingleOrDefault(a => a.Unresolved);
        if (command == null)
        {
            await tx.CommitOwnedAsync(ct);
            return pending == null ? null : Work(f, pending, pending.Operations.First(o => o.CompletedUtc == null),
                configs.SingleOrDefault(c => c.Provider == pending.Configuration.Provider));
        }

        if (!Guid.TryParseExact(h.Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty ||
            !Enum.TryParse<PaymentAction>(command.Action, out var action) || action.ToString() != command.Action ||
            !Enum.IsDefined(action)) throw new RequestValidationException("operation", "invalid");
        var admin = slug != null;
        if (!admin && action == PaymentAction.Refund) throw new UnauthorizedAccessException();
        if (admin && action != PaymentAction.Refund && f.Registration.Source != RegistrationSource.Manual)
            throw new UnauthorizedAccessException();
        int? actor = admin || f.GuestDigest == null ? h.AccountId() : null;
        var fingerprint = PaymentLedger.Digest(new { command, actor, admin });
        var requestKey = key.ToString("N");
        var replay = f.Attempts.SelectMany(a => a.Operations).SingleOrDefault(o => o.RequestKey == requestKey);
        if (replay != null)
        {
            if (replay.Fingerprint != fingerprint) throw Conflict();
            await tx.CommitOwnedAsync(ct);
            return null;
        }
        if (pending != null && !(action == PaymentAction.Cancel && pending.CheckoutToken == command.Checkout &&
            pending.Configuration.Mode == MerchantMode.Sandbox && pending.Operations.All(o => o.Action == PaymentAction.Checkout)) ||
            command.Revision != PaymentSummary.Revision(f, configs)) throw Conflict();

        var now = db.Now();
        PaymentAttempt attempt;
        MerchantConfiguration current;
        if (action == PaymentAction.Checkout)
        {
            current = configs.SingleOrDefault(c => c.Provider == command.Provider) ?? throw Conflict();
            if (command.Currency == null || command.Checkout != null) throw Conflict();
            attempt = PaymentLedger.Reserve(f, current, command.Currency, now);
            if (current.Provider == PaymentPolicy.StripeName && !StripeProvider.SupportsAmount(attempt.Currency, attempt.AmountMinor))
                throw Conflict();
            if (current.Provider == PaymentPolicy.VippsName && !VippsProvider.SupportsAmount(attempt.Currency, attempt.AmountMinor))
                throw Conflict();
        }
        else
        {
            attempt = f.Attempts.SingleOrDefault(a => a.CheckoutToken == command.Checkout) ?? throw Conflict();
            current = configs.SingleOrDefault(c => c.Provider == attempt.Configuration.Provider) ?? throw Conflict();
            if (command.Provider != null || command.Currency != null || !PaymentTransitions.Allowed(attempt.State, action) ||
                attempt.ReviewReason == "refundReversed" ||
                current.Merchant != attempt.Configuration.Merchant || !current.Currencies.Split(',').Contains(attempt.Currency) ||
                action != PaymentAction.Refund && (attempt.OpenRegistrationId == null || attempt.ExpiresUtc <= now ||
                    attempt.ConfigurationId != current.Id || attempt.ReviewReason != null)) throw Conflict();
        }

        if (command.SimulationMethod is string method)
        {
            if (action != PaymentAction.Checkout || current.Provider != PaymentPolicy.Simulator ||
                !PaymentSummary.SimulationMethods(attempt.Currency, attempt.AmountMinor).Contains(method)) throw Conflict();
            attempt.Record(now, "simulation:" + method);
        }

        long amount = attempt.AmountMinor;
        int? obligation = null;
        if (action == PaymentAction.Refund)
        {
            if (command.EntryId.HasValue)
                obligation = f.Obligations.SingleOrDefault(o => o.RegisteredTeamId == command.EntryId)?.Id ?? throw Conflict();
            var available = attempt.Refundable(obligation);
            amount = command.RefundMinor ?? available;
            if (amount < 1 || amount > available || command.EntryId == null && amount != available) throw Conflict();
        }
        else if (command.RefundMinor != null || command.EntryId != null) throw Conflict();
        var op = new PaymentOperation
        {
            RegistrationId = f.RegistrationId, Action = action, CreatedUtc = now, RequestKey = requestKey,
            Fingerprint = fingerprint, ActorId = actor, AmountMinor = amount, ObligationId = obligation,
            ProviderKey = $"{current.Merchant}/{Guid.NewGuid():N}"
        };
        attempt.Operations.Add(op);
        attempt.Record(now, "requested:" + action);
        var work = Work(f, attempt, op, current);
        if (!PaymentProviders.Supports(work.Provider, action, amount != attempt.AmountMinor)) throw Conflict();
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
        return work;
    }

    public async Task<IResult> Run(HttpContext h, string reference, string? slug, PaymentCommand? command, CancellationToken ct)
    {
        try
        {
            var work = await Prepare(h, reference, slug, command, ct);
            PaymentNotice? result = null;
            if (work != null)
            {
                db.ChangeTracker.Clear();
                try
                {
                    var r = work.Request;
                    result = (command, work.Provider, work.Action) switch
                    {
                        (null, IReconcilePayment p, _) => await p.Reconcile(r, ct),
                        (null, var p, _) => await p.Status(r, ct),
                        (_, var p, PaymentAction.Checkout) => await p.CreateCheckout(r, ct),
                        (_, IAuthorizePayment p, PaymentAction.Authorize) => await p.Authorize(r, ct),
                        (_, ICapturePayment p, PaymentAction.Capture) => await p.Capture(r, ct),
                        (_, ICancelPayment p, PaymentAction.Cancel) => await p.Cancel(r, ct),
                        (_, IRefundPayment p, PaymentAction.Refund) => await p.Refund(r, ct),
                        (_, ISimulatePayment p, var outcome) when policy.CanSimulate => await p.Simulate(r, outcome, ct),
                        _ => throw Conflict()
                    };
                }
                catch (Exception ex) when (ex is TimeoutException or HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
                {
                    result = null; // Outstanding intent blocks all financial mutations until authoritative recovery.
                }
                if (result != null)
                {
                    await Receive(result, ct);
                    result = await FollowUp(result, ct);
                }
            }
            db.ChangeTracker.Clear();
            await using var tx = await db.BeginWriteAsync(ct);
            var f = await Access(h, reference, slug, ct);
            await Refresh(f, ct);
            var configs = await policy.Active(db, f.Registration.OrganizationId, ct);
            var publicSlug = await db.PublishedTournaments.Where(t => t.Id == f.Registration.TournamentId).Select(t => t.Slug).SingleOrDefaultAsync(ct);
            var availability = new Dictionary<int, string>();
            if (publicSlug != null && f.Registration.Entries.Any(e => e.Allocation == AllocationStatus.Expired))
            {
                var listing = await CommercialEndpoints.Listings(db).SingleAsync(l => l.TournamentId == f.Registration.TournamentId, ct);
                var counts = await CategoryCapacity.Read(db, listing.Offerings.Select(o => o.Id).ToArray(), db.Now(), ct);
                foreach (var e in f.Registration.Entries.Where(e => e.Allocation == AllocationStatus.Expired))
                {
                    if (listing.Offerings.FirstOrDefault(o => o.Id == e.OfferingId) is not { } category) continue;
                    var (status, wait) = counts.GetValueOrDefault(category.Id).Next(category, listing, db.Now());
                    availability[e.Id] = wait ? "Waiting" : status.ToString();
                }
            }
            var documents = await ReceiptData.ForRegistration(db, f.RegistrationId, ct);
            await tx.CommitOwnedAsync(ct);
            var unavailable = new HashSet<int>();
            if (f.Obligations.Any(o => f.Due(o) > 0) && !f.Attempts.Any(a => a.OpenRegistrationId != null || a.Unresolved))
                foreach (var c in configs)
                {
                    var available = c.Provider switch
                    {
                        PaymentPolicy.StripeName => await h.RequestServices.GetRequiredService<StripeProvider>()
                            .Available(policy.Keys(c)!, ct),
                        PaymentPolicy.VippsName => await h.RequestServices.GetRequiredService<VippsClient>()
                            .Available(policy.UnitKeys(c)!, ct),
                        _ => true
                    };
                    if (!available) unavailable.Add(c.Id);
                }
            return Results.Ok(PaymentSummary.View(f, configs, slug != null, result, unavailable, db.Now(), publicSlug, availability, accounts.Local && accounts.Enabled, documents));
        }
        catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
    }

    // A scheduled lookup selects one persisted attempt, never a caller-supplied merchant or amount.
    internal async Task<bool> Reconcile(int id, CancellationToken ct)
    {
        Dispatch? work = null;
        db.ChangeTracker.Clear();
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(f => f.Realm == policy.Realm &&
                f.Attempts.Any(a => a.Id == id) &&
                db.Organizations.Any(o => o.Id == f.Registration.OrganizationId && o.IsActive) &&
                db.Tournaments.Any(t => t.Id == f.Registration.TournamentId && t.OrganizationId == f.Registration.OrganizationId), ct);
            if (f == null) return false;
            var a = f.Attempts.Single(a => a.Id == id);
            var org = f.Registration.OrganizationId;
            providers.Resolve(a, org);
            await Refresh(f, ct);
            var op = a.Operations.Where(o => o.CompletedUtc == null).MinBy(o => o.Id);
            if (op != null)
            {
                var current = (await policy.Active(db, org, ct)).SingleOrDefault(c => c.Provider == a.Configuration.Provider);
                work = Work(f, a, op, current);
            }
            await tx.CommitOwnedAsync(ct);
        }
        if (work == null) return true;
        db.ChangeTracker.Clear();
        var result = work.Provider is IReconcilePayment p
            ? await p.Reconcile(work.Request, ct) : await work.Provider.Status(work.Request, ct);
        if (result == null) return false;
        await Receive(result, ct);
        await FollowUp(result, ct);
        return !await db.Set<PaymentOperation>().AnyAsync(o => o.AttemptId == id && o.CompletedUtc == null, ct);
    }

    // Re-read under the allocation writer after the authorization commit. Only the
    // request that creates the child intent dispatches it. All others retrieve.
    private async Task<PaymentNotice?> FollowUp(PaymentNotice notice, CancellationToken ct)
    {
        if (notice.Provider != PaymentPolicy.VippsName ||
            notice.State is not (PaymentState.Pending or PaymentState.Authorized) || notice.Detail == "refundPending")
            return notice;
        Dispatch work;
        db.ChangeTracker.Clear();
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            var f = await PaymentLedger.Books(db).SingleAsync(f => f.Realm == policy.Realm &&
                f.Attempts.Any(a => a.ProviderReference == notice.Reference), ct);
            var a = f.Attempts.Single(a => a.ProviderReference == notice.Reference);
            await Refresh(f, ct);
            var org = f.Registration.OrganizationId;
            var current = (await policy.Active(db, org, ct)).SingleOrDefault(c => c.Provider == notice.Provider);
            var cancel = a.OpenRegistrationId == null || current?.Id != a.ConfigurationId;
            if (current?.Merchant != a.Configuration.Merchant ||
                !a.Operations.Any(o => o.Action == PaymentAction.Checkout && o.CompletedUtc == null) ||
                a.Operations.Any(o => o.Action == PaymentAction.Cancel) ||
                a.Operations.Any(o => o.Action == PaymentAction.Capture) &&
                    !(cancel && (notice.Detail == "captureFailed" || a.Events.Any(e => e.Outcome == "captureFailed"))) ||
                !cancel && (notice.State != PaymentState.Authorized || a.State != PaymentState.Authorized || a.ReviewReason != null))
            {
                await tx.CommitOwnedAsync(ct);
                return notice;
            }
            var action = cancel ? PaymentAction.Cancel : PaymentAction.Capture;
            var op = new PaymentOperation
            {
                RegistrationId = f.RegistrationId, Action = action, CreatedUtc = db.Now(), RequestKey = Guid.NewGuid().ToString("N"),
                Fingerprint = PaymentLedger.Digest(new { a.ProviderReference, action }), AmountMinor = a.AmountMinor,
                ProviderKey = $"{current.Merchant}/{Guid.NewGuid():N}"
            };
            a.Operations.Add(op);
            a.Record(op.CreatedUtc, "requested:" + action);
            work = Work(f, a, op, current);
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
        }
        try
        {
            var result = work.Action == PaymentAction.Capture
                ? await ((ICapturePayment)work.Provider).Capture(work.Request, ct)
                : await ((ICancelPayment)work.Provider).Cancel(work.Request, ct);
            await Receive(result, ct);
            return result;
        }
        catch (TimeoutException) { return null; }
    }

    internal async Task<IResult> HostedWebhook(PaymentNotice hint, CancellationToken ct)
    {
        Dispatch work;
        await using (var tx = await db.BeginWriteAsync(ct))
        {
            var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(f => f.Realm == policy.Realm &&
                f.Attempts.Any(a => a.ProviderReference == hint.Reference), ct);
            var a = f?.Attempts.SingleOrDefault(a => a.ProviderReference == hint.Reference);
            var vipps = hint.Provider == PaymentPolicy.VippsName;
            var op = a?.Operations.SingleOrDefault(o => vipps && hint.OperationKey.Length == 0
                ? o.Action == PaymentAction.Checkout : o.ProviderKey == hint.OperationKey);
            if (f == null || a == null || op == null || op.Action is not (PaymentAction.Checkout or PaymentAction.Refund) ||
                vipps && (hint.VerifiedCredentials?.Contains(a.Configuration.CredentialReference!) != true ||
                    (op.Action == PaymentAction.Refund) != (hint.OperationKey.Length > 0)) ||
                a.Configuration.Merchant != hint.Merchant || a.Configuration.Provider != hint.Provider ||
                a.Configuration.Mode != MerchantMode.Sandbox || hint.Realm != policy.Realm) return Results.BadRequest();
            var current = (await policy.Active(db, f.Registration.OrganizationId, ct)).SingleOrDefault(c => c.Provider == hint.Provider);
            work = Work(f, a, op, current, hint.TransactionReference);
            if (a.Events.Any(e => e.EventKey == ReceiptKey(hint.EventKey))) return Results.NoContent();
            await tx.CommitOwnedAsync(ct);
        }
        db.ChangeTracker.Clear();
        try
        {
            var result = await work.Provider.Status(work.Request, ct);
            if (result == null) return Results.StatusCode(503);
            await Receive(result, ct, webhook: true, delivery: hint.EventKey);
            await FollowUp(result, ct);
            return Results.NoContent();
        }
        catch (Exception ex) when (ex is TimeoutException or HttpRequestException or TaskCanceledException)
        { return Results.StatusCode(503); }
    }

    // Called only for a newly posted capture, under the same writer lock. No scan of prior payments.
    private async Task ConfirmPaidPlaces(RegistrationFinance f, PaymentAttempt paid, DateTime now, CancellationToken ct)
    {
        var r = f.Registration;
        if (paid.ExpiresUtc <= now || f.Attempts.Any(a => a.Unresolved || a.ReviewReason != null) ||
            !await db.Set<RegistrationConfirmation>().AnyAsync(p => p.TournamentId == r.TournamentId && p.AfterPayment, ct) ||
            !await db.PublishedTournaments.AnyAsync(t => t.Id == r.TournamentId && t.OrganizationId == r.OrganizationId, ct)) return;
        var listing = await CommercialEndpoints.Listings(db).SingleAsync(l => l.TournamentId == r.TournamentId, ct);
        var counts = await CategoryCapacity.Read(db, listing.Offerings.Select(o => o.Id).ToArray(), now, ct);
        foreach (var o in f.Obligations.Where(o => paid.Allocations.Any(p => p.ObligationId == o.Id)))
        {
            var team = r.Entries.Single(e => e.Id == o.RegisteredTeamId);
            if (!PaymentLedger.Allocated(team) || team.Allocation != AllocationStatus.Submitted || team.SportingTeamId != null ||
                o.Amount <= 0 || f.Due(o) != 0 || f.Total(o, MovementKind.Capture) - f.Total(o, MovementKind.Refund) != o.Amount)
                continue;
            var category = listing.Offerings.SingleOrDefault(c => c.Id == team.OfferingId);
            // The submission already occupies its place. Do not request one more or take one from the queue.
            if (category == null || category.Availability(listing, true, now, counts.GetValueOrDefault(category.Id).Used, 0)
                != RegistrationAvailability.Open || team.CurrentPlayers > category.MaxPlayers(listing)) continue;
            CategoryCapacity.Transition(team, AllocationStatus.Accepted, now, "confirmedAfterPayment");
        }
    }

    private static string ReceiptKey(string id) => "webhook/" + PaymentLedger.Digest(id);

    public async Task Receive(PaymentNotice notice, CancellationToken ct, bool webhook = false, string? delivery = null)
    {
        if (!policy.CanSimulate || notice.Realm != policy.Realm) throw Conflict();
        db.ChangeTracker.Clear();
        await using var tx = await db.BeginWriteAsync(ct);
        var f = await PaymentLedger.Books(db).SingleOrDefaultAsync(f => f.Realm == policy.Realm &&
            f.Attempts.Any(a => a.ProviderReference == notice.Reference), ct) ?? throw new KeyNotFoundException();
        var a = f.Attempts.Single(a => a.ProviderReference == notice.Reference);
        var op = a.Operations.SingleOrDefault(o => o.ProviderKey == notice.OperationKey) ?? throw Conflict();
        providers.Resolve(a, f.Registration.OrganizationId);
        if (notice.Merchant != a.Configuration.Merchant || notice.Provider != a.Configuration.Provider) throw Conflict();
        var events = db.Set<PaymentEvent>().Where(e => e.AttemptId == a.Id);
        var handled = await events.AnyAsync(e => e.EventKey == notice.EventKey, ct);
        if (webhook)
        {
            var receiptKey = ReceiptKey(delivery ?? notice.EventKey);
            if (await events.AnyAsync(e => e.EventKey == receiptKey, ct)) return;
            a.Record(db.Now(), handled ? "webhookAlreadyApplied" : "webhookVerified", receiptKey);
        }
        else if (handled) return;
        var now = db.Now();
        var previous = a.Movements.Select(m => m.Id).ToArray();
        var priorReview = a.ReviewReason;
        var wasPaid = a.Movements.Any(m => m.Kind == MovementKind.Capture);
        if (!handled) PaymentTransitions.Apply(f, a, op, notice, now);
        if (!wasPaid && a.State == PaymentState.Paid && a.Movements.Any(m => m.Kind == MovementKind.Capture))
        {
            await db.SaveChangesAsync(ct);
            await ConfirmPaidPlaces(f, a, now, ct);
        }
        await db.SaveChangesAsync(ct);
        await Refresh(f, ct);
        await ReceiptData.Record(db, f, a, previous, eventsWriter, ct);
        if (priorReview == null && a.ReviewReason != null)
            await eventsWriter.Registration(db, f.Registration, MailKind.Review, $"review/{a.Id}/{a.Events.Max(e => e.Id)}", ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitOwnedAsync(ct);
    }
}
