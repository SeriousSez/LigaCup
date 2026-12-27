# LIGA6B1 · Stripe test Checkout

**The owner accepted local Stripe sandbox validation on 27 December 2026.** LIGA6B1 uses the [shared payment architecture](LIGA6A-shared-payments.md). Actual Checkout used the single dedicated LIGA CUP sandbox with synthetic guest registrations. Automated fixtures replace the Stripe transport. LIGA6B1-INT deploys the implementation with simulation only on staging. Production payments remain disabled with no fallback.

## Run locally

On Windows x64, use PowerShell 7 from the repository root with .NET 10, Python 3.12, Edge and the project's Node.js toolchain installed. Close any other review using ports 42611 and 52611. Use a private, unrecorded desktop session.

```powershell
pwsh -NoProfile -File scripts/prepare-stripe-sandbox.ps1 -Review
```

1. The [preparation script](../../scripts/prepare-stripe-sandbox.ps1) checks the pinned Stripe CLI archive and executable, installs missing browser test dependencies in ignored artifacts, and builds the API and Angular client. Omit `-Review` for preparation only.
2. Select **LIGA CUP sandbox** in Stripe. In **Developers → API keys**, use its sandbox secret. Enter it only in the [masked Windows dialog](../../scripts/stripe-sandbox-key.ps1). The app accepts only `sk_test_` keys. No publishable key is needed. Never enter a credential in chat, a command, a tracked file or a recording. Confirm the sandbox account ID in the second dialog before any test writes.
3. The [acceptance runner](../../scripts/review-stripe-sandbox.py) checks Stripe's own account and balance, including an explicit false `livemode`. It launches a temporary [Stripe CLI listener](https://docs.stripe.com/webhooks#local-listener) scoped to the current account and takes the signing secret from its private output. There is no public webhook endpoint, request logging or external tunnel. The API and browser use loopback and disposable SQLite. Only the CLI and API child processes receive the credentials they need. The runner never changes existing .NET user secrets.
4. The command creates actual sandbox Checkout Sessions, simulates payment on Stripe's hosted page, and requests refunds through LIGA CUP. It prints only check results. If a run fails, review the sandbox activity for incomplete payments or refunds before repeating it. Stripe retains its sandbox records. The test database is temporary.
5. The key is encrypted with Windows Data Protection for the current Windows user under `%LOCALAPPDATA%\LigaCup`. The wrapper removes this copy after the run. After an interruption, remove it with `pwsh -NoProfile -File scripts/stripe-sandbox-key.ps1 -Forget`. Other processes running as that Windows user can decrypt it while present. Use [least privilege and key rotation](https://docs.stripe.com/keys-best-practices). A future restricted-key change should verify all required API and CLI permissions before changing the current key allowlist.

The listener receives snapshot events at the pinned Stripe API version. The loopback relay holds signed requests briefly in memory to control delivery order. It forwards the original bytes and signature to `/api/payments/events/Development/stripe`. It also tests tampering and duplicates. The application must return 204 and commit the event receipt. An acknowledgment from the relay alone cannot pass the test.

## Stripe implementation planner review

The authenticated [Stripe MCP](https://docs.stripe.com/mcp) planner selected **one-time payment with full-page hosted Checkout** for web registrations. The existing `IPaymentProvider`, server-priced lines, durable operation keys, original-tab authorization, signed lookup hints, authoritative retrieval, per-line allocations and immutable movements fit that flow. The provider sends the planner's integration identifier with each request. Link, extra payment methods and currency conversion were not added. The sandbox payment method list must be card-only and the ledger uses the quoted currency.

Actual Stripe responses exposed three differences from the original fixtures.

- This new Standard sandbox reported `charges_enabled=false` and `details_submitted=false` but accepted sandbox card payments. Only Development and Testing accept this exact combination, after checking the account and test balance. Staging still requires charges enabled for activation and new Checkout. Production remains disabled.
- Stripe rejected the card allowlist with the account's Managed Payments default. Each [Checkout request](https://docs.stripe.com/api/checkout/sessions/create) explicitly disables Managed Payments for the registration. Account settings remain unchanged.
- The observed hosted path was `/g/pay/{testSessionId}`. Angular and the adapter now allow both that path and `/c/pay/{testSessionId}` on the exact HTTPS Checkout origin. The server requires the retrieved Session ID. Other hosts, credentials, non-default ports and unknown paths are rejected.

One recovery limitation remains. If the provider accepted a write but the ID was lost, metadata search can assist recovery. A miss cannot prove failure. The system blocks further charges on unresolved results. Preserve that behavior and review independent recovery and alerting before any production proposal.

## Financial and security design

| Realm | Provider policy | Browser and event boundary |
| --- | --- | --- |
| Development | Simulation and explicitly configured sandbox | Loopback API and web origin. CLI forwards development snapshots |
| Testing | Simulation and explicit SDK transport fixtures. External smoke is opt-in | Testing callback, disposable SQL, no normal CI credentials |
| Staging | Owner-enabled simulation only for LIGA6B1-INT. The workflow supplies no Stripe configuration | Fixed HTTPS origin and API host. With no sealed configuration there is no Stripe callback, activation route or payer option. The simulator callback remains gated |
| Production | No providers or payment routes. Configuration and incompatible financial stores rejected | No checkout, simulation, Stripe callbacks or activation controls |

The host selects the realm. No client, administrator flag or secret overlay can enable a production path. For each organization, the owner activates or suspends append-only `MerchantConfiguration` versions with optimistic version checks. Each sandbox entry has an independent positive `Version` identifying secret material. The highest version for the organization is used on the next configuration activation. An attempt pins the SQL version and its account-specific API and signing references. Keep historical entries available. Missing or incompatible pinned references fail startup. Suspend first, reconcile and review open work, and rotate secrets under controlled maintenance. Never reuse a version for a different account. Add another organization with its own sandbox, signing secret, key and versions. Accounts cannot be shared across organizations. This leaves future onboarding separate from registration and sports.

The [official Stripe.net 53.3.0 package](https://www.nuget.org/packages/Stripe.net/53.3.0) targets .NET 10. Only the API adapter uses the SDK. It checks the SDK pin at runtime and rejects incompatible webhook versions. Upgrade the SDK, snapshot endpoint, fixtures and acceptance together. [Versioning guidance](https://docs.stripe.com/api/versioning)

* `IPaymentProvider` creates and retrieves a [hosted Session](https://docs.stripe.com/api/checkout/sessions/create). Use `mode=payment`, `ui_mode=hosted_page`, `allowed_payment_method_types[]=card`, adaptive pricing off and automatic capture. No MobilePay, other redirects or subscriptions. Eligible card wallets such as Apple Pay and Google Pay depend on Stripe, the merchant, location, currency, device and browser. Link is not separately enabled or advertised. Verify the actual wallet surface during sandbox acceptance. [Payment methods](https://docs.stripe.com/payments/checkout/payment-methods) · [Link](https://docs.stripe.com/payments/link/checkout-link)
* `IAuthorizePayment` and `ICapturePayment` are intentionally absent on Stripe. The participant pays at registration. No delayed capture policy has been approved. A returned `requires_capture` records only an authorization and remains unresolved. [Authorization and capture](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method)
* `ICancelPayment` explicitly [expires an open Session](https://docs.stripe.com/api/checkout/sessions/expire). `IRefundPayment` supports partial, line-specific and remaining refunds. `IVerifyPaymentWebhook` checks a signed lookup hint. `IReconcilePayment` retrieves the authoritative resource before a movement can post.
* Before external operations, verify the key's own account ID and explicit false balance `livemode`. Activation and new checkout require charges enabled except for the local Standard sandbox case above. Check the Session and expanded Intent mode, opaque metadata, resource binding, currency, amounts and method allowlist. Refunds are scoped by the checked sandbox client and captured Intent. No global mutable SDK key. Suspended versions cannot start new money operations. Existing transactions remain readable under the original identity, including recovery of funds already received.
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

### Verified on 27 December 2026

The official Stripe plugin was installed with `codex plugin add stripe@openai-curated`. OAuth to `https://mcp.stripe.com` reported a single authorized **LIGA CUP sandbox** with `livemode=false`. The test client required the key's account ID to match that context and independently checked the balance mode. The temporary Windows-encrypted sandbox key was removed after reconciliation. No dashboard settings, staging secrets, public endpoints or production settings changed.

The final combined run used the actual Angular application in Edge, a local Release API, a disposable development database, Stripe.net 53.3.0, Stripe CLI 1.57.0 and signed Stripe snapshots with API version `2026-12-16.endive`. Only [Stripe test cards](https://docs.stripe.com/testing) were entered in Stripe's hosted form.

| Scenario | Verified result |
| --- | --- |
| Cancellation | Returned to LIGA CUP from a DKK 350.00 unpaid Checkout. The page stayed pending until explicit cancellation. Stripe expired the Session. No movement posted. |
| Decline and retry | One DKK 350.00 team and nine players at DKK 45.25 totalled DKK 757.25. A generic decline left that Session open and unpaid. A successful retry captured exactly DKK 757.25 on the same Session. |
| Webhook before status | The runner held the original tab's status request and restarted the API after capture. The signed completion event recovered the purchase from SQLite and Stripe. The subsequent Intent event, return and reload preserved one capture per line. |
| Partial and remaining refunds | The organizer refunded DKK 12.34 and DKK 25.00 against distinct lines, then DKK 719.91 remaining. The registration became fully refunded and both places remained occupied. |
| Status before webhook | Stripe confirmed a successful EUR 25.00 3D Secure challenge. The authorized browser status reconciled the capture before either delivery. Delayed events preserved the balance. A full EUR 25.00 refund succeeded. |
| Signatures and duplicate delivery | The application rejected 10 modified bodies with HTTP 400, returned 204 on the 10 original requests and returned 204 on their 10 replays. The replays added no movements or receipts. |

The combined run committed **8 journal movements and 10 unique webhook receipts**. These covered one `checkout.session.expired`, one `payment_intent.payment_failed`, two `checkout.session.completed`, two `payment_intent.succeeded` and four `refund.created` events. The [read-only journal check](../../scripts/stripe_journal.py) matched each settled attempt to the provider Session, Intent, refunds and hashed event IDs, including currency, exact integer totals, allocation state and closed operations.

### Reconciliation across all runs

The final read-only Stripe check included individual scenario runs, the combined run and unpaid diagnostic attempts. The combined run is already included in these counts.

| Currency | Successful captures | Captured | Successful refunds | Refunded | Unrefunded |
| --- | ---: | ---: | ---: | ---: | ---: |
| DKK | 2 | 1,514.50 | 6 | 1,514.50 | 0.00 |
| EUR | 2 | 50.00 | 2 | 50.00 | 0.00 |

Of the ten local test Sessions, four completed and six expired unpaid. None remained open. The six include diagnostic attempts during redirect and challenge troubleshooting. Stripe retains the sandbox objects. The totals compare captured and refunded principal only.

### Review boundary

This validates guest web Checkout with organizer refunds and CLI-forwarded local webhooks. The simulator still passed in English desktop and Danish mobile layouts, including authorization, capture, direct payment and refunds. Both hosted path variants and malformed redirect rejection passed the separate browser regression. The portable backend run passed 287 tests with 10 skips for MySQL-specific checks and the opt-in load test. Its filter excluded the retired importer and separate external smoke test. All 79 Angular tests passed. The 27 targeted payment tests overlap the portable results.

The Stripe-hosted run did not cover wallet payments, signed-in or manual payer journeys, natural timeout and late reassignment, or a public staging callback. No second sandbox is required. The local acceptance runner uses Stripe's published synthetic card fixtures only. Do not supply real payment details.

## Deferred Stripe acceptance

These are open requirements before live activation. Local signed CLI delivery, HTTP fixtures and hosted simulation provide separate evidence.

- Verify a real public Stripe event destination, authenticated delivery and hosted Checkout return through the staging password gate under a separately approved release. Keep all other routes protected. The present workflow does not read a Stripe secret.
- Exercise the actual sandbox for authenticated participants and manual organizer registrations. Check eligible Apple Pay and Google Pay availability and completion.
- Observe natural Stripe Checkout expiration and late payment after capacity reassignment. Qualify the 35-minute provider lifetime against the provisional 15-minute reservation. Preserve late funds for review without reclaiming a place. Prove durable scheduled reconciliation independently of user activity, including after downtime.
- Provide secure guest checkout recovery beyond the original tab, financial discrepancy resolution and human-readable refund entry in both languages.
- Complete merchant onboarding, separate live authorization and approval of commercial payment, cancellation and refund policies. See the [roadmap](../backlog.md#payment-milestone-acceptance-criteria) and [production prerequisites](#production-prerequisites).

## Local evidence

These Edge screenshots show the separate Angular return regression using controlled HTTP fixtures. The sandbox runner keeps hosted pages, card fields, signatures, and Checkout URLs out of screenshots and logs.

| English desktop | Danish mobile |
| --- | --- |
| ![Paid return with synthetic data](LIGA6B1-screens/en-return.png) | ![Cancelled return with synthetic data](LIGA6B1-screens/da-return.png) |

Build a development client with `npm --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6a/web` and the Release API. Run `python scripts/review-liga6a.py` for end-to-end simulation and `python scripts/review-liga6b1.py` for the return fixtures. Both use Playwright, Pillow and Edge on loopback. Backend tests replace only the SDK transport and use the actual API, Stripe.net serialization, raw signatures, SQL transactions and financial journal.

## Earlier fixture baseline · 27 December 2026

These results predate the sandbox compatibility changes. See [sandbox acceptance](#sandbox-acceptance) for the latest run. MySQL was not rerun for this review.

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
