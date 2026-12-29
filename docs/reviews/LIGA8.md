# LIGA8 · Public match day and QR codes

**Local implementation accepted by the owner · 29 December 2026 UTC**

The LIGA8-INT brief accepts this local experience and requests three refinements for staging. The measurements and deployment boundaries below describe the original local run. The accepted gallery remains permanent. Its QR is a withdrawn loopback example.

[Open the bilingual gallery](LIGA8-gallery/index.html) · [Download PNG](LIGA8-gallery/fjordlys.png) · [Download SVG](LIGA8-gallery/fjordlys.svg) · [Print A4](LIGA8-gallery/fjordlys.pdf) · [Owner steps in DA and EN](../staging-participants.md#liga8) · [LIGA9 handoff](../backlog.md#liga9-handoff--mobile-result-entry-for-referees-and-helpers)

The owner’s brother wanted parents and coaches to scan a code by the pitch, see the schedule and pitches, and follow live results. The [existing tournament page](../../ligacup-web/src/app/pages/tournament/tournament.ts) now does this in Danish and English. Start with [before kick-off](LIGA8-gallery/before.jpg), [two live games](LIGA8-gallery/live.jpg) and [the final results](LIGA8-gallery/results.jpg).

The examples are actual downloads and browser output from a fictional local event. They encode `http://127.0.0.1:42808/t/1`. The rehearsal withdrew that event and stopped the temporary server. **Use these files for visual and print review only.** A phone at a venue needs a code generated on a reachable, approved host.

| Scope | Record |
| --- | --- |
| Accepted base | `90df2714c26c4e41d98a79e4a3db979f0c99c73c` from [LIGA6E-INT](LIGA6E-INT.md) |
| Implementation | `63ec668d1eed6211cd11abfa50b241ac8b92a701` on `feature/ligacup-2.0` |
| Environment | Local Windows, Release .NET API, isolated SQLite, a separate MySQL 8.4 Compose test service and Edge 159.0.4402.78. All tournament data in the rehearsal was synthetic. |
| Boundaries | No push, staging integration, hosted testing or deployment. No DNS, IIS policy, scheduler, merchant or SMTP changes. Staging keeps its password, payment simulation and disabled business email, guest recovery and external payment providers. Production payments and mail stay disabled. |

## Baseline review before implementation

I inspected the public listing, tournament, card, standings and match components, private preview, category links, schedule and pitch allocation, knockout generation and seeding, publication queries, SignalR groups and Maps consent. I ran the accepted application locally before changing it. The [baseline captures](LIGA8-gallery/index.html#baseline) use the existing review fixtures, so their names differ from the final rehearsal.

| Area | Observed on the accepted base | LIGA8 treatment |
| --- | --- | --- |
| [Listing](LIGA8-gallery/baseline-review-spring.jpg) | Rich event information, age groups, offers, availability and registration. The listing took precedence when parents needed the next match. | Retain discovery and registration. Move sport to the top once available and keep the event information together below. |
| [Live event](LIGA8-gallery/baseline-review-live.jpg) | Current scores, clock and event detail, groups, scorers, Danish and English already worked. A help prompt obscured part of a phone screen. | Reuse the clock, localization, event feed and scorer rules. Give the next fixture, score and pitch priority and keep help out of the way. |
| [Archived schedule](LIGA8-gallery/baseline-review-archive.jpg) | Results-only pages, public slugs, fixture links and round views worked. Scheduled games could read as 0–0. No combined team, category, pitch, status and day search. | Preserve those routes. Distinguish scheduled, active and decided games and expose the existing assignments as filters. |
| Pitches and venue | The generator already allocated pitches. The listing had venue, parking, practical notes, contacts, rules and consent-based Maps. There was no pitch-by-pitch timetable. | Reuse the pinned venue and public fields. Add a dedicated [pitch view](LIGA8-gallery/pitches.jpg) and [practical information](LIGA8-gallery/info.jpg) usable without Maps. |
| Tables and knockout | Existing calculations, tiebreakers, group rows and round columns. Dense columns on phones, provisional qualifying positions and weak visual links between rounds. | Keep calculations intact. Disclose extra statistics on demand. Draw verified winner paths and show a round picker. |
| Sharing and live access | The slug was mutable. No built-in printable QR. Published and private groups were separate. Pushes could include internal notes, and reconnect attempts and the lifetime of page subscriptions needed attention. | Add a stable route, shared public redaction, page-scoped groups, freshness handling and authoritative catch-up. |

## What a spectator sees

- **Overview** shows date, venue, participating teams and upcoming games before play. During play, the current scores and next matches lead. Completed and archived events lead with standings, the final and bronze match when played, winners and recent results. The full schedule remains accessible. A kickoff in the past cannot turn a fixture live.
- **Find your team** searches public names and context. Numeric team identity distinguishes the two Fjordlys BK entries. Category, group and short name appear where supplied. The public sporting model has no independent club field for every team. The local browser stores one ID under `ligacup.team.{eventId}`. Clear removes it. No selection is sent for profiling. Blocking storage leaves in-page selection usable.
- **Schedule** sorts by kickoff with deterministic ordering for simultaneous games and undated games last. The local calendar day uses the same browser timezone as the displayed kickoff. The rehearsal used Europe/Copenhagen. Category and section travel in the URL, including the return from a match. Day, pitch and status are temporary. Round grouping retains idle-team information from the complete round. Unassigned games stay in the schedule. Missing times and future participants are left undecided.
- **Pitches** distinguishes the venue and pitch identifier. It shows a selected pitch’s configured name, surface and indoor or outdoor conditions when supplied. Separate venues with the same label stay separate. Current, next and later games on each pitch reflect the category. The selected team is highlighted in context. The schedule action applies the pitch filter alongside the selected team. No floor plan, walking distance, directions between pitches or device location is inferred.
- **Info** uses the existing public address, organizer contacts, rules, parking, directions links and practical notes. Maps remain subject to the existing consent controls. Missing sections disappear. English interface labels coexist with organizer-entered Danish content.
- **Standings** use the existing server order, points and tie rules. Phones show position, team, points, games and goal difference. All statistics reveals wins, draws, losses, goals and form in a bounded scroll area. See the [initial table](LIGA8-gallery/tables-empty.jpg) and [first completed result](LIGA8-gallery/standings.jpg). A provisional position carries no qualification mark.
- **Knockout stage** shows persisted ties, placeholders, scheduled times, pitches and penalty scores where supplied. [Desktop connections](LIGA8-gallery/bracket-desktop.jpg) require both explicit winner sources in the correct order. The bronze game has separate losing semifinal sources. The domain’s winner calculation drives the check mark. Each competition has its own [mobile round selector](LIGA8-gallery/bracket-mobile.jpg). Only the bracket and expanded statistics need local horizontal scrolling. League-only and knockout-only competitions hide irrelevant tabs. The existing engine determines byes, seeding and supported placements.

## Sharing and publication review

**One stable route.** The [link builder](../../ligacup-web/src/app/core/public-link.ts) accepts the current origin and a persisted positive tournament ID. It permits HTTPS on `staging.ligacupfodbold.dk` and `ligacupfodbold.dk`, plus loopback in a development build. It rejects user information, alternate origins, paths, query strings, fragments and invalid IDs. The QR, fallback, clipboard and native share use exactly `/t/{id}` on that origin. The public Angular route renders the existing page. It resolves the ID through `GET /api/tournaments/public/{id}` and checks the IDs returned by the listing and sporting snapshot. Rename the event or change its slug and the same printed code still works. Existing slug and match links remain supported while the slug exists. There is no registry of historical slug aliases.

**Visibility.** The resolver returns only ID, current slug and title for a published listing under an active organization. It uses the same visibility predicate as public detail and SignalR joins. Listing and tournament requests are private, no-store. A QR conveys no authority. The staging login template retains an exact numeric tournament path through the existing password challenge. No password, redirect host, preview grant, organizer path, team filter or token enters the QR. Staging return behavior was tested locally with the actual template script. Hosted authentication remains untested for this change.

| Case | Expected and tested boundary |
| --- | --- |
| Listing draft, unpublished or inactive organization | No public resolver or sporting access. A draft action explains publication. The authenticated preview remains separate. |
| Published listing | Sporting status is independent of publication. A published pre-play event can have a sporting status of Draft. Existing public fixtures belong to the published competition. The model has no independent fixture publication switch. |
| Linked categories | Only links to published competitions on active offers supply sporting data. The store fetches each linked ID once. Unpublished links yield no sports data. Publishing an event never publishes a private competition implicitly. Multiple offers for one sporting competition share one schedule. |
| Results only or archived | Visibility still depends on publication. Results-only keeps the sporting view without registration offers. A published archive stays readable. |
| Withdrawal | A committed visibility change invalidates connected screens. New requests and new joins fail. The broadcaster checks visibility again before sending any sports payload. Withdrawing the parent does not implicitly withdraw an independently published child. Offline screens can retain a last-seen snapshot until they reconnect. |

**Data minimization.** [PublicSport](../../LigaCup.API/Endpoints/PublicSport.cs) applies to both snapshots and updates, including nested knockout matches. It removes manager and roster details, internal notes, event notes and hidden sporting addresses. Public scorer and event names follow the existing player-tracking setting. The existing public listing controls its own published address and eligible organization contacts. Public views receive no participant contact records, waiting list, account data, private registrations, financial ledgers or organizer notifications. The admin roster regression now checks the authenticated endpoint. Existing offer prices and aggregate public availability remain part of the listing.

**Output.** The [shared dialog](../../ligacup-web/src/app/shared/tournament-share.ts) checks current publication before encoding. The organizer can open it in the existing overview, publication editor or planner publication step. The spectator action is **Del / Share**. The browser lazy-loads the locked MIT library `qrcode-generator@2.0.4`, uses error correction Q, a four-module white border and a black matrix, and renders 32 pixels per module for PNG. SVG uses the same matrix. Fullscreen fills the viewport inside a modal. Copy provides a manual fallback and native sharing appears on supported browsers. Print hides the underlying workspace, including link annotations. The downloadable poster is one A4 page with branding, name, instructions and one public URL. No external QR service or tracking script is involved.

## Live data, recovery and load

The [page store](../../ligacup-web/src/app/core/tournament.store.ts) and [live client](../../ligacup-web/src/app/core/live.service.ts) own a single transport per spectator page. The client joins distinct public competitions and reuses the connection across tab, team and category changes. It closes the transport on departure and ignores callbacks from replaced connections. A slow or unavailable hub has a bounded head start of 650 ms before HTTP snapshots proceed.

- Score, status, clock and event updates merge the match, authoritative tables, scorers and bracket successors into the existing detail. The [broadcaster](../../LigaCup.API/Hubs/LiveHub.cs) checks publication and slug under the existing write transaction. Private workspace messages request a fresh authorized read. Public changes without a single match update can send an ID-only refresh after commit, including withdrawal, seeding and schedule generation.
- Reconnect rejoins the groups and reads the listing and sporting snapshots again. Online, pageshow and visible-tab returns also request a refresh. Refreshes are serialized, and pushes arriving during a read queue another reconciliation. Hidden tabs avoid periodic polling. Visible healthy pages recheck after 45–60 seconds with jitter. Stale pages retry after seven seconds. The client retries the hub after the standard reconnect sequence ends.
- Network loss marks the screen pending and suppresses active clock claims. Short failures keep the last snapshot on screen. Access denial or a missing tournament clears the screen and stops the connection. A missed invalidation can take until the next successful snapshot to clear. The client has no offline database or historical event replay.
- Ordinary scores use push data without fetching the full page. The public graph skips the team-roster include. One detail response already includes schedule, standings and bracket, so switching tabs requires no further graph read. Each additional published competition still adds a detail read. The bracket representation repeats matches in the existing transport contract. Large multi-category events, full refresh traffic and fan-out from serialized score writes remain areas to measure before scaling.

### Local measurements

One final loopback run used a Release API, SQLite, a development browser bundle and warm fixture data. Initial navigation from the QR URL to the first match card took **975 ms** in a browser context that had already opened the site. This is a single local navigation sample. The optimized production build reported 485.44 kB initial JavaScript and CSS, estimated 136.94 kB transferred, and a lazy 48.02 kB tournament chunk, estimated 12.28 kB transferred.

Each endpoint received 36 GETs in a separate batch with up to 12 concurrent readers. The main competition had four three-team groups, 12 group fixtures and eight knockout fixtures including bronze. The second competition had a nine-team league with 36 fixtures. Two games were live. No HTTP request failed in the 144 measured reads.

| Endpoint and content | Median ms | p95 ms | Maximum ms | Body bytes |
| --- | ---: | ---: | ---: | ---: |
| Public ID resolution | 4.7 | 7.4 | 8.3 | 53 |
| Event listing with both categories | 21.2 | 43.3 | 45.6 | 2,490 |
| U11 schedule, tables, clock events and knockout | 60.6 | 128.0 | 139.5 | 33,989 |
| U13 schedule and standings | 39.9 | 65.8 | 76.0 | 38,858 |

The [loopback client](../../scripts/review-liga8-live.mjs) opened 12 additional SignalR connections concurrently with the browser rehearsal. Eleven subscribed to U11 and one to U13. Initial connection and join took 109–119 ms. After all clients disconnected together, restarting and rejoining took 35–36 ms. All 12 joined in both rounds. Each intended connection got exactly one update in each probe. The isolation control got zero, and no private note appeared. The API used 3.38 CPU seconds across this combined probe. Five resident-memory samples ranged from 255,467,520 to 269,647,872 bytes. The samples cannot establish peak memory or rule out leaks.

The [hosting plan](../deployment.md) uses shared IIS, a self-contained win-x86 API and MySQL. Local tests do not establish worker lifetime, connection limits, mobile latency, MySQL contention or spectator capacity there. No shared-host load was generated. A later owner-approved exercise would need representative event sizes, backgrounding, network variation and worker recycling before stating any supported attendance.

## End-to-end rehearsal

The [rehearsal driver](../../scripts/review-liga8.py) opened independent Edge contexts for an authenticated organizer, a Danish parent, an English coach and an anonymous spectator. A separate match-detail viewer followed the game. The two-day Fjordlys Cup used 21 teams, U11 and U13, three outdoor pitches and one indoor hall, grass, artificial grass and a sports floor, a staffed contact, rules, parking and practical notes.

| Step | Evidence from the running application |
| --- | --- |
| Publish and scan | A draft denied the public ID lookup. The organizer clicked **Offentliggør**, confirmed and opened [the QR dialog](LIGA8-gallery/qr.jpg). PNG, SVG, clipboard and [fullscreen display](LIGA8-gallery/fullscreen.jpg) succeeded. The decoded URL matched the page opened in the anonymous session. The English coach started at the existing slug with `?view=fixtures`. |
| Find team and pitch | Searching Fjordlys exposed both identities. The parent selected [Lindely FK in U11](LIGA8-gallery/team.jpg), saw two fixtures, reloaded and retained the selection. The coach found the [09.00 game on Pitch 1](LIGA8-gallery/schedule.jpg), opened the match and returned to the same category. Day two returned 36 games. The live filter returned two. The pitch shortcut isolated Pitch 1. |
| Enter the result | The organizer used the existing live console to start the first match and enter 1–0. The parent saw the goal automatically. A second fixture went live. Pausing and resuming in the console changed the clock on the parent and [detail screens](LIGA8-gallery/clock.jpg). The existing score increment does not create a fictional goal event. A subsequent real goal event showed in the timeline without its internal note. |
| Lose and recover the connection | At 2–0 the parent went offline. The [pending view](LIGA8-gallery/pending.jpg) retained the last score. The driver restarted the isolated API and recorded another goal. The other spectator reached 3–0 while the parent remained at 2–0. Reconnecting restored 3–0 and cleared the warning without a page reload. |
| Finish and advance | The organizer clicked **Slut**. The first table awarded three points. An unplayed fixture moved to 12.00 and Pitch 2 and back. The script finished the other games and seeded the bracket through existing authenticated operations. One quarter-final winner advanced on screen. The final and third-place match resolved and all eight knockout results highlighted winners. |
| Withdraw | The organizer clicked **Afpublicer** and confirmed. All open parent-event and match screens lost access. The old QR, listing and slug API returned 404. A fresh scan rendered the unavailable state. There were no uncaught browser errors or Google requests. |
| Separate edge case | A second results-only event with no date or venue produced a 32-team bracket including a third-place match, no standings tab and 32 cards. The same numeric link reopened the bracket after a slug edit. |

The browser exercised the existing publishing, QR, live result and withdrawal interfaces. Fixture setup, secondary matches, a missed goal, schedule edits and bulk completion used existing local API operations. The native share test intercepted the browser call and checked the exact public title and URL. It sent nothing.

### Display and accessibility checks

The rehearsal checked **320, 360, 390, 768, 1366 and 1920 CSS pixels** across the primary spectator sections, match detail, expanded nine-team table, large bracket, organizer dialog and fullscreen view. It checked document width, clipped cards and controls, label presence and a 24 px minimum target dimension for tested visible controls. Primary controls use the existing larger touch sizing. Long team names wrapped and the page stayed within its viewport. Keyboard movement from one active match to the next showed a visible focus outline. The tab buttons expose pressed state. Score and status changes use polite live regions. The driver checked an updated announcement in the DOM. No ticking clock is inside the score announcement.

Calculated color contrast included 16.37 to 1 for main text on white, 6.10 to 1 for secondary text on paper, 7.42 to 1 for live text on white, 6.25 to 1 for pending on paper and 11.27 to 1 for forest on lime. QR software decoding succeeded on the downloaded PNG, the rendered SVG and the rasterized one-page PDF. Separate isolated encodes decoded correctly for the staging and production hosts at the longest supported ID. The gallery check opened all 19 image files, checked 26 links and checked width at all six sizes.

## Validation record

These runs overlap. Counts are per suite. The final run of each suite had zero failures.

| Run | Passed | Skipped | Notes |
| --- | ---: | ---: | --- |
| Release solution build | 1 | 0 | Zero warnings and errors |
| Portable .NET tests | 333 | 11 | Five migration and four provider-specific checks ran in the separate database selections. The optional concurrent sign-in benchmark and real Stripe sandbox were skipped. Legacy import was excluded by filter. |
| Serialized MySQL database integration | 209 | 0 | Isolated local MySQL 8.4, including public boundaries and existing organizer, sporting, account, registration, payment, notification and contact coverage |
| Migration selection | 5 | 0 | Independent databases, populated upgrades, historical data preservation and restore |
| Angular tests | 94 | 0 | Includes [seven LIGA8 tests](../../ligacup-web/tests/match-day.test.ts) covering links, gate paths, fixture order, statuses, pitch identity, grouping, progression and push reconciliation |
| Angular development and production builds | 2 | 0 | Final builds after the return-selection fix |
| Historical Edge regression drivers | 13 | 0 | LIGA5 accounts, verification, discovery, 5A, 5B, 5C, 5C-R1, 6A, 6B1, 6B2, 6B3, 6C and 6E. Reused loopback drivers and the first LIGA8 development build with isolated evidence paths. Simulated payments, provider HTTP fixtures, receipts, local mail processing and contact inbox included. |
| Final LIGA8 Edge rehearsal | 1 | 0 | Final build, four roles, match detail, six widths, both languages, synthetic data and bounded load |
| Recovery with native database | 14 | 0 | Includes dump, independent restore and canonical redump verification |
| Release discovery with a local candidate | 46 | 1 | All five packaged-candidate checks passed. The native restore skipped in this process and passed in the separate recovery run. Local file simulations only. |

The [standings tests](../../LigaCup.Domain.Tests/StandingsCalculatorTests.cs) and [bye tests](../../LigaCup.Domain.Tests/ByeSelectionTests.cs) continue to cover equal positions, head-to-head rules, uneven groups and rotation. [Public API tests](../../LigaCup.Domain.Tests/SpectatorTests.cs) cover current publication, inactive organizations, archive, renamed slugs, missing ID, penalty winners, missing pitch and private-field exclusion. The full npm audit still reports the previously reviewed ten moderate and one high development findings. The repository baseline check passed. The production npm and transitive NuGet audits reported zero known vulnerabilities.

**Issues found during implementation.** Early runs found a public roster assertion using an endpoint that now removes rosters, a small consent link, hidden organizer annotations in the PDF, and a restored category showing the wrong selected option. The roster assertion now uses the authorized endpoint. Control sizing, print isolation and select restoration were corrected. The driver also needed to exclude closed disclosures from visibility checks and to test keyboard focus between actual match links. Final reruns passed. The staging login return-path review found a scan could land at home after a fresh password prompt. The strict return-path check now includes the tournament route.

### Database and local release

No schema change was needed. SQLite and the 17 accepted MySQL migrations remain intact. No score calculation, group ranking, knockout rule, registration or payment behavior changed. The local planner compared the accepted tree to the implementation commit with zero pending migrations and selected **full** because the shared API, browser and staging gate template changed. This is a local compatibility result only. It does not authorize a release.

The candidate used runtime packs 10.0.16 and the standard release builder with its browser input pointed at the isolated LIGA8 production output for this run. This preserved the pre-existing developer dist tree. The tracked release builder was unchanged. Candidate manifest SHA-256 was `de3d36021489d18d4ed55e37764dbe145f53881adc2e55643086402a5d16c376`. The build contract matched the planner and the candidate history matched the 17-entry reviewed manifest.

### Repeating the local review

Use the repository .NET 10 SDK, installed npm dependencies, Edge, Python Playwright, OpenCV, psutil and the Poppler command-line utilities. The rehearsal runs on loopback ports 42808 and 52808, starts a temporary local API and regenerates the canonical examples. Preserve owner-reviewed evidence before any later rerun. The historical baseline option belongs to the accepted base with matching browser and API builds.

```powershell
dotnet build LigaCup.slnx -c Release --no-restore
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'LegacyImport!=true'
Push-Location ligacup-web
npm test
npm run build -- --configuration development --source-map=false --output-path ../artifacts/transient/LIGA8/check-web
npm run build -- --configuration production --output-path ../artifacts/transient/LIGA8/production
Pop-Location
$env:LIGACUP_REVIEW_WEB_DIST=(Resolve-Path artifacts/transient/LIGA8/check-web/browser).Path
python -B scripts/review-liga8.py
```

With a fresh isolated Compose integration target and its local test variables set, use the serialized filters `Category=DatabaseIntegration&Provider!=SQLite&LegacyImport!=true` and `Category=Migration&LegacyImport!=true`. Each uses `-- xUnit.ParallelizeTestCollections=false`. Run `python -B -m unittest discover -s scripts/release -p test_recovery.py -v` with native recovery enabled on that disposable target. Run `python -B -m unittest discover -s scripts/release -v` with `TEST_CANDIDATE` pointing to the local candidate and the existing age tools on PATH.

## Decisions for owner review and remaining limits

I chose the numeric tournament link, the current host allowlist, explicit publication per linked competition, one local team preference per event, a browser-local day boundary, compact tables and per-competition round selection. The QR dialog uses a viewport-sized display and fixed A4 design. No external service, schema, new tracking system or new result-entry flow was introduced. I chose the stated retry intervals and bounded concurrency for local review. The [next milestone](../backlog.md#liga9-handoff--mobile-result-entry-for-referees-and-helpers) can reuse authenticated sporting commands, clocks, assignments, authorization and published push behavior.

The checks establish browser behavior and software readability. Physical camera scans, paper quality, glare, real screen locks, native share sheets, speech output, other browser engines and hosted load remain unqualified. The owner guide lists those checks separately. A device without a connection cannot be told of a withdrawal until it regains access. Historical slug aliases, unconfigured locations, unpublished categories and unsupported placement rounds are outside the data available to spectators.

## STORAGE-R1 closeout and retention review

The LigaCup project owner retains acceptance authority. The development maintainer owns the temporary local validation outputs. The [retention record](../storage/records/LIGA8.json) gives purpose, dependencies, hold, trigger and earliest review for each of 39 scopes. The [file inventory](../storage/records/LIGA8.inventory.jsonl) is the retained output of `python -B scripts/storage_retention.py --closeout LIGA8` on 29 December 2026 UTC. It covers all 1,484 milestone files. No declared scope was empty, no links were skipped and **zero bytes are eligible**.

| Repository artifact measurement | Logical bytes |
| --- | ---: |
| Initial read-only scan, 44,901 files | 15,241,020,308 |
| Closing scan, 46,385 files | 15,572,788,707 |
| Increase, all under the recorded LIGA8 scope | 331,768,399 |
| Legacy, unchanged | 14,360,189,910 |
| Transient, including LIGA8 | 1,212,598,797 |
| Existing review budget | 8,000,000,000 |
| Excess over budget | 7,572,788,707 |
| Initial free space | 89,822,793,728 |
| Closing free space | 87,590,150,144 |

Growth was 2.18%, below both the 1 GB and 10% growth triggers. The existing budget breach still triggers reporting. Free space stayed in the 75–100 GB retention-review band. Drive free space covers concurrent activity and stores outside the repository inventory. The difference in drive space cannot be attributed solely to LIGA8.

- The unpacked packager output accounts for 191,533,120 bytes and the single verified archive set for 83,577,717 bytes. Keep them together with the manifest through review. No hosted release or recovery point depends on this local exercise.
- Regression drivers, traces and automated intermediate captures account for 43,328,722 bytes. They are separate from the [single canonical gallery](LIGA8-gallery/index.html), which occupies 1,452,934 bytes outside the artifact tree. The regression build stayed available while the final development build changed. The optimized build was separate to preserve the existing dist directory. Installed dependencies, browser and SDK were reused.
- Loopback SQLite and the dedicated Compose service isolated synthetic writes, restarts and native recovery from existing environments. After validation the new MySQL runner had no test schemas or other clients. It was stopped and retained. Existing containers, active sessions, licensed assets, recovery material and historical evidence were left in place.
- The [accepted record](../storage/records/LIGA8.json) keeps every hold. The original development build was superseded by the final check build. Intermediate regression captures are superseded by canonical evidence. Earliest build review is 5 January 2027 and intermediate screenshot review is 12 January 2027. Preserve the final builds and release chain with their manifests and traces. Dated traces and tools retain their own windows, including 28 January for the print investigation. Expiry only starts review. Revalidate exact paths, dependencies and active users and obtain explicit owner approval before any destructive cleanup. No cleanup or transfer was scheduled.
