# Product backlog

## LIGA5-ACCOUNTS and R1 · accepted for staging integration

- Public website signup includes a team creation step. The backend must enforce creation of at least one team for this workflow. Initial team creation requires no individual children's personal information.
- Identity is independent of team ownership. An account can have zero, one or multiple team memberships. Organization memberships are independent. Existing organizers and invitation-based accounts need no team.
- Keep the minimum-team rule in the public signup workflow. Future signup paths must be possible without changing authentication or the database structure.
- Participants can manage multiple reusable teams. Preserve a historical team snapshot with each tournament registration so profile edits leave prior entries intact.
- Keep verification, password recovery, manual organizer registration and direct sporting team entry. The [R1 review](reviews/LIGA5-ACCOUNTS-R1.md) covers the shared team fields, participation states and fee wording. See the [current credential policy](participant-accounts.md) for FIX1.
- Future account security improvements include compromised-password screening and optional multi-factor authentication (MFA).
- [LIGA5-ACCOUNTS-INT](reviews/LIGA5-ACCOUNTS-INT.md) records the original deployment and migration. [Persistent staging access](staging-participants.md) supersedes the earlier activation proposal.
- [LIGA6A payment work](LIGA6A-registration-handoff.md) remains deferred until after integration and separate authorization. A confirmed place records participation only. Keep guest availability unchanged pending a separate decision. Machine-enforced age eligibility also needs a business decision.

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
