# LIGA6C · Transactional mail, receipts and guest recovery

**Local owner review · 28 December 2026** · Base `137eaf4b1c8af6bc9cd3bdad5e3b851cafc4d96c`. Staging still has 15 MySQL migrations through UnifiedCheckout. No push, hosted release, mailbox access, DNS change or real transaction was part of this review.

[Open the visual gallery](LIGA6C-gallery/index.html) · [Danish receipt PDF](LIGA6C-gallery/da-receipt.pdf) · [English receipt PDF](LIGA6C-gallery/en-receipt.pdf) · [Validation record](LIGA6C-validation.md)

## Owner review

Start with the two languages side by side. These are sanitized synthetic messages captured from the running application in Edge. Each email has HTML, plain text, a 390 px view and a 1024 px view. The gallery substitutes a local copy of the embedded crest and an inert example origin. Credentials were removed before saving the examples. The PDF examples are browser print output.

| Check | Dansk | English |
| --- | --- | --- |
| Registration with a waiting team | [Tilmelding](LIGA6C-gallery/da-registration-390.jpg) | [Registration](LIGA6C-gallery/en-registration-1024.jpg) |
| Paid and confirmed as separate events | [Betaling](LIGA6C-gallery/da-payment-390.jpg) · [Plads](LIGA6C-gallery/da-participation-390.jpg) | [Payment](LIGA6C-gallery/en-payment-390.jpg) · [Place](LIGA6C-gallery/en-participation-390.jpg) |
| Print and later adjustments | [Kvittering](LIGA6C-gallery/da-receipt-390.jpg) · [Delvis refundering](LIGA6C-gallery/da-partial-refund-390.jpg) | [Receipt](LIGA6C-gallery/en-receipt-1024.jpg) · [Final refund](LIGA6C-gallery/en-full-refund-390.jpg) |
| Waiting list and guest access | [Tilbud](LIGA6C-gallery/da-offer-390.jpg) · [Gæst](LIGA6C-gallery/da-guest-recovery-390.jpg) | [Offer](LIGA6C-gallery/en-offer-390.jpg) · [Guest](LIGA6C-gallery/en-guest-recovery-390.jpg) |
| Mail addresses in organization administration | [Indstillinger](LIGA6C-gallery/da-settings-1024.jpg) · [Historik](LIGA6C-gallery/da-history-1024.jpg) | [Settings](LIGA6C-gallery/en-settings-390.jpg) · [History](LIGA6C-gallery/en-history-390.jpg) |

**Exercise on a disposable local installation.** Use the [participant setup](../participant-accounts.md), a loopback web origin, enabled local accounts and simulator. Use only reserved example addresses. The [gallery harness](../../scripts/review-liga6c.py) runs the services itself against a Release API and development web build with Playwright and Edge. The default development web build path for this harness is `artifacts/liga6b3/web/browser`. Supply `LIGACUP_REVIEW_API_DLL` with the local Release DLL path. It replaces the gallery with fresh synthetic examples. Protect the transient local mailbox and never attach unsanitized capture JSON to an issue.

1. Choose Dansk or English. Sign up, inspect the captured verification, open the link without approving, then explicitly confirm. Reset and change the password. Confirm an address change and compare the two security alerts. Check that the previous address learns no replacement address.
2. As organization owner open **Mailadresser / Email addresses**. Keep the public address separate. Authorize a verified internal registration address and a payment address. Select the language, save and refresh. Override one tournament with no recipients, then restore inheritance. Compare the masked history. A failed, eligible row permits a single manual retry. Check that an ambiguous submission offers no retry.
3. Register two teams, one waiting and one allocated. Review amounts and the absence of a guarantee for the waiting team. Try free, offline and waiting-only entries. Increase capacity, open the offer twice and confirm a decision once. Try expiration, organizer rejection and cancellation.
4. With manual confirmation, record a simulator capture and inspect the payment message while the team awaits confirmation. Confirm the place, transfer it to sporting participation and check the history for a single confirmation. Repeat with automatic confirmation. Check the test label on both organizer and participant copies.
5. Open **Kvittering / Receipt** from the payment history, print or use the browser’s Save as PDF destination. Record a partial and then the remaining refund. Reopen the original. Its ID, allocation snapshot and amounts should be unchanged. An existing confirmation should remain in force.
6. Close the original guest tab. In a separate browser profile request a link with the registration reference and original address. Open the captured link, confirm once, inspect the original receipt and try the old access and link. A second registration should be inaccessible. These exercises demonstrate local scope only. Keep the original tab on hosted staging.

### Decisions awaiting sign-off

- Propose no organizer subscriptions on upgrade. Offer registration activity, financial activity and discrepancy notices separately, Danish by default. Keep participant and security messages independent. Approve recipients and who may mark a contact verified before real use.
- Approve the wording, Copenhagen time, contact address, test labels and informational receipt terminology. Review whether separate team notices should be grouped for large entries. No promotional reminders, automatic refunds or new payment deadline.
- Review five automatic attempts, one narrow owner retry, the staging budgets, a two-day general relevance window, cleanup and alert thresholds below. Confirm the key custodian and restore procedure.
- Select and qualify a protected scheduler. The proposed trigger needs no additional database or broker. No scheduling service or paid plan has been activated.

## Architecture and migration boundary

The existing account, registration, capacity and payment writers continue to determine business outcomes. [MailEvents](../../LigaCup.API/Notifications/MailEvents.cs) records proof and registration intent directly and observes actual changed allocations and verified account credentials during asynchronous saves under the application writer. [PaymentWorkflow](../../LigaCup.API/Payments/PaymentWorkflow.cs) records receipts only for new capture/refund movements before committing. A rollback removes the business change and its mail together. A unique event key scopes replay to the event, kind and destination role. Existing command/event deduplication and change detection prevent repeated saves, page views or policy edits from inventing events.

```mermaid
flowchart LR
  A[Authorized business transition] --> B[Existing database writer]
  B --> C[Grant, allocation or journal]
  B --> D[Notification intent]
  C --> E[Receipt snapshot for new movements]
  D --> F[Commit together]
  E --> F
  F --> G[Mail job claims a lease]
  G --> H[Check scope, proof, state and limits]
  H --> I[Commit attempt before submission]
  I --> J[SMTP or isolated capture outside database transaction]
  J --> K[Record result under the same lease]
  L[Finance job] --> M[Existing provider reconciliation]
  M --> B
```

[Schema](../../LigaCup.Domain/Entities/Notifications.cs) · [MySQL migration](../../LigaCup.Infrastructure/Migrations/MySql/20261228074949_TransactionalMail.cs) · [SQLite migration](../../LigaCup.Infrastructure/Migrations/20261228074959_TransactionalMail.cs)

```mermaid
erDiagram
  REGISTRATIONS ||--o{ NOTIFICATION : scopes
  USERS ||--o{ NOTIFICATION : account
  NOTIFICATION ||--o{ DELIVERY_ATTEMPT : records
  REGISTRATIONS ||--o{ PAYMENT_RECEIPT : owns
  PAYMENT_MOVEMENT ||--o| PAYMENT_RECEIPT : anchors
  PAYMENT_RECEIPT ||--o{ NOTIFICATION : references
  MAIL_PREFERENCE ||--o{ NOTIFICATION : routes
  PAYMENT_ATTEMPT ||--o| RECONCILIATION_CHECK : defers
  JOB_LEASE {
    string job PK
    string owner
    datetime untilUtc
    long lastTrigger
  }
```

The diagram includes logical references. Notification scope is optional and checked again at send time. Only attempts cascade with deleted mail. Receipt references to the registration and first movement use restrictive foreign keys.

| Record | Purpose |
| --- | --- |
| Notification | Random ID, unique event digest, kind and template version, recipient and optional user/contact, language, organization, tournament, registration, team and receipt, request tag, proof digest and transient ciphertext, UTC creation/due/expiry, state, lease, submission flag, counts, last attempt, acceptance, failure and retry flag |
| DeliveryAttempt | Lease ID, notification, start, end and classified outcome. No MIME body, protocol transcript or exception detail |
| PaymentReceipt | Stable reference and one immutable snapshot for a movement group, unique first movement |
| MailPreference | Organization plus tournament ID, version, inheritance, language and bounded contact choices bound to the selected addresses. Zero denotes the organization default |
| JobLease | One owner, expiry, last accepted external timestamp, start, last successful finish and failure count per job |
| ReconciliationCheck | Attempt ID, failed checks and next lookup time. The payment operation remains authoritative |

Add nullable `Registrations.Language` for new requests. Preserve every prior row, grant, checkout binding, confirmation setting, allocation, financial record, contact and sporting result. The six new tables are empty on upgrade. Historical entries have no synthetic mail or fabricated receipt. An older movement can appear in history without a document. New changes to existing registrations can create real notifications. Existing grant digests still work within their original lifetimes. An old memory queue cannot be reconstructed, so drain it before the first replacement and use normal resend if needed.

## Event catalogue and selection

| Source of truth | Participant | Optional organizer |
| --- | --- | --- |
| Issued account grant | Verification, resend, password reset or pending new address proof to its bound address | None |
| Verified credential change | Password change/reset alert and completed email change alert. The previous verified address gets a separate minimal warning | None |
| Committed online or manual registration | One receipt of registration, including all waiting teams and conditional fees | Registration summary with current status and any manual review needed |
| Allocation moves to waiting or offered | New waiting placement, or time-limited offer with explicit accept/decline | None |
| Offer decision or expiry | Accepted place, decline, or expired reservation. No duplicate confirmation for acceptance | Accepted offers under registration activity |
| Actual place confirmation | One affected team per transition, including separate manual and automatic transitions | Existing registration or payment summary includes current status. No second automatic confirmation to organizers |
| Cancellation, rejection or checkout reservation expiry | Affected team, actual state and relevant payment guidance. Refund assessment is separate | Cancellation under registration activity |
| New capture or refund | Immutable receipt details plus separately labelled current status and guidance | Payment or refund summary |
| A new financial review reason | Caution against another payment while checking | Discrepancy category |
| Eligible local recovery request | Original registration mailbox only | None |

The registration's responsible adult receives participant mail. Rendering cancels a stale address or an unavailable tenant. It excludes private organizer notes, children’s individual information, passwords, card details, processor identifiers and arbitrary reply addresses. Online obligations are shown per currency only when the active configuration supports them. Free entries and waiting places carry no online payment request. A payment awaiting manual confirmation remains pending in the participation section. A sporting transfer alone creates no confirmation.

A redirect, pending payment, authorization, failed card attempt, refresh, automatic retry or refund request produces no success notice. An unresolved provider result never triggers a failure email. Actionable balances appear in the registration, offer and payment messages. Reservation expiry follows a capacity transition. Review guidance tells people to wait. Late money does not reclaim a released place. Refunds do not revoke confirmations.

The existing contact screen manages public addresses separately. Server-side owner permission is required for internal settings, history and retries. Up to ten distinct active, verified operational, registration or payment contacts may be chosen. Registration contacts receive no monetary breakdown. Payment contacts cannot receive general registration events. Public visibility alone grants nothing. Current rules are checked on selection and submission. A changed address needs fresh selection. A tournament can inherit, replace or explicitly mute defaults. A single address is deduplicated within each internal routing decision. Existing contact verification is an owner assertion, so verify mailbox control operationally before enabling financial mail.

Account proof requests and guest requests select Danish or English. Security alerts use the last known account notification language. New registrations remember the web preference. Internal routes have their own language. Missing or unsupported participant language falls back to Danish. [Rendering](../../LigaCup.API/Notifications/MailRenderer.cs) uses a shared table layout, inline styles, descriptive actions, a CID crest with visible wordmark, escaped text, trusted origins, currency codes and Copenhagen dates. The same content is available as plain text. No pixels, scripts or analytics.

## Delivery and interruptions

[MailWorker](../../LigaCup.API/Notifications/MailWorker.cs) uses a short serialized claim, a separate preflight and durable attempt, then a short fenced result commit. SMTP runs outside all three transactions.

```mermaid
stateDiagram-v2
  [*] --> Queued
  [*] --> Scheduled
  Queued --> Processing
  Scheduled --> Processing
  RetryScheduled --> Processing
  Processing --> Processing : abandoned before submission, reclaim
  Processing --> RetryScheduled : temporary or budget hold
  Processing --> Accepted : successful SMTP response
  Processing --> Captured : local sink
  Scheduled --> Captured : gated testmail pickup
  Processing --> Uncertain : interrupted after submission marker
  Processing --> Failed : permanent or exhausted
  Processing --> Expired : insufficient remaining lifetime
  Processing --> Cancelled : stale state or route
  Queued --> Cancelled : superseded proof
  Scheduled --> Expired
  Failed --> Queued : one eligible owner retry
```

- A two-minute lease and random owner fence prevent a second worker from submitting a claimed row. After a crash before the durable submission marker, the next worker can reclaim it. Once marked, even a crash immediately before sending is treated conservatively. If SMTP might have accepted a message and the final commit is missing, abandon automatic retries and mark the attempt uncertain. A late worker cannot overwrite another owner’s result. Neither SMTP nor Message-ID provides exactly-once delivery.
- A successful SMTP response means the service accepted the message. There is no inbox or bounce confirmation. MailKit keeps certificate validation and required STARTTLS. Use the existing protected [sender configuration](../account-mail.md#staging-configuration). Each external retry reuses `liga-staging-{notification-id}@ligacupfodbold.dk` as Message-ID. A connection loss or cancellation while sending without a definitive SMTP rejection is ambiguous. Explicit temporary 4xx responses and pre-submission connection errors/timeouts retry. Authentication failures, permanent rejections and invalid preparation stop.
- Provisional default of five total automatic submissions. Delay starts at 30 seconds, doubles and adds roughly 25% maximum positive jitter. A quota hold takes about five minutes plus jitter, consumes no submission and ends at expiry. Suppress links with insufficient time for the configured transport deadline. An owner may requeue one eligible unexpired, failed registration-related message after connection, authentication, transient rejection or timeout failures. No credential, uncertain, cancelled, accepted, expired or superseded row qualifies. The same row goes through authorization, current state, quota and expiry checks again.
- The [shared file budget](../../LigaCup.API/StagingMailLimits.cs) is reserved immediately before submission, under an exclusive lock with atomic replacement. Staging rolling limits are 5 per normalized address, 8 per account, 12 per connection IP, 16 per organization and 24 globally per hour, plus 60 globally per 24 hours. Each external attempt consumes capacity, including failures and retries. The site’s existing IP attribution and shared-host caveats still apply. Background operations without an IP share an unknown bucket. Quota exhaustion can delay urgent notices. Protect and retain `App_Data/staging-mail` across replacements. An unavailable or corrupt ledger fails closed. These limits are application policy.

### Proof custody and recovery

[MailProofs](../../LigaCup.API/Notifications/MailProofs.cs) protects only the temporary 32-byte random proof represented as 64 hex characters. Ordinary account, offer and checkout records keep their existing purpose-bound digests. AES-256-GCM uses a fresh 96-bit nonce, a 128-bit tag and associated data covering notification ID, kind, account, registration, team, proof digest and destination. The key is derived using HMAC-SHA256 with an environment-specific mail-purpose label. The release ID is excluded to support replacement. A wrong environment, key or binding fails closed.

Use a high-entropy environment-specific `MailKeys__Current` of at least 32 characters from protected configuration. The compatibility fallback on staging is a purpose-derived key from the persistent, protected JWT signing secret. Compromise of that root affects both systems. Prefer dedicated custody for activation. Local development generates a persistent random key under `App_Data/mail.key` when no explicit key exists. Keep it private and outside source control, archives and public roots. Tests use disposable values.

Before a planned rotation, preserve the old root separately in restricted custody, deploy the new current value with the old one in `MailKeys__Previous`, and verify delivery of a pre-rotation fixture after restart. New proofs use only the current value. Retire the previous key after all dependent work expires or is cancelled and restore requirements have been settled. Do not rotate twice across outstanding proof generations. The staging quota and sealed SMTP configuration also depend on the existing signing root. Coordinate their separate migration before rotating that root. For suspected compromise freeze submissions, revoke affected grants and sessions, rotate all affected secrets and require fresh authorized requests. Never submit plaintext backups to support.

Workers re-read the authority, destination and expiry. Superseding an undelivered proof scrubs its ciphertext. An in-flight attempt can finish but loses retry material. An already mailed account link retains the existing proof rules, including revocation on successful use. Verification requires an explicit action, preserves first-sign-in protections and has no password field. Staging uses 24 hours for verification and address confirmation and ten minutes for reset. The bound browser and existing request controls remain. Account delivery to synthetic staging addresses uses a session-bound digest, encrypted database payload and one private pickup within ten minutes. The existing signup-session resend cache remains process-local. A lost session can require a new authorized request. No fallback from failed SMTP to private pickup exists.

Offers reuse the existing offer digest, expiry, queue and explicit accept/decline operation. The browser removes the fragment and inspects the offer. Inspection makes no decision. Rotating the organizer-issued access code also invalidates a queued offer link. The actual allocation determines subsequent messages.

[Guest recovery](../../LigaCup.API/Payments/GuestRecovery.cs) requires an online, guest-only registration in the correct payment realm, original contact binding and access to the destination mailbox. Existing unbound enrollments with prior contact corrections are excluded. The initial request returns the same empty acknowledgement for unknown, mismatched and eligible cases. The limiter permits 12 requests per IP per five minutes and eligible reissue is delayed two minutes. A fresh request supersedes the earlier proof. The 15-minute link arrives as a fragment, is stripped promptly and requires explicit POST exchange. Serialized single-use consumption rotates access to a 60-minute registration-only credential, invalidates the old access and grants no account session or other registration. Status and payment safety checks still apply.

**Hosted recovery stays disabled in the API and UI.** The local mailbox and independent browser profiles cannot qualify real ownership. Before changing the local-only guard, obtain specific approval for a narrowly controlled staging qualification with a real mailbox, independent device, protected gate, scanners, adverse cases and post-rotation payment retry. The ordinary hosted recovery route stays closed until that proof and a separate reviewed enablement change. Synthetic pickup must never substitute for it.

### Data minimization and retention proposal

| Data | Local behavior and proposed decision |
| --- | --- |
| Proof material | Destroy ciphertext at terminal outcome, revocation, supersession or expiration. A mail sweep clears up to 100 expired, non-submitting proofs. An abandoned submission resolves by lease. Idle infrastructure delays cleanup, so monitor it. |
| General delivery | 48-hour relevance by default. Proof-bearing work uses its shorter or event-specific validity. Local development prunes up to 50 generated JSON captures older than 30 minutes per sweep. Use disposable profiles and directories. |
| History, failures and attempts | Review 90 days for accepted, captured, failed, cancelled and expired history. Automatic audit deletion is off by default. `Notifications__HistoryDays` enables 30–730 days from creation, at most 50 rows per pass with attempt cascade. Uncertain history is held for investigation. |
| Receipts, journal and unresolved operations | Excluded from mail cleanup. Agree separate accounting, dispute, legal-hold and data-subject handling rules before activation. |
| Backups | Preserve existing encrypted recovery controls. Propose reviewing 30-day rolling operational backups, separately governed recovery points and access logs. No new deletion schedule has been activated. Deleting a live proof cannot remove existing snapshots. |

Treat mailbox addresses, delivery metadata, team labels and keyed client tags as restricted data. Restrict database and backup access, verify host storage encryption and separate the restore and application keys. Mail content necessarily leaves the host once sent. Review GDPR responsibilities, lawful basis and notices for adult contacts, children’s data minimization, processor terms and subprocessors for hosting, SMTP, automation and payment services, international transfers, retention, access/erasure and incident procedures with the owner and advisers. No compliance determination was made.

## Receipt architecture

[ReceiptData](../../LigaCup.API/Notifications/ReceiptData.cs) groups newly recorded components by movement kind, transaction and timestamp within one payment attempt. A payment gets an `LC-` reference and a refund an `RF-` reference derived from the first movement ID. These public identifiers grant no access. Each immutable snapshot contains its registration and tournament, posting time, currency, simulated/sandbox method, applied team lines, fee and status at recording, amount, net and balance in that currency, relevant public contacts and any original receipt reference. The journal keeps the simulator identity. No placeholder provider transaction is created.

The existing scoped status response attaches the saved document to the matching history item. Subsequent views, printing and refunds reuse the original data. Email includes separate current team information so recipients can distinguish posting-time amounts from later participation changes. The authenticated or guest-scoped browser dialog supports print and browser PDF saving without a new public URL, server export store or paid service. Use the browser print preview for long multi-team entries and check pagination on the target device. The test-payment banner remains visible on printed output. The receipt is informational. Legal merchant identity, CVR, VAT status, tax calculation, numbering, correction documents, required issuer/customer details and recordkeeping still need accounting review.

## Independent scheduling and reconciliation

The read-only product review confirmed a Simply.com Basic Suite installation using IIS. [Simply.com cron jobs](https://www.simply.com/en/support/faq/general/356-cron-jobs/) open a URL without following redirects. The documented URL trigger does not demonstrate a protected POST with cookies, fresh headers and signing. SSH crontab support described for PHP does not establish an IIS scheduler. The existing protected release automation can run authenticated scripts. [GitHub schedule limitations](https://docs.github.com/en/actions/how-tos/troubleshoot-workflows) include default-branch dependence and possible delays. An approval-bound release job cannot guarantee an unattended run.

**Proposed path.** Qualify a trusted independently hosted runner that can securely hold two credentials and call both jobs at least once per minute. Measure delays against the shortest valid offer and reset window. Consider existing protected automation for a slower backup check if its default-branch, secret access and approval model allows it. A five-minute best-effort schedule alone is unsuitable for short offers. No new subscription, scheduler registration or workflow with live credentials was created. Normal service must be independent of anyone’s personal computer.

- [Operator client](../../scripts/notification_tick.py) accepts only `mail` or `finance`, with explicit loopback port or fixed staging target. In a separately approved staging exercise it enters the ordinary password gate with `STAGING_GATE_KEY` over HTTPS. It keeps the release cookie in memory, refuses redirects, signs an empty POST to `/api/internal/jobs/{job}` using a dedicated high-entropy `Notifications__TriggerKey` of at least 32 characters and sends timestamp and signature in headers. Provision this separately from mail, gate and signing roots. Protect logs, disable HTTP tracing and never use secrets in arguments or URLs.
- [Job coordinator](../../LigaCup.API/Notifications/NotificationJobs.cs) requires the exact path, verb, empty body, no query, an HMAC-SHA256 signature bound to version, method, path and epoch second, and a 60-second clock window. Missing authentication fails closed. Each job persists a monotonically increasing accepted timestamp and takes its own two-minute lease under the shared writer. A repeated stamp or overlapping invocation cannot execute the job. The endpoint budget is 12 calls per IP per minute. Success is an empty 204. A 409 can indicate overlap, replay, unavailable schema or unsuccessful processing. A 503 during maintenance requires a later tick. No mail or payment payload leaves through this interface.
- Every run checks the exact installed migration sequence and freeze marker. Work receives a 45-second cancellation deadline plus bounded final bookkeeping. The optional in-process pump polls mail every ten seconds on staging and every second in development, finance every minute. Testing disables the pump by default. `Notifications__ExternalOnly=true` suppresses polling for an independent-run exercise. The gallery demonstrates process replacement and signed ticks without the pump. The external runner is still unqualified on Basic Suite.
- Mail claims up to ten rows, prioritizing live proofs. Finance handles overdue reservations and offers in up to four tournaments through existing capacity reconciliation, then selects up to five due attempts in the payment realm. Operations older than 30 seconds with no completion, or expired open attempts, are eligible. Persisted due times catch up on later ticks. A deferred attempt waits roughly one to 64 minutes plus 0–19 seconds of jitter. Global batch size, serialization and backoff limit scheduled provider traffic. The provider adapters retain their own retry and idempotency rules. Live throttle headers and merchant-specific quotas remain to be qualified.
- The finance job reopens the enrollment in the current realm, checks active organization and tournament ownership, resolves the original merchant configuration, refreshes the ledger and uses existing status/reconciliation and Vipps follow-up logic. Requests to a provider run outside the write transaction. Creation, authorization, capture, cancellation and pending refund recovery use existing operation identity. Subsequent receipt and mail writes run under the normal journal writer. Completed discrepancies stay visible for human review. Expired capacity follows the ordinary FIFO logic, including when a late capture is recorded. No guessed settlement or automatic refund.
- Development uses isolated capture. Staging preserves ordinary account SMTP and security mail without an operator session or mailbox allowlist. Business SMTP is closed unless `Notifications__StagingTransactions` is separately enabled after review. Blocked work is recorded and never silently replayed on activation. Synthetic business destinations remain isolated from SMTP and have no public pickup route. Only session-bound synthetic account links use the staging pickup. The staging simulator remains exclusive. Production delivery and scheduler routes are closed. No external provider has been activated.

### Monitoring and alerts

Organization owners can see the latest 100 scoped operational rows, masked recipient, type, tournament, registration ID, creation/attempt/retry times, count, state and sanitized failure. Account and guest proofs are excluded. Separate platform authorization protects `GET /api/admin/platform/notifications`, which provides job timestamps, failures, mail totals by state and reason with oldest creation time, unresolved operations, discrepancies and deferred counts. No body, link, key, full recipient or raw exception belongs in monitoring.

Proposed external monitoring should run independently of IIS and the SMTP service. Use restricted diagnostic access for aggregate sampling and a separate protected deployment watchdog. Do not grant platform privileges to the tick caller. Alert the designated operator through an approved out-of-band channel if freeze persists over ten minutes, release checks fail or no successful job finish is observed for three intervals. Check a growing pending backlog over successive samples, oldest pending age over five minutes, repeated SMTP failures, any ambiguous submission, authentication failure, old unresolved operation or rising discrepancy count. Tighten thresholds for short-lived offers. Deduplicate alerts, require acknowledgement and exercise them before activation. These are recommendations. No live alert destination was configured.

## Release and recovery

1. Obtain owner approval for the exact revision and coordinated staging release. Keep the existing protected release, [freeze and encrypted restore controls](../deployment.md#recovery). Stop independent triggers, apply the freeze, drain in-flight jobs and requests and verify the source release and 15-entry history. Never remove a lock, gate or maintenance marker on a timer.
2. Preserve the DB, app, uploads, private media, quota ledger, relevant key material and SMTP configuration with the existing encrypted backup workflow. Keep protected roots separate. Restore into an isolated environment with SMTP, payment egress and workers disabled. Rehearse the single new migration and compare the old columns and row digests, exact new inventory, empty new tables and untouched financial constraints. Recheck the live inventory under freeze.
3. Check gated readiness and exact account JSON with enabled and staging true, guestRecovery false. Notification availability must be forbidden without the gate, then return exactly version 1 and guestRecovery false. Require application and browser identities, compatibility and inventory to match. Verify a queued synthetic proof survives a controlled replacement with the same keys. Do not flush outbox, lease or quota data. Only the protected release/recovery process may restore writes after review.
4. Re-enable ticks after the approved comparison. Job leases and legitimate business work can then change table digests. Inspect the first successful runs and oldest work. On failure keep the freeze, alert, preserve evidence and use protected forward recovery. A code downgrade after migration is unsafe.
5. For a real point-in-time restore, isolate outbound traffic. Reconcile replayable grants, later submissions and provider movements against newer records before reconnecting. Invalidate lost or ambiguous proofs and suppress potential duplicates. An older copy can resurrect a previously consumed proof or make a sent message appear queued. Do not blindly replay a restored database.

## Delivery qualification and launch gates

The read-only DNS review found the existing apex `v=spf1 include:spf.simply.com -all`, the two `simplycom1` and `simplycom2` DKIM aliases to the corresponding provider selectors, and the `_dmarc` alias to `dmarc.simply.com`. Keep the [earlier audit and Hotmail Junk finding](../account-mail.md#external-deliverability-before-launch) open. Verify the selector actually used, alignment, Return-Path and authentication from specifically authorized received headers. [Simply.com’s script SMTP instructions](https://www.simply.com/en/support/faq/mail/23-outgoing-mail-server-for-scripts/) and [sending policies](https://www.simply.com/en/support/faq/mail/612-email-limits-and-policies/) support the existing authenticated domain and script endpoint. No guaranteed numeric script capacity was established.

- [ ] Approve templates, translation, internal recipients, defaults, caps, retention, support mailbox and receipt terminology.
- [ ] Verify processing agreements, notices, legal identity, VAT and accounting requirements, incident contacts, encryption, key custody and recovery evidence.
- [ ] Separately qualify staging migration, freeze alerts, independent scheduling, replay rejection, missed runs, short offers, SMTP outage and IIS idle/recycle. Test operator access and uncertain outcomes.
- [ ] With explicit approval only, send a few synthetic examples to designated mailboxes. Record Inbox/Junk, From and reply behavior, alternatives, links, blocked images and selector/alignment where authorized. Check Outlook desktop/web, Gmail and Apple Mail plus actual mobile devices. No unrelated mailbox access. Successful authentication gives no guarantee of inbox placement.
- [ ] Qualify a real mailbox and independent-device guest exchange, expiry, contact correction, scanner safety, supersession, lost tab, replay, credential rotation and retry before changing hosted recovery.
- [ ] Complete the existing [Stripe](LIGA6B1-stripe.md) and [Vipps](LIGA6B2-vipps.md) requirements independently, including live rate-limit semantics, uncertain operations, reconciliation and settlement controls. Keep staging simulation-only.
- [ ] Require separate explicit production review and activation work. Production mail, payment and simulator routes remain closed in this candidate.
