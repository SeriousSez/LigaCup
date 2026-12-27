# LIGA6B1 · Stripe test Checkout

Local review based on `9a8fd46bf911b8d5ac9f65aa51897054449be00d`. This builds on [shared payments](LIGA6A-shared-payments.md). Production payment routes remain absent. No live onboarding, CVR, live key, bank account, public deployment or DNS change is needed for this review.

**Acceptance is open.** No Stripe sandbox credentials were available. The owner will create the sandboxes. No hosted Stripe page, actual test charge, Stripe refund, external webhook delivery or hosted staging return has been verified. See [the acceptance checklist](#sandbox-acceptance) before approving a rollout.

## Owner setup

1. Sign in to Stripe or create a Stripe account. In the account picker choose **Sandboxes** and create a separate general sandbox for development and another for staging. Select a blank sandbox with the appropriate country, enable cards and check that test charges are available. Stay in the named sandbox. Leave live activation alone. Use synthetic data only. [Stripe sandboxes](https://docs.stripe.com/sandboxes) · [Manage sandboxes](https://docs.stripe.com/sandboxes/dashboard/manage)
2. In each sandbox open **Developers → API keys**. Reveal or create a sandbox secret key beginning with `sk_test_`. No publishable key is needed. Identify the sandbox’s own `acct_…` account ID from the selected account or via the local script below. The API reads the key's own account and balance, creates, lists, reads and expires Checkout Sessions including their PaymentIntent, and creates, lists and reads refunds. This milestone accepts only sandbox secret keys. Use a dedicated test account without other workloads. [API key separation](https://docs.stripe.com/keys) · [Account](https://docs.stripe.com/api/accounts/retrieve) · [Balance mode](https://docs.stripe.com/api/balance/balance_retrieve)
3. Use a **snapshot** event destination for **your account**, API version `2026-12-16.endive`. Exclude Connect and organization event streams. Select only the events below. Checkout events wake up pending and expired sessions. PaymentIntent events cover confirmation and retries. Refund events cover subsequent changes and failures. [Event catalog](https://docs.stripe.com/api/events/types) · [Webhook setup](https://docs.stripe.com/webhooks)

```text
checkout.session.completed
checkout.session.expired
checkout.session.async_payment_succeeded
checkout.session.async_payment_failed
payment_intent.succeeded
payment_intent.payment_failed
payment_intent.canceled
refund.created
refund.updated
refund.failed
```

### Development

Use PowerShell 7 from the repository root. Start with the [local account setup](../../README.md). Run the official [Stripe CLI](https://docs.stripe.com/stripe-cli) in a private terminal, sign in to the **development sandbox** and ensure its default API version matches the pin. The CLI has its own signing secret. Keep this listener running. Never use live mode, forward request logs, terminal recordings or screenshots of the secret.

```powershell
stripe login --project-name ligacup-dev
$events = 'checkout.session.completed,checkout.session.expired,checkout.session.async_payment_succeeded,checkout.session.async_payment_failed,payment_intent.succeeded,payment_intent.payment_failed,payment_intent.canceled,refund.created,refund.updated,refund.failed'
stripe listen --project-name ligacup-dev --events $events --forward-to http://localhost:5099/api/payments/events/Development/stripe
```

Use the listener's `whsec_…` value privately. In a separate private, non-transcribed PowerShell session, enter the development values into the masked prompts below. Choose the **organization ID**, not a tournament ID or user ID. Find it in the signed-in organization's selection or the `X-Organization-Id` request header. The first organization in a new local database normally has ID 1. Do not copy a bearer header. The script reads only the merchant ID and mode from the sandbox API. Check the displayed account ID against your selected sandbox before saving.

```powershell
function Read-LigaCupStripeSandbox {
    $org = [int](Read-Host 'LIGA CUP organization ID')
    $key = Read-Host 'Sandbox API secret' -MaskInput
    if ($org -lt 1 -or $key -cnotmatch '^sk_test_[A-Za-z0-9_]{16,220}$') { throw 'Expected a sandbox key and organization' }
    $headers = @{ Authorization = "Bearer $key"; 'Stripe-Version' = '2026-12-16.endive' }
    $account = (Invoke-RestMethod https://api.stripe.com/v1/account -Headers $headers -MaximumRedirection 0).id
    $mode = (Invoke-RestMethod https://api.stripe.com/v1/balance -Headers $headers -MaximumRedirection 0).livemode
    if ($mode -isnot [bool] -or $mode -or $account -cnotmatch '^acct_[a-zA-Z0-9]+$') { throw 'Sandbox check failed' }
    if ((Read-Host "Confirm $account for organization $org by typing TEST") -cne 'TEST') { throw 'Stopped' }
    $signing = Read-Host 'Sandbox webhook signing secret' -MaskInput
    if ($signing -cnotmatch '^whsec_[A-Za-z0-9_]{16,160}$') { throw 'Expected a signing secret' }
    ConvertTo-Json -Compress -InputObject @(@{ Organization=$org; Version=1; Account=$account; SecretKey=$key; SigningSecret=$signing })
}
$private = Read-LigaCupStripeSandbox
try {
    @{ 'Payments:StripeTest' = $private } | ConvertTo-Json -Compress | dotnet user-secrets set --project LigaCup.API
} finally { Remove-Variable private }
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Accounts__Enabled = 'true'
dotnet run --project LigaCup.API --no-launch-profile --urls http://localhost:5099
```

The function returns a secret string. Always assign or pipe its output directly. User secrets are a local development store outside the repo. Protect the Windows profile and do not list its contents in recordings or shared terminals. Avoid putting values into command history, appsettings, commits, tickets or chat. For an existing installation with multiple entries, preserve the array and historical versions using your private secret editor. The example initializes a **new** store.

Start `npm --prefix ligacup-web start` in another terminal. Use `http://localhost:4200` consistently, including the original tab. Open a tournament's registrations as an organization owner. Expand **Stripe · Test payments**, choose **Enable Stripe test**, and confirm. Simulation remains a separate choice. Only new registrations are enrolled if no provider was previously active. Choose a new synthetic registration with a positive allocated fee. Check **Stripe · Test cards only**. Manual registrations are payable from the owner's registration detail.

### Staging after owner approval

In the **staging sandbox** open **Workbench → Webhooks → Create event destination**. Select the snapshot events and version above, choose **Webhook endpoint** and enter exactly `https://staging.api.ligacupfodbold.dk/api/payments/events/Staging/stripe`. Reveal that destination's **Signing secret**. It differs from the CLI secret. Delivery will fail until the reviewed API and its overlay have been installed. Do not remove the staging password gate.

In GitHub, use **SeriousSez/LigaCup → Settings → Environments → staging → Environment secrets**. Create `STRIPE_TEST_STAGING` as the compact JSON array produced above using the **staging** merchant, staging organization ID and staging signing secret. Alternatively, with the authorized GitHub CLI and the function defined above, run the following in a private terminal. This step changes the protected staging secret only. Do it yourself when ready.

```powershell
$private = Read-LigaCupStripeSandbox
try {
    $private | gh secret set STRIPE_TEST_STAGING --env staging --repo SeriousSez/LigaCup
} finally { Remove-Variable private }
```

After owner approval, use the existing protected change-aware staging release. A secret-only change needs a full staging run. Only the API preparation step receives this secret. After candidate verification the release tool validates the array, seals it with a dedicated purpose, AES-GCM and the release ID, and reopens it before transfer. The deployment uses the same sealed `ligacup-stripe.config` bytes across prepare and apply. The private overlay is excluded from Git, publish and candidate archives. The staging API is the only allowed remote target. Existing encrypted recovery, freeze, inventory and rollback procedures still apply. Re-enter the staging password in the same tab if required after Stripe redirects. The gate preserves only an exact payment return path. Verify the limited callback exception, then activate the organization as above.

## Financial and security design

| Realm | Provider policy | Browser and event boundary |
| --- | --- | --- |
| Development | Simulation and explicitly configured sandbox | Loopback API and web origin. CLI forwards development snapshots |
| Testing | Simulation and explicit SDK transport fixtures. External smoke is opt-in | Testing callback, disposable SQL, no normal CI credentials |
| Staging | Simulation and only sealed sandbox accounts | Fixed HTTPS origin and API host. Only exact POST to the registered Stripe callback can bypass interactive sign-in |
| Production | No providers or payment routes. Configuration and incompatible financial stores rejected | No checkout, simulation, Stripe callbacks or activation controls |

The host selects the realm. No client, administrator flag or secret overlay can enable a production path. For each organization, the owner activates or suspends append-only `MerchantConfiguration` versions with optimistic version checks. Each sandbox entry has an independent positive `Version` identifying secret material. The highest version for the organization is used on the next configuration activation. An attempt pins the SQL version and its account-specific API and signing references. Keep historical entries available. Missing or incompatible pinned references fail startup. Suspend first, reconcile and review open work, and rotate secrets under controlled maintenance. Never reuse a version for a different account. Add another organization with its own sandbox, signing secret, key and versions. Accounts cannot be shared across organizations. This leaves future onboarding separate from registration and sports.

The [official Stripe.net 53.3.0 package](https://www.nuget.org/packages/Stripe.net/53.3.0) targets .NET 10. Only the API adapter uses the SDK. It checks the SDK pin at runtime and rejects incompatible webhook versions. Upgrade the SDK, snapshot endpoint, fixtures and acceptance together. [Versioning guidance](https://docs.stripe.com/api/versioning)

* `IPaymentProvider` creates and retrieves a [hosted Session](https://docs.stripe.com/api/checkout/sessions/create). Use `mode=payment`, `ui_mode=hosted_page`, `allowed_payment_method_types[]=card`, adaptive pricing off and automatic capture. No MobilePay, other redirects or subscriptions. Eligible card wallets such as Apple Pay and Google Pay depend on Stripe, the merchant, location, currency, device and browser. Link is not separately enabled or advertised. Verify the actual wallet surface during sandbox acceptance. [Payment methods](https://docs.stripe.com/payments/checkout/payment-methods) · [Link](https://docs.stripe.com/payments/link/checkout-link)
* `IAuthorizePayment` and `ICapturePayment` are intentionally absent on Stripe. The participant pays at registration. No delayed capture policy has been approved. A returned `requires_capture` records only an authorization and remains unresolved. [Authorization and capture](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method)
* `ICancelPayment` explicitly [expires an open Session](https://docs.stripe.com/api/checkout/sessions/expire). `IRefundPayment` supports partial, line-specific and remaining refunds. `IVerifyPaymentWebhook` checks a signed lookup hint. `IReconcilePayment` retrieves the authoritative resource before a movement can post.
* Before external operations, verify the key's own account ID and explicit false balance `livemode`. Activation and new checkout require charges enabled. Check the Session and expanded Intent mode, opaque metadata, resource binding, currency, amounts and method allowlist. Refunds are scoped by the checked sandbox client and captured Intent. No global mutable SDK key. Suspended versions cannot start new money operations. Existing transactions remain readable under the original identity, including recovery of funds already received.
* Enrollment, allocation, revisions, historical prices, corrections, waiting-list acceptance, manual registrations and credits use the LIGA6A ledger. Group by currency and reserve only allocated outstanding amounts. Send integer unit prices and quantities or one exact remaining balance per line. The adapter limits new checkout to 250 DKK øre, 50 EUR cents or 300 SEK öre **minimum** and 99,999,999 minor units maximum. Merchant settlement constraints may be stricter. [Currencies and settlement minimums](https://docs.stripe.com/currencies) · [Amount limits](https://docs.stripe.com/api/payment_intents/create)
* Only generic team numbers, fee labels, prices, quantities and random correlation values go in line items and metadata. No roster, child's details, contact, guest secret, PAN, CVC, expiration, banking or authentication fields. Stripe may collect contact and payment information on its own page. Only the payer receives the validated Stripe HTTPS URL. The URL is transient and must stay out of logs, analytics and support captures. Custom Checkout domains are unsupported.
* Both returns use `/payment/{opaqueHandle}/return` or `/payment/{opaqueHandle}/cancel` on the server-selected origin. The handle confers no authority. The same browser tab supplies the saved registration context, JWT with current team memberships, owner scope for manual entries, or guest header checked against the stored digest. Responses are private and no-store. A return reads status. A participant must explicitly confirm cancellation to close an open Session. Do not trust URL status, duplicate an unresolved charge or interpret a missing tab as a failed payment. Guest recovery after tab loss is deferred.

```mermaid
sequenceDiagram
    participant P as Participant or manual owner
    participant L as LIGA CUP API
    participant D as SQL journal
    participant S as Stripe sandbox
    P->>L: Checkout, revision, currency, provider, request UUID
    L->>D: Verify authority and obligations, reserve and commit operation
    L->>S: Check merchant and test mode, create Session with stable key
    L->>D: Bind resource to operation and commit
    L-->>P: Approved hosted URL
    P->>S: Enter test payment and authenticate
    par Browser return
        P->>L: Authorized status request
    and Signed event
        S->>L: Raw snapshot and signature
    end
    L->>S: Retrieve Session and expanded Intent or refund
    L->>D: Serialize updates, deduplicate, apply and commit
    L-->>S: Acknowledge durable webhook
    L-->>P: Current journal balance
```

```mermaid
stateDiagram-v2
    [*] --> Open: Session bound
    Open --> Open: Decline or authentication required
    Open --> Cancelled: Explicit expiry confirmed
    Open --> Expired: Deadline and reconciliation
    Open --> Pending: Complete with unpaid or processing Intent
    Pending --> Failed: Terminal failed payment
    Pending --> Authorized: Unexpected requires_capture
    Authorized --> Paid: Confirmed capture
    Pending --> Paid: Intent succeeded and amount_received matches
    Open --> Paid: Confirmed capture
    Expired --> Review: Late capture retained
    Paid --> RefundPending: Owner refund instruction
    RefundPending --> Paid: Failure preserves original balance
    RefundPending --> PartiallyRefunded: Confirmed partial
    PartiallyRefunded --> RefundPending
    RefundPending --> Refunded: Confirmed remaining
```

An open Checkout can survive a declined card. Continue in that Session. A completed Session alone does not establish cash. Read the [PaymentIntent lifecycle](https://docs.stripe.com/payments/paymentintents/lifecycle) and [asynchronous Checkout outcomes](https://docs.stripe.com/checkout/fulfillment). The journal posts one capture per allocation on verified success. Unknown, incomplete or contradictory results cannot unlock another charge.

## Recovery, capacity and refunds

**No database migration.** Existing attempts, allocations, operation intents, unique event keys and immutable movements cover the new flow. A `resource:<request UUID>` outcome stores a unique `resource/<provider ID>` event key. Capture movements reference the Intent. Refund movements reference the refund. Simulation references and all existing histories retain their meaning. No raw event bodies or Stripe-specific ledger. Keep database and files synchronized during recovery. Never downgrade populated finance tables.

Stripe signs the original body. Limit it to 256 KiB, use strict UTF-8 and the SDK's 300-second timestamp check, keep clocks synchronized, require a test snapshot, enforce the version and event allowlist, and match the signer to the pinned organization and account. A direct account event can omit `account`. Verify an included account and always retrieve using the expected account's authenticated client. The callback rejects unknown references and invalid signatures. Staging retains TLS, hostname, origin restrictions and the maintenance barrier. The simulator, route variants and all other pages and APIs retain interactive protection. [Signatures](https://docs.stripe.com/webhooks/signature) · [Retries, ordering and duplicates](https://docs.stripe.com/webhooks)

A short SQL write lock commits the durable intent before any external write. Revalidate under a separate lock and release it before the network call. The single unresolved operation rule spans providers. Explicit cancellation is a linked operation against that same Session. A fresh writer transaction applies the authoritative result, unique state event and separate receipt for the external event ID before a successful acknowledgement. Duplicate or stale notifications cannot rewind cash.

Lost responses use the known ID or a metadata match in a bounded creation-time Session list or the capture's paginated refunds. Only retry identical creates with the same provider key in the first three minutes for Sessions or 23 hours for refunds. The fixed Session expiry must still allow Stripe's 30-minute minimum. After those windows, read only. A missing resource is not proof of failure. Keep the operation blocked for investigation. [Stripe idempotency retention](https://docs.stripe.com/api/idempotent_requests)

Stripe allows 30 minutes to 24 hours. LIGA CUP requests 35 minutes from the durable creation time. The internal deadline remains **15 minutes**. Local capacity reconciliation releases provisional places and promotes the existing queue independently. Status or webhook processing tries to expire an open Session after expiry, cancellation, suspension or a superseding change. With no request the remote page may remain payable until Stripe expiry. A late capture posts actual funds, requires review and cannot take back capacity. Never automatically refund or remove paid, manual, accepted or sporting places.

Owners may request an exact positive minor-unit amount for one line or the entire remaining capture. Each successful [refund](https://docs.stripe.com/api/refunds/create) appends movements without withdrawing teams. Pending and action-required results block further operations. Failure preserves refundable cash. A later reversal of a previously posted refund flags review and blocks further refunds for that attempt. Investigate contradictions before any manual correction. [Refund statuses](https://docs.stripe.com/api/refunds/object)

IIS recycling and deployment interruptions retain SQL state. Authorized status checks and webhook retries drive recovery today. Before production, schedule an independent durable worker with leases, bounded retries, backoff, stalled-work alerts, outage and restore reconciliation, and an operator audit trail. Include overdue Sessions, pending refunds, unmatched captures and historical reversals. No assumption of continuous IIS availability.

## Sandbox acceptance

1. With one dedicated development sandbox configured, optionally run the smoke test below. It uses disposable SQLite organization 1, creates a Session, retrieves it and expires it. The CLI listener is for the running development application, separate from this in-process smoke test. Never enable the smoke switch in normal CI.
2. Use new synthetic tournaments, a guest, an authenticated team manager and a manual entry. Check multi-team fees, per-player fees, EUR and DKK totals, free and waiting-list lines, revision rejection and explicit Stripe selection. Use Stripe's [official test scenarios](https://docs.stripe.com/testing) for successful Visa, generic decline and required 3D Secure. Enter details only on Stripe. Test returning without paying, explicit cancellation, expiry, refresh, original-tab recovery and two competing tabs.
3. For each case compare the Session and Intent in the sandbox with the authorized status and journal. Verify exact currency, amount, captured amounts and occupancy. Confirm a declined open Session permits a retry without a new charge. Repeat with delayed and duplicate event delivery and a controlled local restart.
4. Issue two partial line refunds and a remaining refund. Match the Stripe refund IDs, statuses and totals to the original capture and journal. Confirm sporting places remain. Test late receipt after reassignment with no automatic refund.
5. After approved staging deployment, verify real snapshot delivery in Workbench, replay an event, check unauthenticated controls still fail and verify return through the staging gate. Capture safe cropped evidence before entering test details and after returning. Exclude addresses, credentials, capability headers, Checkout URLs and browser chrome.

```powershell
$env:LIGACUP_STRIPE_ACCEPTANCE = '1'
try {
    dotnet test LigaCup.Domain.Tests -c Release --filter 'Integration=StripeSandbox'
} finally { Remove-Item Env:LIGACUP_STRIPE_ACCEPTANCE }
```

## Local evidence

These are actual Edge screenshots of the Angular return page with controlled HTTP fixtures. The browser test intercepts the external navigation and sends nothing to Stripe. Real Stripe-hosted screenshots are pending the owner sandbox.

| English desktop | Danish mobile |
| --- | --- |
| ![Paid return with synthetic data](LIGA6B1-screens/en-return.png) | ![Cancelled return with synthetic data](LIGA6B1-screens/da-return.png) |

Build a development client with `npm --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6a/web` and the Release API. Run `python scripts/review-liga6a.py` for end-to-end simulation and `python scripts/review-liga6b1.py` for the return fixtures. Both use Playwright, Pillow and Edge on loopback. Backend tests replace only the SDK transport and use the actual API, Stripe.net serialization, raw signatures, SQL transactions and financial journal.

## Automated validation · 27 December 2026

| Local run | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Portable Release backend | 286 | 0 | 11 |
| Full MySQL 8.4 integration before final merchant checks | 162 | 0 | 0 |
| Final MySQL payment regression filter | 19 | 0 | 0 |
| Final MySQL Stripe fixtures | 8 | 0 | 0 |
| MySQL migrations, native dump and populated upgrades | 5 | 0 | 0 |
| Python recovery suite including isolated MySQL restore | 11 | 0 | 0 |
| Final SQLite Stripe cases | 8 | 0 | 1 |
| Angular tests | 79 | 0 | 0 |

These runs overlap. The portable suite skipped nine MySQL-specific cases, the opt-in load benchmark and the external Stripe test. The Stripe-only run skipped that same external test. As in release CI, the retired importer was excluded. The initial restricted simulator run could not write ASP.NET Data Protection keys. The rerun with local key storage passed. Release solution build, Angular development and production builds, workflow lint, simulated payments, return fixtures, account, discovery and verification browser scripts passed. No external acceptance is included in these counts.

## Production prerequisites

- [ ] Obtain CVR registration, independent merchant approval, settlement and tax verification per organization. Require a reviewed production implementation and explicit audited authorization. No current configuration switch enables live payments.
- [ ] Approve reservation and payment deadlines, refund eligibility, reversals, withdrawals, disputes, credit handling, external payments and adjustment authority. Review currency, settlement minimums and wallet availability with each merchant.
- [ ] Complete PCI DSS scoping and validation, GDPR data mapping and legal basis, privacy notices, processor agreements, international transfers, retention and deletion rules, access controls, accounting exports and statutory recordkeeping with qualified reviewers. Hosted Checkout alone establishes no compliance claim.
- [ ] Verify segregated secret management and rotation, authenticated callbacks, clock synchronization, monitoring, durable scheduled recovery, notifications, original-tab loss recovery and the discrepancy-resolution workflow. Rehearse maintenance and encrypted restore before accepting real payments.
