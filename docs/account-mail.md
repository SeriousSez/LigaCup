# Account email · LIGA-MAIL1

## What changed

At `9ce3289`, [account endpoints](../LigaCup.API/Endpoints/AccountEndpoints.cs) committed proofs before delivery. The existing `IAccountMail` service used a bounded in-memory queue, loopback JSON capture and a dormant production-only plain-text SMTP path. Staging bypassed the queue for [encrypted single-use pickup](../LigaCup.API/StagingParticipants.cs). No separate previous-address, password-changed or other account security notice existed. There was no staging SMTP credential in the release workflow, no recipient policy and no HTML part. The tester gate dropped the intended action on sign-in.

The same account endpoints, worker and private pickup now support restricted staging submission. [MailKit](../LigaCup.API/AccountSmtp.cs) replaces the old transport inside the worker for explicit STARTTLS, authenticated sessions, MIME alternatives and typed failures. No schema change. No account or tournament feature depends on SMTP. See [participant security](participant-accounts.md) for role, team and password rules.

## Provider and DNS audit, 19 December 2026

Simply.com identifies this product as Windows Basic Suite and lists the existing info mailbox. Its mail-client host is `smtp.simply.com`. The [ASP.NET website instructions](https://www.simply.com/en/support/faq/mail/23-outgoing-mail-server-for-scripts/) require **websmtp.simply.com on TCP 587** from Simply.com web servers. Use the complete mailbox address and password. LIGA CUP requires STARTTLS and normal certificate and hostname verification. A plain connection, implicit TLS and fallback ports are excluded. Do not send from a developer machine or GitHub runner.

[Provider limits](https://www.simply.com/en/support/faq/mail/612-email-limits-and-policies/) require a sender on the authenticated domain. Web submission has no published numeric volume cap, size cap or timeout in these instructions. Abuse, spam and list cleaning are prohibited. The provider discourages very large batches. The separate mail-client service cannot be used from Simply.com web servers and has rate and suspension limits, including possible suspension beyond 300 messages or recipients in two hours. Reconfirm capacity and complaint handling before scaling. The application deadline below is a local choice.

| Record | Observed value and interpretation |
| --- | --- |
| MX and discovery | Priority 10 `mx.simply.com`, autoconfig and autodiscover point to `maildiscover.simply.com`. Calendar and contacts discovery point to `dav.simply.com`. No change. |
| SPF | One apex TXT `v=spf1 include:spf.simply.com -all`. Public resolution also returned the provider include. Keep a single record. |
| DKIM | `simplycom1._domainkey` and `simplycom2._domainkey` alias `dkim1.simply.com` and `dkim2.simply.com` respectively. Both aliases exist. Public TXT resolution returned NXDOMAIN for the first provider target and a key for the second. Inspect the active message selector. If the signer uses a missing key, ask Simply.com to check its target before changing the zone. |
| DMARC | `_dmarc` aliases `dmarc.simply.com`. Public resolution showed an existing `p=reject` policy and provider reporting addresses. No policy change. |

These match the [provider-managed record names](https://www.simply.com/en/support/faq/mail/136-spf-dkim-and-dmarc/). Simply.com documents DKIM signing for web submission. The application uses the same mailbox for authentication, From and the requested envelope sender. Actual Return-Path, signing domain, selector, alignment, authentication and folder require received-message evidence. DNS alone cannot establish them.

## Restricted configuration

[Settings and validation](../LigaCup.Infrastructure/Configuration/StagingMailSettings.cs) define the non-secret defaults. No mail settings belong in Angular, the candidate, ordinary appsettings, release summaries or logs.

| Setting | Source and value |
| --- | --- |
| `Email__Mode` | Protected staging prepare step selects `ApprovedStaging`. `Capture` with the mail inputs omitted disables all external work. A missing file also means capture only. Production is hard disabled. |
| `Host`, `Port`, `Tls` | Pinned to `websmtp.simply.com`, `587`, `StartTls`. |
| `User`, `Sender`, `DisplayName` | Fixed mailbox `info@ligacupfodbold.dk` and `LIGA CUP`. The public sender is also the full login identity. |
| `ReplyTo` | Omitted so replies use From. Only the same mailbox is valid. |
| `TimeoutSeconds` | 15 seconds for the whole attempt, including connection, authentication and sending. Validation permits 3–30. |
| `Email__Password` | Existing GitHub **staging environment** secret `SMTP_PASSWORD_STAGING`. |
| `Email__Signup` | `SMTP_SIGNUP_STAGING`, one exact lowercased address for signup, resend and recovery. |
| `Email__Change` | `SMTP_CHANGE_STAGING`, a different exact destination. Omission disables external change confirmations. The current address must match Signup. |

The staging composite action supplies these inputs only to recovery preparation for API deployments. After candidate verification the release tool seals the settings using AES-GCM with a fresh nonce, the installed release as associated data and a purpose-specific HMAC-derived key from the existing staging signing secret. Only ciphertext travels via verified FTPS as `ligacup-mail.config` outside wwwroot, denied by IIS. The planner and application artifacts receive no mail secrets. Prepare, apply and rollback use identical sealed bytes. Managed-file receipts cover ciphertext integrity. Prior managed files remain covered by encrypted, restore-tested recovery. Keep recovery keys and the staging signing secret private. A compromise of the API host or its signing key plus the file would expose this credential. Rotate both on suspected compromise.

For a password or recipient change, update only those environment secrets in GitHub and run a reviewed staging API release. Secret changes alone do not trigger the tree planner. Do not print or compare their values. Invalid explicit configuration fails preparation before the freeze. For capture-only releases set the staging prepare mode to `Capture` and omit all three inputs. Keep the existing staging gate and production disablement. Future production requires separate launch review, exact private release and host approval, production-only credentials, HTTPS origin `https://ligacupfodbold.dk`, verified sender and a new explicit delivery policy. Never reuse the staging permit or recipient settings.

## Owner review

1. Use a fresh approved address for signup. Do not reset or change an existing owner account. Prepare the two environment secrets above before the reviewed release. No change to DNS or tester login is needed.
2. On the owner workstation with the existing Windows-protected staging operator record, PowerShell 7, Python Playwright and Edge, run `./scripts/review-mail.ps1 -ApproveExternalMail`. If using the existing local Playwright installation, first set `$env:PYTHONPATH=(Resolve-Path 'artifacts/liga5-r2b/python').Path`. The helper opens an isolated Edge tab and makes no account request by itself. Use that tab for the four requests. Close it afterwards.
3. Create the first team and account in Danish. After a minute, request one English resend. Verify one link in a mail client and check replay of both. Sign in, sign out, then request recovery in that browser. Reset within ten minutes. Sign in again, reauthenticate and request the approved address change. Confirm the old login stays valid until proof, then use the new address. Never copy passwords or proof links into chat, screenshots or reports.
4. Check inbox and junk folders. Compare text and HTML, display name, reply target, HTTPS destination and the receiving server’s Authentication-Results for SPF, DKIM and DMARC. Check Return-Path and DKIM `d=` against From. Record only outcomes and the selector. A private pickup or SMTP success does not prove receipt.

The helper signs the API release, protected tester cookie, exact action path and destination with a separate purpose-derived key. Only the dedicated tab adds that approval. The API checks it, the trusted Origin, the current address, action and approved destination after the existing account checks. No broad wildcard approval, account lookup or time-based activation. Ordinary testers and automated journeys lack the signature. Synthetic reserved domains are refused in the protected settings. They remain valid for normal signup and private testmail.

### Limited header verification

Only with mailbox-owner permission, dispatch the release workflow manually on the pinned feature revision with target `mail-headers-staging`. Supply one to three comma-separated `reviewId` values from approved private pickups for the sender mailbox. These random message identifiers are distinct from account proofs. Do not copy any other pickup fields. The [check](../scripts/release/mail_headers.py) uses the staging secret and [IMAP over validated TLS on port 993](https://www.simply.com/en/support/faq/mail/831-setting-up-mail-in-outlook-new/). It searches Inbox and common junk folders read-only by specific Message-ID, sender and recipient. It uses BODY.PEEK for selected headers and checks MIME structure without reading content or links. Only fixed outcome fields are printed. Treat missing receiver verdicts as unverified. A second mailbox requires separate access or owner confirmation.

## Security and operations

- Requests return generic acceptance. A 202 does not promise a message. Private staging pickup is bound to the initiating tester session and expires after ten minutes. The shared gate alone cannot recover another session's account. Recovery still needs the browser binding and a verified address. Resend still needs the original session or an authenticated account.
- Private and SMTP copies share the proof. Verification and address confirmation require the current password and expire in 24 hours. An address change also requires reauthentication at initiation. Resends can coexist until successful consumption clears outstanding account proofs and revokes refresh and bearer sessions. No automatic login or extra permissions. Reset keeps the 12–256 code point policy.
- Links use the pinned web origin and a fragment containing the proof and language. The gate accepts only three literal paths and the expected fragment shape. Angular removes it before routing. Neither a request host header nor an external return URL controls the destination. Avoid client tracing and URL screenshots.
- Existing client-IP partitioning allows 15 sensitive requests per minute, with separate login limits. Proof issuance checks one per minute and five per hour per user and purpose, including expired yet recent resets. Successful consumption clears that history. Additional SMTP limits are five attempts per destination and eight total per rolling hour per worker. They reset at restart and are not distributed.
- The worker accepts at most 100 queued messages. No automatic retry. The private message reports a sanitized snapshot at pickup. Capture, policy block, rate limit, queue saturation and queued work are separate from accepted submission, authentication failure, timeout, transport failure, temporary rejection, permanent recipient or other rejection. A lost connection can leave acceptance unknown. Wait for the cooldown and use resend or request another reset. Never log SMTP transcripts, provider text, request bodies or mail payloads.
- A restart can lose pending submissions or captures. Use ordinary testmail for routine tests. Testing and development never load staging credentials. Loopback development writes sensitive capture JSON under `App_Data/account-mail`. Use a disposable directory and discard it after testing.

## LIGA6C handoff

Write idempotent notification events in the same transaction as the business change, keyed by organization, event/version, recipient and notification type. Cover registration decisions, waiting-list offers and acceptance, payments and receipts, failed payments, refunds, reminders, cancellations and schedule changes. Retain the transport boundary and localized renderer. Resolve approved sender, reply-to, organization preferences, language and versioned template at the appropriate event boundary. Never allow arbitrary client headers or bodies.

Use a durable outbox with leases and a separate worker. Record sanitized attempts, provider correlation, timestamps and final state. Retry only transient outcomes with bounded backoff and jitter, reconcile uncertain acceptance, stop on expiry, and alert on backlog, authentication failures, bounces and sustained rejection. Separate provider acceptance, confirmed delivery and bounce state. Protect sensitive payloads, minimize recipient data, enforce tenant access and retention limits, and redact telemetry. Allow reviewed localized template customization separately. None of those notification workflows is activated here.
