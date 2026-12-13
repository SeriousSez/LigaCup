# LIGA5C organizer registration management

The tournament workspace now opens **Holdtilmeldinger / Team registrations** from its main navigation. An organizer can enter a club registration, manage its individual places, then prepare a sporting roster from allocated teams. The local implementation descends from the accepted LIGA5B checkpoint `a0cc426`.

## Workspace and permissions

The capacity dashboard reconciles deadlines under the existing database write coordinator and returns tournament metrics and per-category occupancy. Registered teams counts commercial entries in Submitted or Accepted. Occupied places also include unlinked manual sporting teams under the LIGA5B attribution rule. Reserved places include active offers and unexpired checkout holds. Available places show physical room after occupancy and reservations, clamped to zero. Unlimited capacity displays ∞, and a reduction below current usage shows the excess. Cancelled registrations counts whole registration headers. A filter selected from that metric can therefore produce multiple team rows for one registration.

The table fetches 25 individual entries per page by default. The server bounds page size to 100 and applies the category, allocation and search criteria before sorting and paging, using the entry ID to break ties. It returns FIFO positions for waiting rows. Search accepts a team, club, responsible contact or reference in a POST body. The read-only search avoids taking the writer lock. Contact values and notes are available only in the private detail response. Small screens display the same entries as labeled cards with accessible sorting and per-team actions.

An active Owner, Administrator or TournamentManager membership in the selected organization is required for every management request. The API resolves the tournament, entry, category and competition within that scope. A Viewer cannot access registration contacts. Existing staging and production registration gates continue to apply. The offer response is an independent, purpose-limited participant operation. It exposes the tournament, date, venue, offered team, category, fee and deadline.

## Commercial entry, corrections and decisions

- **Manual entry.** The private wizard and endpoints reuse the public quote, contact/country validation, 1–20 team limit, registration window, fee snapshot and waiting consent. A manual entry receives its own actor-scoped idempotency key namespace, durable reference and organizer-created history. Closed or unpublished registration cannot be bypassed through this flow.
- **Corrections.** An opaque revision covers the selected entry and its registration. The server checks it under the writer lock. Shared club, country, identifier, main contact and notes apply to every sibling. Team name and team contact belong to the selected entry. Every affected entry records the names of changed fields, timestamp and actor. Values such as email, phone and notes are omitted from correction history. A commercial name correction preserves the existing sporting name on a linked team. Both names remain visible in detail.
- **Decisions.** Submitted already occupies a place. An organizer may explicitly confirm it. Rejection records Declined and the organizer action, and cancellation records Cancelled. Individual and whole-registration actions accept a reason. The server checks every affected live entry before writing a whole-registration decision. Terminal entries retain their prior history. Releasing places triggers FIFO reconciliation in the same transaction. Commercial entries remain available in search and detail.
- **Retries.** Submission keeps its original reference, initial team/category names, allocations and historic fees across edits and retries. Management writes use the existing account- and organization-bound editing receipt contract. Revision and preview comparisons also guard changed data. Repeating a completed conversion creates zero additional teams.

## Category transfers and historical pricing

A transfer preview identifies both categories, the destination’s availability, the resulting allocation and both fees. The UI shows the numerical difference when currency matches and shows both currency-denominated amounts when it differs. Confirmation recomputes the preview under the database writer lock. Capacity or price changes that alter the preview require another review.

An entry can move to an available place or join an eligible destination queue. An existing accepted entry keeps Accepted when moving to an available place. Other eligible entries moving to an available place become Submitted. Joining a waiting list requires a separate affirmative checkbox and puts the team behind existing waiters, even if its original registration was older. Offers already in progress await the participant decision or expiry. Terminal entries and checkout holds cannot transfer. A sporting link requires resolution first. Updating the category, releasing the original place, acquiring the new allocation and offering any released capacity commit together.

**Pricing policy.** Transfers keep the original integer fee and currency. Destination pricing is advisory. No exchange rate, additional charge or refund is inferred. The original receipt replays the original category and fee. Mixed-registration reviews and receipts show allocated fees, potential waiting-list fees and the amount currently due, grouped by currency. Only allocated entries contribute to the current amount under the accepted registration terms. A displayed amount does not record receipt of money.

## Sporting preparation and withdrawal

Individual conversion starts in the team detail. Bulk conversion starts on the category card. Both preview the destination competition and the specific teams to create or retain. The existing category competition can be reused or created on confirmation. Entries must have an allocated place. Name conflicts with a manually entered team block the operation and identify the entry needing correction. The organizer can then preview again.

The database write coordinator serializes confirmation. The existing unique sporting-team foreign key persists the relationship and capacity counts it once. Linked teams remain visible on repeat previews. Conversion preserves manually created teams and creates only the required team rows. Group assignments, players and fixtures are separate sporting operations.

Commercial cancellation, rejection and transfer cannot remove a linked team. An explicit withdrawal can remove an unused linked team from a draft competition, recording its identity and competition in commercial history. Its commercial place stays occupied until a subsequent decision. Group assignment, a fixture, recorded results or events, players, sporting adjustments, home-team settings, or a competition beyond Draft block unsafe withdrawal. Results and fixtures take precedence in the explanation. Existing sporting or scheduling administration is the place to resolve an assignment. A competition with historical participation can remain linked permanently. Ordinary sporting team or tournament deletion also checks commercial links.

## Migration and recovery

| Provider | Management migration |
| --- | --- |
| SQLite | `20261213034231_OrganizerRegistrationManagement` |
| MySQL | `20261213034310_OrganizerRegistrationManagement` |

Both migrations add nullable original team/category fields, an indexed waiting ticket, and audit action, actor and detail columns. Existing entries, links, history and fee snapshots retain their values. Legacy queue rows keep their timestamp/entry-ID order ahead of newly ticketed arrivals. New tickets are assigned under the writer lock. New MySQL text columns explicitly specify the application’s UTF-8 binary collation so an isolated logical restore into a database with a different default can upgrade correctly.

The migration importer recognizes the contact, registration and allocation schemas and upgrades an isolated backup copy. Pre-migration publication inventory must run against the deployed schema before enabling writes. Reverting the management columns after commercial activity loses original receipt identity, queue ordering and audit attribution. A consistent rollback requires the matched backup and binaries plus reconciliation of all later activity. Preserve a new backup before a recovery decision. The combined staging plan specifies the before/after checks and authority required. [Protected staging acceptance plan](LIGA5-staging-acceptance-plan.md)

## Local verification and Edge review

The gallery contains genuine Edge captures of synthetic clubs and adult contacts on loopback services. The organizer walkthrough starts with 207 team entries. It exercises paging, search by private contact, category filtering, sorting, corrections, transfer conflicts, individual and bulk conversion, manual entry and anonymous offer decisions. The expiry capture waits for a real deadline. [Open the browser gallery](../../artifacts/liga5c/index.html)

### Automated checks

| Check | Evidence |
| --- | --- |
| Release backend | 192 tests passed in the default configuration. All 18 cases skipped in this configuration passed in the real-provider run. |
| Real MySQL 8.4 | 95 passed, zero skipped. This includes the management, isolation, migration, restoration, concurrent-allocation and load tests. |
| Angular | 53 tests passed. Both development and production bundles compiled. |
| Browser regressions | 22 LIGA5C screenshots at 1,500 × 1,000 and 390 × 860. The accepted public registration suite produced 29 captures, the capacity suite produced 16, and the bilingual contact-visibility walkthrough passed. |
| Provider models and inventory | EF found zero pending changes for either provider. The packaged exporter returned one identical tournament from the contact, LIGA5A, LIGA5B and LIGA5C SQLite copies. All source-file SHA-256 values were identical before and after the read. The exact deployed MySQL contact migration used in the isolated restore test is `20261213003352_IndependentTournamentContacts`. |
| Release and recovery protections | All 11 packaged release-protection tests passed. Both independent recovery tests passed, including a network-isolated MySQL restore and logical redump comparison. Both release workflows passed actionlint. |

The MySQL contact-schema rehearsal exposed a collation inherited from a legacy restore target. The provider migration now assigns the intended collation explicitly. Repeating the native dump, independent restore, pre-migration inventory, upgrade and verification passed. A separate populated dump restored the original names, a 4,000,000,000 queue ticket and the transfer audit actor and detail. The complete MySQL run uses CI’s serial xUnit collection setting for the server-wide EF migration lock. The business tests still execute simultaneous HTTP commands.

The tested candidate uses implementation commit `09a6dd5ac44e8bee82aea76f0ecb00fbdc8cbc54` and win-x86 .NET and ASP.NET Core 10.0.16. Its manifest SHA-256 is `0fa8b01c5b584b9cf1c7b7e276f19fc254e6d1c268d39e9dd3fd1b805e09941f`. The review checkpoint also includes the browser evidence, recovery assertion and acceptance documents.

To reproduce the owner session, build the Release API with `--artifacts-path artifacts/liga5c-dotnet` and the Angular development build with `--output-path ../artifacts/liga5c-build` from the web project. Run `python scripts/review-liga5c.py --owner-review` with Edge, Playwright, Pillow and FFmpeg available. The headed browser uses a fresh database and synthetic organizer. Closing the review tab or browser ends the session.

## LIGA6 handoff

Payment attempts, provider events and financial adjustments should reference immutable commercial entry IDs and historical fee/currency. Allocation, sporting participation and payment status are independent. Awaiting, completed, partial, failed, refund-pending and refunded belong to a future payment model with authenticated callbacks, deduplicated provider events and reconciliation. The detail panel can later display that financial history. LIGA6 also owns actual delivery of secure participant offers, payment arrangements, refunds and explicit adjustments to a transferred entry.
