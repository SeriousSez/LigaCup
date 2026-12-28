# Account and transactional email

[Local LIGA6C design, owner review and validation](reviews/LIGA6C-transactional-mail.md) · [Danish and English examples](reviews/LIGA6C-gallery/index.html)

The candidate stores delivery intent and encrypted proofs in the application database. The shared staging quota ledger now reserves at each submission, including a retry. The session, proof and recipient checks remain in force. Password and completed address changes generate separate security notices. Staging testmail still requires a single pickup by the initiating session. Operational history excludes account proofs and guest recovery. Keep the existing authenticated sender, TLS and credential runbook below.

## LIGA6C staging cutover

Ordinary account mail continues through the existing authenticated sender. The guarded staging release seals separate environment secrets `MAIL_PROOF_KEY_STAGING` and `NOTIFICATION_TRIGGER_KEY_STAGING` alongside the SMTP settings. They supply the equivalents of `MailKeys__Current` and `Notifications__TriggerKey` without changing the installed IIS policy. Generate independent random 32-byte values in protected custody. Preserve the signing root, the mail keys and encrypted recovery artifacts separately. The trigger operator needs only the gate and trigger credentials. Keep all keys out of workflow inputs, reports, URLs and command arguments. The public application package has none of them.

The staging API release requires both dedicated keys. Local or legacy configuration can use the purpose-derived signing-root fallback. For rotation retain the old proof key in `MAIL_PREVIOUS_KEY_STAGING` and set a fresh current key, then reseal in a protected API release. Verify a queued proof after replacement and retain previous custody through proof expiry and the backup horizon. Never rotate the signing root as a shortcut. See the [compromise and rotation procedure](reviews/LIGA6C-transactional-mail.md#proof-custody-and-recovery).

Database intent replaces the old memory queue. A reserved synthetic account proof stays encrypted until its single session-bound pickup or expiry. Synthetic business destinations have no pickup. Keep business SMTP, hosted guest recovery and automatic history deletion off. A contact marked verified by an owner still needs separate evidence of mailbox control for private mail. No historical messages or receipts are created on upgrade. Preserve the ledger and its initialized marker across releases. Each actual submission attempt, including a retry, consumes budget. The additional organization limit is 16 per hour. See [attempts, retries and uncertainty](reviews/LIGA6C-transactional-mail.md#delivery-and-interruptions).

For guest acceptance, obtain approval for an actual controlled mailbox first. Use an isolated guest entry, start simulation and close its tab. Request access with the original contact and reference, open the real link in a second gated profile and close it without confirming. Reopen, confirm once, verify the scope, invalidate old access and replay, and safely resume without a duplicate. Repeat negative, expiry, contact-change and concurrent checks before considering ordinary enablement. No operator bypass or account session is part of recovery.

## Historical baseline · LIGA-MAIL1-R2

The following audit, queue behavior and browser guide describe the implementation before LIGA6C. The cutover notes above supersede the memory queue, reservation timing and key configuration below.

## What changed

At `9ce3289`, [account endpoints](../LigaCup.API/Endpoints/AccountEndpoints.cs) committed proofs before delivery. The existing `IAccountMail` service used a bounded in-memory queue, loopback JSON capture and a dormant production-only plain-text SMTP path. Staging bypassed the queue for [encrypted single-use pickup](../LigaCup.API/StagingParticipants.cs). No separate previous-address, password-changed or other account security notice existed. There was no staging SMTP credential in the release workflow, no recipient policy and no HTML part. The tester gate dropped the intended action on sign-in.

The first SMTP release required an operator signature and fixed recipients. Ordinary browsers now use the same gated account endpoints. A message has exactly one route, selected by its destination. [MailKit](../LigaCup.API/AccountSmtp.cs) replaces the old transport inside the worker for explicit STARTTLS, authenticated sessions, MIME alternatives and typed failures. No schema change. No account or tournament feature depends on SMTP. See [participant security](participant-accounts.md) for role, team and password rules.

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

## Staging configuration

[Settings and validation](../LigaCup.Infrastructure/Configuration/StagingMailSettings.cs) define the non-secret defaults. The password belongs only in the protected staging preparation step and the encrypted host configuration.

| Setting | Source and value |
| --- | --- |
| `Email__Mode` | Protected staging prepare step selects `StagingSmtp`. `Capture` without the password or a missing file disables external work. Real-address tokens remain unavailable through testmail. Production is hard disabled. |
| `Host`, `Port`, `Tls` | Pinned to `websmtp.simply.com`, `587`, `StartTls`. |
| `User`, `Sender`, `DisplayName` | Fixed mailbox `info@ligacupfodbold.dk` and `LIGA CUP`. The public sender is also the full login identity. |
| `ReplyTo` | Omitted so replies use From. Only the same mailbox is valid. |
| `TimeoutSeconds` | 15 seconds for the whole attempt, including connection, authentication and sending. Validation permits 3–30. |
| `Email__Password` | Existing GitHub **staging environment** secret `SMTP_PASSWORD_STAGING`. |

The staging composite action supplies these inputs only to recovery preparation for API deployments. After candidate verification the release tool seals the settings using AES-GCM with a fresh nonce, the installed release as associated data and a purpose-specific HMAC-derived key from the existing staging signing secret. Only ciphertext travels via verified FTPS as `ligacup-mail.config` outside wwwroot, denied by IIS. The planner and application artifacts receive no mail secrets. Prepare, apply and rollback use identical sealed bytes. Managed-file receipts cover ciphertext integrity. Prior managed files remain covered by encrypted, restore-tested recovery. Keep recovery keys and the staging signing secret private. A compromise of the API host or its signing key plus the file would expose this credential. Rotate both on suspected compromise.

To rotate the mailbox credential, update only `SMTP_PASSWORD_STAGING` and run a reviewed staging API release. Secret changes alone do not trigger the tree planner. Neither recipient secret is used. Invalid explicit settings fail preparation before the freeze. Future production requires separate launch review, exact host and release approval, production credentials, HTTPS origin `https://ligacupfodbold.dk`, verified sender and an independent delivery policy.

## Ordinary browser testing

1. Open [staging](https://staging.ligacupfodbold.dk/) and unlock the normal password gate. Create a participant with an unused mailbox you control. No helper, extension, operator login or address configuration is needed.
2. Check the inbox and spam folder. After a minute you can request another verification. Unlock the gate if necessary. Select **Verify email** on the confirmation page. The button sends the proof. Continue to My account if already signed in to that account, or sign in first in this browser. Successful verification invalidates all outstanding links for the account.
3. For password recovery, use a browser in which you previously verified or signed in to that account. The existing recovery cookie is still required. For address changes use account settings and re-enter your password. Confirm at the new destination before signing in with it. A duplicate address never receives a change proof.
4. For synthetic testing use a distinct address under `example.test`. The [reserved domains](../ligacup-web/src/app/core/synthetic-domains.json) and their subdomains always use private pickup. The API validates the destination independently. Do not make up addresses under public domains. An ordinary-looking name such as “test” on a real domain can deliver to a person.

## Delivery and abuse controls

- Only a committed signup, eligible verification resend, recovery or reauthenticated address change from the protected staging origin can enqueue SMTP. The authenticated user supplies the current password for changes. The destination selects the route. External mail uses a neutral greeting, fixed sender, predefined subject, localized content, purpose and action URL. Arbitrary headers, message text, names and return URLs cannot alter external messages.
- The API checks the reserved domain boundary before enqueue, at the transport, when storing a private message and again on pickup. Real-address failures, blocks and missing SMTP never produce private testmail. Synthetic messages are encrypted in memory and scoped to the requesting session for one no-store pickup within ten minutes.
- The existing one-per-minute and five-per-hour issuance checks use database history by account and purpose. Successful proof use clears this history. A separate request limiter allows 15 sensitive calls per IP per minute. Resends require the signup session or signed-in account. Reset requires a verified address and a bound browser. Verification and address proofs expire after 24 hours, reset after ten minutes. See [initial verification](participant-accounts.md#initial-verification) for session rotation and protection against unsolicited signups.
- [Persistent sending limits](../LigaCup.API/StagingMailLimits.cs) allow five attempts per normalized recipient, eight per account, twelve per connection IP and 24 overall per rolling hour. The daily site ceiling is 60 attempts in any 24 hours. Forwarded address headers are never accepted as quota keys. A shared IP shares its limit. Reservations precede enqueue. Failure, restart, password reset and proof consumption do not refund an attempt.
- The single staging site stores only timestamps, keyed digests for account, recipient and IP, random correlation IDs and coarse outcomes in `App_Data/staging-mail/limits.json` outside the web root. An exclusive file lock covers overlapping IIS workers. Flushed atomic replacement protects the previous state. An unreadable, corrupt, locked or missing previously initialized ledger suppresses SMTP. Never delete or reset this directory during restart or deployment. The staging identity needs write access. The next accepted reservation prunes entries outside 24 hours. At most 60 entries remain at rest. The file, replacement scratch file and lock are runtime data outside release archives. A new host or separate server would need shared accounting before taking traffic.
- The worker queue holds at most 100 messages. No automatic retry. A restart can lose pending submissions or captures. A lost connection may leave acceptance uncertain. Check spam before requesting another message. Development uses loopback capture under `App_Data/account-mail`. Testing uses captures or a fake SMTP transport. Neither loads staging credentials.

## External deliverability before launch

The owner received a LIGA CUP verification in Hotmail’s Junk folder. Message arrival and inbox placement are separate checks. The [approved sender-mailbox inspection](https://github.com/SeriousSez/LigaCup/actions/runs/50527371123/job/155905933256) and [R1 recovery inspection](https://github.com/SeriousSez/LigaCup/actions/runs/50537418755/job/155937348882) found SPF, DKIM and DMARC passes, aligned domains and selector `simplycom2` at Simply.com. Those checks cannot establish Microsoft’s verdict. No Hotmail authentication or filtering headers were supplied.

Before launch, test both languages and every transactional template at approved external mailboxes. With permission, compare inbox and junk placement with the recipient’s Authentication-Results, alignment, selector and available filtering verdicts. Exclude action URLs, bodies, identifiers, credentials and personal information from evidence. Investigate with the provider if filtering persists. Keep production disabled pending review. R2 makes no DNS or provider changes.

## LIGA6E · local enquiry review

The [club enquiry workflow](reviews/LIGA6E.md) records the enquiry independently of mail. The organization owner can select **Club enquiries** on a verified operational address under the organization default. Neither public visibility nor tournament settings opt anyone in. Organizer notices use the existing transactional worker with an additional external delivery block. A visitor acknowledgement is only eligible for reserved synthetic addresses in local capture. Neither route uses the visitor as sender or Reply-To. The account proof, pickup, SMTP and signed job policies remain unchanged.

## Operational evidence

Every gated 202 mail request, including an unknown, duplicate or throttled one, receives an independent random `X-LigaCup-Mail-Request` response header. It grants no access. There is no browser endpoint for status lookup. The protected staging file audit can take up to three comma-separated request IDs in `mail_ids` to return only ordered, sanitized outcomes. Use the exact installed API release and reviewed staging revision. An unconfirmed result does not identify a cause. SMTP acceptance alone cannot establish inbox delivery. Never record authorization headers, message bodies, SMTP transcripts or account action links.

Only with mailbox-owner permission, dispatch `mail-headers-staging` for selected requests addressed to the sender mailbox. The [check](../scripts/release/mail_headers.py) uses the staging secret and [IMAP over validated TLS on port 993](https://www.simply.com/en/support/faq/mail/831-setting-up-mail-in-outlook-new/). It searches Inbox and common junk folders read-only by specific Message-ID, sender and recipient. It uses BODY.PEEK for selected headers and checks MIME structure without reading content or links. Other recipients must confirm receipt separately.
