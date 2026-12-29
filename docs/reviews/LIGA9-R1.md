# LIGA9-R1 · Mobile match control

**29 December 2026 · Local refinements accepted.** [Open the 26 screenshots](LIGA9-R1-gallery/index.html) · [Compare with LIGA9](LIGA9-R1-gallery/index.html#compare) · [Try the seven windows](../staging-participants.md#liga9) · [Handoff](../backlog.md)

**Owner decision · 29 December 2026 UTC.** The LIGA9-INT request accepts LIGA9 and the R1 mobile changes. This decision covers local review only. The [updated retention record](../storage/records/LIGA9-R1.json) sets earliest review on 5 January 2027 for builds and 12 January for intermediate images. Intermediate QR and rendering checks are superseded. The reusable review build and matching release package remain dependencies. The interrupted MySQL fixture retains its separate hold through at least 28 January 2027. Preserve the canonical gallery, source and all holds. No removal was authorized. The original measurements below describe the local milestone.

The local baseline is `dc1e109` plus `fc3b898`. The refined application, automated tests and rehearsal are in `cb16f565b6991f400f59601dcc027b82d285543d`. Phase 1 remains on staging. Phase 2 is feature-complete locally, pending staging integration.

The changes are confined to the Angular helper controls, the invitation header, tests and review material. The [LIGA9 architecture and evidence](LIGA9.md) remain available. No backend, sporting handler, request format, access policy, storage schema, timing rule, audit mechanism, public view or organizer console changed. The rehearsal used loopback, disposable SQLite and MySQL, captured synthetic mail and local payment simulation. No push, deployment, hosted connection, real payment, external delivery, scheduler, DNS, access-gate or IIS change occurred.

## What to check on the pitch

| Compare | LIGA9 | LIGA9-R1 |
| --- | --- | --- |
| [Running match](LIGA9-R1-gallery/active.jpg) | [The status sits above the clock](LIGA9-gallery/active.jpg). The save label has a separate row under the score. | The fixture and badge share the first row. The clock grows from 40.8 to 48.8 CSS px at the default font size, about 20%. The score stays larger at 60–88 px. |
| [Goal](LIGA9-R1-gallery/score.jpg) | [The updated score and saved text](LIGA9-gallery/score.jpg) give little indication of which side changed. | A short lime highlight marks the scoring side after acceptance. The numbers, names and goal buttons share the same column centers. |
| [Offline](LIGA9-R1-gallery/offline.jpg) | [The old screen](LIGA9-gallery/offline.jpg) can show saved while disconnected. Correction looks like a link and finish keeps a red outline. | The latest known score stays visible. All sporting actions share the same disabled treatment. [Event inspection](LIGA9-R1-gallery/events.jpg) still opens. |
| [Completion](LIGA9-R1-gallery/confirm.jpg) | [Team and pitch information](LIGA9-gallery/confirm.jpg) can scroll away from the decision. | The confirmation repeats match number, pitch, names and score beside the consequences and both actions. A short repeat guard prevents the opening tap from also confirming. |
| [Header](LIGA9-R1-gallery/list-da.jpg) | The helper header used a smaller crest and plain text. | The [public header](LIGA9-gallery/spectator.jpg) supplies the 44 px crest, two-tone italic wordmark and localized football line. The selector stays right-aligned. The 60 px header compresses to about 51 px on short screens. |

The compact card keeps scoring above correction, pause or resume, the period control when available, finish and events. A finished helper view is read-only and links to the [next assigned match](LIGA9-R1-gallery/finished.jpg) when available. The list and the detail share text and badge treatments for scheduled, live, stopped, interval and full time. The connection label is separate. There is no fixed bottom bar, public menu, extra administration navigation, sound or vibration.

## Saving and recovery

[Component](../../ligacup-web/src/app/pages/day/day.ts) · [Template](../../ligacup-web/src/app/pages/day/day.html) · [Styles](../../ligacup-web/src/app/pages/day/day.scss)

| Danish | English | Meaning |
| --- | --- | --- |
| Opdateret | Up to date | Connected and reconciled. |
| Gemmer… | Saving… | A sporting command is being submitted or checked. The displayed score comes from the last authorized read. |
| Gemt | Saved | A successful receipt matches the refreshed match revision. Returns to the normal label after 2.2 seconds. |
| Afventer forbindelse | Waiting for connection | Offline or the live connection has dropped. Existing information is identified as last known. |
| Forbinder igen | Reconnecting | Restoring the connection or catching up. Controls wait for a fresh read and a connected transport. |
| Ikke bekræftet | Unconfirmed | The result of the command is uncertain. This takes precedence even offline. Check the match and retry only the same action once available. |
| Kunne ikke gemme | Could not save | Rejected or conflicting operation. Read the reason and check the authoritative score before acting. |

- A tap submits immediately. The existing 450 ms event guard and one outstanding operation prevent rapid duplicates. A successful response and a personal SignalR notification can start competing reads. Only the newest successful read may confirm the matching revision. A changed revision, lost connection, failed read or navigation clears transient success.
- A fresh goal or scored penalty marks the credited team. An own goal marks the other team. A missed penalty, aggregate change, external update, reopened match or explicit retry never gets a goal highlight. The client never increments the score itself.
- [Unconfirmed](LIGA9-R1-gallery/unconfirmed.jpg) can coexist with a 2–0 score if a write succeeded but the reply was lost. The screen blocks further sporting commands and offers the original action with its original identifier, payload and expected revision. There is no offline queue or automatic retry. If access disappears, ask the organizer to verify the last action. Recovery across reload still depends on browser storage.
- The [Danish](LIGA9-R1-gallery/paused.jpg) and [English](LIGA9-R1-gallery/paused-en.jpg) screens use **Tid stoppet / Paused**. The language switch also translates visible errors. Danish remains the default. Organizer-entered names remain unchanged.

## Responsive and accessibility observations

The [seven-session driver](../../scripts/review-liga9.py) used Edge 159.0.4402.78 with separate local contexts. These are CSS viewport measurements. The table gives the bottom edge of both 75 px high goal targets from the top of the viewport, rounded up. Both languages returned the same measurements.

| Viewport | Ordinary fixture | Long name and 123–102 |
| --- | ---: | ---: |
| [320 × 568](LIGA9-R1-gallery/narrow.jpg) | 443 | [500](LIGA9-R1-gallery/long.jpg) |
| [360 × 640](LIGA9-R1-gallery/short.jpg) | 450 | 510 |
| 375 × 667 | 455 | 517 |
| [390 × 844](LIGA9-R1-gallery/active-en.jpg) | 502 | 567 |
| [768 × 1024](LIGA9-R1-gallery/tablet.jpg) | 535 | 622 |
| [1366 × 768](LIGA9-R1-gallery/desktop.jpg) | 535 | 622 |
| [1920 × 1080](LIGA9-R1-gallery/wide.jpg) | 535 | 622 |

The ordinary goal buttons fit without scrolling across the matrix. At 320 × 568 the finish action and events require scrolling. Long names wrap in full, including a split within the longest compound word. The score and timer stayed on one line. There was no document overflow or button clipping in the checks. A separate read-only response override exercised an eight-digit minute value and the interval button in both languages. It produced no gallery images or sporting writes. The period reminder uses the same line as the period information. The clock calculation and manual end of play remain unchanged.

- The browser checked team-specific accessible names, 44 px minimum targets in the match panel, native disabled states, Tab order, visible focus, Enter for correction, Space for event inspection, disabled pointer activation and focus entering the review panel. Offline checks covered start, goals, correction, pause, resume, interval, finish, event selection, adding and removing events, score fields, retry and confirmation. Cancel and available read-only controls stayed usable.
- The score uses a polite atomic live region with both names. A single status region conveys synchronization and alerts describe problems or recovery. A mutation observer verified that a clock tick left the score and status text alone. The timer has live announcements off. The reduced-motion run verified a static goal highlight without active animation. A recorded goal left both the target size and position unchanged.
- Calculated text contrast was 6.52∶1 scheduled, 7.87∶1 live, 8.07∶1 paused, 7.88∶1 full time, 6.59∶1 connected, 7.04∶1 waiting, 6.23∶1 failed, 5.56∶1 disabled, 11.27∶1 scoring and 12.01∶1 highlighted score. The focus ring on paper was 5.95∶1.
- These checks cover browser semantics and the accessibility tree. No spoken screen-reader test, physical device, outdoor visibility assessment or formal accessibility certification is claimed.

## Browser rehearsal

The fictional Fjordlys Cup used 21 teams, 56 matches, two competitions and four pitches. The owner, tournament manager, two pitch helpers, one match helper, anonymous parent and coach each had a separate session.

1. Three invitation acceptances created helper accounts without teams. Each list matched its assignments. Cross-pitch writes, private organizer access, protected SignalR groups and unpublished tournament joins were rejected. Existing-account acceptance, helper-only login, tournament selection after reload and proof replay were checked separately in the same run.
2. Start, a rapid double tap, pause and resume produced one home goal and the correct clock state. Liv, the organizer console and the anonymous parent received the update. A public frame contained none of the checked private fields. A simulated HTTP 422 left the away score at zero. A real competing organizer write made the score 1–1 and the helper saw a conflict. Correction to 1–0 generated no goal emphasis.
3. Offline editing was blocked. After the API restart, reconnect took 2,368 ms from the online event. One reply was dropped after commit. Reload and retry returned the existing 2–0. Another request was interrupted before reaching the API. Explicit retry advanced to 3–0 once. Neither retry repeated a highlight.
4. A double tap on finish left the game live. Cancel remained available offline. Explicit confirmation gave the coach three points. The next assigned fixture opened and browser back restored the result. A helper correction was forbidden. An allowed organizer correction to 4–0 appeared on the phone. Changing the pitch assignment removed the selection and revocation cleared the list and returned 403 on a direct read.
5. On another game each of four concurrent pairs returned one 200 and one 409, including helper versus organizer. The group draw finished 1–1. An equal shootout was blocked. The helper confirmed a tied quarter-final with a 3–2 shootout. The next round updated for the coach. All U11 games, including bronze, finished. A subsequent winner change returned 409. The disposable journal contained 52 distinct actor and command pairs, 13 assignment-backed in this run.
6. In the final capture run the first goal HTTP response arrived in 149 ms and the spectator check completed within 262 ms of the start of the interaction. The two retries took 51 and 55 ms. These are individual loopback observations under local test load. They do not measure hosted capacity.

The separate [LIGA8 driver](../../scripts/review-liga8.py) verified joins and rejoins for 12 clients, 144 public reads, digital PNG, SVG and PDF QR decoding, team and pitch views, reconnect, standings, group play, placement, knockout, league, slug change and withdrawal. No page errors or map requests were observed. It used the R1 development build before the final helper-only recovery wording and scroll adjustment. The final seven-session run independently exercised the spectator and organizer paths again.

## Automated validation

The rows overlap. The portable suite was rerun on a freshly rebuilt solution after confirming the prior LIGA9 validation assembly. The table counts only the final portable selection once. The historical importer stayed excluded as in CI.

| Selection | Passed | Failed | Skipped |
| --- | ---: | ---: | ---: |
| Full Angular suite including [12 new deterministic tests](../../ligacup-web/tests/helper-controls.test.ts) | 112 | 0 | 0 |
| Angular development and production builds | 2 | 0 | 0 |
| Release solution build, zero warnings | 1 | 0 | 0 |
| Portable .NET including SQLite integration | 340 | 0 | 11 |
| Full MySQL 8.4.13 integration filter | 216 | 0 | 0 |
| MySQL migration selection | 5 | 0 | 0 |
| SQLite and MySQL design models checked for pending changes | 2 | 0 | 0 |
| Local benchmark | 1 | 0 | 0 |
| Recovery including native dump and restore | 17 | 0 | 0 |
| Release discovery, includes the recovery tests and five candidate tests | 51 | 0 | 0 |
| Seven-session Edge rehearsal | 1 | 0 | 0 |
| LIGA8 spectator Edge rehearsal | 1 | 0 | 0 |
| Headless owner launcher through the review prompt | 1 | 0 | 0 |

The 11 portable skips were five migration cases, four MySQL-only checks, the optional benchmark and the external Stripe sandbox session. The database selections and benchmark ran separately. No live Stripe session was requested. The same loopback runner handled the database suites sequentially with xUnit collection parallelism disabled. The recovery test uses its own temporary network-isolated restore target. The seven-worker local benchmark completed 80 requests in 4.97 seconds with no failures. Organizer score writes measured 1,081.5 ms at p95. Realistic hosted capacity and write latency still need qualification.

### Failures and corrections

- The initial portable attempt in the sandbox passed 317, failed 23 and skipped 11. Local data protection was blocked in 22 cases. The standard test assembly also predated the accepted downstream-lock expectation. With data protection available, it passed 339, failed that one 409 expectation and skipped 11. The matching LIGA9 validation binary passed 340 with 11 skips. The newly rebuilt Release solution then returned the same green result. No test assertion or sporting validation was weakened.
- The first MySQL job used that older standard test assembly. It was cancelled before a result. Its processes exited before the serial rerun using the final LIGA9 validation assembly. The backend and backend tests at this revision are unchanged from LIGA9.
- An early browser rehearsal saw a successful resume without the temporary save status. The client now reconciles the receipt on the newest valid read, including when a SignalR refresh supersedes the first read. A deterministic test forces this order. Subsequent full rehearsals passed.
- The first local package attempt stopped during .NET restore. A single MSBuild worker with the installed package cache and the isolated R1 production input completed the build. Only one candidate was produced. The release builder and its checks remain unchanged.

### Local release assessment

The [planner](../../scripts/release/planner.py) classifies both helper TypeScript components as direct API clients. Their source changes affect its compatibility fingerprint even though the wire format is unchanged. For the [last owner-reported staging identities](LIGA9.md) and one pending helper migration it returned **full**. Recalculate from the actual installation at integration.

| Local evidence | Value |
| --- | --- |
| Candidate suffix | `-9002-2` |
| Build contract | `9ce1be1ed30df0b87bbc759eff301749f334b8076f8fdc0f6d641f4847acf879` |
| Verified manifest SHA-256 | `75de2a8e26f33d25c424e15cfed74397cd6ab1c0242dcc62c5e69a1d73f322c2` |
| Self-contained runtime | win-x86 .NET and ASP.NET 10.0.16 |
| Reviewed local history | 18 migrations ending in MatchDuties. Both design models agree with their snapshots. |

Staging remains at the owner-reported 17 applied migrations. This work made no hosted enquiry or schema change. Both target file trees in the release tests were local simulations.

## Reproduction

Run from the repository root with the installed SDK, Angular dependencies, local Edge, Python Playwright and psutil. Keep ports 42909 and 52909 available on loopback. The normal verification command leaves the canonical gallery unchanged. The interactive launcher prepares a fresh disposable event and pauses for owner review. Use the same development output for both.

```powershell
dotnet build LigaCup.slnx -c Release --no-restore -m:1
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'LegacyImport!=true'
npm.cmd --prefix ligacup-web test
npm.cmd --prefix ligacup-web run build -- --configuration development --source-map=false --output-path ../artifacts/transient/LIGA9-R1/web
npm.cmd --prefix ligacup-web run build -- --configuration production --output-path ../artifacts/transient/LIGA9-R1/production
$env:PYTHONPATH="$PWD\artifacts\liga6b1-browser-deps;$PWD\artifacts\liga5-r2b\python"
python -B scripts/review-liga9.py --verify
python -B scripts/review-liga9.py --owner-review
```

The explicit `--capture-r1` option is for regenerating the R1 evidence. Use `--verify` for routine reruns. The [CI selections](../../.github/workflows/ci.yml) and [local provider instructions](LIGA9.md#reproduction) describe serial integration and migration filters, recovery, benchmark and release discovery. Point TEST_CANDIDATE at the absolute R1 local candidate path for candidate checks. The checked gallery contains 26 R1 images and links to two original LIGA9 images. All 28 unique image sources decoded and links resolved. The gallery fit all seven viewport sizes.

## Decisions at local review

I chose a 2.2-second save indication, a static team highlight with an optional short fade, no goal emphasis on retries, a 450 ms finish-confirmation guard, a 3.05 rem clock and a compact version of the public wordmark. Sporting controls wait for both a connected transport and a current read. I kept read-only event inspection available and left infrequent actions below scoring. The owner accepted these local choices.

The next milestone remains **LIGA9-INT · Hosted Helper Experience and Final Phase 2 Acceptance**. The owner authorized protected integration on 29 December 2026. The [roadmap](../backlog.md) retains the protected migration rehearsal, invitation qualification through the hosted gate, assignment isolation, spectator propagation and owner and brother review. Existing password protection and account SMTP remain unchanged. Business SMTP, external payments and production mail stay disabled. Physical phones, screen locks, outdoor testing, actual mobile networks, printed QR scanning, native sharing, hosted capacity, operational monitoring and recovery, payment provider acceptance, business email delivery, commercial and legal approvals and launch authorization remain open.

## STORAGE-R1 closeout

The [ownership record](../storage/records/LIGA9-R1.json) covers the application revision above. The LigaCup development maintainer retains the local builds, test evidence and environments pending owner review. The [file inventory](../storage/records/LIGA9-R1.inventory.jsonl) is the result of `python -B scripts/storage_retention.py --closeout LIGA9-R1`. There are 37 scopes and 836 milestone files, with no empty scopes or skipped links. **Zero bytes are eligible for owner review for deletion.**

| Repository artifacts | Bytes |
| --- | ---: |
| Baseline · 52,045 files | 17,053,136,781 |
| Closing · 52,881 files | 17,337,435,507 |
| Growth · all in R1 transient output | 284,298,726 |
| Legacy, unchanged | 14,360,189,910 |
| Transient, including R1 | 2,977,245,597 |
| Review budget | 8,000,000,000 |
| Excess above budget | 9,337,435,507 |
| Free on development drive at start | 91,975,647,232 |
| Free at closeout | 90,889,027,584 |

Growth of 1.67% is below both the 1 GB and 10% reporting thresholds. The existing budget breach continues. Free space stayed within the 75–100 GB retention-review band. Within R1, 281,875,968 bytes are held and 2,422,758 protected.

- The development output uses 5,654,103 bytes and production uses 2,422,758. Existing dependencies, browser engines, the final LIGA9 test build and the loopback integration runner were reused. Only the local qualification required the 191,950,744-byte unpacked build and 83,674,955-byte candidate. Keep both with their original manifest, runtime, recovery and migration dependencies. The first restore attempt left empty output directories and a retained log.
- The one canonical R1 gallery uses 1,009,176 bytes outside the artifact scan. Previous evidence stays in place. The spectator driver’s isolated QR and print checks use 367,155 bytes. There are no duplicate historical galleries or new browser traces.
- The prior integration runner was stopped at baseline. It is now running on loopback with one remaining synthetic fixture from the cancelled test. A read-only check found 49 tables and 7,406,588 logical directory bytes outside the repository scan. The temporary filesystem loses its contents when stopped. This fixture remains on a separate hold awaiting an owner decision. No previous database or recovery material was removed.
- Successful trace and environment review starts on 5 January 2027. Resolved failure traces and the separate interrupted fixture are held through 28 January 2027 at the earliest. The original inventory predates acceptance. After acceptance, identify any superseded intermediate output and allow at least seven days for builds and fourteen for images. Revalidate exact paths, use, tracking, links, identities and dependencies before any owner-approved removal. Expiry alone never authorizes removal. No cleanup was scheduled or moved to another drive.
