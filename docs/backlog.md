# Product backlog

## ANGULAR22 · Local owner review

The [Angular 22 review](reviews/ANGULAR22.md) records the [visual comparison](reviews/ANGULAR22-gallery/index.html), regression results and separate [installer risk](reviews/ANGULAR22-evidence/installer.md). The application passes the existing audit gate without SECURITY1-R1. npm still bundles vulnerable tar and the stable build chain resolves eight prerelease entries. Full acceptance is open.

### ANGULAR22-INT · Proposed after owner review

Follow the [integration proposal](reviews/ANGULAR22.md#angular22-int-proposal). Resolve the tooling findings, preserve intervening fixes and reconcile the roadmap without carrying forward a temporary exception. Revalidate the exact revision and recompute the protected plan from the actual installed pair. This local branch grants no deployment authorization.

## THEME1 · Accepted locally for integration

The owner accepted POLISH1, ACCESS1 and THEME1 locally for integration. [Compare the application before and after THEME1](reviews/THEME1-gallery/index.html) and review the [palette, checks and limitations](reviews/THEME1.md). Practical review by the owner and brother remains separate. Consult the current integration branch for deployment status.

### POLISH1 + ACCESS1 + THEME1-INT · Combined Protected Staging Integration

Verify the current authorization for the exact revision and maintenance window before any hosted work. Follow the [combined handoff](reviews/THEME1.md#combined-staging-handoff). Run the full MySQL application suite, authorization and privacy checks and fresh authorized audits on that release. Recalculate the plan from the actual installed pair. Preserve business data, uploads, migration history and recovery evidence. Qualify the gated ASPX response, QR recovery, permissions, theme and guide resizing on the host. Keep production qualification separate.

## ACCESS1 · Accepted locally, awaiting integration

LIGA CUP will launch with its own football tournaments. Visitors can discover events and follow live results. Participants manage teams, register, pay and use waiting lists. Internal staff, referees and helpers receive explicit access. The [website user directory](reviews/ACCESS1.md) supports registration and payment enquiries. Use the [Danish and English review](staging-participants.md#access1) and [local gallery](reviews/ACCESS1-gallery/index.html). Existing launch gates below still apply.

Defer external organizer self-service, club organizer plans, B2B subscription billing, white-label tournament sites, club-specific CMS and multi-merchant self-service indefinitely. Keep the underlying organization, commercial and payment architecture. Financial dashboards, profitability and analytics may later help the owner operate LIGA CUP. They remain outside ACCESS1.

## POLISH1 · Accepted locally, awaiting integration

[Review the recovery screens and account menus](reviews/POLISH1-gallery/index.html) and the [implementation, validation and limitations](reviews/POLISH1.md). Retain the delivery and first-cutover checks in the [deployment procedure](deployment.md#polish1--visitor-access-during-a-staging-interruption). The combined handoff above supersedes the earlier standalone rollout sequence.

## LIGA5-GUIDES-INT · Staging verified, owner acceptance pending

[Review status](reviews/LIGA5-GUIDES-INT.md) · [Danish and English walkthrough](staging-participants.md#liga5-guides). Both components were installed in run 52605506435. The closing file and records jobs have since passed. Recheck the live baseline before new hosted work. Preserve the optional 12-lesson organizer sequence and existing catalogue. The owner and brother decide practical acceptance themselves.

After acceptance resume production qualification. Engineering can prepare match-day incident and recovery drills, device and capacity testing, monitoring, email deliverability review and payment reconciliation checks. The owner and brother lead the full rehearsal on physical phones, including printed QR scans, outdoor readability, network interruptions and screen locking. The brother supplies approved media, testimonials, CVR and business details. Merchant approval, provider and webhook tests, capture and refund policy, business mail, independent scheduling and legal sign-off remain separate gates. No production activation is implied.

Each user-facing milestone must complete the [guide maintenance checklist](interactive-guides.md), update affected DA/EN lessons and rerun their role and browser checks before acceptance.

## Phase 1 and Phase 2 delivery order

**Phase 1 · Sales and registration portal.** The original software feature list is implemented. The landing page and upcoming tournament directory show dates, age groups, competition levels and participation prices. Teams can register online. The shared checkout includes Stripe and direct MobilePay integrations. LIGA6E-INT completes the [Contact form and owner inbox](staging-participants.md) on the accepted staging baseline. The [first local gallery](reviews/LIGA6E-gallery/index.html) records the approved design before the final field, reference and terminology changes.

The website stores enquiries independently of delivery. The website organization’s owner selects any recipients explicitly. The proposed review of closed enquiries after 12 months still needs an owner decision. No automatic deletion is enabled.

**Commercial launch remains gated.** Staging uses simulation exclusively. Account SMTP remains separate from disabled business SMTP. Hosted guest recovery and visitor acknowledgements stay off. Production payments and mail stay disabled. No unattended scheduler is provisioned.

- **Owner and brother** supply approved photographs and video, testimonials, CVR registration, merchant onboarding, payment and cancellation policies and final legal business details.
- **Launch qualification** requires real external provider acceptance, business email delivery and deliverability review, independent unattended scheduling, hosted guest recovery, financial discrepancy resolution, human-readable refund controls, and security, privacy and accounting sign-off. Keep the existing provider and recovery checks below.

**Phase 1 is on staging.** The original scope also includes the transactional communication foundation, payment receipts and the interested-club enquiry form. Provider code and simulated checkout are available for review. Actual payment and business email activation have separate gates.

**Phase 2 is feature-complete locally, subject to owner acceptance and staging integration.** The brother’s last major software request is implemented in [LIGA9](reviews/LIGA9.md). The hosted baseline remains LIGA8-INT.

1. **LIGA8 and LIGA8-INT** · [Spectator experience and QR codes](reviews/LIGA8.md) accepted on staging, including the three refinements.
2. **LIGA9-R1** · Owner visual and functional review of the [refined match controls](reviews/LIGA9-R1-gallery/index.html) with the [bilingual guide](staging-participants.md#liga9).
3. **LIGA9-INT** · Hosted Helper Experience and Final Phase 2 Acceptance. Await explicit approval before integration.
4. **Production qualification for both phases** · After LIGA9-INT, focus on launch readiness.

Defer advanced LIGA6D financial administration, LIGA7 financial dashboards and profitability, LIGA10 advanced analytics, B2B subscription billing, CMS and white-label functionality. Essential refunds with human-readable amounts, security, discrepancy resolution and reliable payment reconciliation still gate live payments. External approvals, mailbox placement and scheduler provisioning can continue alongside the remaining features. The owner's brother supplies approved testimonials, photographs, video permissions and merchant business details.

### LIGA8 handoff · Public Match-Day Experience and QR Codes

The [local gallery](reviews/LIGA8-gallery/index.html) and [Danish and English test guide](staging-participants.md#liga8) cover the phone journey from a scan to the next pitch, score, table and knockout round. A printed `/t/{id}` follows the published tournament across slug changes. Publish linked competitions explicitly. Withdrawal revokes the relevant public page. This work preserves the existing sporting engine and read-only public access.

The spectator software covers mobile anonymous access behind the staging gate, downloadable QR images and A4 printing, team discovery, next and active matches, schedules, pitches, automatic score updates and recovery, standings, knockout progression and practical information. The integration checks cover freshness wording, adjacent rounds and the selected team's highlighted game. Use a newly published test event for scans. The original local sample is withdrawn.

### LIGA9 handoff · Mobile Result Entry for Referees and Helpers

Organizers assign tournament, pitch or fixture access in **Dommere og hjælpere**. **Mine kampe** uses the existing sporting commands and clocks, handles conflicts and interrupted saves, and updates the organizer console and published spectator views. Organizers retain oversight and controlled corrections. Onboarding is restricted to local synthetic mail. See [the review](reviews/LIGA9.md) for permission boundaries, correction safeguards, measurements and outstanding tests.

[LIGA9-R1](reviews/LIGA9-R1.md) is ready for local review. Check team identification, confirmed goals, paused clocks, disabled actions, interrupted operations and read-only results on short screens. Record the owner's decision before integration. The local history still contains 18 migrations. The last reported staging history contains 17.

### LIGA9-INT · Hosted Helper Experience and Final Phase 2 Acceptance

Future work after owner review, in order of dependency.

1. Resolve any LIGA9-R1 review findings, rerun full regression and confirm the installed component identities, gate configuration, recovery capability and migration history. Recalculate the change-aware plan. Preserve all hosted tournaments and records.
2. Rehearse the reviewed eighteenth MySQL migration with the existing protected restore and inventory comparison. Require explicit migration and release approval, observe event-day restrictions, verify preservation and check zero pending after integration.
3. Qualify an approved, secure invitation path through the protected site, including account continuation, expiry, resend and revocation. Current development-only synthetic proofs cannot qualify hosted delivery. Keep account SMTP independent. No live payments, business SMTP, hosted guest recovery, visitor acknowledgements or new scheduler are authorized by this plan.
4. Use new fictional hosted fixtures for permission isolation, assignment changes, phone controls, clock recovery, concurrent updates, completion, audit, downstream locks, spectator propagation, withdrawal and revocation. Arrange actual owner and brother review. Record their acceptance before declaring Phase 2 deployed.

### Launch qualification after LIGA9-INT

- **Match day** · Physical phones, scanning printed QR codes, sunlight readability, native sharing, screen locks, backgrounding and realistic mobile interruption. Establish representative hosted spectator and helper capacity, rehearse a full tournament day, document event-day deployment restrictions and train organizers on recovery.
- **Payments** · Public Stripe webhook and remaining hosted Stripe acceptance, authorized Vipps MobilePay MT access and real payment, capture and refund acceptance. Resolve discrepancies, enable clear human-readable refund controls, agree capture timing, finish merchant onboarding and CVR details. Require separate approval to activate production payments.
- **Email and operations** · Real business mail and helper invitation delivery, hosted guest recovery, Hotmail deliverability review, independent unattended scheduling, monitoring, deployment failure alerts, long-term key custody and retention approval.
- **Commercial and legal** · The brother supplies approved photographs, video, testimonials and business information. Confirm legal identity, privacy information, commercial payment and cancellation terms, accounting and receipt requirements. Require explicit production approval.

## LIGA5-ACCOUNTS and R1 · accepted for staging integration

- Public website signup includes a team creation step. The backend must enforce creation of at least one team for this workflow. Initial team creation requires no individual children's personal information.
- Identity is independent of team ownership. An account can have zero, one or multiple team memberships. Organization memberships are independent. Existing organizers and invitation-based accounts need no team.
- Keep the minimum-team rule in the public signup workflow. Future signup paths must be possible without changing authentication or the database structure.
- Participants can manage multiple reusable teams. Preserve a historical team snapshot with each tournament registration so profile edits leave prior entries intact.
- Keep verification, password recovery, manual organizer registration and direct sporting team entry. The [R1 review](reviews/LIGA5-ACCOUNTS-R1.md) covers the shared team fields, participation states and fee wording. See the [current credential policy](participant-accounts.md) for FIX1.
- Future account security improvements include compromised-password screening and optional multi-factor authentication (MFA).
- [LIGA5-ACCOUNTS-INT](reviews/LIGA5-ACCOUNTS-INT.md) records the original deployment and migration. [Persistent staging access](staging-participants.md) supersedes the earlier activation proposal.
- [LIGA6A](reviews/LIGA6A-shared-payments.md) adds opt-in simulation on staging. A confirmed place alone records participation only. Keep guest availability unchanged pending a separate decision. Machine-enforced age eligibility also needs a business decision.

### Payment milestone acceptance criteria

The owner accepted [LIGA6B1 local Stripe sandbox acceptance](reviews/LIGA6B1-stripe.md#sandbox-acceptance). Keep the single sandbox local. Staging regression uses only simulation. Production has no payment provider or fallback.

The owner accepted the [LIGA6B2 implementation and automated fixtures](reviews/LIGA6B2-vipps.md) for staging integration. Actual Merchant Test (MT) acceptance remains open and does not block development. Keep credentials off staging and GitHub. No external callbacks or payment controls on staging. Complete the [acceptance checklist](reviews/LIGA6B2-vipps.md#external-acceptance-checklist) before live activation.

- Run the secure local procedure with one authorized Danish MT sales unit, matching test credentials and a synthetic test user. Verify creation, landing page, app approval, authorization, capture, customer cancellation, natural expiry, partial and full refunds, authoritative reconciliation and exact journal agreement after restart. Cover desktop, mobile, guest, signed-in and manual registrations, app return, a different tab and secure recovery after tab loss.
- Qualify authenticated public MT webhooks separately. Verify target and host forwarding, signatures, merchant and sales unit isolation, rotation, retry, delayed, duplicate and out-of-order events and outage recovery. Test natural expiry, late authorization, safe cancellation of uncaptured funds and late capture after reassignment. Protect the new place. Schedule independent reconciliation, monitor provider limits, alert on discrepancies and resolve them.
- Obtain merchant approval for market, currency, settlement, authorization and capture timing. Application-triggered capture is for MT evaluation only. Agree tournament advance-payment terms, cancellations and refunds. Review processor agreements, privacy, accounting, retention, access, incidents and recovery. Require explicit live approval.
- LIGA6B3 checked the current [brand and redirect guidance](reviews/LIGA6B3-unified-checkout.md#mobilepay-in-denmark). Before the change and again at final pre-launch review, verify the [announced 12 January 2027 brand transition](https://developer.vippsmobilepay.com/docs/knowledge-base/brand-change/), artwork, buttons, approved redirect domains, Danish and English terminology and browser and app restrictions. Retest existing journeys before any switch. Keep Danish MobilePay wording and the current redirect allowlist meanwhile.

Before any live activation, retain the following [Stripe acceptance requirements](reviews/LIGA6B1-stripe.md#deferred-stripe-acceptance).

- Verify actual public signed event delivery and hosted Checkout return through the staging password gate under separately approved configuration. Test the actual sandbox for signed-in participants, manual organizer registrations and eligible Apple Pay and Google Pay wallets.
- Qualify natural provider expiration and late capture after capacity reassignment. The provisional 15-minute internal reservation and requested 35-minute Stripe lifetime are independent. Preserve the journal and the reassigned place. Prove durable scheduled reconciliation without user activity.
- Complete secure guest recovery beyond the original tab, financial discrepancy resolution and human-readable refund entry. Require merchant onboarding, separate live activation approval and agreed commercial payment, cancellation and refund policies.

The [owner guide](staging-participants.md#try-simulated-payments) covers the current foundation. Staging must never move real money. Production payments stay disabled until CVR registration, provider approval for the merchant, validated isolated configuration and explicit activation. Missing or invalid configuration must leave payments disabled.

| Milestone | Required before acceptance |
| --- | --- |
| LIGA6B1 Stripe and LIGA6B2 direct Vipps MobilePay, each independently | In a separately approved test setup, scope non-interactive webhook access to the exact official provider callback. Keep the entire staging gate intact for this integration. Authenticate the provider-specific payload, merchant, realm and mode. Reject live events and mismatched references. Demonstrate duplicate and out-of-order delivery, restart-safe reconciliation of uncertain operations and zero real funds. |
| LIGA6B3 unified checkout and LIGA6C notifications | Recover guest checkout securely by email beyond the original tab. Possession of a registration reference alone must reveal no financial information. Prove time-limited, scoped recovery and safe retries. Deliver durable transactional payment notifications and receipts. Schedule reconciliation independently of participant or organizer status requests and verify restart recovery. |
| Mandatory payment launch controls | Accept human-readable refund amounts formatted for Danish and English. Convert exactly to integer minor units internally. Verify explicit confirmation, authorization, refundable balance and audit history. Reconcile and resolve discrepancies and apply owner-approved refund and adjustment policies. The advanced LIGA6D workspace is deferred. |

The configurable **15-minute checkout hold** is provisional. It is separate from any registration payment deadline. The owner still needs to approve both durations, refund eligibility, cancellation and withdrawal rules, external payment recording and who may make manual financial adjustments.

### LIGA6B3 · unified checkout handoff

The owner accepted [LIGA6B3 and R1](reviews/LIGA6B3-unified-checkout.md) for staging integration. Use the [bilingual owner guide](staging-participants.md#try-simulated-payments) for simulated card and MobilePay acceptance. The [local gallery](reviews/LIGA6B3-screens/index.html) is the visual baseline. Record the installed component identities, migration rehearsal, before-test business comparison and final publication audit separately. Owner sign-off on hosted staging remains open.

The existing journal drives checkout, participant summaries and owner filtering. Preserve server-side method eligibility, provider versions, the independent 15-minute hold and the separate sporting transfer. Confirmation stays manual unless the owner explicitly enables automatic confirmation for a tournament. Test cases do not qualify either external provider. Guest recovery is verified only with a disposable local mailbox.

### LIGA6C-INT · accepted on staging

[Daily operations and launch gates](reviews/LIGA6C-transactional-mail.md) · [Local bilingual examples](reviews/LIGA6C-gallery/index.html) · [Staging exercises](staging-participants.md)

1. Keep organizer subscriptions opt-in. Five automatic submissions, one eligible manual retry, 48 hours of general relevance and shorter proof lifetimes apply. Keep Danish fallback, Copenhagen mail dates and informational receipts. No automatic history deletion. Review 90 days separately and preserve the journal and receipts.
2. Qualify an independent timer through IIS inactivity and replacement. Test missed-run and prolonged-freeze alerts, key rotation, restore compatibility and incident ownership. Signed manual calls alone cannot establish unattended service.
3. Qualify actual approved mailboxes, native clients, physical devices and independent-browser guest recovery. Keep business SMTP and guest recovery disabled until qualified and explicitly enabled. Staging uses simulation exclusively. Production email and payments remain disabled.
4. Require privacy and processor agreements, legal business identity, CVR and VAT information, accounting and receipt review, merchant approval, payment deadlines, reservation duration, cancellation and refund policies, and explicit production approval.

### Team manager invitations

Retain the scoped team memberships. An invited manager must be able to join an existing team without creating a personal team. Keep issuance, verified acceptance, revocation and ownership transfers together in a focused follow-up. See the [membership and invitation design](participant-accounts.md).

### Outstanding launch work

- Test physical QR scanning from screens and printed A4, outdoor readability, screen locking, network changes, native sharing and real devices. Qualify representative hosted spectator capacity with approval and rehearse a real tournament day. Browser checks establish neither attendance limits nor formal accessibility.
- Retain Stripe hosted and public webhook checks, authorized Vipps MobilePay MT access and real test payment, capture and refund acceptance. Resolve essential discrepancies, capture timing, readable refunds and merchant/CVR onboarding.
- Verify business email delivery, hosted guest recovery, unattended scheduling, monitoring and alerting. Approve long-term key custody and retention. Keep Hotmail placement under review.
- Obtain approved photos, footage, testimonials, legal identity, privacy terms, commercial payment and cancellation policies, accounting and receipt requirements, and explicit production activation approval.

- **External inbox placement is a launch requirement.** The owner reported a Hotmail verification in Junk. Test signup, resend, recovery and address changes at approved external mailboxes, record placement, inspect the receiving system’s redacted authentication and filtering results with permission, and resolve or explicitly review any remaining junk placement before authorizing production. See [account email](account-mail.md). Production SMTP remains disabled.
- Qualify effective client IP handling, trusted proxies and rate limits across workers.
- Complete a full accessibility and screen-reader audit in both languages.
- Agree account retention and deletion policies, including team history and backups. Implement cleanup for abandoned unverified accounts and expired tokens.
- Review the privacy policy and account registration terms.
- Validate hosted eight-hour tester expiry.

## Public and organizer presentation

Deferred at LIGA4 integration on 12 December 2026. These items can be scheduled independently of team registration.

| Area | Requested improvement | Review criterion |
| --- | --- | --- |
| Future tournament discovery | Evaluate saved searches, automated recommendations and opt-in event notifications separately. | Require a privacy, consent and retention review before retaining searches or contacting participants. |
| Tournament directory | Group records in the all-events view into upcoming, in-progress and historical sections. | Section headings reflect the recorded sporting status and the existing date rules. Filters and direct results links still work. |
| Commercial cards | Align equivalent content and detail actions across neighboring commercial cards. | Compare cards with different title lengths and category counts at desktop, tablet and phone widths. A single card retains its width and historical cards stay compact. |
| Administration navigation | Shorten the Danish and English labels for email management. | The label fits in compact navigation and still distinguishes organization addresses from tournament enquiry assignments. |
| Publication status | Make draft, published and withdrawn states easier to distinguish at a glance. | Each state has a localized text label, is discernible without color and corresponds to actual public visibility. |
| External-content consent | Bring the existing Google Maps controls into the future privacy preferences interface. | Visitors can review or withdraw their saved choice across tournament pages in Danish and English. |
| Mobile footer | Adjust the floating help button so it clears the footer navigation. | On a phone, the final navigation item remains visible and tappable with the help button present. |

Earlier administration items are recorded in the [LIGA2B integration backlog](reviews/LIGA2B-INT-integration.md#deferred-usability-work).
