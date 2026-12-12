# LIGA2B administration workspace

**Ready for local owner review, 12 December 2026.** An organizer now opens an organization overview, finds or creates a tournament and works within eight focused tournament routes. Membership, private organization settings and platform operations each have their own destination. The local gallery contains actual Angular and API captures. [Open the interactive review gallery](../../artifacts/liga2b/index.html)

The subsequent owner-requested usability pass, updated login and gallery are documented in the [LIGA2B-R1 refinement report](LIGA2B-R1-usability-refinement.md).

## Repository and review environment

| Item | Recorded value |
| --- | --- |
| Repository | `SeriousSez/LigaCup` |
| Starting point | Fetched `origin/feature/ligacup-2.0` and verified the approved LIGA2 commit `a05fa529ca0ec46b9746e98d9fbb73b8e5edaa6a`. The two references agreed when development began. |
| Local worktree | `C:/Users/Sez/.codex/worktrees/liga2b-admin-workspace/LigaCup` |
| Branch | `feature/liga2b-admin-workspace` |
| Packaged application commit | `b64a6a1d81b66d7ddb61995825eaa7bc21610830` |
| Browser environment | Chromium, Angular development build, Windows Release API, ephemeral SQLite and uploads. Only the served development bundle’s loopback API port was substituted. Web port 42187, API port 51987. |
| Integration environment | Disposable real MySQL in Compose project `liga2b-review` on port 33487, temporary credentials and independent data. The project was brought down after verification. |

Implementation and generated files were confined to the linked worktree and disposable test storage. The primary checkout contained in-progress provisioning work from the separate session. Its files, processes, hosted staging, recovery and owner account remained with that session. All actions for this milestone were local. Production remains disabled. The two private videos were outside the review.

The baseline review covered the README, LIGA3A database, LIGA3B migration and security, both LIGA3C deployment/staging reports, both LIGA3D organization/staging reports, and the approved LIGA2 visual review. These establish the server permission model, editing contract, deployment triggers and visual comparison. [LIGA3D foundation](LIGA3D-organization-foundation.md) · [Approved LIGA2 review](LIGA2-visual-redesign.md)

## Administration and routes

The root lazy-loads the administration route tree. Its shell provides LigaCup branding, an organization context and role, Danish/English selection, account actions, logout and a public-site link. A single active membership is automatically selected. Multiple memberships use a compact selector with an account-specific session preference. Desktop uses a persistent sidebar. At narrow widths navigation opens in a modal drawer over the page. A tournament keeps its name, date, progress, organization, public link, live action and return link above the current section.

| Destination | Audience and purpose |
| --- | --- |
| `/admin` | Signed-in organization overview. Counts all, active and completed tournaments from the private summary. Lists the next dated draft tournaments and current in-progress tournaments. Handles empty organizations and accounts awaiting a selection. |
| `/admin/org/tournaments` | Active organization members. Search by name, sort by date or localized name, filter by persisted progress. Each list item includes available date, venue, team/match counts and permitted actions. A viewer can open the public tournament. |
| `/admin/org/create` | Members with tournament editing rights. Dedicated name, date/time, venue, competition-format and player-tracking form. Checks required values, handles cancel and pending/error states, then opens the returned tournament. |
| `/admin/org/members` | Owners and organization administrators. Add an existing account, create a staff account, review or change role and active state. A confirmation identifies the account and proposed change. Only permitted roles are offered. |
| `/admin/org/settings` | Owners. Name, description and private contact email update through the revision-checked organization endpoint. |
| `/admin/platform/organizations` · `/admin/platform/accounts` | Platform administrators. Create organizations with an initial owner, manage activation and manage platform-wide accounts and privileges. Existing API policies and audit records govern the mutations. |
| `/admin/tournaments/:slug` | Authorized editors of a tournament in the selected organization. The overview derives team, applicable group, match and finished-match counts, active and upcoming fixtures, and preparation steps from persisted detail. Groups apply to group-stage formats. Optional rich content is independent of readiness. |
| `…/settings` · `…/teams` · `…/groups` | Configure competition settings, clocks and tiebreakers, edit teams and players, and manage groups. |
| `…/schedule` | Generate fixtures, review structural changes, assign pitches, edit kickoffs and venues, reorder fixtures and save individually or in bulk. |
| `…/rules` · `…/parking` | Separate rich-text editors with image upload, formatting, selection and explicit settings saves. |
| `…/live` | Immediate match status, clock, score and event commands, including deep links with `?match=`. Uses the existing scoring controls and SignalR feed. |

Legacy `/admin/:slug`, `/admin/:slug/live?match=…` and `/admin/users` resolve to the tournament overview, selected live console and platform accounts respectively. The public homepage, directory, `/:slug` and `/:slug/matches/:matchId` retain their LIGA2 routes. The organizer guide follows the management routes.

## Components and editing contract

| Responsibility | LIGA2 lines | LIGA2B lines |
| --- | ---: | ---: |
| Tournament setup and shared editing session (`admin-setup.ts`) | 2,693 | 541 |
| Organization overview (`admin-home.ts`) | 335 | 49 |
| Tournament settings page | Part of setup | 215 |
| Team and group pages / roster commands | Part of setup | 176 / 187 |
| Schedule page / schedule commands | Part of setup | 262 / 450 |
| Rules and parking editor | Part of setup | 411 |
| Live console | 703 | 696 |

The parent tournament route owns its store, SignalR service, settings snapshot, revision-aware team and match drafts, and leave confirmations. Child pages reuse the session while moving within a tournament. A different slug constructs a fresh parent. Read responses are checked against the active request or store lifetime. Private list results are keyed by organization. Nested navigation refreshes editing permission. A transient failure while checking another tournament section cancels that navigation and retains the current draft. The API independently authorizes every protected request.

| Operation | Persistence and recovery |
| --- | --- |
| Tournament settings, scoring rules, rules and parking | Explicit settings save. Acknowledges the submitted revision, keeps newer input and offers comparison, keep-draft or use-server actions on conflict. |
| Individual teams and fixtures | Scoped saves. A revision-aware draft retains unrelated changes when fresh server data arrives. |
| Bulk scheduling and regeneration | Schedule saves send changed fixtures together. The existing transactional backend, expected revisions, replacement confirmation and failed-generation recovery remain in use. |
| Structure and roster commands | Adding groups, teams and players or assigning groups is an explicit command. Failed inputs remain available for retry. The leave dialog can save eligible settings and fixtures together. Other pending inputs keep the editor open for an explicit decision. |
| Live match operations | Scores, match states and events persist on command. The public match receives the existing WebSocket update. |
| Creation and retries | A synchronous submission lock covers double-clicks. Ambiguous writes reuse their operation key within the same account, organization and request. A successfully acknowledged command allows a new intentional operation. |
| Memberships | Revision-checked row saves preserve other edited rows, their original revisions and the add-account draft. Failed changes retain the local values. Sensitive actions and explicit discard require confirmation. |
| Leaving the workspace | In-app guards offer recovery before discarding. A browser refresh or close can trigger the native warning. Cancelling leaves the in-memory draft intact. Confirming a full reload or closing the tab ends the draft session. |

One API correction was required during acceptance. Creating a tournament with a Danish `æ` in the generated slug failed when the server wrote its HTTP `Location` header. The endpoint now escapes that URI path segment. The stored slug, response body, command replay and public URL contract are preserved. An API regression covers creation, replay and public lookup. The milestone introduced no schema migration.

## Permissions and isolation

A viewer sees organization tournaments and public links. Tournament managers can run their organization’s tournaments. Owners and administrators can manage members within the LIGA3D role hierarchy, and only owners edit organization settings or assign ownership. A platform administrator can operate the platform without membership, but tournament management still requires an authorized membership in the selected organization. Final-owner protection, revisions, command receipts and platform logging continue to be enforced on the server.

Browser acceptance used independent owner, viewer, platform-only and spectator sessions. It checked inaccessible links and direct private URLs, member revocation, switching between an empty and a populated organization, and cancel/discard during organization and tournament changes. The dedicated backend isolation tests exercise cross-organization reads, writes and receipts, stale sessions, public access after revocation and concurrent final-owner changes. [Isolation results](../../artifacts/liga2b/isolation.log) · [Browser run](../../artifacts/liga2b/browser.log)

## Visual and accessibility review

The gallery contains 21 screens or states and 41 after captures. Danish screenshots use 1440 × 960 and 390 × 844 viewports, with full-page scrolling captures where useful. The navigation overlay has a phone-only capture. Ten approved LIGA2 captures supply comparisons for the previous admin home, combined setup, organization management, platform administration and live console. Images, gallery, candidates and logs are workstation files under the ignored `artifacts/liga2b` directory. The captures contain synthetic tournament and account data. [Interactive gallery](../../artifacts/liga2b/index.html) · [Gallery verification](../../artifacts/liga2b/gallery.log)

| Review example | Approved LIGA2 | LIGA2B desktop | LIGA2B mobile |
| --- | --- | --- | --- |
| Organization overview | [Previous overview](../../artifacts/liga2b/before/admin-desktop.png) | [Overview](../../artifacts/liga2b/screens/organization-overview-desktop.png) | [Overview](../../artifacts/liga2b/screens/organization-overview-mobile.png) |
| Tournament management | [Combined setup](../../artifacts/liga2b/before/setup-desktop.png) | [Tournament overview](../../artifacts/liga2b/screens/tournament-overview-desktop.png) | [Schedule](../../artifacts/liga2b/screens/schedule-mobile.png) |
| Live scoring | [Previous console](../../artifacts/liga2b/before/live-mobile.png) | [Console](../../artifacts/liga2b/screens/live-console-desktop.png) | [Console](../../artifacts/liga2b/screens/live-console-mobile.png) |
| Draft recovery | Local browser scenario | [Stale revision](../../artifacts/liga2b/screens/conflict-desktop.png) | [Leave confirmation](../../artifacts/liga2b/screens/leave-dialog-mobile.png) |
| Navigation | [Previous mobile home](../../artifacts/liga2b/before/admin-mobile.png) | [Persistent navigation](../../artifacts/liga2b/screens/tournament-list-desktop.png) | [Open drawer](../../artifacts/liga2b/screens/mobile-navigation.png) |

The browser exercised 360, 390, 768, 1024, 1440 and 1920 px. Nineteen screens were checked in both languages and the focused discard dialog in Danish, for 234 page-width checks. The browser verified no horizontal document overflow at those sizes. A 360 px header overflow found during review was corrected. The tournament section selector exposes all eight sections on narrow screens. Management uses a semantic list, labeled filter controls and responsive actions. Overview metrics use a definition list.

Keyboard checks covered opening the mobile drawer, Escape and focus restoration, activation of navigation, and the initial safe action in the destructive dialog. The drawer leaves the content’s vertical position unchanged. Navigation and live scorer targets checked on mobile measured at least 44 px. Forms expose labels, custom selects name their controls, status messages use live regions or alerts, and the review ran with reduced motion enabled. Sample contrast ratios were 16.37:1 for charcoal on white, 6.10:1 for muted text on off-white, 11.27:1 for forest on lime, and 6.46:1 for the blue focus indicator on white.

## Validation

| Check | Result and local evidence |
| --- | --- |
| Backend Release build | Succeeded, zero warnings and errors. [Build](../../artifacts/liga2b/build.log) |
| Complete backend regressions | 162 passed, zero failures or skips, including opt-in database and benchmark cases. [Backend](../../artifacts/liga2b/backend.log) |
| Real MySQL CI integration filter | 43 passed, zero failures or skips. This is a separate rerun of an overlapping subset. [MySQL](../../artifacts/liga2b/mysql.log) |
| Organization isolation | 3 passed in the dedicated rerun, zero failures or skips. [Isolation](../../artifacts/liga2b/isolation.log) |
| Frontend regressions | 43 passed, zero failures or skips. Covers editor scopes, stale revisions, partial failures, retries by account and organization, double-submit prevention, membership row drafts and routing. [Frontend](../../artifacts/liga2b/frontend.log) |
| Production Angular build | Succeeded within the configured bundle budgets. [Production output](../../artifacts/liga2b/production.log) |
| Dependency audits | All seven NuGet projects, including transitive dependencies, reported zero known vulnerable packages. Production npm audit reported zero vulnerabilities. [NuGet](../../artifacts/liga2b/nuget.log) · [npm](../../artifacts/liga2b/npm-audit.json) |
| Release protection | All 9 tests passed on the locally built candidate, including manifest/runtime checks, file protection, encrypted backup, recovery and environment gates. The harness models both deployment targets with temporary directories. [Package](../../artifacts/liga2b/package.log) · [Release tests](../../artifacts/liga2b/release.log) |
| Browser and gallery | Actual creation, team editing, player addition, group creation, fixture generation and two-row bulk pitch updates, rich text, byte-identical public image retrieval, moving and cancelling drafts, a real HTTP 409, organization settings, staff creation, platform operations, clock visibility, live scoring and public WebSocket delivery. Checked deep links, back/forward, mobile navigation, role separation and revocation. [Browser](../../artifacts/liga2b/browser.log) · [Gallery smoke test](../../artifacts/liga2b/gallery.log) |

To repeat the browser run locally, first build the API in Release and build the Angular development configuration into an ignored directory. With Python Playwright and a matching Chromium installation, run `python scripts/review-liga2b.py --dist <development-browser-directory> --output artifacts/liga2b/screens --executable <chromium-executable> --dotnet <dotnet-executable>`. The runner creates its own accounts, temporary database and media store, checks that its ports are available and stops its own services on exit.

## Production weight and limitations

| Initial production bundle | Raw | Estimated transfer |
| --- | ---: | ---: |
| Approved LIGA2 | 374.76 kB | 104.21 kB |
| LIGA2B | 373.81 kB | 103.94 kB |
| Reduction | 0.95 kB | 0.27 kB |

Selected lazy chunks, raw / estimated transfer, are workspace shell 13.61 / 3.78 kB, settings 10.73 / 2.23 kB, roster pages 9.39 / 2.09 kB, schedule 17.66 / 3.78 kB, rich content 51.34 / 15.10 kB and live console 18.85 / 4.98 kB. Angular also emits shared lazy chunks. Direct imports and shared dependencies determine an individual navigation’s total. The initial measure excludes lazy chunks and media. Switching tournament sections retains loaded detail and drafts while rechecking membership. Cold entry also verifies tournament scope before loading detail. No new UI framework was added. [Production build](../../artifacts/liga2b/production.log)

Chromium viewport emulation covered responsive layout and keyboard behavior. Physical iOS/Android, assistive-technology sessions and production-network latency were outside the measured coverage. Drafts are held in memory. Confirmed refresh or tab closure discards them. Gallery screenshots preserve the synthetic data and selected language at capture time. Overview counts and the preparation checklist derive from the existing private summary/detail and its current status values.

## Future integration

LIGA4 is the next commercial milestone after acceptance. Add server-enforced publication, sales visibility, registration availability, categories, fees and capacity at the API boundary. Then expose authorized controls under tournament settings and consume the permitted public projection in the existing directory and public tournament pages. Current tournament progress should retain its sporting meaning.

Registrations, reusable teams, participating clubs and referee assignments fit within tournament routes when tied to an event. Organization-wide club management, customer enquiries, payments/refunds and aggregate reporting belong under permission-checked organization routes as each product capability ships. Tie payments to the future registration and transaction contracts. Public commercial contact information needs its own explicitly published fields. LIGA2B ships the navigation and ownership boundaries for these integrations.

## Safe integration into the development branch

1. Have the owner review the local gallery, draft/conflict examples and route structure. Coordinate timing with the session responsible for hosted staging, recovery and owner provisioning.
2. After owner acceptance, fetch the current `feature/ligacup-2.0` tip. Compare it with `a05fa52` and reconcile intervening changes in a fresh local integration worktree based on that tip. Bring over the LIGA2B commits in order, preserving the other session’s work.
3. Rerun the Release build, full backend and real MySQL suites, isolation cases, frontend regressions, production build, audits, release-protection package tests and browser acceptance on the combined tree. Review routes, scope checks, draft behavior and the generated candidate together.
4. Obtain explicit authorization before a remote push or merge. Updating `feature/ligacup-2.0` automatically starts staging deployment. Coordinate hosted acceptance with the designated session and retain the existing production-disabled configuration.

## Complete changed-file inventory

Relative to `a05fa52`, including this review. A marks a new file and M an edited file. The generated images, gallery and validation outputs stay outside version control.

| Change | File |
| --- | --- |
| M | `LigaCup.API/Endpoints/TournamentEndpoints.cs` |
| M | `LigaCup.Domain.Tests/Phase2ApiTests.cs` |
| A | `docs/reviews/LIGA2B-administration-workspace.md` |
| M | `ligacup-web/src/app/app.config.ts` |
| M | `ligacup-web/src/app/app.routes.ts` |
| M | `ligacup-web/src/app/app.scss` |
| M | `ligacup-web/src/app/app.ts` |
| M | `ligacup-web/src/app/core/auth.service.ts` |
| M | `ligacup-web/src/app/core/command-retry.ts` |
| M | `ligacup-web/src/app/core/i18n/strings.ts` |
| M | `ligacup-web/src/app/core/tournament.store.ts` |
| M | `ligacup-web/src/app/pages/admin/admin-home.ts` |
| M | `ligacup-web/src/app/pages/admin/admin-setup.ts` |
| M | `ligacup-web/src/app/pages/admin/admin-users.ts` |
| A | `ligacup-web/src/app/pages/admin/content-editor.ts` |
| A | `ligacup-web/src/app/pages/admin/create-tournament.ts` |
| M | `ligacup-web/src/app/pages/admin/live-console.ts` |
| M | `ligacup-web/src/app/pages/admin/organization-panel.ts` |
| A | `ligacup-web/src/app/pages/admin/organization-settings.ts` |
| A | `ligacup-web/src/app/pages/admin/organization-tournaments.ts` |
| M | `ligacup-web/src/app/pages/admin/platform-organizations.ts` |
| A | `ligacup-web/src/app/pages/admin/roster-editing.ts` |
| A | `ligacup-web/src/app/pages/admin/roster-pages.ts` |
| A | `ligacup-web/src/app/pages/admin/schedule-editing.ts` |
| A | `ligacup-web/src/app/pages/admin/schedule-page.scss` |
| A | `ligacup-web/src/app/pages/admin/schedule-page.ts` |
| A | `ligacup-web/src/app/pages/admin/tournament-management.ts` |
| A | `ligacup-web/src/app/pages/admin/tournament-overview.ts` |
| A | `ligacup-web/src/app/pages/admin/tournament-settings.ts` |
| A | `ligacup-web/src/app/pages/admin/tournament-workspace.scss` |
| A | `ligacup-web/src/app/pages/admin/workspace-shell.ts` |
| A | `ligacup-web/src/app/pages/admin/workspace.routes.ts` |
| A | `ligacup-web/src/app/pages/admin/workspace.scss` |
| M | `ligacup-web/src/app/shared/admin-guide.ts` |
| M | `ligacup-web/tests/f02.test.ts` |
| M | `ligacup-web/tests/phase1.test.ts` |
| M | `ligacup-web/tests/phase2.test.ts` |
| M | `ligacup-web/tests/scheduling.test.ts` |
| A | `ligacup-web/tests/workspace.test.ts` |
| A | `scripts/review-liga2b.py` |
