# Product backlog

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

[LIGA6B2 direct Vipps MobilePay](reviews/LIGA6B2-vipps.md) is a local review candidate. Keep MT credentials and callbacks off staging and GitHub. Hosted sandbox configuration is rejected. Before live activation, complete these additional checks.

- Obtain authorized access to one Danish MT sales unit and test user. Qualify the actual landing page, app approval and cancellation, expiration, capture, line and remaining refunds, restart recovery and journal comparison. Repeat on mobile and desktop for guest, signed-in and manual registration, including app return to another tab.
- Verify public signed MT webhooks in a separately approved setup. Prove exact target and host forwarding, secret rotation, delayed and duplicate delivery, outage recovery, provider limits and cash reconciliation after a late authorization or capture. Monitor unresolved and mismatched provider adjustments independently of IIS and user activity.
- Confirm each merchant's market, currency and capture terms. Resolve tournament advance-payment timing, refund eligibility and cancellation with the owner. Review provider agreements, legal and accounting obligations, privacy, retention, access, incident handling, scheduled reconciliation and recovery. Obtain explicit approval before changing any live allowlist.
- Recheck the [announced 12 January 2027 brand transition](https://developer.vippsmobilepay.com/docs/knowledge-base/brand-change/), approved artwork, actual MT domains and browser restrictions before switching Danish copy or links. Keep MobilePay until the change.

Before any live activation, retain the following [Stripe acceptance requirements](reviews/LIGA6B1-stripe.md#deferred-stripe-acceptance).

- Verify actual public signed event delivery and hosted Checkout return through the staging password gate under separately approved configuration. Test the actual sandbox for signed-in participants, manual organizer registrations and eligible Apple Pay and Google Pay wallets.
- Qualify natural provider expiration and late capture after capacity reassignment. The provisional 15-minute internal reservation and requested 35-minute Stripe lifetime are independent. Preserve the journal and the reassigned place. Prove durable scheduled reconciliation without user activity.
- Complete secure guest recovery beyond the original tab, financial discrepancy resolution and human-readable refund entry. Require merchant onboarding, separate live activation approval and agreed commercial payment, cancellation and refund policies.

The [owner guide](staging-participants.md#try-simulated-payments) covers the current foundation. Staging must never move real money. Production payments stay disabled until CVR registration, provider approval for the merchant, validated isolated configuration and explicit activation. Missing or invalid configuration must leave payments disabled.

| Milestone | Required before acceptance |
| --- | --- |
| LIGA6B1 Stripe and LIGA6B2 direct Vipps MobilePay, each independently | Scope non-interactive webhook access to the exact official provider test callback. Keep the staging gate everywhere else. Authenticate the provider-specific payload, merchant, realm and mode. Reject live events and mismatched references. Demonstrate duplicate and out-of-order delivery, restart-safe reconciliation of uncertain operations and zero real funds. |
| LIGA6B3 unified checkout and LIGA6C notifications | Recover guest checkout securely by email beyond the original tab. Possession of a registration reference alone must reveal no financial information. Prove time-limited, scoped recovery and safe retries. Deliver durable transactional payment notifications and receipts. Schedule reconciliation independently of participant or organizer status requests and verify restart recovery. |
| LIGA6D financial administration | Accept human-readable refund amounts formatted for Danish and English. Convert exactly to integer minor units internally. Organizers must never have to enter minor units. Verify explicit confirmation, authorization, refundable balance and audit history. Provide a reconciliation and resolution workspace and apply owner-approved refund and adjustment policies. |

The configurable **15-minute checkout hold** is provisional. It is separate from any registration payment deadline. The owner still needs to approve both durations, refund eligibility, cancellation and withdrawal rules, external payment recording and who may make manual financial adjustments.

### LIGA6C · durable email delivery

The in-memory queue can lose accepted messages on restart. Plan a persistent outbox for email verification, password recovery, registration confirmations, waiting-list offers and future payment receipts. It needs durable scheduling, automatic retries with backoff, delivery attempt history, duplicate-delivery mitigation, restart recovery and operational monitoring of delays and failures.

Review payload protection, access control, logging and retention before implementation, including deletion from backups. Do not persist raw account tokens or sensitive links without an explicitly reviewed protection and retention design. Qualify retries, concurrent workers and recovery from interruptions before enabling delivery.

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
