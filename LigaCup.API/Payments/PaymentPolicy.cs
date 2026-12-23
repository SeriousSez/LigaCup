using System.Text.Json.Serialization;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record SimulationSettings(bool Active, string[] Currencies, int ReservationMinutes = 15, int Version = 0);

public sealed record PaymentPolicy(PaymentRealm Realm)
{
    public const string Simulator = "simulation";
    public bool CanSimulate => Realm is PaymentRealm.Development or PaymentRealm.Testing or PaymentRealm.Staging;
    public string Callback => $"/api/payments/events/{Realm}/{Simulator}";

    public static PaymentPolicy Load(IHostEnvironment host, IConfiguration settings)
    {
        if (!Enum.TryParse<PaymentRealm>(host.EnvironmentName, out var realm) || realm.ToString() != host.EnvironmentName ||
            !Enum.IsDefined(realm)) throw new InvalidOperationException("Unknown payment environment.");
        // No real provider or secret source is installed. Ignore no overlays, including legacy enable flags.
        foreach (var (key, value) in settings.AsEnumerable().Where(p => p.Value != null))
        {
            var root = key.Split(':', '_')[0];
            if (key.Equals("Payments:Enabled", StringComparison.OrdinalIgnoreCase) && bool.TryParse(value, out var enabled) && !enabled) continue;
            if (new[] { "Payments", "Payment", "Stripe", "Vipps", "VippsMobilePay", "MobilePay" }.Contains(root, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unsupported payment configuration.");
        }
        return new(realm);
    }

    public MerchantConfiguration Create(int org, int actor, SimulationSettings input, DateTime now)
    {
        if (!CanSimulate || input.Currencies is not { Length: >= 1 and <= 3 } ||
            input.Currencies.Any(s => s is not ("DKK" or "SEK" or "EUR")) ||
            input.Currencies.Distinct().Count() != input.Currencies.Length || input.ReservationMinutes is < 1 or > 1440)
            throw new RequestValidationException("configuration", "invalid");
        return new()
        {
            OrganizationId = org, ActorId = actor, AtUtc = now, Realm = Realm, Mode = MerchantMode.Simulation,
            Provider = Simulator, Merchant = $"{Realm}/{Simulator}/{org}", Methods = Simulator,
            Currencies = string.Join(',', input.Currencies.Order(StringComparer.Ordinal)),
            ReservationMinutes = input.ReservationMinutes, Callback = Callback, Active = input.Active,
            Onboarding = input.Active ? MerchantStatus.Approved : MerchantStatus.Suspended
        };
    }

    public bool Compatible(MerchantConfiguration c, int org)
    {
        if (!CanSimulate || c.OrganizationId != org || c.Realm != Realm || c.Mode != MerchantMode.Simulation ||
            c.Provider != Simulator || c.Methods != Simulator || c.Merchant != $"{Realm}/{Simulator}/{org}" ||
            c.Callback != Callback || c.CredentialReference != null || c.SigningKeyReference != null ||
            c.ReservationMinutes is < 1 or > 1440 || c.Onboarding != (c.Active ? MerchantStatus.Approved : MerchantStatus.Suspended))
            return false;
        var codes = c.Currencies.Split(',');
        return codes.All(x => x is "DKK" or "SEK" or "EUR") && codes.Length == codes.Distinct().Count();
    }

    public async Task ValidateStore(LigaCupContext db)
    {
        if ((await db.Set<MerchantConfiguration>().AsNoTracking().ToListAsync()).Any(c => !Compatible(c, c.OrganizationId))
            || await db.Set<RegistrationFinance>().AnyAsync(f => f.Realm != Realm)
            || await db.Set<SimulatedResult>().AnyAsync(s => s.Realm != Realm || Realm == PaymentRealm.Production))
            throw new InvalidOperationException("Incompatible payment store.");
    }

    public Task<MerchantConfiguration?> Latest(LigaCupContext db, int org, CancellationToken ct) =>
        db.Set<MerchantConfiguration>().Where(c => c.OrganizationId == org && c.Realm == Realm && c.Provider == Simulator)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);

    public void Guard(MerchantConfiguration c, int org, string currency, string reference)
    {
        if (!Compatible(c, org) || !c.Active || !c.Currencies.Split(',').Contains(currency) ||
            !reference.StartsWith(c.Merchant + "/", StringComparison.Ordinal) ||
            !Guid.TryParseExact(reference.AsSpan(c.Merchant.Length + 1), "N", out _))
            throw new RequestConflictException("paymentUnavailable");
    }
}

public sealed class PaymentProviders(PaymentPolicy policy, IEnumerable<IPaymentProvider> providers)
{
    public static bool Supports(IPaymentProvider provider, PaymentAction action, bool partialRefund) => action switch
    {
        PaymentAction.Checkout => true,
        PaymentAction.Authorize => provider is IAuthorizePayment,
        PaymentAction.Capture => provider is ICapturePayment,
        PaymentAction.Cancel => provider is ICancelPayment,
        PaymentAction.Refund => provider is IRefundPayment refunds && (!partialRefund || refunds.PartialRefunds),
        _ => provider is ISimulatePayment && provider.Mode == MerchantMode.Simulation
    };

    public IPaymentProvider Resolve(PaymentAttempt a, int org)
    {
        var c = a.Configuration;
        policy.Guard(c, org, a.Currency, a.ProviderReference);
        return providers.SingleOrDefault(p => p.Name == c.Provider && p.Mode == c.Mode)
            ?? throw new RequestConflictException("paymentUnavailable");
    }
}
