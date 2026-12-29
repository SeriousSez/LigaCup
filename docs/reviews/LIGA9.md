# LIGA9 · Mobile result entry for referees and helpers

**29 December 2026 · Local implementation accepted.** [Open the 28 captures](LIGA9-gallery/index.html) · [Danish and English test guide](../staging-participants.md#liga9) · [Roadmap and integration handoff](../backlog.md) · [Synthetic match journal](LIGA9-gallery/audit.json)

**Owner decision · 29 December 2026 UTC.** The LIGA9-INT request accepts LIGA9 and the R1 mobile changes. This decision covers local review only. The [updated retention record](../storage/records/LIGA9.json) sets earliest review on 5 January 2027 for builds and 12 January for intermediate images. The earlier development builds, isolated validation output and intermediate regression images are superseded. The local package and its matching production inputs remain linked to the manifest. Preserve the canonical gallery, source and all holds. No removal was authorized. The original measurements below describe the local milestone.

Phase 1 is on staging. Phase 2 is feature-complete locally, pending staging integration. Commercial launch has separate requirements.

| Reference | Identity |
| --- | --- |
| Accepted integration and starting point | `f87efa2309f960b3d51541933e4099d1f593eda7` |
| Installed frontend reported by owner | `d9b69324f46ed2f270de67046cb3bb3f4118287f-52425219624-1` |
| Installed API reported by owner | `f87efa2309f960b3d51541933e4099d1f593eda7-52438925930-1` |
| Owner-reported staging MySQL | 17 applied, zero pending for the installed version |
| Local application and tests | `dc1e1095e9b7801e4da5c4266be075365581f9ea` |

No hosted connection was needed. No push, staging mutation, production change, real transaction, real outbound email or infrastructure provisioning occurred. Local scripts use loopback, disposable SQLite or the dedicated MySQL 8.4 test container, simulated checkout and captured mail. The candidate is an offline validation artifact.

## Audit before changes

Reviewed the accepted [LIGA8 design and rehearsal](LIGA8.md), local LIGA8-INT record, [participant instructions](../staging-participants.md), [deployment policy](../deployment.md), [backlog](../backlog.md) and the implementation paths below. The [390 px](LIGA9-gallery/baseline-390.jpg) and [1366 px](LIGA9-gallery/baseline-1366.jpg) live console captures use the accepted build before LIGA9 edits. The console remains available.

| Existing capability | Reuse and gap |
| --- | --- |
| [Organization policy](../../LigaCup.API/AuthorizationPolicies.cs) and [staff](../../LigaCup.API/Endpoints/OrganizationEndpoints.cs) | Active membership, organization selection, editor and member management checks exist. Staff credentials and adding members by username convey organization roles. No role described a match-only grant. |
| [Accounts](../../LigaCup.API/Endpoints/AccountEndpoints.cs), verification, invitation-style email proofs and notifications | Reuse session validation, email normalization, collision and password checks, credential hashing, profile fields, rate limiting, proof protection and durable delivery. Public registration still requires a first team. A specific invitation can create a personal account with no team. |
| [Tournament administration](../../ligacup-web/src/app/pages/admin/workspace-shell.ts) and [live console](../../ligacup-web/src/app/pages/admin/live-console.ts) | Retain setup, team and pitch planning, detailed scoring, player events, periods, added time, penalties and corrections. Rich administration responses are too broad for a pitch official. |
| [Match service](../../LigaCup.ApplicationService/Services/MatchService.cs), fixtures, pitches and [clock](../../LigaCup.Domain/Timing/MatchClock.cs) | Reuse match IDs, current pitch label or number, schedule, status transitions, elapsed time, events, deletion, score commands, standings, tiebreakers, seeding, winners and losers. Organizer seeding stays explicit. Protect dependent results against conflicting edits. |
| [Editing middleware](../../LigaCup.API/Endpoints/EditingCommands.cs) and [revisions](../../LigaCup.Domain/Entities/EditRevision.cs) | Reuse serialized writes, existing account-scoped receipts and replacement-form revisions. Add a required expected live revision for every mobile operation and a current-revision header from the existing console. |
| [SignalR](../../LigaCup.API/Hubs/LiveHub.cs) and [public projection](../../LigaCup.API/Endpoints/PublicSport.cs) | Retain publication checks, private workspace invalidations, public match DTOs, spectator reconciliation, QR routing and withdrawal. Introduce a payload-free personal refresh for assigned accounts. |
| Sporting history | Match events describe play. Retry receipts identify commands, but did not provide an editor-facing before/after journal with the acting assignment. New entries start at migration time. Financial and delivery records remain independent. |

## Access and onboarding

**One permission model.** Dommer and stævnehjælper have identical match operations. [MatchDuty](../../LigaCup.Domain/Entities/MatchDuty.cs) represents one invitation and its subsequent assignment per normalized email and tournament. One accepted account can have a grant in each of multiple tournaments. A grant covers the whole sporting tournament ID or the union of selected pitches and fixtures. Related competitions on the same listing need their own grants. Active owners, administrators and tournament managers retain edit rights and can use the simplified view without a grant. Viewers retain their existing read rights. Platform status alone supplies no new organization editing right. Existing participant, platform and organization privileges remain separate.

**Assignment lifecycle.** In [Dommere og hjælpere / Referees and helpers](../../ligacup-web/src/app/pages/admin/helpers.html), editors inspect accepted and pending coverage, edit selections, resend pending or expired invitations, revoke, filter uncovered fixtures, open a match or review the last 30 sporting changes. Revocation is confirmed. Version checks prevent stale edits. A pending edit rotates the proof. A revoked assignment must be invited again. The local scope picker offers current fixture pitch identifiers and an existing selection. Create the schedule first for pitch or match selection. The limit is 500 explicit targets per assignment.

**Fixture changes.** A pitch grant follows the authoritative fixture's label, with a separate numeric fallback for legacy fixtures. A move from pitch 1 to 2 removes access via 1 and adds access via 2. A direct match grant follows the match ID across moves. Replacing a schedule removes deleted fixture targets via foreign keys. A newly generated fixture needs a new direct assignment. Recheck grants when pitch identifiers change. Unscheduled games remain visible through whole or explicit coverage. Draft and in-progress competitions support internal play. Completed or archived tournaments close the mobile workspace. Publication and withdrawal control public access independently. The current domain has no cancelled tournament status.

**Proof and delivery.** [MatchDuties](../../LigaCup.API/Endpoints/MatchDuties.cs) creates a 32-byte random proof with a separate digest, a 48-hour lifetime and an encrypted notification payload. A unique digest and a serialized acceptance transaction guard use. The worker rechecks scope, state and expiry. Resend, revocation and acceptance invalidate the previous proof. A fragment is removed before routing and retained in memory for the acceptance screen. Reopen the email after a reload. No bearer invitation is in the HTTP path or gallery. The two rendered [Danish](LIGA9-gallery/mail-da.jpg) and [English](LIGA9-gallery/mail-en.jpg) samples use the real HTML with the link disabled and embedded crest resolved.

Existing users need the invitation, a valid signed-in session and the matching verified, unambiguous account. A fresh address needs the proof, name and a valid confirmed password. It receives no membership, team or administrative role. Successful acceptance opens the match list. Helper-only login defaults there. A participant keeps the account destination and an administrator keeps administration. Eligible accounts can switch from the menu. Validated return URLs retain precedence. A proof route is never a general login return destination.

**Delivery limit.** New and resent helper invitations and proof consumption are deliberately limited to local development and synthetic mail. The email worker also refuses external helper delivery. Hosted invitation continuation through the existing access gate, sender policy, identity checks and delivery testing belong to LIGA9-INT. No current hosted gate, SMTP configuration or visitor acknowledgement policy was relaxed.

## Mobile operation

[Mine kampe / My matches](../../ligacup-web/src/app/pages/day/day.html) is an authenticated standalone route at `/match-day/matches`. The current tournament, pitch filter, list filter and match are URL state. Per-account local storage remembers the last position and at most one unresolved operation for recovery. Restored data never supplies permission or match state.

- Active fixtures come first, followed by scheduled matches by kickoff and finished games by latest finish. Filters expose active and completed matches. Single choices need no selector. Teams, date, kickoff, category, pitch, stage, status, score and match number identify the fixture. The category falls back to the sporting tournament name if a single offering cannot be identified. No automatic kickoff or finish occurs. Missing teams disable start. Postponed and abandoned games have no play controls.
- Each goal button records one team goal at the server-calculated minute. A rapid repeat within 450 ms is suppressed and an outstanding write blocks controls. Penalty goals, missed penalties, own goals against the committing team and configured cards use the existing event method. Helpers see and can remove team events without player or note data. Removing an event uses the original reversal. Correcting aggregate scores uses the score command without inventing events. Negative scores are rejected. The helper flow requests no children's data.
- The clock comes from persisted start, banked elapsed time, period and server time. The display interpolates from the last sample with monotonic elapsed time. It stops interpolation on stale data, marks disconnection and requests a fresh snapshot after visibility changes. Pause follows the tournament setting. Interval and resume use the configured periods. Exceeding the period duration shows a reminder. Added-time administration stays in the full console. No extra-time, automatic finish or competition rule was added.
- Finish shows the teams, match identity, score and progression consequences. Cancel returns to play. Group draws stand. A tied knockout requires nonnegative, unequal shootout totals. The score and status transition share the write transaction. The engine advances winners and bronze participants. Group qualification still uses the organizer's seeding command. Finished matches show a read-only result, match number for reporting an error and a next-game shortcut where possible.
- Final corrections use the existing organizer console. The additional conservative lock rejects a group correction once knockout participants have been assigned, even when their first knockout game is still scheduled. A knockout correction cannot remove the winner or change a winner with a dependent winner or loser slot. Seeding and advancement check that downstream games are unplayed. Violations return a localized conflict and roll back before publication. No automatic rollback or reseeding is attempted.

## Transactions, recovery and visibility

The [match-day API](../../LigaCup.API/Endpoints/MatchDay.cs) authorizes the current session, active competition and assignment inside the existing command transaction, before receipt lookup. An editor is resolved by the selected tournament's actual organization. Direct IDs, client membership headers and cached selections cannot expand access. Mobile writes require a nonempty UUID, a matching live revision and a permitted action for the current state. The live revision includes the match update timestamp, including score-neutral event changes. The existing console sends a quoted `If-Match` on immediate operations. Older organizer clients can still omit that optional header. The existing aggregate form retains its required revision.

Receipts are bound to actor, organization, request path, method and body. A replay returns the prior outcome with no second write, journal entry or progression. A mismatched request conflicts. Revocation denies even a matching receipt. A write committed before revocation remains committed. The UI shows saving, saved, failed, unconfirmed or changed state. A conflict refreshes the match and closes a stale draft. An interrupted write preserves the same identifier, payload and expected revision across reload when local storage is available. The user explicitly retries. An offline phone has no score queue. If access disappears during recovery, ask the organizer to verify the last operation.

The [client](../../ligacup-web/src/app/pages/day/day.ts) rereads on authorized personal SignalR invalidation, reconnect, visibility, pageshow, online and a 15-second foreground check. Fetch and command timeouts are 10 and 12 seconds. A late read cannot replace a newer snapshot. A lost assignment clears the selection or returns to the available tournament list. An offline client cannot learn of revocation until reconnection. Server enforcement applies on the next request.

[Post-commit publication](../../LigaCup.API/Endpoints/PendingNotifications.cs) retains the existing spectator and organizer channels. Personal `matchDayChanged` has no payload and uses SignalR user IDs. Fixture changes and progression can invalidate other assignments. Every read rechecks current authorization. Helpers never join an organizer workspace through a duty. Public updates still require current publication and use the accepted public projection. The new journal, names of helpers, assignment versions, operation keys and proofs stay outside public push.

[SportingLog](../../LigaCup.API/Endpoints/SportingLog.cs) records actor, assignment ID and version for helper actions, organization, tournament, fixture, operation, UTC time, command and before/after score, period, clock and event summaries. Organizer calls without a key receive an audit ID. Only tournament editors can read recent activity. Historical IDs survive schedule changes. The journal captures match commands including completion, not a reconstruction of past games or a new ledger of every derived table. The linked synthetic journal contains fictional numeric actors, synthetic command IDs, assignment references, timestamps and sporting state.

## Security review

| Boundary | Check and result |
| --- | --- |
| Assignment administration | `/api/admin/helpers/{id}` requires current organization edit authority. The organization query filter and explicit tournament keys reject other organizations, unrelated fixtures and duplicate targets. A viewer who owns a different organization did not acquire edit rights. |
| Invitation | Only a valid proof can inspect the offer. Inspection returns organization, competition, targets, expiry and whether sign-in is required. No recipient address or account credentials are returned. Acceptance returns the username for login. Expired, revoked, reused and replaced links, wrong account and external address cases were exercised. |
| Read model | `/api/match-day` returns eligible choices and participant presence. The competition DTO contains sporting settings, assigned fixture IDs, teams, times, pitch, status, goals, shootout, clock, revision and team event summaries. The query checks the grant version and scopes fixtures before hydrating teams and events. A final exact coverage check precedes projection. No roster, notes, children, account, contact, private audit or financial fields appear. Responses are private and non-cacheable. |
| Commands | Only `/api/match-day/{id}/matches/{matchId}` accepts a helper command. The response is limited to match ID and revision. Tests include ID substitution, other pitches and tournaments, tampered command reuse, missing keys, negative scores, disabled cards, stale revisions, replay after loss of authority, final-result editing and organizer-only seeding. |
| Other privileges | Helper requests to private administration, membership, notification, payment configuration, registrations, commercial settings, the rich live API, other assignments and seeding were rejected. A separate editor role is still honored for its own organization. |
| Live | The [hub probe](../../scripts/review-liga9-live.mjs) rejected a helper workspace subscription and an unpublished tournament, and accepted public access to the published slug. Public visibility still comes from publication. The app supplies no helper subscription method accepting arbitrary assignment IDs. |
| Audit and privacy | Journal rows and assignment details are only available through the scoped editor read. There are no helper audit edit or deletion endpoints. The gallery journal is a purpose-made export from the disposable fixture, never a public API response. |

## Storage model and release assessment

[SQLite 20261229093604](../../LigaCup.Infrastructure/Migrations/20261229093604_MatchDuties.cs) and [MySQL 20261229093616](../../LigaCup.Infrastructure/Migrations/MySql/20261229093616_MatchDuties.cs) each add Duties, DutyPitch, DutyFixture and SportingEntries. Separate snapshots were updated. The 17 installed MySQL migrations are unchanged. Existing roles, matches, commercial rows and historical audit remain untouched. No automatic assignments or historical journal rows are created.

The two tournament-bound composite foreign keys on fixture targets prevent a grant from referring to a match in another competition. Pitch keys are unique per grant. Database uniqueness covers tournament/email, accepted user/tournament and digest. A grant references its tournament and user. The historical journal keeps independent actor and fixture identifiers. The new tables were empty after upgrade.

Both EF models passed `has-pending-model-changes`. Fresh creation and a populated previous-version upgrade ran on both providers. The [fixture tests](../../LigaCup.Domain.Tests/MatchDayTests.cs) checked preserved matches, listings, membership and absence of historical grants, uniqueness and cross-tournament foreign keys. A separate local MySQL run used EF to apply the first 17 migrations and then the eighteenth. All 44 previous table inventories matched. The release guard verified 11 new primary, unique or secondary indexes and five foreign keys with delete rules. Existing checks found 54 indexes, 18 restrictive foreign keys and seven enforced checks in the protected business schema.

The [release preflight](../../scripts/release/registration_rehearsal.py) expects exactly the accepted enquiry baseline plus the pending duty migration. It preserves the enquiry reference and all previous table inventories. The protected workflow pin was advanced in source only. The local planner compared the two supplied installed commits with the application commit and selected **full** with one pending migration. This result must be recomputed at integration. It confers no release authority.

- Build contract `58721acb8ff3941a9d45508168b8c2c4abefab5e52df9086c13dc2f6651c89af`.
- One local full candidate, release suffix `-9001-1`, self-contained win-x86 .NET and ASP.NET 10.0.16, 18-entry reviewed history. Manifest SHA-256 `42862c937f0057c3c03bf51f05be224c57a4df7b1b13aa3c3459b8866abdbe6c`.
- The local build supplied the isolated Angular production input, installed package cache and single MSBuild worker to the existing builder. The builder, release validation and host checks remain intact. Advisory checks ran separately. No hosted approval variable, credential, policy or runtime setting was changed.

## Seven-session rehearsal

[Driver](../../scripts/review-liga9.py) · Edge 159.0.4402.78 · disposable SQLite · June 12–13 fictional event · 21 teams · 56 fixtures across two competitions · four pitches including a hall. U11 had four three-team groups, eight knockout fixtures including bronze and 20 games overall. The U13 league had nine teams and 36 fixtures. Fixtures included simultaneous starts, long names and undecided entrants. The driver created the schedule through authenticated owner API calls, published the main event through the UI and opened separate browser contexts for the owner, tournament manager, two pitch helpers, one match helper, anonymous parent and anonymous coach.

1. The owner invited Maja for pitch 1, Jonas for pitch 2 and Liv for one specific match. All accepted through local captured emails and created accounts without teams. Each list matched its authorized fixture IDs exactly. Jonas's direct attempt to start Maja's game returned 403.
2. Maja started match 1. A rapid double click produced a single 1–0 goal. The anonymous parent, Liv and the existing owner console updated without refresh. The parent saw the pause and resume. An organizer increment landed before a second phone request. The phone showed the conflict and 1–1. Maja corrected the aggregate to 1–0.
3. The phone went offline and blocked scoring. The API was restarted against the same SQLite file. The view reconnected and survived reload. A goal reached the server while its response was dropped. Retrying after reload returned the same 2–0 outcome. A second request was interrupted before reaching the server. Retrying that command advanced to 3–0 exactly once.
4. Maja confirmed 3–0. The anonymous coach saw three points. A new helper correction was forbidden. The organizer's console sent a revision-checked correction to 4–0 before seeding and the helper saw it. The manager reviewed coverage and activity. Moving Maja's grant to pitch 2 cleared the current match. Revocation then cleared the list and the old session received 403. Separate tests moved fixtures while retaining explicit match access.
5. The organizer expanded Liv's scope. Two simultaneous commands competed for one revision in each of four rounds on a second match. Start, a goal, a helper-versus-organizer goal and finalization each produced one 200 and one 409. Final score 1–1. No duplicated operation was accepted.
6. The manager tested a long U13 name with 123–102 and browser back. The owner completed the remaining U11 groups and seeded four quarterfinals. A helper advanced a tied quarterfinal on penalties 3–2 and the coach saw the next round update. All U11 results including bronze were completed. An attempted winner change after progression returned 409. The journal held 52 distinct actor/command pairs including 13 assignment-backed operations in the gallery run. Which actor wins a concurrent pair can vary.

### Local observations

Times in milliseconds from the final gallery run. Command times include browser interaction and arrival of the HTTP response. Spectator detection is an upper bound including Playwright's observation. These are small loopback samples under concurrent development activity. They do not establish hosted throughput.

| Measurement | Observed |
| --- | --- |
| Invite acceptance through first list | 851, 340, 248 |
| Reload through visible list / open cached match | 329 / 40 |
| Authorized assignment retrieval, 10 requests | 10–13, median 12, zero errors |
| Start / pause / resume | 258 / 105 / 260 |
| Goal / aggregate correction / completion | 122 / 59 / 64 |
| Tap through visible spectator score | ≤162 |
| Explicit retry after commit / before commit | 56 / 56 |
| Online event through reconciled status following restart | 2,354 after API availability |
| Paired write elapsed times, concurrency 2 | 169, 171, 168, 172. Four successes, four expected conflicts, no unexpected errors |
| API resident set near end | 274,423,808 bytes |

The separate LIGA8 regression used 12 SignalR joins and rejoins, plus 36 reads each for public ID, listing, U11 and U13. All 144 reads succeeded. Respective observed p95 values were 6.3, 58.4, 68.1 and 106.2 ms. The API resident samples were 262,193,152–282,021,888 bytes and CPU time was 4.00 seconds during the read sample. Public team, schedule, pitch, detail, clock, standings, bracket, placement, rename, QR/PDF and withdrawal checks passed. There were no page errors or map requests.

A separate verification pass inspected an actual public SignalR frame for helper addresses, names, duty, actor, command and proof fields. It checked the direct helper-only login destination, no administration link, acceptance of U13 on an existing account, tournament selection surviving reload and rejection of the consumed invitation. No extra screenshots were retained.

### Visual and accessibility review

The organizer editor and coverage workspace, both language lists, upcoming and active controls and long-name, three-digit score case were checked at 320, 360, 390, 768, 1366 and 1920 CSS px. The driver checked document overflow, button clipping, labels, minimum visible control size of 24 px except checkboxes with larger labels, and a visible keyboard outline. Goal controls are about 75 px high. The main actions and checkbox labels use at least 44 px. Score changes have a polite atomic region with team names, actions have accessible labels, problems use alerts, sync and saving use status text, and the ticking timer has live announcements off.

Calculated contrast ratios were 13.75 for forest on white, 11.27 for forest on lime, 6.10 for muted text on paper, 7.16 for saved text, 7.01 for the connected badge, 8.07 for the connectivity warning, 8.54 for finish text and 5.95 for focus on paper. All 28 gallery images decoded. The index fit the six widths. Checks covered the link set, absence of bearer/proof markers and uniqueness of the synthetic journal. No screen-reader, formal accessibility, real phone or outdoor certification is claimed.

## Automated validation

The suites overlap. Each row describes its own run. Legacy import is filtered out as in CI. The portable skips include five migration cases, four MySQL-only checks, the optional benchmark and the live Stripe sandbox test. The first ten were exercised separately. No real Stripe session was requested.

| Selection | Passed | Failed | Skipped | Scope |
| --- | ---: | ---: | ---: | --- |
| Release solution | 1 | 0 | 0 | No build warnings or errors. Final test-only revisions also compiled in an isolated output while the original testhost was using its DLLs |
| Portable .NET | 340 | 0 | 11 | Domain and API including standings, progression, registration, account, commercial and notification regression |
| MySQL integration, first full run | 212 | 1 | 0 | Historical enquiry assertion expected one pending migration from the mail schema |
| MySQL 8.4.13 integration, final serialized run | 216 | 0 | 0 | Full CI integration filter on the corrected build in 23 min 10 s |
| MySQL, final focused checks | 7 | 0 | 0 | Corrected enquiry upgrade, helper lifecycle, multiple memberships, scopes, activity, scoring and correction policy |
| MySQL migration selection | 5 | 0 | 0 | Independent schemas, populated historical upgrades and restore cases |
| Local benchmark | 1 | 0 | 0 | Seven workers, 80 requests on an isolated local MySQL instance |
| Angular | 100 | 0 | 0 | Includes routing and preserved administration behavior |
| Angular builds | 2 | 0 | 0 | Development and optimized production |
| Historical Edge drivers | 13 | 0 | 0 | Final outcomes including the corrected account rerun. Accounts, verification, discovery, LIGA5A, 5B, 5C, 5C-R1, 6A, 6B1, 6B2, 6B3, 6C and 6E |
| LIGA8 Edge | 1 | 0 | 0 | Final build with isolated output, existing sporting and QR behavior |
| LIGA9 Edge | 1 | 0 | 0 | Final seven-session gallery run with live console correction |
| Recovery | 17 | 0 | 0 | Native dump, restore and canonical redump included |
| Release discovery | 51 | 0 | 0 | Includes the 17 recovery tests and five candidate checks. Both target file trees were simulated locally |

The [bounded MySQL benchmark](../../LigaCup.Domain.Tests/MigrationLoadTests.cs) ran after the focused checks. Three concurrent organizer score writers, three readers and one login worker completed 80 requests in 5.32 seconds with zero failures. Each of three matches gained exactly 12 goals. There were 54 InnoDB lock waits totaling 5,276 ms. Score writes (36) measured p50 346.5 ms, p95 1,461.1 ms and max 1,470.6 ms. Public reads (36) measured 76.8, 119.4 and 121.1 ms. Logins (8) measured 131.2, 993.7 and 993.7 ms. This separate organizer benchmark shows a write-latency cost worth watching during hosted qualification. It cannot predict phone-to-host latency or capacity.

Dependency checks found no npm production or NuGet transitive findings with the configured sources. The full npm audit returned 10 moderate and one high development findings. The repository's reviewed baseline check passed. Dependency versions were unchanged.

**Failures and recovery during development**

- The sandbox denied normal data-protection access during early .NET runs. Local test execution outside that constraint and an isolated build for locked output resolved the environment issues. Earlier test counts are superseded by the recorded final runs.
- The enquiry migration test now verifies both migrations pending from the mail baseline. The new external-mail rejection test initially chose a reserved synthetic domain. The test now uses an address outside the reserved set. A stricter HTTP client exposed an unquoted revision and the console now emits a quoted entity tag. A pre-seeded fixture correctly refused an organizer correction, so the test verifies the conflict and unchanged score. The browser also verifies an allowed pre-seeding correction.
- Stale Angular navigation expectations and a historical account keyboard test initially failed. The account link remains first in the administration account menu. The historical drivers used isolated output paths and a common development build. The affected driver passed against the revised build. The original LIGA9 rehearsal completed its assertions but Windows held a SQLite handle during teardown. The driver now closes the export connection before teardown. Subsequent runs exited normally.
- An optional direct execution of a concatenated historical EF SQL script stopped at an old statement boundary. No historical migration was edited. Applying the actual EF migrations on a new local schema passed the release guard and inventory checks. Use the supported EF migration path.
- A supplementary attempt to split the integration suite across independent processes stalled on the provider's server-wide `__EFMigrationsLock`. I stopped only the stalled LIGA9 testhosts and their waiting benchmark, verified no remaining user lock and returned to serial execution. Those aborted fragments are excluded from pass counts. The complete serial rerun passed all 216 tests. Do not run overlapping migration selections against the same MySQL server.

## Reproduction

Use the repository SDK, installed npm dependencies, local Edge, Python Playwright, psutil and the existing synthetic browser dependencies. Run from the repository root. The local browser driver binds 127.0.0.1 ports 42909 and 52909. It generates ephemeral test credentials internally. The interactive launcher pauses after preparing the independent windows. The headless setup check reached this prompt and exited cleanly. The launcher and the additional browser-only assertions were added in the review commit. They are outside the packaged application inputs.

```powershell
dotnet build LigaCup.slnx -c Release --no-restore -m:1
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'LegacyImport!=true'
npm.cmd --prefix ligacup-web test
npm.cmd --prefix ligacup-web run build -- --configuration development --source-map=false --output-path ../artifacts/transient/LIGA9/final-web
npm.cmd --prefix ligacup-web run build -- --configuration production --output-path ../artifacts/transient/LIGA9/production
$env:PYTHONPATH="$PWD\artifacts\liga6b1-browser-deps;$PWD\artifacts\liga5-r2b\python"
python -B scripts/review-liga9.py --verify
python -B scripts/review-liga9.py --owner-review
```

Use `--verify` to avoid changing the gallery. Without flags the driver regenerates canonical evidence. The baseline option is for the accepted pre-change API and web build only. Use both design contexts under LigaCup.Infrastructure for model checks. With isolated loopback Compose test variables set as in CI, run `Category=DatabaseIntegration&Provider!=SQLite&LegacyImport!=true` then `Category=Migration&LegacyImport!=true` with `-- xUnit.ParallelizeTestCollections=false`. The optional local benchmark uses `LIGACUP_BENCHMARK=1` and `Category=Benchmark`. For recovery and release discovery use `python -B -m unittest discover -s scripts/release -v` with test database recovery enabled, age on PATH and TEST_CANDIDATE set to the absolute local candidate directory. Keep all fixture work isolated from existing databases.

## Decisions for owner review and remaining qualifications

I chose a common grant per sporting competition, pitch keys that follow the current schedule, explicit match IDs, editor-managed access, 48-hour invitations, local synthetic-only proof handling and an editor activity window of 30. I chose an authenticated route with filters, one unresolved action at a time, a 450 ms repeat guard, a 15-second fallback read and conservative downstream locks. The owner accepted these local decisions. Local storage can be disabled or cleared, in which case recovery across reload is unavailable. Use the organizer journal to check an ambiguous outcome on another device. Multiple tabs are independent clients and always require current server authorization and revision checks.

The [LIGA9-INT handoff and launch gates](../backlog.md) cover future staging evaluation, secure hosted invitation qualification, owner and brother testing, physical phones, actual screen locking, network changes, outdoor readability, QR paper scans, sharing, hosted capacity and full event-day operations. Media, testimonials, merchant and business approvals, privacy, accounting, payments, email, scheduling and production activation remain separate. No stage of this local review authorizes deployment.

## STORAGE-R1 closeout and retention review

The project owner has not yet accepted LIGA9. The LigaCup development maintainer holds the local builds, test evidence and isolated environments for the application revision above. The [pending record](../storage/records/LIGA9.json) identifies purposes, dependencies, holds and review triggers. The read-only `python -B scripts/storage_retention.py --closeout LIGA9` [file inventory](../storage/records/LIGA9.inventory.jsonl) covers every one of 2,125 milestone files across 94 scopes. No empty scopes or skipped links. Of the milestone bytes, 440,961,350 are held and 2,694,766 protected. **Zero bytes are eligible for cleanup.**

| Repository artifact tree | Bytes |
| --- | ---: |
| Initial, 49,920 files | 16,609,480,665 |
| Closing, 52,045 files | 17,053,136,781 |
| Growth, entirely in the LIGA9 scope | 443,656,116 |
| Legacy, unchanged | 14,360,189,910 |
| Transient, including LIGA9 | 2,692,946,871 |
| Existing review budget | 8,000,000,000 |
| Excess over budget | 9,053,136,781 |
| Free on the development drive at start | 94,352,617,472 |
| Free at closeout | 91,951,058,944 |

Growth was 2.67%, below both growth thresholds. The existing budget breach requires reporting. Free space remained in the 75–100 GB retention-review band. Drive usage outside the scan can change independently.

- The unpacked release build uses 191,942,193 bytes and its single candidate uses 83,672,400. Retain the manifest and migration dependencies together. An isolated .NET output uses 110,261,230 bytes because older test processes held DLLs open. Two browser development revisions allowed historical regression and final review to proceed without changing the same files in use. The optimized build kept the existing dist untouched. The SDK, dependencies, browser and age tools were reused.
- Historical driver outputs use 43,419,604 bytes. Prior accepted galleries were not copied. The single [LIGA9 gallery](LIGA9-gallery/index.html), including the synthetic journal, uses 1,788,578 bytes outside the artifact tree. The verification pass wrote no second screenshot set.
- The LIGA9-only tmpfs MySQL runner was stopped and retained after checking for clients, locks and leftover fixture data. The manual schema probes contained migration history and defaults only. No existing environment, container, volume or historical recovery file was removed. The first SQLite teardown failure left five temporary files totaling 778,442 bytes outside the artifact tree. They remain on hold with a private reference in the record. Do not share that temporary directory.
- Successful traces and validated test environments have a review date of 5 January 2027. Resolved failure traces and the separate failed teardown hold have a review date of 28 January 2027. The original inventory predates acceptance. After acceptance, identify any superseded intermediate builds and captures, allow at least seven and fourteen days respectively, then revalidate exact paths, use, links and dependencies. Keep accepted evidence and recovery material protected. Every removal needs explicit owner approval. No cleanup was scheduled or moved to another drive.
