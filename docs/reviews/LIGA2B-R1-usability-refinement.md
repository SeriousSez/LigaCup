# LIGA2B-R1 administration usability and shared components

**Ready for local owner visual review, 12 December 2026.** The default schedule shows fixtures as compact rows. Selecting a team opens its roster, and selecting a match opens its editor. The gallery starts with the corrected login screen and offers desktop, mobile and baseline comparisons. [Interactive review gallery](../../artifacts/liga2b-r1/index.html)

## Repository and review environment

| Item | Value |
| --- | --- |
| Repository | `SeriousSez/LigaCup` |
| Dedicated worktree | `C:/Users/Sez/.codex/worktrees/liga2b-admin-workspace/LigaCup` |
| Local branch | `feature/liga2b-admin-workspace` |
| Reviewed baseline | `aa9bd1381013a2b17941ca07eaaacb42734c99c4` |
| Approved visual baseline | `a05fa529ca0ec46b9746e98d9fbb73b8e5edaa6a` |
| Browser | Chromium, Angular development build, Windows Release API, ephemeral SQLite and uploads on loopback. Review ports 42187 and 51987. |
| Database regression environment | Disposable real MySQL 8.4 with test-only credentials, independent schemas and a dedicated Compose project. |
| Artifacts | Ignored workstation directory `artifacts/liga2b-r1/`. The local release rehearsal uses a synthetic release ID derived from the compiled JavaScript. |

The primary development checkout and concurrent owner-provisioning changes were outside the write set. The refinement uses the existing API, schema, public URLs, lazy route architecture, SignalR feed and organization-scoped command handlers. All test identities and tournaments were local fixtures. Hosted resources, deployment settings and production configuration received no writes. [Accepted workspace](LIGA2B-administration-workspace.md) · [Visual baseline](LIGA2-visual-redesign.md) · [Stabilization](ligacup-stabilization-phase2.md) · [Organization foundation](LIGA3D-organization-foundation.md)

## Login and password visibility

The reviewed login used an intrinsically sized, absolutely positioned button inset 4 px from the input edge. The global pressed-button transform replaced its centering transform. At 390, 768 and 1440 px, pressing the control moved it down 23 px and clicking it transferred focus to the button. The replacement shares one CSS grid cell with the native input. The button occupies a 44 px end column, the input owns the single border, and password and text types use the same padding. The native input stays mounted and retains its accessible label, autocomplete setting, value and Angular form registration. Login, platform account creation, staff account creation and platform password reset use the same control. [Normal-motion geometry](../../artifacts/liga2b-r1/login-geometry.json)

The slogan previously scaled against the viewport even after the login panel reached its maximum width. The Danish text extended 10.67 px beyond the illustration at 1920 px. The new font size follows the illustration's content width. Text-range measurements covered Danish and English at 360, 390, 600, 601, 768, 1024, 1440 and 1920 px. All measured lines fit. [Text bounds](../../artifacts/liga2b-r1/slogan.json)

The browser exercised 96 toggles across both languages, six viewport widths and two validation states. It checked the complete button and input rectangles, pressed geometry, icon centering, input styles, focus, accessible name, preserved password and login request count. A real rejected login supplied the error state. [Danish desktop](../../artifacts/liga2b-r1/screens/login-da-desktop.png) · [Danish mobile](../../artifacts/liga2b-r1/screens/login-da-mobile.png) · [English desktop](../../artifacts/liga2b-r1/screens/login-en-desktop.png) · [English mobile](../../artifacts/liga2b-r1/screens/login-en-mobile.png)

## Tournament administration

| Area | Organizer workflow |
| --- | --- |
| Schedule | Scan time, opponents, stage or group, round, pitch, venue and written status. Search team names and combine group, stage, round, pitch and status filters. Reset the filters with one action. Open one editor for team, time, venue, pitch, ordering, individual save or removal. Each row reflects its draft. The sticky toolbar saves all changed schedules, including filtered fixtures. |
| Scheduling tools | Round and all-match views remain available. Stage-aware round headings keep knockout and group fixtures separate. Round creation, copy, manual order, generation, replacement confirmation, bye selection, first-home selection and knockout seeding still use their original command handlers. |
| Teams and players | The searchable directory shows names, abbreviations, group assignment, roster count and selection. Desktop shows the selected team alongside the list. Phones switch between list and detail. Team metadata includes manager, logo URL, colour and points adjustment. Player creation and editing respect the tournament's registration mode and retain the original player ID and revision. Number-only creation supplies a printable shirt identifier for the API's required name. |
| Groups | A card shows each group's count and assigned teams. A separate card lists unassigned teams. Changing the shared selector calls the dedicated group-assignment endpoint. The fixture review warning remains available after structural changes. The browser moved a team between two groups and through the unassigned state. |
| Members and platform | Membership rows show the username, role and active state. A focused editor exposes authorized changes. Adding existing users and creating staff accounts open separately. Account rows disclose email, role, activity and password actions. Existing final-owner and role restrictions remain server-enforced. The membership projection supplies username, role, active state and revision. Email appears in the authorized platform account directory. |
| Tournament management | Date and venue occupy separate elements with spacing. Written status and a direct workspace link are visible. A shared actions disclosure holds public, workspace, live and authorized delete actions. Deletion uses the existing confirmation dialog. |
| Settings and layout | General information, format, points and advancement, player settings, clock options and tiebreakers are grouped within the existing save scope. Numeric fields use compact widths. Creation uses the shared page header and panel. The organization tournament link remains active within tournament sections. |
| Live console | The existing large score controls, match clock, attribution, event actions and public updates retain their original commands. Match and player selection use the shared searchable selector for long lists. |

## Shared component audit

| Controls | Implementation and exceptions |
| --- | --- |
| Dropdowns | A source scan across the Angular app found zero native select elements after the replacements. The existing ControlValueAccessor now reports the selected value and disabled options, wraps labels, bounds list height to available space, scrolls the active option into view and filters lists of 20 or more options. Keyboard and pointer tests covered opening, Home, arrows, Enter, Space, Escape, outside dismissal and return focus. |
| Date and time | Creation, settings and full kickoff editing reuse the date/time picker. Time-only scheduling uses a native time input to change the local clock while retaining the date. The shared calendar uses a native time input internally. The browser exercised date and time selection with touch and Escape dismissal with a keyboard. At 360 px the English calendar had caused 13 px of page overflow. The picker now fits its mobile field and measures horizontal space before placing its desktop popover. |
| Menus and language | The account menu and tournament actions share the disclosure component. Both shells share a translated language button and the same language service. |
| Confirmations and feedback | Guarded page exits, sensitive membership changes and platform operations route through the shared confirmation dialog. Compact save status links to detailed scope guidance. The existing status toast remains available for accounts. Inline status and alert regions identify which edit failed. HTTP status and validation fields select translated recovery text. |
| Input, search and selection | Text, search, numeric, URL, checkbox and textarea controls retain native input and keyboard behavior. Global button styles, focus rings, written status badges and native details/summary cover actions, selections and disclosures. Icon actions provide accessible labels, with native titles where applicable. |
| Browser-owned controls | The browser owns refresh/close warnings. The rich-content editor retains its native file chooser and prompts for image descriptions or URLs. Both have a data-entry purpose. The application adds no new UI framework or dependency. |

Organizer-facing Danish labels use *stævne*, *pulje*, *hold*, *spillere*, *kampprogram*, *livekonsol*, *medlemmer* and *indstillinger*. The schedule translates seeded knockout placeholders. Conflict feedback tracks the active language, and the short Danish discard action retains its full word on mobile. [Conflict](../../artifacts/liga2b-r1/screens/conflict-desktop.png) · [Leave dialog](../../artifacts/liga2b-r1/screens/leave-dialog-mobile.png)

## Drafts, conflicts and permissions

The tournament parent owns match and team drafts. Filters, collapsed editors and child routes operate on the same editable objects. The status indicator reports pending, saved, failed and conflict states. Settings and schedules retain separate save actions. Membership, group, roster and live commands retain their existing persistence semantics. The leave dialog keeps the editor open if saving the eligible settings and fixtures leaves another scope unresolved.

The browser tested a real stale settings PUT returning HTTP 409, inspected the preserved local name, exercised cancel/discard and loaded the newer server settings. Frontend regressions cover atomic schedule batches, original revisions after failed writes, explicit reconciliation, newer edits during a pending save, and unrelated membership drafts. A large-tournament pitch change survived collapse, a filter that hid every row and a trip through the teams route. A single schedule-only batch acknowledged one changed fixture. All 239 fixtures retained their scores, penalties, clocks, events and statuses. The changed fixture's full live concurrency token advanced because it also covers scheduling fields. [Browser evidence](../../artifacts/liga2b-r1/browser.log) · [Frontend regressions](../../artifacts/liga2b-r1/frontend.log)

The browser also verified a server-rejected team deletion, viewer restrictions, direct access checks, membership revocation, organization switching, platform-only access, public image retrieval and public WebSocket scoring. Three dedicated organization tests exercise cross-organization reads, writes and receipts, revoked staff sessions and concurrent final-owner changes. [Isolation rerun](../../artifacts/liga2b-r1/isolation.log)

## Scalability, responsive layout and accessibility

The small fixture has eight teams, two groups, group-stage matches and a knockout bracket. The larger fixture has **64 teams, eight groups, 256 registered players and 239 matches**. A 64-team directory renders one roster. A 239-match schedule starts with zero match editors. Opening a fixture creates one editor. Search on the large fixture was verified against the actual API list for each of five team names.

The large schedule took 284 ms from route navigation to all rows appearing. Five end-to-end search samples took 19, 24, 13, 11, 8 ms. The full browser run passed 336 administration page-width checks, in addition to the login geometry matrix.

The responsive pass exercised 360, 390, 768, 1024, 1440 and 1920 px. It checked document overflow in both languages and verified a touch-enabled 360 px interaction with the calendar and selector. Other checks included dialog focus, Escape restoration, disabled options, translated control names, the mobile drawer, local list scrolling and scoring targets. The gallery groups **61 captures into 31 screens or states**, with 51 desktop/mobile baseline comparisons. [Gallery verification](../../artifacts/liga2b-r1/gallery.log) · [Large schedule](../../artifacts/liga2b-r1/screens/large-schedule-desktop.png) · [Large team directory](../../artifacts/liga2b-r1/screens/large-teams-desktop.png)

| Before and after | Reviewed LIGA2B | R1 desktop | R1 mobile |
| --- | --- | --- | --- |
| Login | [Login](../../artifacts/liga2b-r1/before/login-1440.png) | [Login](../../artifacts/liga2b-r1/screens/login-da-desktop.png) | [Login](../../artifacts/liga2b-r1/screens/login-da-mobile.png) |
| Schedule | [Expanded editors](../../artifacts/liga2b-r1/before/schedule-desktop.png) | [Compact schedule](../../artifacts/liga2b-r1/screens/schedule-desktop.png) | [Focused match editor](../../artifacts/liga2b-r1/screens/match-editor-mobile.png) |
| Rosters | [Team forms](../../artifacts/liga2b-r1/before/teams-desktop.png) | [Selected roster](../../artifacts/liga2b-r1/screens/teams-desktop.png) | [Team editor](../../artifacts/liga2b-r1/screens/team-edit-mobile.png) |
| Groups | [Group chips](../../artifacts/liga2b-r1/before/groups-desktop.png) | [Group composition](../../artifacts/liga2b-r1/screens/groups-desktop.png) | [Unassigned team](../../artifacts/liga2b-r1/screens/unassigned-mobile.png) |

## Production weight and maintainability

| Raw production output | Reviewed LIGA2B | R1 |
| --- | ---: | ---: |
| Initial raw | 373.81 kB | 374.41 kB |
| Initial estimated transfer | 103.94 kB | 104.78 kB |
| Workspace shell | 13.61 kB | 13.95 kB |
| Schedule | 17.66 kB | 23.39 kB |
| Roster | 9.39 kB | 16.53 kB |
| Settings | 10.73 kB | 10.95 kB |
| Live console | 18.85 kB | 19.08 kB |
| Platform accounts | 14.39 kB | 14.40 kB |

Angular keeps the administration routes lazy. The bundle table lists named files. Angular also emits shared lazy chunks. Direct ID lookup in the draft map removes a full record scan for each row's dirty check. Inventory below includes the shared components that replaced duplicated implementations. [Production output](../../artifacts/liga2b-r1/production.log)

| Representative source lengths | Reviewed LIGA2B | R1 |
| --- | ---: | ---: |
| `pages/admin/schedule-page.ts` | 262 | 325 |
| `pages/admin/roster-pages.ts` | 176 | 223 |
| `pages/admin/organization-panel.ts` | 169 | 178 |
| `pages/admin/admin-setup.ts` | 541 | 566 |
| `pages/admin/admin-users.ts` | 462 | 418 |
| `shared/select-field.ts` | 342 | 387 |
| `pages/login/login.ts` | 139 | 99 |

## Automated validation

| Check | Result |
| --- | --- |
| Backend Release build | Zero warnings and errors. [Build](../../artifacts/liga2b-r1/build.log) |
| Full backend suite | 162 passed with MySQL and benchmark enabled. [Complete run](../../artifacts/liga2b-r1/backend-serial.log) |
| Real MySQL and isolation | 43 passed in the MySQL filter and three passed in the organization filter. These are overlapping subsets of the full suite. [MySQL](../../artifacts/liga2b-r1/mysql.log) · [Organization](../../artifacts/liga2b-r1/isolation.log) |
| Frontend | 46 passed, including original assertions and new tests for stage grouping, player revisions and number-only registration. [Frontend](../../artifacts/liga2b-r1/frontend.log) |
| Angular | Development and production builds passed. [Development](../../artifacts/liga2b-r1/development.log) · [Production](../../artifacts/liga2b-r1/production.log) |
| Audits | Seven NuGet projects with transitive dependencies and the production npm tree reported zero known vulnerabilities. [NuGet](../../artifacts/liga2b-r1/nuget.log) · [npm](../../artifacts/liga2b-r1/npm-audit.log) |
| Release and recovery | Nine local release-protection tests passed on a freshly built candidate. Two recovery tests passed, including a real MySQL dump, restore and comparison. [Package](../../artifacts/liga2b-r1/package.log) · [Release](../../artifacts/liga2b-r1/release.log) · [Recovery](../../artifacts/liga2b-r1/recovery.log) |
| Browser | Updated local Angular/API scenario, screenshot checks and permission checks passed. [Browser](../../artifacts/liga2b-r1/browser.log) · [Gallery](../../artifacts/liga2b-r1/gallery.log) |

The first full run timed out in a WebSocket test while multiple MySQL test connections were waiting for the server-wide EF migration lock. That run was stopped. The fresh serial run and the separate organization run both passed the WebSocket case with the original assertions. Both disposable Compose projects were removed.

## Limitations and integration

Responsive and touch checks used Chromium emulation. Physical phones, Safari, Firefox and screen-reader sessions remain unverified. Timing includes local API, browser and test-driver overhead. Production-network latency was outside this review. Drafts remain in memory and a confirmed browser reload ends the editing session. The membership API's existing projection limits which account details the directory can display.

1. Review the local gallery and approve the desktop and phone layouts.
2. After owner acceptance, coordinate with the owner-provisioning session. In a separate integration worktree based on the then-current development tip, reconcile both sets of local changes.
3. Rerun the combined builds, frontend and backend suites, real MySQL, isolation, audits, release protections, recovery simulations and browser flows.
4. Obtain explicit staging authorization before pushing a deployment-triggering branch or deploying. The next commercial milestone remains LIGA4.

## Complete changed-file inventory

Relative to `aa9bd13`. Generated screenshots, the HTML gallery, logs, bundles and the disposable release candidate live under the ignored artifact directory.

- `docs/reviews/LIGA2B-R1-usability-refinement.md`
- `docs/reviews/LIGA2B-administration-workspace.md`
- `ligacup-web/src/app/app.ts`
- `ligacup-web/src/app/core/edit-drafts.ts`
- `ligacup-web/src/app/core/i18n/strings.ts`
- `ligacup-web/src/app/core/request-error.ts`
- `ligacup-web/src/app/pages/admin/admin-setup.ts`
- `ligacup-web/src/app/pages/admin/admin-users.ts`
- `ligacup-web/src/app/pages/admin/create-tournament.ts`
- `ligacup-web/src/app/pages/admin/live-console.ts`
- `ligacup-web/src/app/pages/admin/organization-panel.ts`
- `ligacup-web/src/app/pages/admin/organization-settings.ts`
- `ligacup-web/src/app/pages/admin/platform-organizations.ts`
- `ligacup-web/src/app/pages/admin/roster-editing.ts`
- `ligacup-web/src/app/pages/admin/roster-pages.ts`
- `ligacup-web/src/app/pages/admin/schedule-editing.ts`
- `ligacup-web/src/app/pages/admin/schedule-page.scss`
- `ligacup-web/src/app/pages/admin/schedule-page.ts`
- `ligacup-web/src/app/pages/admin/tournament-management.ts`
- `ligacup-web/src/app/pages/admin/tournament-settings.ts`
- `ligacup-web/src/app/pages/admin/tournament-workspace.scss`
- `ligacup-web/src/app/pages/admin/workspace-shell.ts`
- `ligacup-web/src/app/pages/admin/workspace.scss`
- `ligacup-web/src/app/pages/login/login.ts`
- `ligacup-web/src/app/shared/action-menu.ts`
- `ligacup-web/src/app/shared/confirm-dialog.ts`
- `ligacup-web/src/app/shared/confirmation.ts`
- `ligacup-web/src/app/shared/date-time-picker.ts`
- `ligacup-web/src/app/shared/language-button.ts`
- `ligacup-web/src/app/shared/password-input.ts`
- `ligacup-web/src/app/shared/select-field.ts`
- `ligacup-web/src/styles.scss`
- `ligacup-web/tests/organization.test.ts`
- `ligacup-web/tests/phase2.test.ts`
- `ligacup-web/tests/workspace.test.ts`
- `scripts/review-liga2b.py`
