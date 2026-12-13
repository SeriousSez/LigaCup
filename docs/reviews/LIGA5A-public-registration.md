# LIGA5A public team registration

Coaches can enter a published tournament from its category cards, review the organizer’s fees and submit up to 20 teams together. The public journey runs in Development and Testing. In Staging and Production the API omits both registration POST routes and returns the disabled capability on public listings.

The isolated branch is `codex/liga5a-registration`. Its base is the verified remote development head `7b70c6fc4174c43c08e8682e27b13e0eb0c17fc5`. The packaged implementation commit is `7741f2fbc619740ebe73e152d68f1e233d515706`.

The current refinement and its desktop and mobile evidence are recorded in [the LIGA5A-R1 review](LIGA5A-R1-registration-usability.md).

## Participant and organizer journeys

Choose **Tilmeld hold** or **Register team** on an open category. Each team has a name, category and optional adult contact. All teams share the club, country and main contact. The country picker defaults to Denmark and stores an ISO code. Participants can add an optional note to the organizer. The form keeps entries in component memory when moving between steps. Reloading or leaving the page clears the draft and receipt. The privacy notice explains the organizer’s use of the adult contact details. Registration requires neither an account nor player information.

The review shows the event, dates, venue, teams, contacts, deadlines, applicable rules, fees and totals. Amounts in different currencies have separate totals. A changed fee requires another submit action. If places run out, the page refreshes the available categories and preserves the entries for correction. The participant receives a reference, status, itemized fees, public organizer contacts and the next step. Paid entries explicitly direct the participant to the organizer to arrange payment.

The tournament overview links to **Holdtilmeldinger** or **Team registrations**. This read-only view shows each submission and its adult contacts. Sporting teams, fixtures and publication remain under the existing organizer workflows.

## Storage, history and capacity

| Record | Data and relationships |
| --- | --- |
| `Registrations` | Internal primary key, organization and tournament foreign keys, unique customer reference, unique hashed operation key, request fingerprint, club information, main adult contact, notes, status, creation and modification times, and an event snapshot. The snapshot includes the title, dates, venue, public organizer addresses and participation information shown at submission. |
| `RegisteredTeams` | One row per entered team, linked to the registration and participation offering. Each row snapshots the category name, integer fee in minor units and currency. Optional adult details override the main contact for that team. |
| Existing sporting tables | Registration writes only the two new tables. The separate registration ID and entry IDs provide attachment points for future payments, refunds and controlled competition-team links. |

A submitted registration starts in `Submitted`. Both `Submitted` and `Accepted` consume one place per team in its linked category. `Cancelled` and `Declined` release those places. LIGA5A exposes submission only. The other states reserve lifecycle semantics for future organizer actions.

Category-level fee, capacity and dates use the existing inheritance rules. A null effective capacity is unlimited. Zero capacity is unavailable. Positive capacity is full when the complete requested quantity exceeds the remaining places. Opening time is inclusive and closing time exclusive. The listing must be published under an active organization. Results-only listings, inactive categories and manually closed categories cannot accept submissions.

An organizer can rename, reprice or remove a category. Removal clears the optional live offering link and preserves the historic category and charge. A tournament with a registration history rejects deletion with a conflict. The organizer can withdraw its public listing.

## Public API and consistency

| Method and path | Contract |
| --- | --- |
| `GET /api/listings` and `GET /api/listings/{slug}` | Publish the registration capability and effective category availability. Occupancy is aggregated separately from the sporting-team count. |
| `POST /api/listings/{slug}/registration/review` | Accepts an ordered array of offering IDs, one per team. Returns event details, ordered quote lines, totals by currency and a review token. It collects no adult information and reserves no places. |
| `POST /api/listings/{slug}/registration` | Requires a UUID in `Idempotency-Key`. Accepts `club`, an ISO 3166-1 alpha-2 `country`, optional `clubIdentifier`, `contact`, optional `notes`, ordered `teams` and `reviewToken`. A contact contains `name`, `email` and `phone`. Each team has `name`, `offeringId` and optional `contact`. Returns a receipt with reference, status, submission time, event, teams and totals. |
| `GET /api/admin/registrations/{slug}` | Uses the existing organizer authentication and organization-selection policy. Active owners, administrators and tournament managers can read entries for the selected organization. |

The server builds the quote from current event and offering records. Its token fingerprints the event details and ordered, priced lines. On submit the server reacquires those records under the existing write transaction and recomputes all charges and eligibility. Fees supplied as extra client properties have no effect. If a valid selection has changed, HTTP 409 with `reviewChanged` includes the revised quote. A capacity or window conflict returns its availability reason. Hidden or withdrawn tournaments return 404. Invalid inputs return 400 and throttled requests return 429.

Every submit enters `BeginWriteAsync` before reading the operation or counting occupied places. SQLite obtains its writer reservation. MySQL acquires the shared InnoDB `LigaCupWriteLock` row under Read Committed, the same lock used by organizer changes. Teams are grouped by category for the capacity check and persisted in one transaction. Any failure rolls back the entire batch.

The unique operation hash and request fingerprint are stored with the registration. An identical retry recovers the saved receipt even after the category fills or the tournament is withdrawn. Reusing the key with a different payload yields 409. The browser keeps its operation key through retries and disables edits after an ambiguous response. Automatic cross-session recovery is deferred. Save the reference displayed on confirmation.

## Privacy and abuse controls

Public listing, directory and results DTOs have no registration or contact navigation. The submit receipt includes only team names, charges and public event data. There is no public receipt lookup by reference or database ID. The private list scopes both tournament and registration queries to the authorized organization. Public registration responses and private organizer reads use `private, no-store`. Registration sends no SignalR notification, email or analytics event and adds no request-body logging. Browser drafts and idempotency keys stay in memory.

The API validates string lengths, email, telephone and team count, caps registration request bodies at 64 KiB, and limits the two anonymous POST endpoints to 40 requests per remote IP per minute per API process. The review uses the existing map-consent behavior on the tournament page.

## Migrations and recovery

| Provider | Previous schema | LIGA5A migration |
| --- | --- | --- |
| SQLite | `20261213003340_IndependentTournamentContacts` | `20261213021043_PublicTeamRegistration` |
| MySQL | `20261213003352_IndependentTournamentContacts` | `20261213021155_PublicTeamRegistration` |

Both migrations add the registration and entry tables, their indexes and foreign keys. The recovery rehearsal caught the MySQL provider inheriting the restored database’s default collation. The migration now explicitly applies `utf8mb4_0900_bin` to the two empty registration tables. The candidate inventory projects the existing tournament fields without querying the pending tables. The SQLite backup importer recognizes the previous contact schema, upgrades a copy in memory, checks organization and offering relationships, and includes the new rows in import and verification.

The MySQL rehearsal takes a populated synthetic backup at the exact accepted migration, restores it into a second schema, runs the candidate inventory before upgrade, applies the new migration and verifies the recovered data. A separate native dump checks the current schema with registration and fee data. The release recovery suite also restores a logical dump in a network-isolated MySQL container and compares canonical dumps.

Both Down migrations drop the two new tables. After entries exist, downgrading discards registrations, private contact records and retry history. Restoring a pre-upgrade backup likewise loses subsequent writes. A later cutover needs a verified backup, matching application files and an explicit decision about preserving registrations received since that backup. MySQL DDL can commit individual operations. Verify migration history and recover from the backup after an interrupted migration.

## Browser evidence

The gallery contains 21 captures from Edge against the actual Angular application and a disposable SQLite API. The English desktop journey entered two teams in separate categories with a team-specific contact. The Danish mobile journey entered one team. The review was also checked at English mobile and Danish desktop widths. The browser went back through both earlier steps, verified the draft fields and returned to review. A deliberately lost acknowledgment after commit recovered the original receipt through the retry action. The gallery also covers validation, closed and unavailable categories, a reviewed price change, a competing registration for the last place and the private organizer list. All fixture identities and contact details are synthetic. [Open the gallery](../../artifacts/liga5a/index.html)

The local owner session uses the same harness with `--owner-review`. It opens Edge on a freshly seeded event, signed in as a synthetic owner. Closing the review tab ends the session and removes its temporary database. To regenerate the gallery, build the Release API and the development frontend into `artifacts/liga5a-build`, then run `python scripts/review-liga5a.py` with Playwright, Edge and FFmpeg available.

## Validation

| Check | Local result |
| --- | --- |
| Release backend | 178 passed. The default run conditionally skipped 16 cases, including the opt-in performance benchmark. |
| Real MySQL 8.4 | 70 integration tests passed with no skips. Concurrent requests for one place produced one accepted submission and one conflict. Identical concurrent retries produced one entry. |
| Migrations and recovery | All 11 migration tests passed, including the accepted-schema inventory, independent restore and populated registration backup checks across the integration and migration suites. Both release recovery checks passed. |
| Angular | 52 frontend tests passed. Development and production builds passed. |
| Browser | 21 Edge captures at 390, 1280 and 1440 CSS pixels. Both language layouts fit their viewport. The organizer list was opened from the tournament overview. The existing LIGA4-R3 contact review also passed for both languages, including default and explicit addresses and anonymous access. |
| Release protections | All 11 candidate tests passed, including digest checks, synthetic deployment and recovery. Both workflow files passed actionlint. |
| Dependency audit | The .NET audit and production npm audit reported zero vulnerable packages. The full npm audit matched the existing reviewed development-tool baseline of 14 moderate and one high finding. |

The packaged candidate used win-x86 .NET and ASP.NET Core 10.0.16. Its manifest SHA-256 is `ee8ef033b29f9b0f3cd0cb4a37d2235306957ae3d137067e6ae34d25c12979e2`. Packaging, deployment simulations, migrations and restore rehearsals ran locally with synthetic data. The owner checkpoint adds the review evidence to the packaged application source.

## Remaining milestones

- **LIGA5B** adds advanced capacity management, waiting lists and organizer policies for releasing or reallocating places.
- **LIGA5C** adds authorized lifecycle transitions, category transfers and controlled links or conversion to sporting competition teams.
- **LIGA6** adds payment collection, payment and refund records, reconciliation and transactional email. Public production registration remains gated pending commercial launch approval.
