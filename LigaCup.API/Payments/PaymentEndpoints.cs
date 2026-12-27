using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Security;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

public static class PaymentEndpoints
{
    internal sealed record StripeCallback(string Path);
    public static void AddPayments(this WebApplicationBuilder builder)
    {
        var policy = PaymentPolicy.Load(builder.Environment, builder.Configuration);
        builder.Services.AddSingleton(policy);
        builder.Services.AddScoped<PaymentWorkflow>();
        builder.Services.AddScoped<PaymentProviders>();
        if (!policy.CanSimulate) return;
        builder.Services.AddDataProtection();
        builder.Services.AddScoped<SimulatedProvider>();
        builder.Services.AddScoped<IPaymentProvider>(sp => sp.GetRequiredService<SimulatedProvider>());
        if (policy.SalesUnits.Length > 0)
        {
            if (policy.Realm == PaymentRealm.Development)
                builder.Services.AddSingleton(sp => new VippsClient(policy, sp.GetRequiredService<TimeProvider>(),
                    new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false,
                        PooledConnectionLifetime = TimeSpan.FromMinutes(5) }));
            // Testing must inject a fixture. There is deliberately no network transport there.
            builder.Services.AddScoped<VippsProvider>();
            builder.Services.AddScoped<IPaymentProvider>(sp => sp.GetRequiredService<VippsProvider>());
        }
        if (policy.Sandboxes.Length == 0) return;
        builder.Services.AddSingleton(_ => new StripeTransport(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        }));
        builder.Services.AddScoped<StripeProvider>();
        builder.Services.AddScoped<IPaymentProvider>(sp => sp.GetRequiredService<StripeProvider>());
    }

    public static void MapPayments(this WebApplication app)
    {
        var policy = app.Services.GetRequiredService<PaymentPolicy>();
        var launch = app.Services.GetRequiredService<RegistrationLaunch>();
        if (!policy.CanSimulate || !launch.Enabled) return;
        var limited = app.MapGroup("").WithMetadata(new RequestSizeLimitAttribute(8192), launch);
        var config = app.MapGroup("/api/admin/payments/configuration").RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Settings), new RequestSizeLimitAttribute(2048));
        config.MapGet("/", async (LigaCupContext db, CancellationToken ct) =>
        {
            var c = await policy.Latest(db, db.OrganizationScope!.Value, ct);
            return Results.Ok(new { version = c?.Id ?? 0, active = c?.Active ?? false,
                reservationMinutes = c?.ReservationMinutes ?? 15, currencies = c?.Currencies.Split(',') ?? [] });
        });
        config.MapPost("/", async (SimulationSettings input, HttpContext h, LigaCupContext db, CancellationToken ct) =>
        {
            if (launch.Staging && h.Request.Headers.Origin != StagingAccess.WebOrigin) return Results.StatusCode(403);
            var org = db.OrganizationScope!.Value;
            var prior = await policy.Latest(db, org, ct);
            if ((prior?.Id ?? 0) != input.Version) return Results.Conflict();
            var c = policy.Create(org, db.ActorId!.Value, input, db.Now());
            db.Add(c);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { version = c.Id });
        });
        var admin = limited.MapGroup("/api/admin/payments/{slug}/{reference}").RequireAuthorization();
        admin.MapPost("/status", (string slug, string reference, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
            => payments.Run(h, reference, slug, null, ct));
        admin.MapPost("/command", (string slug, string reference, PaymentCommand command, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
            => payments.Run(h, reference, slug, command, ct));
        if (launch.PublicEnabled)
        {
            if (policy.Local && app.Services.GetRequiredService<AccountLaunch>().Local) GuestRecovery.Map(limited);
            var participant = limited.MapGroup("/api/payments/{reference}").RequireRateLimiting("registration");
            participant.MapPost("/status", (string reference, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
                => payments.Run(h, reference, null, null, ct));
            participant.MapPost("/command", (string reference, PaymentCommand command, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
                => payments.Run(h, reference, null, command, ct));
        }
        app.MapPost(policy.Callback, Webhook).WithMetadata(new RequestSizeLimitAttribute(8192)).RequireRateLimiting("registration");
        if (policy.SalesUnits.Length > 0)
        {
            MapSandbox(app, policy, PaymentPolicy.VippsName);
            if (policy.SalesUnits.Any(k => k.WebhookSecret != null))
                app.MapPost(policy.VippsCallback, VippsWebhook).WithMetadata(new RequestSizeLimitAttribute(16384))
                    .ExcludeFromDescription();
        }
        if (policy.Sandboxes.Length > 0)
        {
            app.MapPost(policy.StripeCallback, StripeWebhook).WithMetadata(new RequestSizeLimitAttribute(262144),
                new StripeCallback(policy.StripeCallback)).ExcludeFromDescription();
            MapSandbox(app, policy, PaymentPolicy.StripeName);
        }
    }

    private static void MapSandbox(WebApplication app, PaymentPolicy policy, string name)
    {
        if (!policy.Local) throw new InvalidOperationException("Hosted sandbox disabled.");
        var vipps = name == PaymentPolicy.VippsName;
        bool Missing(int org) => vipps ? policy.Unit(org) == null : policy.Sandbox(org) == null;
        var sandbox = app.MapGroup("/api/admin/payments/configuration/" + name).RequireAuthorization()
            .WithMetadata(new OrganizationPolicy(Permission.Settings, ReadOnly: true), new RequestSizeLimitAttribute(2048));
        sandbox.MapGet("/", async (LigaCupContext db, CancellationToken ct) =>
        {
            var org = db.OrganizationScope!.Value;
            if (Missing(org)) return Results.NotFound();
            var c = await policy.Latest(db, org, ct, name);
            return Results.Ok(new { version = c?.Id ?? 0, active = c?.Active ?? false,
                reservationMinutes = 15, currencies = c?.Currencies.Split(',') ?? (vipps ? ["DKK"] : Array.Empty<string>()) });
        });
        sandbox.MapPost("/", async (SimulationSettings input, HttpContext h, LigaCupContext db,
            AuthService auth, CancellationToken ct) =>
        {
            var org = db.OrganizationScope!.Value;
            if (Missing(org)) return Results.NotFound();
            if (input.Active && !(vipps
                ? await h.RequestServices.GetRequiredService<VippsClient>().Available(policy.Unit(org)!, ct)
                : await h.RequestServices.GetRequiredService<StripeProvider>().Available(policy.Sandbox(org)!, ct)))
                return Results.Conflict();
            await using var tx = await db.BeginWriteAsync(ct);
            if (!await auth.IsSessionValidAsync(h.User, ct) ||
                !await AuthorizationPolicies.AuthorizeAsync(h, db, Permission.Settings) || org != db.OrganizationScope)
                return Results.StatusCode(403);
            var prior = await policy.Latest(db, org, ct, name);
            if ((prior?.Id ?? 0) != input.Version) return Results.Conflict();
            var c = vipps ? policy.CreateVipps(org, db.ActorId!.Value, input, db.Now())
                : policy.CreateStripe(org, db.ActorId!.Value, input, db.Now());
            db.Add(c);
            await db.SaveChangesAsync(ct);
            await tx.CommitOwnedAsync(ct);
            return Results.Ok(new { version = c.Id });
        });
    }

    private static async Task<IResult> VippsWebhook(HttpRequest request, VippsProvider provider,
        PaymentWorkflow payments, PaymentPolicy policy, CancellationToken ct)
    {
        var target = request.HttpContext.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpRequestFeature>()?.RawTarget;
        // In-memory TestServer has no wire request line. Kestrel must supply the exact raw target.
        if (policy.Realm == PaymentRealm.Testing && string.IsNullOrEmpty(target)) target = request.Path.Value;
        if (!policy.Local || request.Method != "POST" || request.PathBase.HasValue || request.QueryString.HasValue ||
            request.Path.Value != policy.VippsCallback || target != policy.VippsCallback) return Results.BadRequest();
        var headers = new Dictionary<string, string>();
        foreach (var name in new[] { "Authorization", "Host", "x-ms-date", "x-ms-content-sha256" })
        {
            if (request.Headers[name] is not { Count: 1 } values) return Results.BadRequest();
            headers[name] = values.ToString();
        }
        var bytes = new byte[16385];
        var length = await request.Body.ReadAtLeastAsync(bytes, bytes.Length, false, ct);
        var hint = provider.Verify(bytes.AsMemory(0, length), headers, target);
        return hint == null ? Results.BadRequest() : await payments.HostedWebhook(hint, ct);
    }

    private static async Task<IResult> StripeWebhook(HttpRequest request, StripeProvider provider,
        PaymentWorkflow payments, PaymentPolicy policy, CancellationToken ct)
    {
        if (request.Path.Value != policy.StripeCallback || request.QueryString.HasValue ||
            !request.Headers.ContainsKey("Stripe-Signature")) return Results.BadRequest();
        var bytes = new byte[262145];
        var length = await request.Body.ReadAtLeastAsync(bytes, bytes.Length, false, ct);
        var headers = new Dictionary<string, string> { ["Stripe-Signature"] = request.Headers["Stripe-Signature"].ToString() };
        var hint = provider.Verify(bytes.AsMemory(0, length), headers, request.Path.Value);
        return hint == null ? Results.BadRequest() : await payments.HostedWebhook(hint, ct);
    }

    private static async Task<IResult> Webhook(HttpRequest request, SimulatedProvider provider, PaymentWorkflow payments,
        LigaCupContext db, CancellationToken ct)
    {
        var bytes = new byte[8193];
        int length = await request.Body.ReadAtLeastAsync(bytes, bytes.Length, false, ct);
        var headers = new Dictionary<string, string> { ["X-Simulation-Signature"] = request.Headers["X-Simulation-Signature"].ToString() };
        var notice = provider.Verify(bytes.AsMemory(0, length), headers, request.Path.Value!);
        if (notice == null)
        {
            request.HttpContext.RequestServices.GetRequiredService<ILogger<PaymentWorkflow>>()
                .LogWarning("Rejected malformed or unauthenticated payment event.");
            return Results.BadRequest();
        }
        var config = await db.Set<PaymentAttempt>().AsNoTracking().Where(a => a.ProviderReference == notice.Reference)
            .Select(a => a.Configuration).SingleOrDefaultAsync(ct);
        if (config == null || config.Merchant != notice.Merchant) return Results.BadRequest();
        var result = await provider.Status(new(config, notice.Reference, notice.OperationKey, notice.Currency,
            notice.AmountMinor, default), ct);
        if (result != notice) return Results.BadRequest();
        await payments.Receive(notice, ct, webhook: true);
        return Results.NoContent();
    }
}
