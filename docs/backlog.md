# Product backlog

## Phase 1 and Phase 2 delivery order

**Phase 1 · Sales and registration portal.** The original software feature list is implemented. The landing page and upcoming tournament directory show dates, age groups, competition levels and participation prices. Teams can register online. The shared checkout includes Stripe and direct MobilePay integrations. LIGA6E-INT completes the [Contact form and owner inbox](staging-participants.md). Staging acceptance is pending. The [first local gallery](reviews/LIGA6E-gallery/index.html) records the approved design before the final field, reference and terminology changes.

The website stores enquiries independently of delivery. The website organization’s owner selects any recipients explicitly. The proposed review of closed enquiries after 12 months still needs an owner decision. No automatic deletion is enabled.

**Commercial launch remains gated.** Staging uses simulation exclusively. Account SMTP remains separate from disabled business SMTP. Hosted guest recovery and visitor acknowledgements stay off. Production payments and mail stay disabled. No unattended scheduler is provisioned.

- **Owner and brother** supply approved photographs and video, testimonials, CVR registration, merchant onboarding, payment and cancellation policies and final legal business details.
- **Launch qualification** requires real external provider acceptance, business email delivery and deliverability review, independent unattended scheduling, hosted guest recovery, financial discrepancy resolution, human-readable refund controls, and security, privacy and accounting sign-off. Keep the existing provider and recovery checks below.

After LIGA6E staging acceptance, proceed directly in this order.

1. **LIGA8** · Public match-day experience with QR codes, pitch overview and live results.
2. **LIGA9** · Mobile result entry for referees and helpers.
3. **Phase 1 and Phase 2 final acceptance and production qualification** · Resolve the launch gates below before activating live services.

Defer advanced LIGA6D financial administration, LIGA7 financial dashboards and profitability, LIGA10 advanced analytics, LIGA5-GUIDES, B2B subscription billing, CMS and white-label functionality. Essential refunds with human-readable amounts, security, discrepancy resolution and reliable payment reconciliation still gate live payments. External approvals, mailbox placement and scheduler provisioning can continue alongside the remaining features. The owner's brother supplies approved testimonials, photographs, video permissions and merchant business details.

### LIGA8 handoff · Public Match-Day Experience and QR Codes

Start Phase 2 with the spectator at the pitch. A scan should open the right published event on a phone and show where and when to go, current scores and standings without a participant login.

| Reuse | Remaining work |
| --- | --- |
| [Public tournament](../ligacup-web/src/app/pages/tournament/tournament.ts), listing and results-only modes, public slugs and private preview | Generate printable QR codes for stable public event URLs. Check scanning, redirects, withdrawn events and private publication boundaries. Never encode a preview, access token or staging credential. |
| [Fixture generation](../LigaCup.Domain/Scheduling/FixtureGenerator.cs), [scheduling](../LigaCup.Domain/Scheduling/FixtureSchedule.cs), match cards, group tables and knockout bracket | Make current and next matches, schedules, live results, groups and progression quick to find on a small screen. Check ties, delays, changes and incomplete rounds. |
| [Pitch allocation](../LigaCup.ApplicationService/Services/TournamentPitches.cs), venue, parking, [Google Maps links](../ligacup-web/src/app/core/maps.ts) | Add a pitch overview and filter. Distinguish pitch numbers from venue directions. Handle missing venue data. |
| [SignalR hub](../LigaCup.API/Hubs/LiveHub.cs), [live client](../ligacup-web/src/app/core/live.service.ts), tournament store and Danish and English translations | Verify real-time spectator updates, catch-up after backgrounding or losing signal, stale state and withdrawal during a live session. Check mobile readability, keyboard access, outdoor use and event load in both languages. |

Reserve quick mobile result entry for authorized referees and helpers for LIGA9. Keep spectator access read-only. No commercial additions or general redesign in LIGA8.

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

- **External inbox placement is a launch requirement.** The owner reported a Hotmail verification in Junk. Test signup, resend, recovery and address changes at approved external mailboxes, record placement, inspect the receiving system’s redacted authentication and filtering results with permission, and resolve or explicitly review any remaining junk placement before authorizing production. See [account email](account-mail.md). Production SMTP remains disabled.
- Qualify effective client IP handling, trusted proxies and rate limits across workers.
- Complete a full accessibility and screen-reader audit in both languages.
- Agree account retention and deletion policies, including team history and backups. Implement cleanup for abandoned unverified accounts and expired tokens.
- Review the privacy policy and account registration terms.
- Validate hosted eight-hour tester expiry. Keep LIGA5-GUIDES deferred.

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
