# LIGA6B2 · Direct Vipps MobilePay

LIGA6B2-INT · Owner accepted local implementation `d21464e8b1ac4d8e9b9fa6ee95bafbf5ff31a450` and automated fixtures for staging integration · 27 December 2026

**Actual Merchant Test acceptance remains open.** No MT credentials or authorized test user were available. The HTTP fixtures, intercepted browser journeys and credential-free HTTPS rehearsal below are independent local checks. Hosted staging exercises only the simulator. None of these establishes actual provider acceptance or approval for live use. Development can continue without merchant onboarding.

## Owner setup and local review

The [Danish business requirements](https://help.vippsmobilepay.com/en-DK/articles/what-do-i-need-before-applying) include an active CVR. Vipps offers a [Merchant Test environment (MT)](https://developer.vippsmobilepay.com/docs/knowledge-base/test-environment/) with synthetic users, simulated cards and a separate app. Merchant access depends on an active customer relationship and API access. The current milestone requires no CVR, support contact, merchant application or new credentials. Retain the local procedure for later authorized testing.

### Without provider access

Run in PowerShell 7 from the repository root on Windows with .NET 10, Python 3.12, Node.js 24 and Edge. Keep ports 42622 and 52622 free. The first command builds the application, prepares the pinned browser packages, creates a temporary loopback certificate and rehearses the local test with **simulation**. The second runs the **Angular HTTP fixtures** on ports 42621 and 52621. Neither needs payment secrets.

```powershell
pwsh -NoProfile -File scripts/prepare-vipps-mt.ps1
$env:PYTHONPATH = (Resolve-Path artifacts/liga6b1-browser-deps).Path
python scripts/review-liga6b2.py
```

These captures show the running Angular return page with synthetic, intercepted payment responses. They do not show provider pages. The [browser checks](../../scripts/review-liga6b1.py) exercise missing tab context, hostile redirect targets, the protected return, refresh, pending authorization and capture, cancellation and success.

| English desktop | Danish phone, 320 px |
| --- | --- |
| ![Amount and MobilePay action](LIGA6B2-screens/en-due.png) | ![Danish checkout](LIGA6B2-screens/da-due.png) |
| ![Authorized, zero captured](LIGA6B2-screens/en-authorized.png) | ![Waiting for approval](LIGA6B2-screens/da-pending.png) |
| ![Paid](LIGA6B2-screens/en-return.png) | ![Cancelled](LIGA6B2-screens/da-return.png) |

[Desktop pending](LIGA6B2-screens/en-pending.png)

### Once authorized for MT

1. Use the existing [business portal](https://portal.vippsmobilepay.com/) account with Developer access, or the test material assigned by Vipps. Under **For developers → API keys → Test**, use one dedicated Danish DKK sales unit. If none exists and the portal permits it, choose **Add test sales unit**, name it LIGA CUP and create it with standard online payments. Leave skip-landing-page, partner and recurring options off. Confirm the reserve-and-capture setup. Allow a few minutes. See the [portal guide](https://developer.vippsmobilepay.com/docs/knowledge-base/portal/).
2. Read the test Merchant Serial Number (MSN) next to the unit. Under **Show keys** use its client ID, client secret and either subscription key. Keep all values private. Never use live credentials, a real payment card, real user details or a bank account.
3. In **For developers → Test users**, reuse one Danish user or select **Add a new test user**. Follow the [MT app links and setup](https://developer.vippsmobilepay.com/docs/knowledge-base/test-environment/#test-apps) for TestFlight on iOS or the MT Google group and Play Store on Android. Choose Denmark, use only the generated MT identity and phone, follow the test confirmation and PIN instructions, and allow notifications. The app can be orange. Use its preloaded test card. Even [force approval](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/force-approve/) needs a prior manual approval. This test exercises the actual app path.
4. In a private unrecorded console run the command below. Verify the unit, type MT, then enter the three values at masked prompts. Use the MT test phone **only on the provider page** and approve DKK 757.25 in the MT app when prompted. Keep the original desktop tab open. Add `-Expiry` to include a separate unattended ten-minute expiry.

```powershell
pwsh -NoProfile -File scripts/prepare-vipps-mt.ps1 -Review
```

The [wrapper](../../scripts/prepare-vipps-mt.ps1) pins a short-lived TLS certificate only in this browser session. The [runner](../../scripts/review-vipps-mt.py) keeps API credentials in memory and injects temporary configuration into the disposable Development API child. It never writes provider keys to files, user secrets, arguments, logs or browser storage. The browser receives the normal transient redirect. The temporary server, certificate and SQLite site are cleaned up on exit. Use a private computer because other processes running as that user may inspect process memory. No public tunnel is opened.

The script creates synthetic registrations, explicitly cancels one pending payment, restarts the API during another checkout, polls through the existing owner status interface, requests a DKK 12.34 line refund and the remaining DKK 744.91, then checks provider events, keys and aggregates against SQLite. Require the final agreement message. The dry run only qualifies the local prerequisites. If interrupted, inspect the dedicated MT unit for open payments or discrepancies before repeating. The disposable journal is temporary. Do not infer completion from an error, a returned browser or a successful HTTP POST. No webhook secret is required for this local polling run.

## Boundaries and configuration

| Host | Available methods and credentials |
| --- | --- |
| Development | Owner-enabled simulation, explicit Stripe sandbox, explicit Danish Vipps MT. MT requires an HTTPS loopback web origin and loopback API bindings. |
| Testing | Disposable databases and injected MT transport only. No MT network transport or mandatory secrets. Existing optional Stripe smoke stays separate. |
| Staging | Owner-enabled simulation exclusively. External settings and the previous sealed Stripe file are rejected. No external activation or callback route. The password gate stays in place. |
| Production | No financial routes, simulation, fallback, sandbox or live adapter. Foreign financial stores and incompatible payment settings fail startup. |

[PaymentPolicy](../../LigaCup.API/Payments/PaymentPolicy.cs) derives the realm from the host, validates existing stores and checks every pinned configuration. The protected owner endpoint `/api/admin/payments/configuration/vipps` appears only with local keys. Owners enable or suspend payment for new enrollment in the registration list, using the current SQL version. Existing registrations retain the [LIGA6A enrollment rules](LIGA6A-shared-payments.md). No tenant or client selects a merchant, environment or origin.

For persistent local testing the single private setting `Payments:VippsTest` is a JSON array, supplied via a private process secret source. Prefer the wrapper. Each entry contains positive `Organization` and credential `Version`, `Environment` equal to `MT`, `Country` equal to `DK`, the test `Msn`, `ClientId`, `ClientSecret`, `SubscriptionKey`, and optionally `WebhookSecret` and `PreviousWebhookSecret`. Origins cannot be configured. Opaque keys do not reliably identify their environment by appearance. Verify the Test tab at entry. API calls can reach only [apitest.vipps.no](https://developer.vippsmobilepay.com/docs/knowledge-base/servers/). Activation and availability require successful authentication and an MSN-scoped read of the Webhooks v1 list. That check validates access. The market is an operator assertion from the sales unit, with DKK enforced again on every returned amount. Do not assume a partner Management API grant.

Each organization owns its sales-unit identity and secrets. Sharing an MSN or credentials across units is rejected. New configuration versions use the highest provisioned key version. A separate immutable SQL version pins the original MSN and credential and signing references. Suspend, reconcile open work, retain historical versions, add new key material under a fresh version and reactivate under maintenance. Keep valid read credentials for outstanding history and plan replacement before revocation. A revoked key or missing version needs investigation. The application cannot reconstruct historical access. Suspended units allow recovery reads of existing activity and block new writes.

## Direct API design

The [official API catalogue](https://developer.vippsmobilepay.com/docs/APIs/) and [publisher repositories](https://github.com/vippsas) did not establish a maintained official .NET 10 ePayment SDK. [VippsClient](../../LigaCup.API/Payments/VippsClient.cs) therefore uses typed requests and responses with the project's .NET 10 HttpClient and System.Text.Json. No Stripe component carries these payments.

- [Access Token 2.0.0](https://developer.vippsmobilepay.com/api/access-token/) uses standard POST `/accesstoken/get`. Each message includes the subscription key, MSN and Vipps system name and version. Only token acquisition adds client ID and secret. Other calls use bearer authorization. Tokens live in memory per immutable key entry. A semaphore serializes renewal. Expiry uses the earlier of the two supplied limits and one hour, with a minute of headroom. One 401 refresh rechecks the writer conditions and retains the exact key and request. Cookies, automatic redirects and HTTP client logging handlers are absent.
- [ePayment 1.8.5](https://developer.vippsmobilepay.com/api/epayment/) uses `/epayment/v1/payments`, GET `/{reference}`, GET `/{reference}/events` and POST `/{reference}/capture`, `/cancel` or `/refund`. [VippsProvider](../../LigaCup.API/Payments/VippsProvider.cs) implements IPaymentProvider, ICapturePayment, ICancelPayment, IRefundPayment, IReconcilePayment and IVerifyPaymentWebhook. Authorization belongs to the customer in the wallet. There is no merchant IAuthorizePayment command.
- The [online flow](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/) uses WALLET and WEB_REDIRECT. The desktop landing page collects any required mobile number. Universal links can switch apps on phones. No payment phone field, customer object, profile scope, names, team details, roster, guest token, card data or banking information is sent. The payment description is LIGA CUP. Existing adult registration contact information stays separate.
- Angular and the server restrict navigation to the documented HTTPS payment MT hosts. The server builds `/payment/{opaqueHandle}/return` from its configured origin. The handle is not authority. The original tab retains the guest capability or account context. The API revalidates the guest digest, current verified memberships or manual-entry owner scope. Status and financial responses are private and no-store. Another tab or app browser may lack context. Return to the original tab or authenticated account. Email recovery belongs to LIGA6B3 and LIGA6C.
- Use the current Danish MobilePay label and test action. The [announced transition](https://developer.vippsmobilepay.com/docs/knowledge-base/brand-change/) is 12 January 2027 for Denmark and Finland. Verify approved [checkout assets and placement](https://developer.vippsmobilepay.com/docs/knowledge-base/design-guidelines/buttons/), the transition date and published MT host list together. A newly announced but unverified redirect host fails closed. Final brand asset review remains open.

## Journal and timing

[PaymentWorkflow](../../LigaCup.API/Payments/PaymentWorkflow.cs) keeps the shared registration lock, financial revision, server-calculated snapshots and obligations. Per-player counts, mixed categories, offers, credits, corrections and per-line receipts use the existing ledger. Zero due creates no transaction. A DKK request must fall between 1 and 65,000,000 øre. A Danish unit does not acquire access to other currencies merely because the general API lists them. Unsupported offers are omitted. No conversion or repricing occurs.

```mermaid
sequenceDiagram
    participant B as Browser or app
    participant L as LIGA CUP
    participant D as SQL journal
    participant V as Vipps MT
    B->>L: Choose MobilePay with revision and UUID
    L->>D: Check access, reserve and commit checkout
    L->>V: Create wallet payment
    L-->>B: Validated MT destination
    B->>V: Approve or decline
    B->>L: Authorized status refresh
    V-->>L: Optional signed lookup hint
    L->>V: Retrieve payment and events
    L->>D: Record verified reservation
    L->>D: Recheck place and commit one capture or cancellation
    L->>V: Adjust with original payment reference
    L->>V: Retrieve aggregate and operation events
    L->>D: Append movements and settle intents
    L-->>B: Current authorized balance
```

```mermaid
stateDiagram-v2
    [*] --> Pending: CREATED
    Pending --> Pending: Failed authorization while still open
    Pending --> Cancelled: ABORTED or TERMINATED
    Pending --> Expired: EXPIRED
    Pending --> Authorized: AUTHORIZED and reservation confirmed
    Authorized --> CapturePending: Valid allocation and committed intent
    Authorized --> Cancelled: Release confirmed after lost place
    CapturePending --> Review: Failure or uncertainty
    CapturePending --> Paid: Confirmed full capture
    Review --> Paid: In-time capture verified
    Review --> Review: Late capture posted without reclaiming place
    Paid --> RefundPending: Owner instruction
    RefundPending --> Paid: Confirmed failure on first refund
    RefundPending --> Partial: Confirmed line refund
    Partial --> RefundPending: Further refund
    RefundPending --> Refunded: Confirmed remaining refund
```

**Reservation does not count as cash.** The [provider state](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/concepts/) remains AUTHORIZED even after financial adjustments. [Payment details](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/get_info/) and the [event log](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/get_event_log) establish what actually happened. Require matching wallet, reference, currency, original amount, successful event and aggregate. Only full capture is initiated. A declined attempt can leave the provider request open. Resume that same payment. A customer abort and merchant termination both cancel checkout.

The standard approval window is about 10 minutes. No long-lived expiry is requested. The local reservation is provisionally 15 minutes from checkout, with earlier terminal expiry releasing new holds. The [Danish reservation capture deadline](https://developer.vippsmobilepay.com/docs/knowledge-base/reserve-and-capture) is normally 14 days and bank holds can lapse earlier. None of these is a commercial registration deadline. For **MT evaluation only**, trigger an application [capture](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/capture/) on verified reservation while the version, allocation, amount and time remain valid. Live capture timing requires owner approval and review of merchant delivery and advance-payment terms.

Internal expiry, invalidated registration or version change prevents new capture. When safe and the merchant remains active, issue a separate [cancellation](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/cancel/) for a still-created request or a remaining reservation. A confirmed release can clear authorization review. An indeterminate capture blocks competing action. Late captured cash is posted and flagged. Never reclaim a reassigned place or automatically refund. Accepted, manual, paid and sporting places retain the shared capacity protections.

[Refunds](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/operations/refund/) require an authorized owner, original merchant and capture, remaining journal and provider balances and the selected line or full remainder. Each modification carries integer øre. A successful adjustment response alone leaves a refund pending until the keyed event and aggregate agree. A confirmed failure retains the original balance. Successful movements append to the existing journal without withdrawing teams. Provider confirmation establishes the provider operation, not the date of the bank credit. Minor-unit entry remains a test control pending LIGA6D.

### Identity and recovery

- The internal reference and each operation key have a realm, provider, organization, MSN and random 32-hex UUID. Only the UUID suffix crosses the provider boundary. The payment reference is stable per attempt, within the 8–64 character reference contract. Create, capture and refund each use a distinct durable UUID within the 50-character [Idempotency-Key limit](https://developer.vippsmobilepay.com/docs/knowledge-base/http-headers/). Cancellation targets the remaining balance once under a persisted child intent. The cancel contract does not specify a key.
- The checkout stays unresolved through authorization. The allocation writer serializes follow-up intent creation. Only its creator sends the request, after commit. Each POST checks the pinned merchant and operation again after network reads. No SQL transaction spans a provider request. Capture and cancellation settle the checkout and child together. Movement references hash the namespaced attempt and provider event pspReference. Adjustment responses may contain the **creation** pspReference. They cannot identify a refund.
- A repeated browser UUID checks the command fingerprint. A new command cannot switch providers or reserve again during uncertainty. On lost replies, process restart, recycle or interrupted deployment, an authorized status request or authenticated event queries the original reference. No new reference, search-based failure assumption or blind delayed replay. The general header guidance does not establish a guaranteed replay lifetime for every ePayment write. A timeout, conflict, unavailable provider or [rate limit](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/errors/) cannot prove failure.
- Preserve the original journal and investigate if a committed intent never reached the provider, retrieval stays missing, a capture fails, the merchant is suspended, a key is revoked, event keys or amounts disagree, or an external adjustment is unmatched. Compare the MSN, reference, event identifiers, idempotency keys, amounts and capacity trail. No automatic correction or new charge. Request-driven recovery needs an independent durable scheduler and alerts before launch.

### Webhook boundary

[Webhooks API v1](https://developer.vippsmobilepay.com/api/webhooks/) is optional for local polling. The only mapped MT route is POST `/api/payments/events/{Development|Testing}/vipps` with signing material. No staging registration or gate exception was added. For a future approved HTTPS test receiver, register its exact URL with the same test unit via POST `/webhooks/v1/webhooks`. Subscribe to [ePayment events](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/webhooks/) with names `epayments.payment.<event>.v1` for created, authorized, aborted, expired, terminated, cancelled, captured and refunded. Protect the returned secret immediately. Register a replacement before retiring the old webhook, allow short overlap on the matching pinned entries, confirm delivery and revoke the old registration. Never use an unrelated unit's key.

[VippsWebhook](../../LigaCup.API/Payments/VippsWebhook.cs) follows [request authentication](https://developer.vippsmobilepay.com/docs/APIs/webhooks-api/request-authentication/). Require one each of Host, x-ms-date, x-ms-content-sha256 and Authorization. Require the exact POST target with no base path or query. Compute Base64 SHA-256 over the bounded raw body. Use the UTF-8 registration secret for HMAC-SHA256 of `POST\n<raw target>\n<date>;<host>;<base64 body hash>`. Compare the complete expected authorization value in constant time. The signed request date has a local five-minute tolerance. The original business event can be older.

Only signed hints with matching MSN, reference and pinned credential version reach provider retrieval. Event identity includes the merchant, payment reference, event name, pspReference, outcome and amount. The SQL receipt deduplicates redelivery across restarts. Webhooks acknowledge durable processing with 204. Unavailable verification returns 503. Replays never rely on arrival order or callback amounts for settlement. The [delivery guide](https://developer.vippsmobilepay.com/docs/APIs/webhooks-api/api-guide/) describes a ten-second timeout, up to three MT retries and up to seven days of production retries. Validate real forwarding and retry dates, including slow retrieval and signature rotation. No payload archive, public listener or hosted test is enabled.

## Validation and release boundary

No new tables, columns, migration or snapshot. Both EF contexts report no pending changes. Preserve existing business and financial history, signed release checks, change-aware deployment planning, controlled maintenance, encrypted recovery points, protected migration rehearsal and installed-pair verification. Restore the matching files and database together and reconcile any external changes since the backup. Never downgrade populated finance tables or change realm labels to force startup.

| Local check | Result |
| --- | --- |
| Release solution | Passed with zero warnings and errors |
| Portable backend, excluding retired importer | 303 passed, 11 skipped, no failures |
| Focused SQLite Stripe and Vipps fixtures | 25 passed, one opt-in Stripe smoke skipped |
| MySQL 8.4 integration | 180 passed, no skips |
| Migration, populated upgrade and native restore | 5 passed, no skips |
| Recovery including disposable MySQL restore | 11 passed, no skips |
| Angular | 79 passed, no skips. Development and production builds passed |
| Local browser | Simulator, Stripe and MobilePay returns, accounts, discovery and Edge/Chrome verification passed |
| HTTPS preparation | Synthetic DKK 757.25 simulation and API restart passed |
| External MT | Blocked by access. No external acceptance claimed |

The portable skips are nine database-specific cases, the optional load benchmark and external Stripe smoke. The [MT fixture suite](../../LigaCup.Domain.Tests/VippsPaymentTests.cs) exercises HTTP contracts, tenant separation, credential versions, concurrency, restart, timing, guest, participant and manual prices, refund allocation, waiting-list reassignment and signed events. Existing shared regressions cover paid and sporting places. Initial fixture runs exposed missing in-memory raw targets and a missing squad count. Corrected and rerun. During browser harness development an interception pattern missed two synthetic URLs. The Stripe and MobilePay MT error pages loaded with dummy identifiers. No payment API credentials were involved. The corrected suites intercept HTTPS with a regular expression.

## External acceptance checklist

- [ ] Use the [prepared runner](../../scripts/prepare-vipps-mt.ps1) with one authorized Danish MT sales unit, its test credentials and one authorized synthetic user. Additional units require a demonstrated need. Keep secrets local. The credential-free run exercises only simulation.
- [ ] Verify actual creation, provider landing page, MobilePay or Vipps test app approval, authorization, capture, customer cancellation, natural expiry, partial and full refunds. Retrieve authoritative state, restart the API and match every operation, amount, currency and identifier to the journal. Authorization alone must record no cash.
- [ ] Qualify guest, signed-in participant and manual organizer flows on desktop and mobile, including app-to-browser return, a different tab and secure recovery when the original tab is gone.
- [ ] Under separate approval, prove authenticated public MT delivery, exact target and host forwarding, provider signatures, duplicates, out-of-order events, delays, retries, signing secret rotation, downtime recovery and merchant and sales unit isolation. No staging gate exception is part of this milestone.
- [ ] After natural expiry and capacity reassignment, verify late authorization, safe cancellation of uncaptured reservations and handling of late captured funds without taking back a place. Demonstrate independent scheduled reconciliation, monitoring, alerts and documented discrepancy resolution.
- [ ] Obtain approved merchant onboarding, market, currency and settlement configuration. Agree tournament advance-payment requirements, authorization and capture timing, cancellation and refund policies. Application-triggered capture is accepted for MT evaluation only. Complete privacy, processor, accounting and retention reviews and obtain explicit live authorization.
- [ ] During [LIGA6B3](../backlog.md#liga6b3--unified-checkout-handoff) and again before launch, recheck the announced Danish transition date of 12 January 2027 with the provider. Verify approved artwork, buttons, redirect domains, Danish and English copy, browser and app redirect restrictions and existing payment journeys before changing branding. Keep MobilePay terminology and reject unverified hosts.

### Before any production decision

- Complete actual MT acceptance, mobile and cross-browser return paths, real webhook delivery, retry and rotation, suspension and delayed adjustments. Preserve the [deferred Stripe requirements](LIGA6B1-stripe.md#deferred-stripe-acceptance).
- Have each merchant approved for the exact product, settlement and currency. Review fulfillment, lawful capture timing, cancellation, refunds and withdrawal independently. Require explicitly approved live activation and validated isolated secrets. No current flag enables it.
- Complete processor and data-sharing agreements, GDPR roles, privacy notices, data minimization, retention, access and deletion procedures, payment security assessment, incident response, accounting exports, settlement and audit reconciliation. A hosted wallet alone establishes no formal compliance.
- Complete independent scheduled recovery, monitoring, secure guest recovery and receipts, operator discrepancy resolution and accessible human-readable refund controls. Rehearse restore and verify approved branding before launch. See the [roadmap](../backlog.md#payment-milestone-acceptance-criteria).
