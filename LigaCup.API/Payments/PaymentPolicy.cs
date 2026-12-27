using System.Text.Json.Serialization;
using LigaCup.ApplicationService.Payments;
using LigaCup.ApplicationService.Services;
using LigaCup.Domain.Entities;
using LigaCup.Infrastructure;
using LigaCup.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;

namespace LigaCup.API.Payments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record SimulationSettings(bool Active, string[] Currencies, int ReservationMinutes = 15, int Version = 0);

public sealed record PaymentPolicy(PaymentRealm Realm)
{
    public const string Simulator = "simulation";
    public const string StripeName = "stripe";
    public const string VippsName = "vipps";
    internal bool Local => Realm is PaymentRealm.Development or PaymentRealm.Testing;
    internal VippsTestSettings[] SalesUnits { get; private init; } = [];
    internal string VippsCallback => $"/api/payments/events/{Realm}/vipps";
    internal StripeTestSettings[] Sandboxes { get; private init; } = [];
    internal string ReturnOrigin { get; private init; } = "";
    internal string StripeCallback => $"/api/payments/events/{Realm}/stripe";
    public bool CanSimulate => Realm is PaymentRealm.Development or PaymentRealm.Testing or PaymentRealm.Staging;
    public string Callback => $"/api/payments/events/{Realm}/{Simulator}";

    public static PaymentPolicy Load(IHostEnvironment host, IConfiguration settings)
    {
        if (!Enum.TryParse<PaymentRealm>(host.EnvironmentName, out var realm) || realm.ToString() != host.EnvironmentName ||
            !Enum.IsDefined(realm)) throw new InvalidOperationException("Unknown payment environment.");
        var local = realm is PaymentRealm.Development or PaymentRealm.Testing;
        foreach (var (key, value) in settings.AsEnumerable().Where(p => p.Value != null))
        {
            var root = key.Split(':', '_')[0];
            if (value == "" && key.Equals("Payments", StringComparison.OrdinalIgnoreCase)) continue;
            if (local && key.Equals("Payments:StripeTest", StringComparison.OrdinalIgnoreCase)) continue;
            if (local && key.Equals("Payments:VippsTest", StringComparison.OrdinalIgnoreCase)) continue;
            if (key.Equals("Payments:Enabled", StringComparison.OrdinalIgnoreCase) && bool.TryParse(value, out var enabled) && !enabled) continue;
            if (new[] { "Payments", "Payment", "Stripe", "Vipps", "VippsMobilePay", "MobilePay" }.Contains(root, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Unsupported payment configuration.");
        }
        var file = Path.Combine(AppContext.BaseDirectory, StripeTestSettings.FileName);
        if (!local && File.Exists(file)) throw new InvalidOperationException("Hosted sandbox disabled.");
        var keys = local ? StripeTestSettings.Parse(settings["Payments:StripeTest"]) : [];
        var units = local ? VippsTestSettings.Parse(settings["Payments:VippsTest"]) : [];
        var external = keys.Length > 0 || units.Length > 0;
        var origin = local ? settings["Cors:AllowedOrigins:0"] ?? "http://localhost:4200" : StagingAccess.WebOrigin;
        if (external && (!Uri.TryCreate(origin, UriKind.Absolute, out var web) ||
            units.Length > 0 && web.Scheme != "https" ||
            web.Scheme is not ("http" or "https") || !web.IsLoopback || web.UserInfo != "" ||
            origin != web.GetLeftPart(UriPartial.Authority)))
            throw new InvalidOperationException("Sandbox requires a loopback web origin.");
        if (realm == PaymentRealm.Development && external &&
            (settings["urls"]?.Split(';') is not { Length: > 0 } bindings ||
             bindings.Any(b => !Uri.TryCreate(b, UriKind.Absolute, out var u) || !u.IsLoopback)))
            throw new InvalidOperationException("Sandbox development requires loopback API bindings.");
        return new(realm) { Sandboxes = keys, SalesUnits = units, ReturnOrigin = origin };
    }

    internal VippsTestSettings? Unit(int org) => Local
        ? SalesUnits.Where(k => k.Organization == org).MaxBy(k => k.Version) : null;

    internal string Merchant(VippsTestSettings key) => $"{Realm}/vipps/{key.Organization}/{key.Msn}";
    internal VippsTestSettings? UnitKeys(MerchantConfiguration c) => Local ? SalesUnits.SingleOrDefault(k =>
        c.OrganizationId == k.Organization && c.Merchant == Merchant(k) &&
        c.CredentialReference == $"{c.Merchant}/{k.Version}/api" &&
        c.SigningKeyReference == (k.WebhookSecret == null ? null : $"{c.Merchant}/{k.Version}/webhook")) : null;

    internal MerchantConfiguration CreateVipps(int org, int actor, SimulationSettings input, DateTime now)
    {
        var key = Unit(org) ?? throw new RequestConflictException("paymentUnavailable");
        if (input.Currencies is not ["DKK"] || input.ReservationMinutes != 15)
            throw new RequestValidationException("configuration", "invalid");
        var c = Create(org, actor, input, now);
        c.Provider = VippsName;
        c.Mode = MerchantMode.Sandbox;
        c.Merchant = Merchant(key);
        c.Methods = "WALLET";
        c.Callback = VippsCallback;
        c.CredentialReference = $"{c.Merchant}/{key.Version}/api";
        c.SigningKeyReference = key.WebhookSecret == null ? null : $"{c.Merchant}/{key.Version}/webhook";
        return c;
    }

    internal StripeTestSettings? Sandbox(int org) => Sandboxes.Where(k => k.Organization == org).MaxBy(k => k.Version);

    internal StripeTestSettings? Keys(MerchantConfiguration c) => Sandboxes.SingleOrDefault(k =>
        k.Organization == c.OrganizationId && c.Merchant == $"{Realm}/stripe/{k.Organization}/{k.Account}" &&
        c.CredentialReference == $"{c.Merchant}/{k.Version}/api" && c.SigningKeyReference == $"{c.Merchant}/{k.Version}/webhook");

    internal MerchantConfiguration CreateStripe(int org, int actor, SimulationSettings input, DateTime now)
    {
        var key = Sandbox(org) ?? throw new RequestConflictException("paymentUnavailable");
        var c = Create(org, actor, input, now);
        c.Provider = StripeName;
        c.Mode = MerchantMode.Sandbox;
        c.Merchant = $"{Realm}/stripe/{org}/{key.Account}";
        c.Methods = "card";
        c.Callback = StripeCallback;
        c.ReservationMinutes = 15;
        c.CredentialReference = $"{c.Merchant}/{key.Version}/api";
        c.SigningKeyReference = $"{c.Merchant}/{key.Version}/webhook";
        return c;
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
        if (!CanSimulate || c.OrganizationId != org || c.Realm != Realm ||
            c.ReservationMinutes is < 1 or > 1440 || c.Onboarding != (c.Active ? MerchantStatus.Approved : MerchantStatus.Suspended))
            return false;
        var codes = c.Currencies.Split(',');
        if (!codes.All(x => x is "DKK" or "SEK" or "EUR") || codes.Length != codes.Distinct().Count()) return false;
        return c.Provider switch
        {
            Simulator => c.Mode == MerchantMode.Simulation && c.Methods == Simulator && c.Merchant == $"{Realm}/{Simulator}/{org}" &&
                c.Callback == Callback && c.CredentialReference == null && c.SigningKeyReference == null,
            StripeName => Local && c.Mode == MerchantMode.Sandbox && c.Methods == "card" && c.Callback == StripeCallback &&
                c.ReservationMinutes == 15 && Keys(c) != null,
            VippsName => Local && c.Mode == MerchantMode.Sandbox && c.Methods == "WALLET" && c.Callback == VippsCallback &&
                c.ReservationMinutes == 15 && c.Currencies == "DKK" && UnitKeys(c) != null,
            _ => false
        };
    }

    public async Task ValidateStore(LigaCupContext db)
    {
        if ((await db.Set<MerchantConfiguration>().AsNoTracking().ToListAsync()).Any(c => !Compatible(c, c.OrganizationId))
            || await db.Set<RegistrationFinance>().AnyAsync(f => f.Realm != Realm)
            || await db.Set<SimulatedResult>().AnyAsync(s => s.Realm != Realm || Realm == PaymentRealm.Production))
            throw new InvalidOperationException("Incompatible payment store.");
    }

    public Task<MerchantConfiguration?> Latest(LigaCupContext db, int org, CancellationToken ct, string provider = Simulator) =>
        db.Set<MerchantConfiguration>().Where(c => c.OrganizationId == org && c.Realm == Realm && c.Provider == provider)
            .OrderByDescending(c => c.Id).FirstOrDefaultAsync(ct);

    internal async Task<MerchantConfiguration[]> Active(LigaCupContext db, int org, CancellationToken ct)
    {
        if (!CanSimulate) return [];
        MerchantConfiguration?[] versions = [await Latest(db, org, ct),
            Unit(org) == null ? null : await Latest(db, org, ct, VippsName),
            Sandbox(org) == null ? null : await Latest(db, org, ct, StripeName)];
        return versions.OfType<MerchantConfiguration>().Where(c => c.Active && Compatible(c, org)).ToArray();
    }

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
