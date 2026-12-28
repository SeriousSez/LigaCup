# LIGA6E · Club enquiries

**Local owner review · 28 December 2026** · Based on accepted LIGA6C-INT `023ede86e320a260080f60b9045f5275e1224604`. Staging remains at 16 MySQL migrations. No push, staging integration, deployment, live provider, mailbox, DNS, IIS or scheduler work.

[Open the gallery](LIGA6E-gallery/index.html) · [Danish and English owner exercises](../staging-participants.md) · [Roadmap](../backlog.md)

## Owner walkthrough

| View | Dansk | English |
| --- | --- | --- |
| Homepage invitation | [Kontakt os](LIGA6E-gallery/da-home.jpg) | [Get in touch](LIGA6E-gallery/en-home.jpg) |
| Public Contact | [Desktop](LIGA6E-gallery/da-desktop.jpg) · [320 px](LIGA6E-gallery/da-mobile.jpg) | [Desktop](LIGA6E-gallery/en-desktop.jpg) · [390 px](LIGA6E-gallery/en-mobile.jpg) |
| Switching topics | [Generelt spørgsmål](LIGA6E-gallery/da-general.jpg) | [General enquiry](LIGA6E-gallery/en-general.jpg) |
| Recovery | [Validering](LIGA6E-gallery/da-validation.jpg) · [Afbrudt svar](LIGA6E-gallery/da-retry.jpg) | [Validation](LIGA6E-gallery/en-validation.jpg) |
| After commit | [Modtaget](LIGA6E-gallery/da-received.jpg) | [Received](LIGA6E-gallery/en-received.jpg) |
| Owner inbox | [Henvendelser](LIGA6E-gallery/da-inbox.jpg) · [320 px](LIGA6E-gallery/da-inbox-mobile.jpg) | [Enquiries](LIGA6E-gallery/en-inbox.jpg) · [320 px](LIGA6E-gallery/en-inbox-mobile.jpg) |
| Private details | [Desktop](LIGA6E-gallery/da-detail.jpg) · [360 px](LIGA6E-gallery/da-detail-mobile.jpg) | [Desktop](LIGA6E-gallery/en-detail.jpg) · [360 px](LIGA6E-gallery/en-detail-mobile.jpg) |
| Status filtering | [Under behandling](LIGA6E-gallery/da-filter.jpg) | [Closed](LIGA6E-gallery/en-filter.jpg) |
| Recipient settings | [Mailadresser](LIGA6E-gallery/da-recipients.jpg) | [Email addresses](LIGA6E-gallery/en-recipients.jpg) |
| Organizer capture | [Image](LIGA6E-gallery/da-organizer.jpg) · [HTML](LIGA6E-gallery/da-organizer.html) · [Text](LIGA6E-gallery/da-organizer.txt) | [Image](LIGA6E-gallery/en-organizer.jpg) · [HTML](LIGA6E-gallery/en-organizer.html) · [Text](LIGA6E-gallery/en-organizer.txt) |
| Visitor capture | [Image](LIGA6E-gallery/da-visitor.jpg) · [HTML](LIGA6E-gallery/da-visitor.html) · [Text](LIGA6E-gallery/da-visitor.txt) | [Image](LIGA6E-gallery/en-visitor.jpg) · [HTML](LIGA6E-gallery/en-visitor.html) · [Text](LIGA6E-gallery/en-visitor.txt) |

The homepage reuses its contact section. About already links to the localized Contact page. Both open the tournament option. The single form keeps public addresses and the tournament directory available independently. Choosing a general question or other topic removes tournament fields from the request. The form preserves an in-memory draft after recoverable failures, focuses validation or confirmation, and disables repeated submits during a request. Refreshing or leaving the page discards the draft.

## Proposed defaults for review

These are implementation choices pending owner approval.

| Decision | Local behavior |
| --- | --- |
| Contact fields | Club, adult contact name and email required for all three topics. Optional phone, city or area and message. Only tournament requests offer optional preferred day, 1–9,999 estimated teams, age groups and indoor or outdoor setting. Blank means undecided. General public email remains available without a club. |
| Status | **Ny / New** on receipt. **Under behandling / In progress** means the owner is following up. **Afsluttet / Closed** ends active handling. Owners can reopen. No status commits to a booking, price or date. |
| Visibility | Only an active owner of the selected active organization. No automatic recipient. No new account, participant, competition, transaction, obligation or registration. |
| Intake | Eight attempts per connection IP per ten-minute fixed window per worker. Up to 60 accepted enquiries per website organization per rolling hour, persisted across workers and restarts. No waiting queue. Same-content checks cover ten minutes. |
| Notification | Select up to ten contacts across all internal purposes per rule. Club enquiries are available only for explicitly selected, active, verified operational contacts at organization level. Danish fallback. No address is preapproved, including the info mailbox. |
| Acknowledgement | External visitor sends are disabled. Only reserved synthetic addresses in a local account-enabled test environment receive a capture intent. No hosted visitor outbox entry. The on-screen receipt works independently. |
| Retention | Review open enquiries quarterly. Propose reviewing closed enquiries for removal 12 months after closure, subject to outstanding obligations, dispute holds and owner approval. Separately review notification history at 90 days under the existing mail policy. No automatic deletion enabled. |

## Storage and access

[Public and owner endpoints](../../LigaCup.API/Endpoints/EnquiryEndpoints.cs) use the existing application database. The Contact read and submission resolve the same trusted `Website:OrganizationId`, defaulting to the previous public site organization 1. The write requires an active destination. It rejects query overrides, organization headers, unknown JSON fields and recipient selection. An independent site would need its own trusted mapping. No host header, contact assignment or user identity chooses a public destination.

The anonymous POST to `/api/contact/enquiries` validates before taking the existing writer lock. It commits the enquiry and eligible notification intents together. The only success data is a random 96-bit reference. There is no public retrieval endpoint. A UUID from the form scopes an organization-specific durable retry digest. A matching retry returns the original reference even at the hourly ceiling. Changed content under the same key or matching content under a fresh key within ten minutes returns a conflict without disclosing a reference. There is no background client retry. A network interruption can happen after commit, so retry unchanged in the same form.

[Owner inbox](../../ligacup-web/src/app/pages/admin/enquiry-inbox.ts) at `/admin/org/enquiries` uses the organization owner guard and `Permission.Settings` on every API operation. Platform status alone grants no access. Each query applies the authorized organization scope, including lookups by reference. Private responses are marked no-store. Search posts a body, keeping names and addresses out of URL logs. Results are ordered newest first in pages of 25. Search covers club, person, email and reference. Non-ASCII case folding depends on the database. Mail and phone links open local applications. Contact information and the original message appear only in authorized details and the selected organizer template. A version check prevents stale status edits and records the last actor and UTC time. There is no correspondence archive.

[SQLite migration](../../LigaCup.Infrastructure/Migrations/20261228124203_ClubEnquiries.cs) and [MySQL migration 17](../../LigaCup.Infrastructure/Migrations/MySql/20261228124200_ClubEnquiries.cs) add `Enquiries`, a restrictive organization foreign key, unique tenant/request index, creation, status and duplicate lookup indexes, and an indexed nullable `Notification.EnquiryReference`. The latter follows existing logical outbox scope and is checked alongside tenant ownership when rendering. The calendar date has no timezone. MySQL maps its DATE reader result explicitly. Previous migrations, subscriptions, financial tables and historical values are unchanged. Existing contacts generate no historical enquiries or mail.

## Mail and abuse boundaries

[Selection](../../LigaCup.API/Notifications/MailEvents.cs) binds an explicit choice to its address digest. The owner selects **Klubhenvendelser / Club enquiries** under the organization default for every website topic. Registration, finance, discrepancy, public, tournament and account purposes remain separate. The renderer rechecks current address, subscription, tenant and active state. A changed address needs fresh selection. Owner verification is an assertion and needs independent mailbox-control evidence.

| Observation | Meaning |
| --- | --- |
| Reference displayed | Database commit completed. The owner can work from the inbox. |
| No recipient | No organizer intent. A later subscription does not resend old enquiries. |
| Queued | A durable intent exists with the existing two-day relevance window. |
| Suppressed or blocked | A reserved staging destination is cancelled as `SyntheticOnly`. External enquiry submission is blocked as `PolicyBlocked` even with account SMTP configured. A stale local route cancels as `Superseded`. |
| Captured | Local worker rendered HTML and plain text into the isolated sink. The gallery substitutes the repository crest for the CID and an inert example origin for loopback. |
| SMTP accepted / mailbox received | Neither was exercised. A server acceptance would still need separate inbox and junk-folder evidence. |

The templates use the existing LIGA CUP sender and trusted site links. No visitor-controlled From or Reply-To header. Single-line values reject controls, the HTML renderer encodes text and plain-text message lines are quoted. The acknowledgement omits the original message, phone, contact name and tournament details. No external marketing, tracking or translation service.

The JSON ceiling is 24 KiB including streamed bodies. Limits in characters are 120 each for club and person, 200 for email, 32 for phone, 100 for area, 160 for ages and 3,000 for the message. There is a hidden non-focusable trap, email validation, constrained phone syntax, type and format allowlists, and server-side validation independent of the UI. No raw client IP is added to the enquiry. The request limiter uses the server connection address with IPv4 normalization. Application code does not consume caller-supplied forwarding headers. Before unrestricted traffic, verify the effective address under the actual IIS and trusted proxy chain, shared NAT, proxy spoofing, worker recycling, saturation and monitoring. The per-worker limiter can reset and distributed clients can exhaust the site allowance.

No external enquiry submission is permitted. Future delivery would need explicit policy changes, mailbox authority, visitor abuse review and the existing [persistent attempt budget](../account-mail.md) of 5 per recipient, 8 per account, 12 per client, 16 per organization and 24 overall per rolling hour, plus 60 overall per 24 hours. Review tighter visitor limits and third-party address verification before any enablement. Keep signed job triggers, independent scheduling qualification, guest recovery and actual external receipt as separate launch gates.

## Privacy and review boundaries

The [IIS template](../../LigaCup.API/web.config) uses out-of-process hosting. The existing [staging-only client check](../../LigaCup.API/StagingAccess.cs) can compare worker and client partitions without exposing addresses. The local test varied forwarded headers without buying additional requests. It does not establish how the hosted proxy sets the connection address. Keep the staging password gate and strict submission origin check.

Only use fictional clubs and reserved addresses for testing. The form explains the response purpose, discourages sensitive or child information and collects no marketing consent. No suitable site privacy policy was available to link. Before launch, approve the privacy notice and basis, access controls, retention and deletion process. Include enquiry rows, digests, linked notification records, any mailbox copies, exports and recovery copies in a supervised removal process. Verify identity and scope, document holds and prevent restored data from silently reversing an approved deletion. Preserve required financial records separately. No formal privacy or accessibility certification is claimed.

Production intake and owner enquiry routes remain off. The staging migration rehearsal and deployment approvals still describe the previously accepted release. Future staging work must qualify the exact populated 16-to-17 transition under the existing freeze and recovery controls before changing those guards. No staging acceptance is implied.

## Local reproduction

Reuse the .NET 10 SDK, installed Angular dependencies, Edge and Python Playwright. From the repository root build the Release solution, then run `npm run build -- --configuration development --output-path ../artifacts/transient/LIGA6E/web` inside `ligacup-web`. Run `python -B scripts/review-liga6e.py` from the root with Playwright available. `LIGACUP_REVIEW_WEB_DIST` and `LIGACUP_REVIEW_API_DLL` select alternative local builds. The [harness](../../scripts/review-liga6e.py) uses loopback only, a disposable SQLite database, synthetic contacts and a signed local mail tick after restarting the API. It regenerates the canonical review gallery. Preserve owner-reviewed evidence before any later rerun.

## Validation

Results are per invocation and overlap. See [the enquiry tests](../../LigaCup.Domain.Tests/EnquiryTests.cs) and [Angular payload tests](../../ligacup-web/tests/enquiries.test.ts).

| Check | Local outcome |
| --- | --- |
| .NET 10 Release and EF | Final solution build had zero warnings and errors. Both contexts report no pending model changes. The ReleaseDb manifest lists the 16 accepted MySQL entries followed by ClubEnquiries. |
| Portable backend | Final CI selection passed 327, failed 0, skipped 11. Skips cover five migration cases, four MySQL-only checks, the optional load run and a real Stripe sandbox call. The retired importer is excluded by the existing CI filter. |
| Enquiry coverage | All seven final cases passed separately on SQLite and MySQL. Includes hostile inputs, oversized requests, IP and durable hourly limits, replay after losing a response, rejection of new-key duplicates, trusted routing, platform and member denial, status conflicts, scoped search, missing recipients, route revalidation, rollback, preserved legacy mail and local bilingual rendering. |
| MySQL 8.4 regression | Original serialized CI selection passed 200, failed 2, skipped 0. Both failures were the bilingual date-reader cases. The corrected focused runs below passed. The entire selection was not rerun. |
| Migration and recovery | Five migration cases passed without skips and passed again on the final solution build. A final MySQL selection of seven enquiry tests plus TLS and exact history readiness passed all eight. The separate Python recovery run passed all 11, including native dump, isolated restore and canonical redump. |
| Angular | 86 passed with no failures or skips. Development and production builds passed. |
| Release controls | Python discovery reported 39 tests, 33 passed, 6 skipped, 0 failed. Five need a packaged release candidate. This is a local review without a deployment package. The other skip requires the isolated MySQL restore service. |
| Browser acceptance | Edge 159.0.4402.78 passed the LIGA6E exercise with 29 screenshots and four captured messages. The 12 existing browser suites passed on completed runs. |

### Browser scope

The public form, owner inbox and detail view were checked in both languages at 320, 360, 390, 768, 1366 and 1920 CSS pixels. Checks covered horizontal overflow, visible controls, target sizes, accessible names, focus after validation, Tab navigation and visible focus, confirmation focus, successful status changes, status filtering and search. Recipient settings and the gallery index fit the same widths. Visual inspection included the mobile form and details, desktop Contact, inbox, call to action, recipient configuration and captured mail. The checks do not replace assistive technology or physical device review.

The harness intercepted the first response **after** the server committed, dropped it and checked that a retry reused its UUID and reference. Two submissions yielded two inbox entries and four messages after process replacement. A separate general question submitted at 320 px with no organizer recipients omitted a previously entered team count and remained readable to the owner. The run covered the contextual About link and retained public email. Existing API visibility tests cover independent event contacts.

The prior browser suites exercised accounts, verification, discovery, LIGA5A, 5B, 5C, 5C-R1, 6A, 6B1, 6B2, 6B3 and 6C. This includes the 126-view checkout regression and 28-message transactional replay. The existing suites ran on the first development build. LIGA6E ran again against the final development build after the production visibility and small layout adjustments. Payment redirects used fixtures. No live processor, SMTP or mailbox was exercised.

### Failures and corrections

The first sandboxed solution build exited without a compiler diagnostic. A serialized Release build succeeded. The first Angular build caught a missing explicit element type in the focus helper. Both web builds passed after correction. The first browser driver invocation lacked Playwright on the Python path. The runs reused the existing installation. Accounts, 5A and 5B hit loading timeouts. One account rerun also timed out waiting for an offer decision. Isolated driver copies used the larger local HTTP queue from the payment suite and a longer account assertion timeout. No assertion was removed. Regression files stayed separate from earlier accepted galleries.

The initial MySQL run exposed a provider cast from DateTime to DateOnly in both bilingual mail cases. After adding the explicit DATE conversion, a focused 14-case MySQL run passed. The separate final seven-case run includes the extended preservation and hourly-limit tests. The original failed executions remain recorded separately.

## Development storage

The LigaCup project owner retains the [review record](../storage/records/LIGA6E.json) and [file inventory](../storage/records/LIGA6E.inventory.jsonl) for this local milestone. The [gallery](LIGA6E-gallery/index.html) is the sole permanent visual evidence. Its 38 files include 29 screenshots, four HTML and four plain-text email examples and the index. They total 3,212,558 bytes outside the artifact inventory. The email HTML uses the existing repository crest. Keep the original and its provenance.

Reused the SDK, NuGet cache, installed Angular tree, Edge, Chrome, Playwright, age and the pinned MySQL test image. A project-specific loopback MySQL service used a temporary data directory for destructive migration and recovery fixtures. Disposable browser databases and regression driver copies protected earlier galleries. An isolated Release test output and a second development web build allowed corrections without altering files in use by the first runs. Local outputs are under `artifacts/transient/LIGA6E`. No source tree, licensed asset collection or database backup was copied into the review.

All entries remain on hold. The owner has not accepted this review or identified superseded evidence. Acceptance-based windows have not begun. Trace dates start a review only. No cleanup or transfer is authorized.

The temporary test service was stopped after checking that no test schemas or other test clients remained. The local container was retained. No pre-existing environment or recovery point was changed.

The read-only `python -B scripts/storage_retention.py --closeout LIGA6E` scan covered 41,997 artifact files with no skipped links or empty output records. The inventory includes 1,813 milestone files in 44 output records.

| Storage measure | Bytes |
| --- | ---: |
| Starting artifacts, all legacy | 14,360,189,910 |
| LIGA6E transient growth | 179,811,416 |
| Closing artifacts | 14,540,001,326 |
| Eligible for owner review | 0 |
| Development drive free at closeout | 120,724,008,960 |

The existing 8,000,000,000-byte project review budget remains exceeded. Growth was about 1.25%, below both growth triggers. Free space stayed in routine monitoring. Nothing was moved to another drive.
