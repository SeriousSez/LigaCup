using LigaCup.API.Endpoints;
using LigaCup.ApplicationService.Payments;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

public static class PaymentEndpoints
{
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
            var participant = limited.MapGroup("/api/payments/{reference}").RequireRateLimiting("registration");
            participant.MapPost("/status", (string reference, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
                => payments.Run(h, reference, null, null, ct));
            participant.MapPost("/command", (string reference, PaymentCommand command, HttpContext h, PaymentWorkflow payments, CancellationToken ct)
                => payments.Run(h, reference, null, command, ct));
        }
        app.MapPost(policy.Callback, Webhook).WithMetadata(new RequestSizeLimitAttribute(8192)).RequireRateLimiting("registration");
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
