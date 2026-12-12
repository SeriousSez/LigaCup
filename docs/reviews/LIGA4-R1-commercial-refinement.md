# LIGA4-R1 commercial presentation and UI refinement

**Approved by the owner · 12 December 2026**

[Open the interactive gallery](../../artifacts/liga4-r1/index.html) for 42 desktop and mobile captures. The **Before** links open the corresponding LIGA4 screens. All gallery events, accounts, contact details and films are synthetic. The two genuine recordings have a separate, authenticated local browser preview.

## Baseline and release status

Work continued on `codex/liga4-commercial` from implementation `e88107f` and review `3678244`. The initial R1 packaged candidate uses `1bfd5b5c009054f3df8a4bb994fa4425b01f82e7`. The branch retains the approved event, offering, competition and authorization model. R1 introduces no schema migration.

LIGA2B hosted acceptance passed on the same development baseline, `00250ddb970e691161ddb4fd482bd422b53f0fd2`. The permanent owner signed in. Six tournament graphs, nine fixtures and four previously recorded media digests passed preservation checks. The remote development branch still pointed to that commit at final inspection. The acceptance report and screenshots created in the primary worktree belong to that separate milestone. R1 ran locally. [LIGA2B release run](https://github.com/SeriousSez/LigaCup/actions/runs/48942820111) · [LIGA4 foundation](LIGA4-commercial-foundation.md)

## Public presentation

| Owner feedback | Implemented behavior |
| --- | --- |
| One event filled the row, archive cards had large gaps | A single shared card serves home and directory. Desktop uses three tracks, tablet two and mobile one. Each card stops growing at 27 rem and aligns to the top of its row. Commercial covers have a fixed 2.35:1 crop. Missing covers use the approved football-pitch SVG. Results-only cards omit the image and commercial terms. |
| A card for four categories resembled a price list | Cards show the date range, venue, short introduction, deduplicated age and format labels, overall availability, eligible price and detail link. At most six labels appear, with an additional count when needed. Full offering details live on the event page. |
| Historical results were difficult to distinguish | Compact cards show the recorded competition format and status, team count, date and available venue. The action reads “Se resultater” or “View results”. Existing slugs and individual match links remain valid after approved classification. |
| Filters were hard to scan | Upcoming is the default. In progress, past and all are directly selectable. Free text searches event, venue and address. The shared picker has a date-only mode with a localized placeholder. Picking a day produces a calendar date, closes the panel and compares events through their end against midnight in the visitor’s local timezone. The clear action resets inputs within the selected view. |
| Event detail read like configuration | The introduction places essential information alongside a bounded cover on desktop and a short cover on mobile. Category cards use “Rækker”, fee per team, maximum team capacity, relevant dates and explicit, color-distinguished availability. Repeated age/format tokens are omitted when already present in the category name. Contact actions use the configured enquiry recipients. The page explains that online entry is still pending. |

Multiple offering filters must match one published active offering. U9 and 8v8 cannot match a U9 5v5 and a separate U11 8v8. A published commercial event with no date and a draft sporting status appears in the all-events view. Recorded InProgress competitions stay in the in-progress view even after their date. An earlier-date note alerts visitors on the results card. Completed and archived competitions are historical. The application never changes sporting state from the date. [Mixed directory](../../artifacts/liga4-r1/all-events-desktop.png) · [Open date picker](../../artifacts/liga4-r1/date-only-mobile.png) · [Commercial detail](../../artifacts/liga4-r1/event-detail-mobile.png)

### Price and capacity rules

The displayed price is drawn from open offerings. When none are open, the summary can use offerings that open later, alongside that availability label. Within the selected state, one distinct price displays exactly. Different prices in one currency display “Fra” or “From” plus the lowest qualifying price. Multiple currencies display “Se rækkepriser” or “See category prices”. When only unavailable, closed or full categories exist the card omits the headline price. A closed cheap category cannot set the advertised starting price. Per-category detail still shows its own terms. Integer minor units, explicit currency and offering ownership are unchanged.

A positive capacity is the organizer’s maximum number of teams. Null means unspecified. Zero means the organizer has configured no places and is displayed as **Ikke tilgængelig / Unavailable** when the entry window has not expired or been closed manually. Manual closure and an expired deadline display Closed. No LIGA4-R1 calculation emits Full from zero capacity or infers registrations from sporting teams. LIGA5 should calculate remaining places from the maximum less confirmed registrations and unexpired holds, with atomic allocation, expiry, cancellation and idempotent retry. Only that booking model can establish a genuinely full category.

### Hero typography and language

The global heading rule allowed arbitrary word breaks, and viewport-based font sizing outgrew the half-width hero column. The text panel now uses inline-size containment, like the corrected login illustration. The headline scales with that panel’s **content** width and preserves padding and italic overhang. Danish uses three intentional lines, “Hvor”, “fodboldglæden” and “vinder”. English uses two phrases. Both keep the approved bold and italic treatment. The video and pitch artwork share the same text panel. At highly zoomed phone widths the navigation retains the crest and its accessible LigaCup name and makes room for the language and menu controls.

The public heading audit also covered event titles, editorial headings and card titles. Those allow regular word boundaries and a fallback for unusually long organizer-authored text. Danish and English localize application labels, fees, dates, status and the generated league table heading. Tournament names, category names, skill levels and free-form format descriptions remain as supplied by the organizer. There are no independent translated content fields. [Danish homepage](../../artifacts/liga4-r1/one-upcoming-desktop.png) · [English homepage](../../artifacts/liga4-r1/english-home-desktop.png) · [Danish mobile](../../artifacts/liga4-r1/one-upcoming-mobile.png) · [English mobile](../../artifacts/liga4-r1/english-home-mobile.png) · [Measured width and zoom matrix](../../artifacts/liga4-r1/typography.json)

## Shared controls and administration

- **Dropdowns.** The options panel previously had both horizontal edges pinned to its trigger, while the labels allowed arbitrary breaks. The shared panel now measures its content, stays at least as wide as the trigger, shifts horizontally inside the viewport and chooses the available vertical space. Large lists scroll. The trigger keeps its original size. The existing active option, disabled items, search, ARIA announcements, Escape and focus handling still use the same component. [Danish role selector](../../artifacts/liga4-r1/role-da-mobile.png) · [English role selector](../../artifacts/liga4-r1/role-en-desktop.png)
- **Action menus.** The primary Administration link appears once. Projected links and buttons have consistent leading alignment and hit areas, the destructive item has a divider, and the menu fits the viewport. Arrow keys, Home and End move among enabled actions. Escape returns focus to the trigger. Authorization and deletion confirmation still apply. [Open tournament menu](../../artifacts/liga4-r1/actions-mobile.png)
- **Focus outline.** The workspace content is a focusable main landmark. The mobile drawer directs focus there after navigation, the skip link can also focus it, and the global focus-visible rule drew a blue border around the entire region. The correction targets the noninteractive main landmark. Keyboard focus on buttons, links and disclosure summaries remains visible. The browser exercised settings, navigation, programmatic focus and expansion/collapse. [Settings](../../artifacts/liga4-r1/settings-desktop.png)
- **Publication checklist.** A compact shared section selector replaces the competing second navigation row. Completed and missing items lead to the relevant editor. Suggested cover and summary are optional. The publish button reflects the current form, including title, dates, active categories, amounts, capacity, registration windows and eligible enquiry contacts. Results-only mode drops the commercial requirements. Saved private preview, revision conflicts, membership checks and server validation continue to use the original protected endpoints. [Incomplete](../../artifacts/liga4-r1/missing-checklist-mobile.png) · [Ready](../../artifacts/liga4-r1/ready-checklist-desktop.png)
- **Match status and standings.** “LIVE · LIVE” came from the clock formatter’s empty fallback on a live match with tracking disabled. The match status now appears once, with a minute only when available. A separate issue made an archived competition look live whenever its SignalR connection was established. The header now shows actual competition status and identifies connectivity separately during active play. Mobile standings retain semantic table markup and every statistic. The local scroll region has a visible cue. Team names and points stay in view when extra columns scroll, and team names can wrap. The browser drove a touch swipe and checked that the page itself did not scroll horizontally. [Live tournament](../../artifacts/liga4-r1/live-desktop.png) · [Scrolled mobile standings](../../artifacts/liga4-r1/standings-mobile.png)

## Historical publication inventory and cutover

The offline ReleaseDb tool can produce a read-only JSON inventory before the commercial migration. It reports organization and activation, tournament ID, name, slug, existing URL, UTC date, recorded progress, team and match counts, finished matches, unique stored media references, current publication and a review proposal. The media count describes referenced covers, logos and embedded images. Physical byte verification remains part of the backup and hosted preservation check. An in-progress competition proposes ActiveCompetition. A completed or archived competition with finished matches can propose HistoricalResultsOnly. A sporting draft without matches proposes UnfinishedDraft. Inactive organizations, inconsistent states and other ambiguous cases require owner review.

For a local rehearsal, run the packaged tool against a copy of the database at the same path for both operations.

```powershell
dotnet LigaCup.ReleaseDb.dll inventory sqlite C:\Review\ligacup.db > inventory.json
# Review the exported inventory and save an explicitly approved copy.
dotnet LigaCup.ReleaseDb.dll reconcile sqlite C:\Review\ligacup.db approved.json
```

The owner fills in `approvedBy` and changes every row’s `decision` from `Review` to `PublishResultsOnly` or `KeepExisting`. Proposals never publish data. KeepExisting leaves the record as currently configured, including unclassified drafts. Review validates the target, full roster of IDs, organization, original URL/slug, activation and a fingerprint of relevant sporting and media data. A stale or incomplete plan is rejected. Reconciliation acquires the existing application writer lock, commits all new results-only listings in one transaction and skips a previously completed decision. Existing organizer-configured listings require the workspace for changes. IDs, slugs, graphs and source media are preserved.

**Authorized staging procedure**

1. Obtain separate authorization to run the read-only `inventory Staging` command with the existing verified-TLS staging connection. Review every row, including old legitimate URLs and synthetic records. No hosted database was queried during R1.
2. Install the owner-approved JSON as the staging environment secret `STAGING_PUBLICATION_PLAN`. For the first populated commercial upgrade the release preflight requires it, checks the decisions and binds the plan digest to the backup receipt. Use the existing encrypted backup and independent restore verification. Recheck the development tip and explicitly authorize the staging push and `APPROVED_MIGRATION=20261212064836_CommercialFoundation`. The local SQLite counterpart remains `20261212064814_CommercialFoundation`.
3. With the API still in maintenance, the release rechecks the approved plan, applies the schema and reconciles the results-only links **before** serving the new API. Then verify representative old tournament, match and media URLs inside the tester gate, a private draft 404, owner access, SignalR visibility and contact privacy. This avoids an additional per-tournament publishing outage.
4. A stale approval or conflicting listing stops the release. Preserve maintenance and the recovery receipt while investigating. Reconciliation can be rerun against the same approved state. If the schema already advanced, verify the migration history before taking another release action. For rollback, restore the verified native database snapshot with its matching previous application files and uploads, and repeat the preserved-link checks before reopening. Restoring database state alone would leave the previous public access behavior dependent on the deployed binary.

Local CLI rehearsal created one approved archive, returned zero additions on retry, restored its legacy URL to HTTP 200 and retained HTTP 404 for a private draft. Tests also exercised pre-organization and organization-era data, target mismatch, incomplete decisions, KeepExisting and stale fingerprints on SQLite and MySQL. The synthetic example has a disposable target identity. It cannot authorize staging. [Example inventory](../../artifacts/liga4-r1/inventory-rehearsal/inventory.json) · [Rehearsal result](../../artifacts/liga4-r1/inventory-rehearsal/result.json)

## Actual recordings and privacy

The owner explicitly authorized **internal local review of both recordings** during this refinement. Offline processing produced two silent full-length H.264 copies (36.1 seconds for 13 June and 32.1 seconds for 30 August), one 12-second 640 × 360 montage and three posters. The review cut uses June 16.9–22.9 seconds and August 22–28 seconds. The owner visually approved this montage and both dated film presentations for private local review. The originals were preserved. All derivatives live under the owner’s local application-data folder outside the repository and web roots.

A dedicated Edge window hosts the private preview on loopback. The API requires a release-bound tester cookie for the manifest, posters, films and range requests. The private development mode requires explicit loopback-only server bindings. The review browser restricts network requests to the local host. The owner can pause the montage, open each dated film on demand, and see the pitch fallback at small widths or with reduced motion. The actual-film session verified anonymous denial, authenticated partial reads, both complete video sources decoding, muted playback, pause/resume and reduced motion. Closing that dedicated window ends the session. A local launcher beside the private media can reopen it. The gallery and release candidate contain no identifiable capture. Protected staging review, public promotional use and music licensing require separate decisions.

### Final playback controls

The montage and both dated videos use one player with white Font Awesome play and pause icons. Hovering anywhere over a video reveals its control. Keyboard focus also reveals it, and touch controls stay visible. The montage control sits in the lower-right corner. Each dated video has a centered control and keeps its date above the poster. After a dated video starts, its native timeline and fullscreen controls remain available.

Edge checks covered hover away from the button, keyboard focus, Space and Enter, phone and tablet touch input, the translated action names and icon changes after pause, ending and replay. With reduced motion enabled, the montage uses the pitch artwork and the controls have no fade. Gallery captures use synthetic films. [Hero control](../../artifacts/liga4-r1/video-desktop.png) · [Dated videos on desktop](../../artifacts/liga4-r1/experience-desktop.png) · [Dated videos on mobile](../../artifacts/liga4-r1/experience-mobile.png)

## Validation

| Check | Result |
| --- | --- |
| Release build | All seven .NET projects compiled with zero warnings and zero errors. Angular production and development builds passed. |
| Backend with real MySQL | 164 passed, zero skipped. Includes organization isolation, migration, importer, command replay, concurrency and live/public restrictions. [Results](../../artifacts/liga4-r1/backend.trx) |
| SQLite | 153 passed. The 11 MySQL-only tests ran successfully in the full matrix. [Results](../../artifacts/liga4-r1/sqlite.trx) |
| Frontend | 49 passed, including eligible prices, multiple currencies and date/progress classification. |
| Browser | 42 refinement captures, 12 links to before views and 41 earlier LIGA4 regression captures. Checked short/long selected labels in both languages, searchable options, menu keyboard behavior, date-only selection, combined offering filters, ready/incomplete publication, mobile touch scrolling, permissions and playback. [R1 gallery](../../artifacts/liga4-r1/index.html) · [Legacy regression gallery](../../artifacts/liga4-r1/legacy-regression/index.html) |
| Typography | Both languages at 360, 390, 768, 1024, 1440, 1920 and 2560 px at real Edge zoom of 100%, 125% and 150%. All 42 combinations passed word-boundary, overhang and document-overflow assertions, with video available and the pitch fallback selected responsively. |
| Dependencies | All seven NuGet projects, including transitives, and the production npm tree reported zero known findings. The full npm tree contains the previously reviewed 14 moderate and one high development-tool finding. [Full npm audit](../../artifacts/liga4-r1/npm-audit.json) |
| Release and recovery | Nine candidate protection tests and two recovery tests passed. These include tamper and media exclusion, the approved plan digest across backup/apply, simulated staging and production file operations and a native MySQL dump, restore and comparison. Workflow lint passed. [Local candidate manifest](../../artifacts/liga4-r1/candidate/manifest.json) |
| Release restrictions | GitHub reported production disabled and the existing staging OrganizationFoundation approval. No R1 push, merge, hosted database change or deployment. [Read-only configuration check](../../artifacts/liga4-r1/release-switches.json) |

Browser validation used Edge on Windows with emulated mobile viewports and touch input. The gallery and candidate are local artifacts, excluded from Git. Actual booking, availability derived from reservations, payments and delivery remain future work.

## Owner sign-off

The owner approved the complete LIGA4-R1 local review at commit `8abe702`, including the commercial presentation, publication workflow and final playback controls. Footage approval covers the montage and both dated recordings in the private local preview.

A future staging release requires an owner-reviewed historical publication list, a public enquiry address and separate release authorization. The next development milestone is **LIGA5, Team Registration and Capacity Management**.

## Changed-file inventory

Relative to the original LIGA4 review checkpoint `3678244`.

### Publication, storage and server tests

- `LigaCup.API/Endpoints/CommercialEndpoints.cs`
- `LigaCup.API/Endpoints/ReviewMedia.cs`
- `LigaCup.API/Program.cs`
- `LigaCup.ApplicationService/Services/HistoricalPublication.cs`
- `LigaCup.Domain.Tests/CommercialTests.cs`
- `LigaCup.Domain.Tests/OrganizationMigrationTests.cs`
- `LigaCup.Domain/Entities/Commercial.cs`
- `LigaCup.ReleaseDb/Program.cs`
- `LigaCup.ReleaseDb/PublicationCommand.cs`

### Web application and frontend tests

- `ligacup-web/src/app/app.scss`
- `ligacup-web/src/app/core/commercial.ts`
- `ligacup-web/src/app/core/i18n/commercial.ts`
- `ligacup-web/src/app/pages/admin/commercial-editor.ts`
- `ligacup-web/src/app/pages/admin/tournament-management.ts`
- `ligacup-web/src/app/pages/admin/workspace.scss`
- `ligacup-web/src/app/pages/home/home.scss`
- `ligacup-web/src/app/pages/home/home.ts`
- `ligacup-web/src/app/pages/home/tournament-card.ts`
- `ligacup-web/src/app/pages/home/tournament-list.ts`
- `ligacup-web/src/app/pages/tournament/listing-detail.ts`
- `ligacup-web/src/app/pages/tournament/tournament.ts`
- `ligacup-web/src/app/shared/action-menu.ts`
- `ligacup-web/src/app/shared/date-time-picker.ts`
- `ligacup-web/src/app/shared/match-card.ts`
- `ligacup-web/src/app/shared/select-field.ts`
- `ligacup-web/src/app/shared/standings-table.ts`
- `ligacup-web/src/app/shared/video-player.ts`
- `ligacup-web/src/styles.scss`
- `ligacup-web/tests/redesign.test.ts`

### Release and browser review tools

- `.github/workflows/release.yml`
- `scripts/release/deploy.py`
- `scripts/release/test_release.py`
- `scripts/review-liga4-r1.py`
- `scripts/review-liga4.py`

### Review reports

- `docs/reviews/LIGA4-commercial-foundation.md`
- `docs/reviews/LIGA4-R1-commercial-refinement.md`
