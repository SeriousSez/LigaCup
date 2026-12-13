# LIGA5B capacity and waiting lists

Coaches can see availability, enter several categories in one registration, acknowledge waiting-list places and respond to a place offer. Organizers can inspect and change capacity, offer duration and queue limits, and cancel one team or a whole registration. The public registration and offer routes and the new organizer commands run in Development and Testing. The hosted commercial launch gate still covers Staging and Production.

The implementation and packaged candidate use commit `5f17a8ca53ed8a06088317f02c3c004c8872e0f2` on the isolated `codex/liga5a-registration` branch, based on the accepted `b3c6e1d` checkpoint. [Browse the Edge evidence](../../artifacts/liga5b/index.html)

## What occupies a place

The unit of allocation is one registered team in one participation category. The registration header retains its commercial status. `CategoryCapacity.Read` counts commercial entries, current reservations and the sporting roster. Listings, organizer previews, registration quotes, the organizer dashboard, sporting-team creation and offer decisions use this calculation.

| Team allocation | Occupied | Reserved | Waiting | Transition |
| --- | ---: | ---: | ---: | --- |
| Submitted | 1 | 0 | 0 | Submission places the team directly in the category. Organizer cancellation releases it. |
| Waiting | 0 | 0 | 1 | Explicit submission consent puts the team in FIFO order. An available place moves it to Offered. Cancellation removes it from the queue. |
| Offered | 0 | 1 until expiry | 0 | Acceptance converts its reservation to an occupied place. Decline, cancellation or expiry releases it. |
| Accepted | 1 | 0 | 0 | The participant accepted the offer. Organizer cancellation releases the place. |
| CheckoutReserved | 0 | 1 until expiry | 0 | A distinct state for a future checkout hold. The shared expiry processor can release it. |
| Cancelled, Declined or Expired | 0 | 0 | 0 | Terminal for this entry. A fresh registration joins at its new submission time. |

A cancelled or declined commercial header contributes zero entries. Existing accepted and submitted registrations retain their places on upgrade. `AllocationChange` records each transition and its UTC time. Offer creation and expiration timestamps remain on the team after the offer ends. Team names, category and charge snapshots, contacts, registration references and operation hashes survive cancellation.

An unlinked sporting team in the category’s linked competition consumes one occupied place. If several categories link to one sporting competition for results, its oldest category by database ID owns the manual roster count. Reordering cards has no effect. A sporting team with a commercial entry link follows that entry’s allocation. The unique sporting-team link prevents counting the same sporting team through both paths. Existing sporting teams without a category-linked competition continue in their sporting tournament.

For a finite limit, physical remaining capacity is the larger of zero and **limit − occupied − reserved**. Public availability also accounts for earlier waiting teams with first claim on those places. A null limit is unlimited and its card omits the progress bar. Zero capacity with waiting enabled permits queue-only registration inside the registration window. Zero capacity with waiting disabled retains the existing unavailable state. The organizer sees occupied, reserved, remaining, queue size and excess as separate values.

## Inherited settings and FIFO

Open **Team registrations / Holdtilmeldinger** in the tournament workspace. Tournament defaults control maximum teams, waiting-list admission, maximum waiting-list size and offer duration. Category settings can override them independently. A blank non-inherited limit is unlimited. A blank category duration inherits the tournament duration. The initial offer duration is 1,440 minutes and the supported range is 1 through 43,200 minutes.

Reducing capacity preserves every entry and reservation. The organizer sees the excess. New places and offer acceptance require sufficient capacity. A participant can still decline a live offer. Reducing the waiting-list maximum or closing new waiting-list admission preserves the existing queue and its priority. Reopening or increasing capacity applies the same FIFO rule. Listing edits that would orphan an active queue or reservation return a conflict.

Within each category, the allocator orders by persisted registration creation time, then team-entry ID. Equal timestamps, application restarts and retries produce the same order. When several teams enter together, the quote shows the outcome for each selection in input order. Earlier queue entries have first claim even immediately after a reservation expires, before its terminal state has been written. Offers start only for active, published, eligible categories during their registration window.

Cancellation, decline, expiry and capacity increases leave the remaining queue in its original order. A decline or missed deadline ends that team’s offer. Disabling intake does not cancel an already held place. The organizer can refresh and exercise an offer but cannot move a newcomer ahead of another team.

## Submission, offers and cancellation

Review quotes bind the event snapshot, ordered categories, fees and allocation outcomes. The server recomputes the quote inside the submission write transaction. A changed allocation or fee requires a fresh review. Every quote containing a waiting-list team requires explicit acknowledgement. All teams commit together. The original client operation key and request fingerprint recover the original submission receipt, including its initial per-team outcomes, after a retry or later cancellation.

The review and receipt show the snapshotted fee for every team. Their totals cover directly allocated teams. Waiting-list lines label the potential fee separately. An all-waiting registration shows that no payment is due. An offer shows the team, category, historic price and response deadline.

A new offer reserves one place for one team. The local organizer’s **Open participant offer / Åbn tilbud som deltager** control generates a random 256-bit credential. Only its purpose-specific SHA-256 digest is persisted. Reissuing access rotates the credential without extending the deadline or creating another reservation. The raw value crosses a private, authorized response and the participant’s POST body. The browser passes it through transient navigation memory and clears it after use. The route and query string contain no credential. Access issuance bypasses durable editing receipts.

The participant page at `/registration/place-offer` can also receive a code typed into a masked field. Inspect, accept and decline use `POST /api/place-offers`. Possession of a current credential authorizes only this offer. The public response contains the team, category, fee, deadline and allocation. It omits contact information, database keys and the registration reference. The server checks the credential and offer state under the database lock and invalidates the digest on a terminal transition. A second acceptance cannot consume another place. The registration reference grants no offer access. The endpoints use private, no-store responses, small request bodies and the existing public rate limiter.

Individual and whole-registration cancellations use the shared confirmation dialog. A whole-registration cancellation visits its eligible teams in one transaction. Repeating cancellation leaves both counts and history stable. Once all entries are terminal and at least one was cancelled, the registration header is cancelled. Financial settlement is a separate future operation.

## Concurrency and expiration

SQLite takes its immediate write transaction. MySQL retains its existing Read Committed transaction and shared InnoDB `LigaCupWriteLock` row. Organizer authorization and scope checks run inside the write transaction. Commercial submissions, manual team creation, offer acceptance and FIFO promotion serialize through the same coordinator. Settings use the listing version to reject stale edits. FIFO promotion rechecks the durable state under the lock, so repeated reconciliation cannot create two reservations for a team.

The server supplies UTC time through `TimeProvider`. A reservation is live only while **expiry > now**. Public reads exclude expired reservations immediately and account for outstanding FIFO claims. Successful submission, policy updates, cancellation, offer handling, relevant roster changes and opening or refreshing the local organizer dashboard reconcile durable records. The next eligible team receives a fresh deadline from the time its offer is created. This works after an idle period or process restart. There is no timer, delivery worker or requirement for an application instance to stay awake.

## Database upgrade and recovery

| Provider | Accepted contact schema | LIGA5A schema | LIGA5B migration |
| --- | --- | --- | --- |
| SQLite | `20261213003340_IndependentTournamentContacts` | `20261213021043_PublicTeamRegistration` | `20261213030951_CategoryAllocation` |
| MySQL | `20261213003352_IndependentTournamentContacts` | `20261213021155_PublicTeamRegistration` | `20261213031016_CategoryAllocation` |

Both migrations add the allocation fields, optional sporting-team relation, policy settings, indexes and transition history. Existing entries inherit the allocation corresponding to the stored commercial status, with a history row dated at its recorded modification time. The existing fee snapshot, reference, contact records, tournament organization and publication decisions remain intact.

The saved staging readiness record identifies the accepted MySQL contact schema in the table. The candidate inventory exporter ran on populated local copies of that schema **before** migration and again after migration. The packaged inventory CLI also reproduced the complete tournament row and fingerprint on a seeded SQLite database at the contact, registration and allocation schema versions. The rehearsal also dumped and restored an independent schema before the upgrade and compared the full publication inventory. A separate populated LIGA5A test covered all four historical registration statuses. SQLite backup import upgrades an in-memory copy, preserves the original digest and verifies imported fields and relationships. The current-schema dump rehearsal compares a restored live reservation, allocation history, historic charge and contact record. All fixtures and databases used in this review were local.

A Down migration discards queue positions, entry-specific decisions, reservation deadlines, access digests, sporting links, policy settings and history. LIGA5A can interpret surviving team entries under its older registration-level counting rule. Restoring a pre-upgrade backup loses subsequent writes, including newly submitted teams and accepted offers. Operational recovery after new activity requires a verified backup, a matching application version and reconciliation of the later commercial activity. Interrupted MySQL DDL or a SQLite table rebuild can leave a partly applied schema.

## Validation and browser review

The deterministic API tests exercise mixed consent, fee snapshots, finite and unlimited capacity, queue limits, manual and linked sporting teams, last-place contention, cancellation retries, rotating and expired credentials, concurrent acceptance, FIFO handoff, restart at the exact expiration boundary, organization isolation and the hosted registration gate. The browser rehearsal also waits for a real one-minute deadline.

| Check | Local evidence |
| --- | --- |
| Release backend | 187 passed. The default configuration skipped 17 opt-in cases. |
| MySQL 8.4 | 89 passed with zero skips, including allocation races, inventory, migration and restoration cases and the opt-in load test. Every case skipped by the default backend configuration passed in this run. |
| Angular | 53 tests passed. Both development and production builds succeeded. |
| Edge | 16 LIGA5B captures and all 29 LIGA5A-R1 regression captures passed. Gallery links, JPEG integrity and viewport widths were verified. The LIGA4-R3 bilingual organizer and anonymous contact-visibility regression also passed. |
| Provider models | Both EF migration snapshots matched the final model. |
| Release protections | 11 candidate tests passed, including simulated deployment, recovery and preservation of existing media. Both workflow files passed actionlint. |
| Independent recovery | Both native dump comparison and network-isolated MySQL restore tests passed. |
| Dependency audit | The .NET restore audit passed and the production npm audit reported zero advisories. The full npm audit matched the existing reviewed development-tool baseline of 14 moderate and one high. |

The packaged candidate used win-x86 .NET and ASP.NET Core 10.0.16. Its manifest SHA-256 is `4c51c1886cdb22518170b00f9d49dcbe5ba810564df770f1d11c92301767564a`.

The gallery includes all four availability cards, single and mixed waiting-list journeys, per-team confirmations, organizer settings and queue order, capacity increases and reductions, a cancellation dialog, participant acceptance and an expired offer opened anonymously. It uses English at 1,440 CSS pixels and Danish at 390 CSS pixels. The separate LIGA5A-R1 regression run checks the original registration journey, including ambiguous retries and 320-pixel fee layout. [Open the 16-capture gallery](../../artifacts/liga5b/index.html)

To reproduce the review, build the Release API and the Angular development build with output path `../artifacts/liga5b-build` from the web project. Run `python scripts/review-liga5b.py` with Edge, Playwright, Pillow and FFmpeg available. Pass `--owner-review` for the interactive synthetic owner session. Closing that review tab ends the session and removes the temporary database.

## Remaining milestones

LIGA5C owns broader organizer management, transfers, explicit sporting-team conversion and management of those links. LIGA6 owns participant delivery, checkout, payment confirmation, failed or abandoned payments, callback deduplication and refund processing. A future payment record can reference the immutable entry ID and fee snapshot. Its provider event key must be unique, and confirming or releasing a checkout reservation must check its current state and deadline inside the same write transaction. Cancellation history remains available to drive a separate refund decision. Production launch remains subject to owner approval.
