# POLISH1 · Maintenance, startup recovery and account menus

**Local implementation a745b9d061f03c222f10db320e62d46fa3543041 · 29 December 2026 · Awaiting owner review**

[17 screenshots in Danish and English](POLISH1-gallery/index.html) · [Deployment and recovery procedure](../deployment.md#polish1--visitor-access-during-a-staging-interruption) · [Guide checklist](../interactive-guides.md) · [Roadmap](../backlog.md)

The local release simulation shows a branded explanation during a confirmed update and a different message when startup fails. Signed-in visitors get one account disclosure across the public, participant and administration headers. The helper controller keeps its compact controls. No push, staging operation, production activity, new infrastructure, business mail, real transaction, hosted recovery activation or policy change took place.

## Starting point and evidence

The [LIGA5-GUIDES-INT record](LIGA5-GUIDES-INT.md), installation evidence and [protected deployment result](https://github.com/SeriousSez/LigaCup/actions/runs/52605506435) identify **both** installed components as `1dddbcabf0b7136d86413d4dd09520907a611d81-52605506435-1`. The branch started at that revision. The recorded smoke passed, 18 migrations were applied and none were pending. The 833.55-second write freeze and the 48-table comparison belong to that earlier deployment. Production was skipped. The [business comparison](https://github.com/SeriousSez/LigaCup/actions/runs/52612628671) and [publication inventory](https://github.com/SeriousSez/LigaCup/actions/runs/52612924688) completed successfully.

The earlier handoff left two checks open. The individual GitHub jobs for the [closing file audit](https://github.com/SeriousSez/LigaCup/actions/runs/52613139858/job/162808283277) and [post-login records inventory](https://github.com/SeriousSez/LigaCup/actions/runs/52613390866/job/162829724870) subsequently reported success and uploaded their respective artifacts. The closing file evidence identifies the same installed release. The records job captures an inventory. It does not by itself prove a row comparison. Owner acceptance remains open. This identifies the last verified installation from existing evidence. No new privileged host inspection ran. Inspect the current pair again before integration.

## Audit and implementation

| Area | Finding and change |
| --- | --- |
| Startup | The old bootstrap catch showed one line of text and relied on JavaScript loading successfully. The [entry](../../ligacup-web/src/index.html) now owns independent UI, asset error handling and a watchdog. [Bootstrap](../../ligacup-web/src/main.ts) tracks configuration, initialization and first route completion. Diagnostics identify the phase without printing the original URL or exception text. |
| Planned status | API write protection and `app_offline.htm` operate on a different site. Losing either API or configuration cannot identify a planned update. The existing managed staging operation now installs, probes and owns a temporary gated web response. Only the exact marker status and header authorize planned wording. A missing marker follows the existing IIS static rewrite. |
| Release and recovery | The previous client did not know this signal. The first joint change can substitute a verified standalone entry under the operation lock. The old entry remains in the archived inventory. Subsequent aware entries check the marker. The freeze, native recovery copy, durable encrypted upload, inventory, protected smoke, signed receipt, rollback restrictions and ten-minute reporting warning are retained. The [runbook](../deployment.md) details the release and failure order. |
| Identity and readiness | Runtime settings already restricted the API origin and release format. Hosted startup now binds configuration to the browser identity and sends the existing contract header to readiness. The server checks its database and migration state. A 412, invalid payload or unavailable API keeps recovery visible. Compatible API-only releases may have a different identifier. Protected rollout smoke checks both exact identities. |
| IIS and caching | The owner approved a local ASPX candidate. Authorized maintenance GET and HEAD require 503, Retry-After 30 and no-store, with staging noindex. The unchanged static route still responds with 200. No maintenance HTML is substituted for JSON. No IIS or Simply.com change was applied. |
| Authenticated shell | Public navigation previously mixed account links with public links. Participants use that shell. Organization and tournament administration shared a separate narrow menu. [AccountMenu](../../ligacup-web/src/app/shared/account-menu.ts) now uses the existing native [ActionMenu](../../ligacup-web/src/app/shared/action-menu.ts) disclosure in both places. Narrow screens retain a labeled avatar and chevron. Match-day pages retain their direct navigation and dedicated help. |

### Visitor experience and limits

The standalone document is **94,153 bytes** for the test release including the embedded existing PNG crest, the existing italic wordmark treatment, inline pitch art and both languages. It uses local system fonts. The release builder derives the independent holding page from the same source without Angular, external stylesheets or services. Retry, language selection and readable status continue to work after ordinary assets or the API disappear. JavaScript and delivery of the entry document are required. An unavailable web server, a gap in file replacement, disabled scripting or a first offline visit can prevent this experience. Already running applications retain their existing handling of service failures and protected commands.

A marker check precedes startup on staging. Recovery uses the fresh entry, approved runtime API origin, web release, contract-aware readiness and entry scripts, then rechecks the marker. A successful response alone is insufficient. Offline, API, asset, configuration, incompatibility and bootstrap failures have distinct internal states. Visitors see short Danish or English wording without internal detail. Probes omit referrers. The original URL stays in memory. Private fragments are neither diagnostic data nor retry parameters. The staging login validates supported local paths, clears the return fragment and requires the existing gates. A new IIS challenge may keep only the stable QR path. If the API is offline a new staging login must wait.

I chose 15, 30 and then 60 seconds between checks, a 24-check ceiling, a ten-second request timeout and a 30-second startup deadline. A per-tab flag permits one automatic reload until initialization and first navigation succeed. Manual retry remains available. Automatic checks pause when hidden, resume on visibility or network return and do not announce each poll. The code only revisits the requested document. It never resubmits a sporting action, payment or registration. Existing recovery and idempotency remain authoritative.

### Account and help

The profile has first name and surname without a separate custom display-name field. The component uses the existing display helper, then an email or usable username and finally the localized account label for opaque logins. Initials use the supplied personal fields or a single fallback character. There is no inferred name. A profile save invalidates the displayed data. Stale responses for another login are ignored. Both full name and email can wrap in the panel. The trigger may shorten a long name. The full identity remains available when opened.

The standard panel is 19.5 rem wide where space allows, with 44 px minimum rows, the installed Font Awesome solid icons and a separate restrained sign-out action. Native summary semantics support Tab, Enter, Escape, outside dismissal and focus return. The active account or administration destination is indicated. The selected organization role, platform area, participant context and match-day capabilities determine the label and links. Ambiguous contexts can omit the role. Routes, server permissions, draft handling and session invalidation stay in their existing owners.

**Hjælp og vejledninger / Help and guides** closes the disclosure and passes the trigger to the existing deferred guide library. The recommendation still comes from the current route, permissions and language. Escape returns to the invoking control. No guide targets, IDs, revisions, steps, 42-guide catalogue or 12-lesson organizer sequence needed changes. The dedicated help buttons remain available. No account service, avatar upload, migration, authentication, API behavior or contract schema was added. The planner’s build fingerprint still changes when shared client inputs change.

## Local verification

Results below overlap. Counts are per run. Browser checks used headless Edge 159.0.4402.78 with disposable local data. The gallery contains actual rendered screens and no real contact details. Its administration comparison uses the preceding guide build for the earlier view. The current views use the corrected development build and the packaged startup template. All 17 full-size links and images decoded and both gallery languages fit all six viewports.

| Check | Result |
| --- | --- |
| Angular | 126 passed, 0 failed, 0 skipped, including account identity, staging returns, guide integrity and existing workflows. Development and optimized production builds passed. |
| [Startup rehearsal](../../scripts/review-polish1-recovery.py) | Normal QR, standalone transition, absent assets, manual check, API outage, invalid 200, missing and mismatched configuration, incompatible API, missing main script, actual dependency initialization fault twice, offline and reconnect, visibility, backoff, language, simulated fresh and expired gates and successful QR return passed. Local interception modeled the IIS redirect and login response with external DNS blocked. No live ASPX or hosted cookie behavior was exercised. |
| Additional recovery checks | With a virtual clock the page stopped after 24 attempts. A manual retry through an expired API gate returned to `/t/1?category=1#fixtures`. Incompatible retries stayed on home, directory, match, participant, organizer and duty URLs. Account, checkout and invitation proof fixtures produced no detected disclosure or application write on retry. |
| [Account rehearsal](../../scripts/review-polish1.py) | Owner, viewer, administrator, tournament manager, platform, participant, helper-only navigation and combined responsibilities passed. Covered active indication, long identities, missing names, authorized links, forbidden direct navigation, sign-out, keyboard, click, route dismissal, guide context and focus. Local accounts and real guards were supplemented with fictional profile and match-assignment responses. Separate helper journeys exercised real fixture assignments. |
| Guide interaction | 126 entry checks passed. All 84 tour cases passed on an unchanged rerun. Sequence and populated waiting list passed separately. One earlier run sampled an out-of-bounds dialog while resizing to 768 × 1024. The trace is held. Recheck tablet rotation during acceptance. |
| Existing browser journeys | All 16 final scripts passed. LIGA5 discovery, R2B, A, B, C, C-R1, accounts and verification covered public, organizer and participant work. LIGA6 A, B1, B2, B3, C and E covered simulated checkout, notification capture and enquiries. LIGA8 passed QR, reconnect, knockout and withdrawal checks. LIGA9 passed helper invitations, assignments, scoring, audit and controls. Temporary runners reused the candidate, waited for mounted controls or settled layout and isolated captures. Existing assertions were retained. |
| Release | 21 planner and lifecycle tests passed separately. The complete **57-test** release run, including those tests, passed without skips against the real local package and isolated native MySQL restore. Covered web-only availability, retained components, interruption, rollback, migration hold, marker drift, unauthorized access, smoke and receipt order. |
| Package | The unchanged planner chose **full** from the prior receipt because operational release files changed. No forced override. Verified the web, API and ReleaseDb archives, 114 non-entry web files, .NET and ASP.NET Core 10.0.16 and the same 18 migrations with zero pending. Local manifest SHA-256 `869e2377aef09cc0bc87aa4da5d7ce824b5686281345a26b0bce18f3e8f980ca`. The synthetic local release suffix was `-9007-1`. |
| Backend and MySQL | Portable Release run passed 342 with 23 conditional skips. The first sandbox attempt could not access Data Protection. The permitted rerun had zero failures. A separate disposable MySQL 8.4 run passed the TLS and exact-history readiness test and all five current migration tests. Native dump, restore and canonical re-dump passed within the release suite. Backend and schema sources were unchanged. The full provider matrix, retired importer, load tests and live provider tests were outside this run. |
| Dependencies | No new package, manifest or lockfile change. The offline npm dependency tree had no reported problems. No fresh online vulnerability audit ran. Earlier findings in [the previous review](LIGA5-GUIDES-INT.md) are historical. Run authorized CI audits during integration without sending private metadata elsewhere. |

Both experiences were checked at **320 × 568, 360 × 640, 390 × 844, 768 × 1024, 1366 × 768 and 1920 × 1080**. The standalone layout fit without document overflow. Account tests measured viewport containment, row height, hit testing and wrapped identity text. Reduced motion was enabled. The retry button showed a keyboard outline. Visible status, document title and language, pressed language controls and a separate live region support accessible recovery. Calculated contrast was 12.67 to 1 for the heading, 6.97 to 1 for body text and 11.27 to 1 for the retry label. Physical phones, screen readers and hosted browser behavior still require qualification.

### Repeating the focused checks

Use the existing local Release API, installed frontend dependencies and Python Playwright with Edge. Build from `ligacup-web` into `../artifacts/transient/POLISH1/candidate` and `../artifacts/transient/POLISH1/production` using the respective development and production Angular configurations. Use a fresh milestone path or an existing matching build to preserve evidence. Point `LIGACUP_REVIEW_API_DLL` at the local API and `LIGACUP_REVIEW_WEB_DIST` at the development browser folder. The recovery script reads the optimized browser folder under POLISH1. Run from the repository root without capture flags to preserve the review gallery.

```powershell
python -B scripts/review-polish1.py
python -B scripts/review-polish1-recovery.py
python -B -m unittest discover -s scripts/release -p test_planner.py -v
```

The complete release suite additionally needs a locally verified release candidate, isolated MySQL fixture and recovery tools. Follow the [deployment procedure](../deployment.md) for the approved release workflow. Keep protected recovery and hosted credentials outside the gallery.

## POLISH1-INT handoff

1. Obtain owner review of the local gallery and explicit authorization for the exact revision, push, protected inventory and a quiet staging window. Confirm the latest LIGA5-GUIDES-INT evidence, current pair, history, file integrity, active fixtures and existing records. Stop on activity, disagreement or unavailable recovery evidence.
2. Run authorized CI and recalculate the plan against live evidence. Expect a full operation for the first transition. Warn participants before freezing. Observe the ten-minute threshold and arrange external monitoring. The prior 833.55 seconds are context only.
3. Qualify Simply.com’s missing-file HEAD rewrite, protected anonymous redirect, UTF-8 rendering, 503 GET and HEAD, Retry-After, no-store, noindex and exact body. Check that the ordinary visitor URL retains the documented static limitation. Verify the gate from fresh, authorized and expired sessions before proceeding. Stop if IIS replaces the body, exposes the page or omits required headers.
4. During the authorized change observe the first holding entry, API outage, freeze, recovery evidence, release switch, credentialed CORS readiness, protected smoke and marker removal in order. Never interrupt staging for a failure drill. Reconcile receipt, business records, media, quotas, files, release IDs, worker, 18 migrations and zero pending. Confirm staging restrictions and simulation-only settings remain effective.
5. On real devices scan the stable QR link, check sign-in after the API release changes, restore intended navigation, check both languages, rotate during a guide and test the public, participant, organization, platform and compact helper headers. Record actual timings and hosted limitations separately. Obtain owner and brother acceptance. Production, payments and business email remain separate decisions.

## STORAGE-R1 closeout and retention review

The LigaCup project owner retains acceptance authority. The development maintainer holds the local outputs for reproduction, troubleshooting and owner review. The [ownership record](../storage/records/POLISH1.json) covers all 452 POLISH1 artifact files. The [file inventory and totals](../storage/records/POLISH1.inventory.jsonl) were produced with `python -B scripts/storage_retention.py --closeout POLISH1`. There were no empty scopes or skipped links.

| Measure | Bytes |
| --- | ---: |
| Initial repository artifacts | 18,086,395,601 |
| Closing repository artifacts | 18,100,877,269 |
| Net increase | 14,481,668 |
| POLISH1 scoped artifacts | 14,474,316 |
| Concurrent LIGA5-GUIDES-INT closing records | 7,352 |
| Legacy artifacts | 14,360,189,910 |
| Transient artifacts | 3,740,687,359 |
| Budget overage against 8,000,000,000 | 10,100,877,269 |
| Development drive free at closeout | 96,077,901,824 |
| Eligible for owner review | 0 |

The increase is below both growth thresholds. The existing budget breach and 75–100 GB free-space band require retention review. Prioritize a read-only review of the legacy inventory and older transient outputs by owner and dependency. Keep the 1,202,802-byte canonical gallery under docs separate from the artifact budget. Local testing reused installed packages, browser, Release API and corrected development and optimized builds. The earlier layout build remains held. Release packaging used isolated intermediate files to verify the exact revision and target runtime. MySQL ran in disposable fixtures isolated from development and hosted data. No additional release archives or database copies were retained.

All recorded outputs are on hold. After owner acceptance, identify superseded builds and the intermediate screen, then apply at least seven and fourteen days respectively. Completed traces and validated tooling have a first review date of 5 January 2027. Resolved failure traces wait until 28 January 2027. The tablet resize investigation has no expiry while open. Preserve release provenance, the gallery, existing recovery points, active sessions, fixtures, originals and unrelated work. Dates only trigger review. Revalidate exact paths and obtain explicit owner approval before any cleanup. No deletion or transfer was scheduled.
