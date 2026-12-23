# LIGA6A • Shared payments

This is a local review of the simulation foundation on top of `489ebdf` (LIGA-MAIL1-R2). There are no live adapters, payment secrets, external account calls or production payment routes. No CVR is needed.

## Try it locally

1. Start the development API and Angular client as described in the [README](../../README.md). Select an organization where you are an owner.
2. Open a tournament's registrations, expand **Simulated payments** and confirm activation. This applies to the organization. It enables the simulator for DKK, EUR and SEK by default. Existing registrations remain outside the ledger.
3. Submit a new paid registration as a guest or verified team manager. The receipt shows the current balance by currency. Choose **Start checkout** and an outcome. A failed or cancelled attempt may be retried while the place remains allocated. **Interrupt response** commits a simulated capture and loses its acknowledgement. Refresh to query the durable result. There is no charge on form submission.
4. A guest can return to the registration page in the same tab for the last checkout for that tournament. A signed-in submitter can reopen it from account registrations. Access still requires current membership of every included team. The receipt is historical. The payment panel is current.
5. In registration details an owner can inspect payment status, refund a specified amount against one team in minor units or refund the remaining capture. Only the owner can run the simulated payer flow for a manual registration. Online payment actions belong to the participant.
6. For a repeatable demonstration, build Angular with `npm --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6a/web`, build the API in Release, then run `python scripts/review-liga6a.py` with Playwright, Pillow and Edge installed. The harness creates a temporary SQLite database, synthetic data and a random owner password. It uses only loopback.

### Browser evidence

Captured from Angular and the running API. The desktop example combines a team fee with nine player fees. The mobile example uses a single team.

| English desktop | Danish mobile |
| --- | --- |
| ![English simulated checkout](LIGA6A-screens/en-checkout.png) | ![Danish simulated checkout](LIGA6A-screens/da-checkout.png) |
| ![English payment result](LIGA6A-screens/en-paid.png) | ![Danish payment result](LIGA6A-screens/da-paid.png) |

[Initial balance](LIGA6A-screens/en-due.png) · [Owner view after a partial refund](LIGA6A-screens/en-refund.png)

## Trust boundaries

| Host environment | Available money path | Credentials and identity |
| --- | --- | --- |
| Development | Explicit organization activation, simulation only | Development namespace, no merchant secrets |
| Testing | Same deterministic scenarios with a replaceable clock | Testing namespace and disposable database |
| Staging | Simulation only behind the existing protected host and participant gates | Staging namespace, no live or provider test secrets |
| Production | Disabled. The live provider allowlist is empty. | No simulator registration, checkout, event receiver or configuration UI endpoint |

`PaymentPolicy.Load` derives the realm from the host. It rejects unknown realms and provider configuration overlays, including legacy enable flags. An explicit legacy false value is harmless. `ValidateStore` checks the database after migrations and before account bootstrap. The hosted database, deployment identity, TLS, staging access and origin checks remain in force. An incompatible database must be isolated and investigated. Never edit its realm labels to make startup pass.

Every configuration version is bound to an organization, realm, provider, mode, merchant, activation, onboarding state, enabled methods, currency set, callback and reservation duration. Owners append versions with an expected previous version. The API accepts only activation, currencies, minutes and version. Merchant names and callback paths are server-derived. Secret reference fields must be empty for the simulator. The only approved combination today is an explicitly activated simulated merchant. Activation does not confer any real merchant approval.

Provider resolution checks the pinned configuration, tenant, currency and namespaced reference. Execution rechecks the approved merchant, active organization, current configuration, operation, revision and expiry. The gateway key and transaction reference include realm, provider and organization. The callback path includes the realm. The Data Protection purpose also binds the realm and callback. No feature or tenant setting can enable a production simulator or real staging payments. Deployment operators must continue to keep other environments' secrets out of the host and process entirely. Application validation cannot secure unrelated credentials injected by a hosting administrator.

Owner-only reads and writes revalidate the session and selected organization under the database lock and require the tournament slug and registration to match. Neither platform administration alone nor fixture, scoring or tournament edit permissions grant financial access. Team checkout requires a verified submitter who still manages all lines. A guest uses a separate random 256-bit bearer capability sent in a header. Only its domain-separated digest is stored with enrollment. It is never placed in a URL or returned by a status request. Closing the tab, replacing its latest guest registration or blocking session storage can remove resume access. No recovery by reference or email lookup is provided.

Payment responses use private no-store caching. Participants receive an opaque checkout handle and revision, amounts and team display information. Provider keys, underlying entry IDs, actor IDs and merchant information stay private. The simulator accepts scenario choices only. No account numbers, card data, banking details or authentication credentials are collected. No redirect or browser-supplied payment amount settles an obligation. Refund amounts are owner instructions bounded by the remaining captured amount on the selected line.

## Model and transitions

```mermaid
erDiagram
  Organization ||--o{ MerchantConfiguration : versions
  TeamRegistration ||--o| RegistrationFinance : enrolled
  RegistrationFinance ||--o{ PaymentObligation : contains
  RegisteredTeam ||--o| PaymentObligation : priced
  PaymentObligation ||--|{ ObligationChange : debits_and_credits
  RegistrationFinance ||--o{ PaymentAttempt : attempts
  MerchantConfiguration ||--o{ PaymentAttempt : pins
  PaymentAttempt ||--|{ PaymentAllocation : plans
  PaymentObligation ||--o{ PaymentAllocation : covers
  PaymentAllocation ||--o{ PaymentMovement : journal
  PaymentAttempt ||--|{ PaymentOperation : intents
  PaymentOperation ||--o| SimulatedResult : gateway_key
  PaymentAttempt ||--|{ PaymentEvent : history_and_webhook_receipts
```

The registration determines organization and tournament. Each payable entry has at most one obligation. The opening amount and subsequent signed changes carry a financial revision, quantity, time and actor where known. Unit price, pricing model and currency come from the immutable receipt. The revision covers allocation, category, entry identity, current quantities and snapshot prices. Taking a temporary hold preserves the quoted financial revision. Transfers retain the accepted price snapshot. Corrections use the existing roster and squad bounds.

Amounts are integers in minor units. Each line is bounded by the existing signed 32-bit registration limit. Twenty lines fit in a checked 64-bit total of at most 42,949,672,940. Free and unallocated entries have no opening debit. A quote, offer or checkout allocation records no cash. Payment movements distinguish authorizations, captures, refunds, external settlement and credit settlement. The latter is a non-cash record of how much of a refund discharged an existing credit. This preserves the correct amount due on a subsequent increase. General refunds do not automatically demand repayment. There is no external-payment write API.

```mermaid
stateDiagram-v2
  [*] --> Outstanding : allocated positive fee
  Outstanding --> Pending : reserve and create
  Pending --> Authorized : provider authorization
  Authorized --> Paid : capture
  Pending --> Paid : direct capture
  Pending --> Failed
  Pending --> Cancelled
  Pending --> Expired
  Pending --> Superseded : incompatible revision
  Authorized --> Cancelled
  Failed --> Outstanding : retry available
  Cancelled --> Outstanding : place still allocated
  Paid --> PartiallyRefunded
  PartiallyRefunded --> Refunded
  Paid --> Refunded
  Paid --> PartiallyPaid : new debit
  PartiallyPaid --> Pending : explicit checkout
  Pending --> Review : response missing
  Review --> Paid : confirmed in time
  Expired --> Review : late funds
  Superseded --> Review : late funds
  Paid --> Review : credit due
```

The diagram combines attempt state with the participant balance. **Review** is a blocking condition, independent of received cash. A paid currency can coexist with an outstanding balance in another currency. Nothing due, free, paid, failed, cancelled, expired and refunded remain distinguishable. Cancellations and reductions append credits. No automatic charge or refund occurs. The retry starts a new attempt on the same obligations.

```mermaid
stateDiagram-v2
  [*] --> Waiting : category full
  [*] --> Submitted : place available
  Waiting --> Offered : capacity reconciled
  Offered --> Accepted : accepted in time
  Offered --> Expired
  Offered --> Declined
  Submitted --> CheckoutReserved : first online checkout
  CheckoutReserved --> Submitted : payment or release before expiry
  CheckoutReserved --> Expired : hold expires
  CheckoutReserved --> Cancelled : withdrawal
  Submitted --> Accepted : organizer confirms
  Submitted --> Cancelled
  Accepted --> Cancelled : withdraw sporting team first
  Expired --> [*] : capacity available to queue
```

The provisional simulation hold lasts 15 minutes, configurable from 1 to 1,440. It replaces the existing occupied place with one reservation. Accepted, manual, already paid and sporting places are preserved on checkout expiry. The existing allocation reconciler expires holds and offers places to older queued teams first. Expiration is evaluated against UTC on access, including during payment confirmation. Allocation changes never create sporting teams through a payment callback. A late capture posts the money and requires review without reclaiming capacity. Unresolved authorizations also require review. The owner still needs to approve a registration payment deadline.

## HTTP contract for local review

| Route | Authorization and behavior |
| --- | --- |
| `GET` and `POST /api/admin/payments/configuration` | Owner of the selected organization. Read the current version before posting `active`, `currencies`, `reservationMinutes` and `version`. Changes are append-only. |
| `POST /api/payments/{reference}/status` | Verified submitter or the guest's `X-Checkout-Access` value from submission. Reads current balances and reconciles ambiguous results. |
| `POST /api/payments/{reference}/command` | Same authority. Requires a UUID `Idempotency-Key` and the latest financial `revision`. The initial `Checkout` command selects an allowed provider and currency. Subsequent commands use the opaque checkout handle. |
| `POST /api/admin/payments/{slug}/{reference}/status` and `/command` | Recheck the owner's membership and tournament. Only the owner can request `Refund`. For a partial refund supply the receipt's checkout handle, `entryId` and `refundMinor`. |
| `POST /api/payments/events/{realm}/simulation` | Accepts a signed simulator notice at this host's exact callback path. Clients have no signing endpoint. |

Financial API writes return the current authorized view on a valid replay. An incompatible command or stale revision conflicts. Refresh status after an ambiguous response. Never interpret a transport failure as a declined charge. Sensitive values should stay out of request logging, support tickets and analytics.

## Retry and recovery contract

1. Under `BeginWriteAsync`, revalidate authority and revision, load the canonical lines, create one currency-specific attempt and persist the operation intent. SQLite reserves the writer. MySQL takes the existing InnoDB lock. The nullable unique open-registration key spans providers and currencies. One unresolved operation blocks a different charge or refund. A request UUID is unique per enrollment and is bound to the actor, command and revision. Replays return current authorized state. Changing the payload under the same UUID conflicts.
2. Commit and dispose before calling the provider. The simulated acquirer uses its own short transaction and a unique operation key. Pending, authorize, capture, success, failure, cancellation, expiry, lost acknowledgement and refunds are deterministic. No amount is read from the payer for a charge.
3. In a fresh transaction, validate the normalized response, apply per-line movements, update capacity, mark the operation complete and store its unique event key. Verified webhook receipts have a separate deduplication key and record whether the result was already applied. Delivery is acknowledged after commit. Older pending events cannot rewind settlement.
4. Status requests by the authorized participant or owner reconcile incomplete operations by querying the provider. A verified event can also complete them. Only the simulator can prove an operation absent by atomically fencing the missing result after two minutes. A real timeout must be queried at the provider or escalated. Never resubmit an unknown debit. If a valid capture arrives after a cancellation or expiry its journal entry remains and review blocks another checkout.

Payment state and recovery work survive restarts in SQL. Recovery is access-driven. There is no background polling SLA, process-local work queue or dependency on an always-running IIS process. An owner can request status in registration details. Corrections, delayed authorizations, suspended merchants and late payments can require human review. The milestone has no manual resolution or payout workflow. Keep the affected registration blocked until the provider and internal journal have been checked.

The simulated event endpoint verifies a detached Data Protection token over the exact request digest, checks the namespace, and compares the event against the gateway result. Invalid deliveries are rejected without storing raw payloads or signatures. The signer is internal to the test harness. A lost test key ring can invalidate old signatures. SQL status recovery remains available. No webhook endpoint bypasses staging access.

## Provider contract and next integrations

| Capability | Interface and responsibility |
| --- | --- |
| Checkout and status | `IPaymentProvider` creates the request and identifies an authoritative result by the server's operation reference. |
| Separate authorization and capture | `IAuthorizePayment` and `ICapturePayment` are independently discoverable. Authorization does not count as cash. |
| Cancellation | `ICancelPayment` closes the provider request when supported. |
| Refund | `IRefundPayment` advertises partial support. Full reversal uses the remaining unrefunded capture. |
| Webhook | `IVerifyPaymentWebhook` checks raw bytes and headers before producing a normalized notice. |
| Reconciliation | `IReconcilePayment` resolves uncertain outcomes. Status lookup is the fallback for a provider without special reconciliation. |
| Test scenarios | `ISimulatePayment` is restricted to the simulated mode. |

Future adapters need provider-controlled checkout handoff, scoped secret resolution, provider-specific state mapping and callback verification, separate test/live origins, durable external references and reconciliation against provider totals. Preserve operation identity across retries. Register each capability only if it exists. No common organizer-controlled flag may assert payment.

- **Stripe** should bind the merchant account and mode to hosted Checkout and the underlying payment, verify the original webhook body, reconcile asynchronous outcomes, and map each capture and refund independently. See [Stripe webhook guidance](https://docs.stripe.com/webhooks) and [idempotent requests](https://docs.stripe.com/api/idempotent_requests).
- **Direct Vipps MobilePay** should bind the sales unit and merchant serial number, retain payment and operation references, distinguish reservation from capture, and check authoritative details when events are delayed. See [ePayment operations](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/), [operation references](https://developer.vippsmobilepay.com/docs/APIs/epayment-api/api-guide/concepts/) and [webhook authentication](https://developer.vippsmobilepay.com/docs/APIs/webhooks-api/request-authentication/).

## Migration and operational review

SQLite `20261223152025_SharedPayments` and MySQL `20261223152020_SharedPayments` independently add ten tables after TeamDiscovery. There are no updates to previous tables or historical backfills. Existing accounts, hashes, memberships, snapshots, offers, sporting data, media and other installations retain their existing handling. Existing clients without the guest capability cannot resume a new guest payment. Release the matching client and API together.

Foreign keys restrict deletion and bind allocations and operations to the same enrollment. Unique keys protect line obligations, change versions, attempts, provider requests, movements and processed events. SQL checks bound amounts. EF rejects edits or deletes to journal rows and configuration history. Attempt state and one-time operation completion remain mutable. Direct database administration still requires separate least-privilege controls.

The release rehearsal requires the exact previous history, approved next migration, unchanged pre-existing inventories, the exact new column inventory and empty new tables. The local workflow pin is updated. No hosted approval variables, production settings, IIS configuration or databases were changed. Before any hosted rollout, run the protected migration rehearsal and recovery steps with owner approval. Do not downgrade a populated payment store. A down migration removes the new tables. Preserve the journal and reconcile provider activity across any restore window.

## Production activation checklist for a later release

- [ ] Complete the chosen provider milestone and hosted checkout. Review its capability map, method and currency rules, separate callbacks, replay behavior and operational support.
- [ ] Obtain merchant approval for the specific organization. Verify legal identity, settlement destination, currency, fees and refund authority. There is no assumed central merchant or commission.
- [ ] Provision live-only secret references, environment-specific signing keys, least-privilege access, rotation and a tested recovery path. Keep sandbox and staging identities segregated.
- [ ] Verify approved production origins, Webhook TLS and signature checks, event replay handling, durable scheduled follow-up, monitoring and incident ownership. Rehearse outage, expiry, late payment, duplicate request and recovery scenarios.
- [ ] Approve business policies for payment deadlines and release of places, authorization lifetime, retries, refunds after reductions and withdrawals, credits, external settlement, manual adjustment authority, disputes and reconciliation.
- [ ] Review accounting exports, receipts, tax and retention periods, erasure restrictions, legal holds, data access, processor agreements, deletion of expired guest capabilities and redacted operational logs. This work makes no PCI DSS or GDPR compliance claim.
- [ ] Complete backups, migration and compatibility checks. Require independently verified onboarding and an explicit, audited owner activation for the live merchant. Leave disabled on missing, suspended, mismatched or unapproved configuration.

The real integrations, unified checkout, automated financial messaging, finance workspace, dashboards, onboarding and contact form remain outside this milestone.

## Local validation • 23 December 2026

Results are per run. Several suites exercise the same cases on separate providers.

| Suite | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Portable backend, final Debug build, `LegacyImport!=true` | 278 | 0 | 10 |
| Full MySQL 8.4 Release integration run, before final hardening | 153 | 0 | 0 |
| MySQL payment cases after final hardening, Debug | 18 | 0 | 0 |
| MySQL native dump, restore and upgrade suite | 5 | 0 | 0 |
| Final Release MySQL rerun of payment, database foundation and migration cases | 31 | 0 | 0 |
| Angular `npm test` | 79 | 0 | 0 |
| Python release planner, protection and mail header checks | 25 | 0 | 0 |
| Python recovery checks including network-isolated MySQL restore | 10 | 0 | 0 |

The portable run skipped nine database-specific cases and one opt-in load benchmark. The retired SQLite import path was excluded as in the repository instructions. MySQL ran against the local Compose integration service using fresh disposable schemas. The upgrade tests include populated TeamDiscovery databases on both providers. Both EF contexts report no pending model changes. The final portable and focused MySQL tests include the history write guard, separate webhook receipts, refund of credits followed by another increase, configuration suspension and absent production routes.

Debug and Release solution builds finished with zero warnings and zero errors. Angular development and production builds passed. The checkout harness exercised owner activation, guest submission, two pricing models, reload, authorization, capture, direct success, partial refund and full remaining refund in Edge. The existing account, discovery and Edge/Chrome verification browser scripts also passed. Verification initially timed out loading a signup page. Matching the discovery test server's connection backlog fixed the repeatable failure. The first sandboxed portable run could not write the ASP.NET test key ring. The results above are from the successful rerun with local key storage available.

No hosted rehearsal, candidate promotion, deployment or provider test environment was used. The screenshots are local. The staging migration still requires its separate protected rehearsal and owner approval.
