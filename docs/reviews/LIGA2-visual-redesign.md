# LIGA2 visual redesign and brand foundation

**Local owner review, 12 December 2026.** The Angular application now opens on a bilingual football homepage. The tournament directory, public scoreboards, sign-in and organizer tools share a light visual system. The before/after gallery opens directly from the workstation. [Open the screenshot gallery](../../artifacts/liga2/index.html)

## Branch and scope

The implementation is uncommitted on `feature/ligacup-2.0`. Accepted application code at `27c3f3f` supplied the baseline. Local commit `1f16ec5` checkpoints only the outstanding LIGA3D hosted staging report. Its working copy and the independent review backup had SHA-256 `6F396B83544B37EF09B9C2EEFC8602B632C387CC8A5BDF43093EE1716DACEA83`. The branch is one local documentation commit ahead of its tracking branch. [Hosted staging report](LIGA3D-hosted-staging.md)

GitHub returned `PRODUCTION_ENABLED=false` during this review. Staging auto-deployment makes a development push a release action. Owner visual approval is the next gate. The production website was accessed once by a read-only HTML download for the SVG. All database writes, browser sign-ins, media uploads, candidate packaging and deployment simulations in this milestone used disposable local targets.

## Design and assets

| Token | Value | Use |
|---|---|---|
| Forest | `#123326` | Wordmark, pitch illustration, footer and live scoring panel |
| Lime | `#C6FA57` | Primary actions and pitch markers with dark lettering |
| Surface / paper | `#FFFFFF` / `#F5F6F2` | Navigation, cards, forms and page backgrounds |
| Text / supporting text | `#17221D` / `#526057` | Headlines, scores, explanatory text and metadata |
| Gold | `#D4AF37` | Existing crest and achievement palette |
| Success / warning / danger | `#246340` / `#805100` / `#AC273B` | Written confirmations, warnings and live/error states |
| Focus / control border | `#1660A5` / `#818A82` | Keyboard focus rings and input boundaries |

The heavy, italic homepage headline borrows the movement of the coming-soon wordmark. Body text uses the existing Inter/system stack with Segoe UI and Arial fallbacks. Tabular numerals keep scores aligned. Fluid gutters sit inside a 1280 px container. Cards use a 10 px radius, controls use 6 px, and the shadow is shallow. The shell and content use white and off-white, leaving forest concentrated in the illustration and selected high-contrast elements. The design adds zero font downloads or UI dependencies.

| Asset | Provenance and treatment |
|---|---|
| [Circular crest](../../ligacup-web/src/app/assets/liga-cup-logo.png) | Original owner asset, 59,084 bytes. Displayed alongside an italic text wordmark in the header and retained as the favicon. |
| [Football pitch](../../ligacup-web/public/assets/branding/football-pitch.svg) | 462-byte transparent SVG extracted from the original homepage HTML. The 640 × 900 viewBox and all six geometry elements and attributes were compared directly. CSS controls positioning, rotation, scale, opacity and mask. The hero uses CSS stripes and markers, and sign-in uses a cropped, faded treatment. [Original page](https://ligacupfodbold.dk/) |
| [Parking image](../../ligacup-web/src/app/assets/parking.png) | Existing tournament information asset. It is the only other raster file in the release's assets directory. |

## Public website

- The homepage leads with **Hvor fodboldglæden vinder** or **Where the joy of football wins**, a single directory action and a calendar populated from the public API. The calendar shows up to three dated tournaments from the visitor's current local day forward, ordered by start time. Completed and archived events stay in the directory. Missing dates produce an explicit empty calendar.
- The directory uses `/staevner/oversigt`. Its two segments avoid claiming a possible single-segment tournament slug. Cards expose names, known dates, progress, team and match counts, description and permitted venue links. Error, retry, loading and empty views are distinct.
- About and matchday sections describe the existing tournament experience. Contact directs tournament-specific enquiries to the organiser. The source page supplied no verified public address, telephone number or email. Private organization contact settings stay private.
- A sticky white header contains the crest, wordmark, language control and navigation. The phone menu opens over the page, exposes its expanded state, closes on Escape or navigation, and returns keyboard focus on Escape. Fragment links reach the About and Contact sections. Route titles and document language follow the active language.
- Standings expose points immediately after the team name. Full statistics remain available in a keyboard-focusable horizontal region. Live cards identify play with text, a clock and a score. Brackets stack on phones and scroll locally across wide layouts. Existing fixture sorting, scorer, rules, parking, match clock, SignalR subscription and public URLs continue through their existing components.

## Administration

The application sign-in pairs a focused form with the pitch artwork. The organizer workspace shows the selected organization and role on the overview and identifies the organization on nested admin pages. Organization settings, members, platform accounts, tournament creation and setup use the same surfaces, forms, selects, feedback and tables.

Setup puts the title and navigation above save guidance. Conflicts and recovery choices remain visible when they occur. Account confirmations use a dismissible status toast. The shared confirmation dialog uses native modal focus containment with Cancel initially focused. The live console highlights team names and scores in a forest panel with large touch controls. The data services, authorization guards, session handling, editing commands, revision checks, command receipts and database schema received no implementation changes.

## Desktop and mobile comparison

These are real Edge captures of the development builds using the local Release API, synthetic teams and disposable SQLite databases. Desktop uses 1440 × 960 and mobile uses 390 × 844. Some images capture the full page for scrolling review. The previous homepage doubled as its directory. The overview example shows a live match while the standings capture shows the table before kickoff. The local gallery and screenshots live under the ignored `artifacts/liga2` tree. They accompany this workstation review. [Open side-by-side comparison](../../artifacts/liga2/index.html)

| Screen | Before | LIGA2 |
|---|---|---|
| Homepage | [Desktop](../../artifacts/liga2/before/home-desktop.png) · [Mobile](../../artifacts/liga2/before/home-mobile.png) | [Desktop](../../artifacts/liga2/after/home-desktop.png) · [Mobile](../../artifacts/liga2/after/home-mobile.png) |
| Homepage with an empty calendar | [Desktop](../../artifacts/liga2/before/home-empty-desktop.png) · [Mobile](../../artifacts/liga2/before/home-empty-mobile.png) | [Desktop](../../artifacts/liga2/after/home-empty-desktop.png) · [Mobile](../../artifacts/liga2/after/home-empty-mobile.png) |
| Tournament directory | [Desktop](../../artifacts/liga2/before/home-desktop.png) · [Mobile](../../artifacts/liga2/before/home-mobile.png) | [Desktop](../../artifacts/liga2/after/directory-desktop.png) · [Mobile](../../artifacts/liga2/after/directory-mobile.png) |
| Empty directory | [Desktop](../../artifacts/liga2/before/home-empty-desktop.png) · [Mobile](../../artifacts/liga2/before/home-empty-mobile.png) | [Desktop](../../artifacts/liga2/after/directory-empty-desktop.png) · [Mobile](../../artifacts/liga2/after/directory-empty-mobile.png) |
| Public overview with a live fixture | [Desktop](../../artifacts/liga2/before/overview-desktop.png) · [Mobile](../../artifacts/liga2/before/overview-mobile.png) | [Desktop](../../artifacts/liga2/after/overview-desktop.png) · [Mobile](../../artifacts/liga2/after/overview-mobile.png) |
| Group standings | [Desktop](../../artifacts/liga2/before/standings-desktop.png) · [Mobile](../../artifacts/liga2/before/standings-mobile.png) | [Desktop](../../artifacts/liga2/after/standings-desktop.png) · [Mobile](../../artifacts/liga2/after/standings-mobile.png) |
| Match schedule | [Desktop](../../artifacts/liga2/before/schedule-desktop.png) · [Mobile](../../artifacts/liga2/before/schedule-mobile.png) | [Desktop](../../artifacts/liga2/after/schedule-desktop.png) · [Mobile](../../artifacts/liga2/after/schedule-mobile.png) |
| Knockout bracket | [Desktop](../../artifacts/liga2/before/bracket-desktop.png) · [Mobile](../../artifacts/liga2/before/bracket-mobile.png) | [Desktop](../../artifacts/liga2/after/bracket-desktop.png) · [Mobile](../../artifacts/liga2/after/bracket-mobile.png) |
| Sign-in | [Desktop](../../artifacts/liga2/before/login-desktop.png) · [Mobile](../../artifacts/liga2/before/login-mobile.png) | [Desktop](../../artifacts/liga2/after/login-desktop.png) · [Mobile](../../artifacts/liga2/after/login-mobile.png) |
| Administration overview | [Desktop](../../artifacts/liga2/before/admin-desktop.png) · [Mobile](../../artifacts/liga2/before/admin-mobile.png) | [Desktop](../../artifacts/liga2/after/admin-desktop.png) · [Mobile](../../artifacts/liga2/after/admin-mobile.png) |
| Tournament setup | [Desktop](../../artifacts/liga2/before/setup-desktop.png) · [Mobile](../../artifacts/liga2/before/setup-mobile.png) | [Desktop](../../artifacts/liga2/after/setup-desktop.png) · [Mobile](../../artifacts/liga2/after/setup-mobile.png) |
| Organization settings and membership | [Desktop](../../artifacts/liga2/before/organization-desktop.png) · [Mobile](../../artifacts/liga2/before/organization-mobile.png) | [Desktop](../../artifacts/liga2/after/organization-desktop.png) · [Mobile](../../artifacts/liga2/after/organization-mobile.png) |
| Platform organization and account management | [Desktop](../../artifacts/liga2/before/platform-desktop.png) · [Mobile](../../artifacts/liga2/before/platform-mobile.png) | [Desktop](../../artifacts/liga2/after/platform-desktop.png) · [Mobile](../../artifacts/liga2/after/platform-mobile.png) |
| Live console | [Desktop](../../artifacts/liga2/before/live-desktop.png) · [Mobile](../../artifacts/liga2/before/live-mobile.png) | [Desktop](../../artifacts/liga2/after/live-desktop.png) · [Mobile](../../artifacts/liga2/after/live-mobile.png) |

## Responsive design and accessibility

The browser harness visits 14 populated and empty views at 360, 390, 768, 1024, 1440 and 1920 px in both languages. All 168 page, width and language combinations passed the document-width checks, including long Danish and English team names. It exercises the skip link, mobile menu keyboard activation and dismissal, anchor navigation, the scrollable standings region, reduced-motion pulse, destructive-dialog cancellation and native focus placement. The menu, language control and primary directory action have a measured minimum 44 px hit height. Scores, statuses and qualifying places have textual or symbolic cues.

| Colour pair | Contrast |
|---|---:|
| Charcoal text on white | 16.37∶1 |
| Supporting text on off-white | 6.10∶1 |
| Forest text on lime | 11.27∶1 |
| Error text on white | 6.76∶1 |
| Blue focus indicator on white | 6.46∶1 |
| Form border on white | 3.56∶1 |

The review caught a Danish save action displaying in English, a points column that needed horizontal scrolling, and a notification dismiss button covered by the guide. The final screenshots and browser run include the corrections.

Coverage uses Chromium viewport emulation and keyboard interaction. Physical iOS/Android, assistive-technology listening tests and outdoor brightness were outside this local review.

## Performance

| Production build | Initial raw | Estimated transfer |
|---|---:|---:|
| Baseline at `27c3f3f` | 484.87 kB | 126.74 kB |
| LIGA2 | 374.76 kB | 104.21 kB |
| Reduction | 110.11 kB (22.7%) | 22.53 kB (17.8%) |

An intermediate build reached 506.38 kB raw. The root shell was eagerly loading the guide and its icon dependencies. The final implementation defers the guide to routes where it appears, bringing the initial total below baseline. The production initial warning budget remains 700 kB. The initial measure excludes lazy route chunks and image requests. The fallback uses the small shared SVG and CSS with no video downloads. [Final production output](../../artifacts/liga2/production.log)

## Validation

| Check | Result |
|---|---|
| Release build | All seven .NET projects built, 0 warnings and 0 errors. [Build log](../../artifacts/liga2/build.log) |
| Backend regressions | 150 passed and 11 opt-in cases skipped in the default run. All **161 passed with zero skips** in the full run with MySQL and benchmark enabled. [Default](../../artifacts/liga2/backend.log) · [Complete](../../artifacts/liga2/all-backend.log) |
| Real MySQL and organization isolation | 42 passed in the CI MySQL integration filter, including organization ownership, authorization and session cases. The separate migration run passed 7. These counts overlap with the full run. [MySQL](../../artifacts/liga2/mysql.log) · [Migrations](../../artifacts/liga2/migration.log) |
| Recovery | Both recovery tests passed, including a real restore and comparison across isolated MySQL servers. [Recovery log](../../artifacts/liga2/recovery.log) |
| Frontend | 38 tests passed, 0 failures and 0 skips. Added checks cover calendar date selection and ordering, bilingual copy coverage and public slug compatibility. [Frontend log](../../artifacts/liga2/frontend.log) |
| Browser | Separate owner and spectator sessions exercised language switching, sign-in, organization creation/selection and settings, account creation, tournament creation/editing, fixture generation, private editing controls and public links. A mobile-width console registered a score. The spectator received a SignalR WebSocket update and displayed 1–0 without navigation. A synthetic PNG uploaded through the rich-text editor rendered publicly with identical bytes. [Browser evidence](../../artifacts/liga2/browser-after.log) · [Baseline evidence](../../artifacts/liga2/browser-before.log) |
| Angular production | Passed with output hashing and existing budgets. Browser captures use the development API configuration for loopback. The production runtime host allowlist and separate tester-access gate retain their existing code. |
| Dependency audits | All seven .NET projects reported zero known vulnerable packages including transitive dependencies. Production npm audit reported zero. Full npm audit matched the existing reviewed development-tool baseline of 14 moderate and one high. [NuGet](../../artifacts/liga2/nuget.log) · [Full npm audit](../../artifacts/liga2/npm-audit.json) |
| Release protections | 9 tests passed on a fresh local candidate, including existing staging and production simulations plus a private-media exclusion test. The candidate archives contain 378 API files, 71 database-tool files and 33 frontend files. The only frontend assets are the crest, pitch SVG and existing parking image. This candidate is local test evidence. [Release log](../../artifacts/liga2/review-release.log) |

## Video review and deployment

The two original recordings are dated 13 June and 30 August 2026. They remain in the owner's Videos folder. There are no participant thumbnails, transcodes, media hostnames, video elements or footage paths in the running application. Git ignore rules cover MP4, M4V and private-media folders. Candidate creation and verification reject both extensions and private-media directory members in every archive. Screenshots use only synthetic tournament data.

**The video preview is pending.** Internal review rights, music rights and a separately provisioned access-protected media location have yet to be verified for this review. The pitch artwork therefore occupies the hero, and the matchday section provides the public experience content. No original video was passed to a third-party inspection service. A future staging preview needs authorization at the media origin on every request, including range requests, outside deployment-managed directories and production promotion. Once available, the proposed hero treatment is a 10–15 second muted loop with a pause control and a static reduced-motion/mobile fallback. The two dated original recordings would load on user request. Public promotional use requires separate owner approval.

## LIGA4 dependencies and limits

The current compatible public API returns every tournament, including drafts and archived records. Progress reflects play. The upcoming date filter selects a calendar view and grants no access rights. Synthetic names in these screenshots are review fixtures. The existing public model cannot distinguish publishable marketing inventory, registration availability or sales status.

LIGA4 needs server-enforced publication and sales visibility, registration opening and closing times, age/competition categories, capacity, fees, verified public organizer contacts and an enquiry destination. The existing competition date, slug and organization relationships can connect those records to the tournament. Registration, payment, confirmation and enquiry workflows remain subsequent milestones.

## Changed-file inventory

Inventory covers tracked modifications and new source, tests and documentation relative to the local LIGA3D report checkpoint. The screenshot gallery, screenshots, build outputs, evidence logs and baseline copy are workstation-only review artifacts. The standalone LIGA3D report was the sole file in the preceding checkpoint.

33 paths.

- `.gitignore`
- `docs/reviews/LIGA2-visual-redesign.md`
- `ligacup-web/public/assets/branding/football-pitch.svg`
- `ligacup-web/src/app/app.config.ts`
- `ligacup-web/src/app/app.routes.ts`
- `ligacup-web/src/app/app.scss`
- `ligacup-web/src/app/app.ts`
- `ligacup-web/src/app/core/i18n/strings.ts`
- `ligacup-web/src/app/pages/admin/admin-home.ts`
- `ligacup-web/src/app/pages/admin/admin-setup.ts`
- `ligacup-web/src/app/pages/admin/admin-users.ts`
- `ligacup-web/src/app/pages/admin/live-console.ts`
- `ligacup-web/src/app/pages/admin/organization-panel.ts`
- `ligacup-web/src/app/pages/home/directory.ts`
- `ligacup-web/src/app/pages/home/home.scss`
- `ligacup-web/src/app/pages/home/home.ts`
- `ligacup-web/src/app/pages/home/tournament-list.ts`
- `ligacup-web/src/app/pages/login/login.ts`
- `ligacup-web/src/app/pages/match/match-detail.ts`
- `ligacup-web/src/app/pages/tournament/tournament.ts`
- `ligacup-web/src/app/shared/admin-guide.ts`
- `ligacup-web/src/app/shared/confirm-dialog.ts`
- `ligacup-web/src/app/shared/date-time-picker.ts`
- `ligacup-web/src/app/shared/match-card.ts`
- `ligacup-web/src/app/shared/select-field.ts`
- `ligacup-web/src/app/shared/standings-table.ts`
- `ligacup-web/src/app/shared/status-toast.ts`
- `ligacup-web/src/index.html`
- `ligacup-web/src/styles.scss`
- `ligacup-web/tests/redesign.test.ts`
- `scripts/release/bundle.py`
- `scripts/release/test_release.py`
- `scripts/review-liga2.py`
