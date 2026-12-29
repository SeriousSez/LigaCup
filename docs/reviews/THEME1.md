# THEME1 · Brand identity and colour refinement

**Local review for the owner and brother · 29 December 2026 UTC**

[Compare before and after](THEME1-gallery/index.html) · [Mobile layouts](THEME1-gallery/index.html#mobile) · [Match day](THEME1-gallery/index.html#matches) · [Guides](THEME1-gallery/index.html#guides) · [Roadmap](../backlog.md)

The public homepage now opens on a continuous forest-green pitch. Tournament dates and scores stand out on shorter green banners. Participant and administration screens retain light working areas. The two independent recovery states use the same forest glow. The local implementation is `f0b6409` plus the match-day contrast correction `e48cc07557e17376cdc085675ccdecb089159466`.

**Decision requested** · Compare the green-to-light balance, the readability of team names and prices, the dark account trigger and the distinction between an update and an unexpected failure. The gallery opens locally with Danish and English captions. Select an image for its original size. The comparisons use actual Edge renders of the accepted ACCESS1 build and THEME1 with disposable fictional data. The header views show the top of the original home captures. The maintenance comparison reuses the [POLISH1 original](POLISH1-gallery/maintenance-da.jpg). Browser fixtures represent different roles and test switches. They do not establish hosted acceptance.

## Starting point and boundaries

The branch `feature/ligacup-2.0` started at `dd0c6ef`, four commits ahead of its local tracking reference. The owner accepted [POLISH1](POLISH1.md) (`a745b9d`, `8eabffa`) and [ACCESS1](ACCESS1.md) (`01d3c64`, `dd0c6ef`) locally. Both are still awaiting integration. The [last installed record](LIGA5-GUIDES-INT.md) and retained component receipt identify both staging components as `1dddbcabf0b7136d86413d4dd09520907a611d81-52605506435-1`. No new host inventory was requested. Existing unrelated edits and untracked evidence remain separate.

The only live site inspection was a read of the public coming-soon HTML. All changes and rehearsals were local. No push, staging integration, production change, IIS or DNS change, hosted account operation, credential request, external email, real payment or infrastructure work occurred. There is no new dependency, asset, permission, API, database or sporting change.

## Production identity audit

The [production coming-soon page](https://ligacupfodbold.dk/) returned HTTP 200. Its HTML contained the CSS and SVG directly. The values below come from that source. The existing [pitch SVG](../../ligacup-web/public/assets/branding/football-pitch.svg) has the same 640 × 900 geometry, areas, arcs and centre circle.

| Element | Values observed in the public source |
| --- | --- |
| Canvas and lighting | Body and theme colour `#102b20`. A fixed layer uses `radial-gradient(ellipse at 95% 45%, #285d36 0, transparent 58%)`. There is no flat sage working surface on the holding page. |
| Text and rules | Main `#f5f7ef`, paragraph `#c3d0c6`, language `#c2d0c6`, footer `#a6b8ad`. Footer line `#ffffff20`, selector and status lines `#ffffff30`. |
| Accent and pitch | `#c6fa57` on the second heading line, CUP, label, active language, dot and short rule. Dot halo `#c6fa5720`. Pitch stroke `#d7ffae`, width 3, rotated −18°, 65% wide, right −7%, opacity .16, mask fading to solid at 38%. At 600 px and below it becomes 115% wide, right −45%, opacity .11. |
| Type and wordmark | Arial, Helvetica, sans-serif. Italic uppercase 900 at 29 px with −1.7 px tracking. The 9 px upright subline has 4 px tracking. Heading 900 at clamp(54 px, 9vw, 116 px), .91 line height and −.065em tracking. Mobile clamp(50 px, 12vw, 76 px). Body 17–21 px at 1.6. |
| Controls | The source has two language buttons with 12 px bold Arial, 9 × 13 px padding and 24 px corners. Transparent resting fill, lime active fill, forest ink, white 2 px focus with a 3 px offset. The outer pill has 4 px padding and gap. There is no separate commercial action on this page. |
| Composition | Full-height flex column, 1200 px maximum, 6% horizontal inset. Header and footer use 30 px vertical padding, 24 px on mobile. Main uses 70/100 px vertical spacing, 55/70 px on mobile. Copy is limited to 740 px and paragraphs to 500 px. Footer is a 12 px split row with a fine top rule and mobile wrapping. |

## Application audit and implementation

The [LIGA2 foundation](LIGA2-visual-redesign.md), [administration](LIGA2B-administration-workspace.md), [usability refinements](LIGA2B-R1-usability-refinement.md) and [interaction contract](LIGA2C-interaction-consistency.md) established the light workspace and action hierarchy. [LIGA8](LIGA8-INT.md) and [LIGA9-R1](LIGA9-R1.md) established the match-day constraints.

| Before | Where the change belongs |
| --- | --- |
| The global system already had forest `#123326`, lime `#c6fa57`, paper `#f5f6f2`, ink `#17221d`, muted `#526057` and accent `#286044`. White shell backgrounds and independent muted greens often hid the brand. | [Global styles](../../ligacup-web/src/styles.scss) own the palette, banner, brand bar, buttons, fields, tables, feedback, focus, reduced motion and responsive help clearance. Use the existing [action mixins](../../ligacup-web/src/_action-states.scss) for interactive states. |
| The home text sat on white beside a separate striped green block. The old stripes used `#234b39` and `#29543f`. Sign-in, access and cards each drew their own green field. | [Homepage](../../ligacup-web/src/app/pages/home/home.scss) spans the viewport around the existing content width. One glow joins the copy to the masked pitch. Keep the approved slogan, graphic, three desktop markers and optional media slot. A quieter pitch sits behind mobile copy. Sage discovery, light cards, editorial copy, a dark contact panel and the footer follow. |
| Public and admin headers were white. The trigger had dark text, a pale avatar and a near-white hover. Hardcoded light menu styles leaked through a simple header colour change. | [Public shell](../../ligacup-web/src/app/app.scss) and [workspace](../../ligacup-web/src/app/pages/admin/workspace.scss) share the dark bar and language treatment. White and lime wordmark, official crest, underlined current language, lime initials, pale chevron and translucent hover. The [disclosure](../../ligacup-web/src/app/shared/action-menu.ts) and [account panel](../../ligacup-web/src/app/shared/account-menu.scss) keep the accepted keyboard and dismissal paths. The panel stays light. |
| Directory and event headings lacked separation. The live badge depended on the underlying background. Some table headers and chosen teams were difficult to distinguish. | Use `.event-banner` for directory, event, spectator and match headings. Keep light filters, category and price cards, signed-up teams, match cards, standings and knockout rounds. Use the gradient only behind the fallback pitch, never over a supplied photo. Keep labels for availability, fees, live, stopped, interval, scheduled and final states. Live updates have pale mint or amber text on the banner. |
| Native inputs and the date and select triggers shared a border. Checkout repeated local greys and blue outlines. Disabled ink `#9ca59e` on `#e9ece8` was faint. | Preserve white fields, labelled options, notices, the simulation banner, method logos, totals, retry, receipt and status text. Use shared borders, dark checked markers and focus. Dialogs, drawers, popovers, pagination, empty states and account recovery keep their existing controls and semantics. |
| Participant navigation was already dark and selected in lime. Admin sidebars and panels were uniformly white. | Keep that participant navigation on sage with white cards. Use a forest admin bar, light sidebar, green icons, selected tint and inset edge. Statistics use dark green numerals. Shared shell styles cover organization, event, staff, owner directory and platform tools. Do not apply a decorative gradient to tables or to match controls. |
| Guide cards, progress, tooltip and overlay used the existing palette. The broad scrim shadow partly covered the lime ring. | [Guide styles](../../ligacup-web/src/app/shared/admin-guide.scss) put the 3 px lime shadow in front of the 58% scrim with a 2 px forest inner edge. The light dialog retains scrollable text, controls and completion labels. No changes to targets, progress keys, translations or recommendations. |
| Maintenance and startup failure shared independent off-white CSS and a pale pitch. | [Entry document](../../ligacup-web/src/index.html) keeps the inline illustration and local system type. Its separate embedded CSS mirrors the exact glow, dark pitch, off-white heading, lime state and retry, muted explanation and pill selector. The existing [standalone builder](../../scripts/release/maintenance.py) embeds the crest. It still needs no Angular asset or API to render. Only presentation and the browser theme colour changed. |

## Token reference

Use the existing custom properties in new components. Select a surface first, then its corresponding ink and interactive state. Keep status meaning in text, icons or accessible attributes. The palette below supersedes the earlier numerical examples for the same action classes.

| Properties | Values | Intended use |
| --- | --- | --- |
| `--forest`, `--pitch`, `--lime`, `--gold` | `#102b20`, `#285d36`, `#c6fa57`, `#d4af37` | Primary dark brand, secondary green glow, accent, existing achievement gold |
| `--brand-gradient` | `radial-gradient(ellipse at 95% 45%, var(--pitch), transparent 58%) var(--forest)` | Brand areas and fallback artwork |
| `--on-forest`, `--muted-on-forest` | `#f5f7ef`, `#c3d0c6` | Dark-surface text and supporting copy |
| `--line-on-forest`, `--hover-on-forest` | `#ffffff30`, `#ffffff17` | Decorative separators and hover fill |
| `--paper`, `--workspace` | `#e6efe5`, `#f0f5f0` | Public and participant canvas, lighter administration canvas |
| `--surface`, `--surface-raised`, `--surface-line` | `#fff`, `#eff5ee`, `#c6d6c9` | Cards and form fields, tinted layers and table headings, quiet separators |
| `--shadow` | `0 3px 12px rgb(16 43 32 / 7%)` | Card elevation. Keep ordinary working panels flat. |
| `--text`, `--text-muted`, `--accent` | `#17221d`, `#475c50`, `#185638` | Light-surface body, supporting text and links or selection markers |
| `--selected`, `--hover`, `--accent-strong` | `#d7ebd8`, `#eaf3ea`, `var(--lime)` | Selected navigation and followed team, hover, strong selected fill |
| `--control-line`, `--outlined-line`, `--focus-ring` | `#70867a`, `#45715a`, `#135fa0` | Field, outlined action and light-surface focus. Use white focus on forest. |
| `--disabled-ink`, `--disabled-fill`, `--disabled-line` | `#56655b`, `#e2e8e2`, `#a3b2a7` | Native unavailable controls. The helper scope retains `#526057`, `#e9ece8` and `#c9cfc9`. |
| `--success`, `--warning`, `--danger`, `--info` | `#21643b`, `#805100`, `#ac273b`, `#175981` | Confirmations, cautions, errors or destructive choices, information. `--warn` remains an alias. Live badge fill `#ffe8ec`. Inverse connection inks `#bcf6cb` and `#ffda84`. |

Use `.primary` for the main decision, lime with forest ink and a green boundary on light surfaces. Use `.secondary` for a forest alternative with white ink and a light edge when placed on forest. Use `.outlined` for supporting commands, `.neutral` for dismissal and `.danger` for consequential actions. Keep links as links and provide a name for icon-only buttons. Hover and press mix 7% and 16% ink respectively into the fill. Press also adds an inset edge. Preserve native disabled, busy spinner and focus semantics. Never signal account, payment, waiting-list or connection state with colour alone.

**Design choices awaiting approval** · The sage surfaces, darker link green, higher contrast control edges, slightly looser slogan tracking, stronger desktop pitch lines and tinted selected rows are application choices. The holding page supplies no form or table palette. Its faint .16 pitch becomes .42 on desktop to keep the existing field and markers visible, with a mobile fade. The app keeps its existing system/Segoe UI type stack, single language toggle, tap sizes, crest and navigation. The holding page has a text-only wordmark and two language buttons. The recovery screen retains two controls and its accepted centered layout. The controller keeps its compact light layout and high-contrast controls.

## Contrast and responsive checks

Calculated using sRGB relative luminance and (lighter + 0.05) / (darker + 0.05). The gradient checks include its brightest solid endpoint. Ratios are rounded to two decimals. The measurements describe representative colour pairs, not a formal accessibility certification.

| Pair | Ratio |
| --- | ---: |
| Off-white on forest / on pitch green | 14.00 / 7.17 |
| White on forest / on pitch green | 15.12 / 7.75 |
| Muted light text on forest / on pitch green | 9.48 / 4.86 |
| Lime on forest / on pitch green | 12.40 / 6.35 |
| Lime on white | **1.22**, unsuitable for text or an isolated indicator |
| Dark ink on white / muted ink on sage / green links on sage | 16.37 / 6.12 / 7.35 |
| Forest on selected sage / lime scoring and retry buttons | 12.07 / 12.40 |
| Disabled labels on disabled fill, shared / helper | 4.95 / 5.56 |
| Field border against white / sage | 3.90 / 3.32 |
| Primary outline against lime / sage | 4.57 / 4.74 |
| Blue focus against white / sage | 6.62 / 5.62 |
| White focus against forest / two-tone guide edges | 15.12 / 12.40 |
| Success and warning on white / danger on live tint / info on raised surface | 7.12 / 6.79 / 5.79 / 6.82 |
| Connected and reconnecting text on brightest banner green | 6.34 / 5.76 |

The ordinary text target was 4.5 to 1, large text and relevant control boundaries 3 to 1. Decorative rules and shadows are separate from required indicators. The bright goal labels retain the dark ink. The unchanged helper test checks names, focus, visibility, alignment, numeric wrapping and control heights.

Local Edge 159.0.4402.78 covered **320 × 568, 360 × 640, 375 × 667, 390 × 844, 768 × 1024, 1366 × 768 and 1920 × 1080**. Home, menu, discovery, tournament, registration and administration checks also rotated through 1024 × 768 and 844 × 390. The English and Danish slogan lines fit after reflow. The directory, light forms and checkout kept their actions in bounds. Table and knockout scroll areas stay local to their panels. Both header menus retained accessible controls and the dropdown stayed inside the viewport. Secondary checks at five sizes covered both about and contact routes, sign-in, signup, forgotten password and verification. Hover, active and keyboard focus were sampled on the optimized hero. All 36 gallery links (34 distinct captures) decoded. Both languages and all three comparison modes passed at nine sizes.

## Payload

Raw byte counts use the retained ACCESS1 optimized build and the optimized build of `e48cc07`, with source maps off. Both initial lists contain 24 JavaScript files and one stylesheet. Lazy routes and deferred guides remain separate.

| Measurement | Before | THEME1 | Change |
| --- | ---: | ---: | ---: |
| Initial JavaScript | 597,657 | 598,036 | +379 |
| Initial CSS | 12,213 | 13,964 | +1,751 |
| Combined initial | 609,870 | 612,000 | +2,130 |
| Optimized index before packaging | 19,076 | 19,284 | +208 |
| Complete optimized browser folder | 2,448,538 | 2,454,108 | +5,570 |
| Packaged home, unique static assets plus entry | 918,468 | 922,440 | +3,972 |
| Standalone page with identical test release identifier | 94,150 | 94,357 | +207 |
| Official crest / pitch SVG | 59,084 / 462 | 59,084 / 462 | 0 |

Angular estimated 168.92 → 169.36 kB initial transfer. In the isolated startup simulator Edge requested 42 distinct local static paths in each populated home run. The totals count each once plus the embedded entry (97,696 → 98,188 bytes), excluding dynamic responses, headers and duplicate crest requests. First contentful paint measured 1,228 and 388 ms respectively in two single local loads with concurrent testing. These are observations only. They cannot establish a speedup or hosted performance. SHA-256 matched across builds for the [original crest](../../ligacup-web/src/app/assets/liga-cup-logo.png) (`f52dbf4ed6e14d7b87f452df6aee64774a529fbcdfd32a66be5aab30c9e74dc0`) and pitch (`5b8da1965ca603b1dcaec7b09276934c9d5ba17db5dbc29b44ee3fb75cbdc4d2`).

## Local validation

The rows overlap. They count separate runs and should not be added together. The final client and package checks use `e48cc07`. The backend projects were unchanged since ACCESS1. The portable and focused MySQL tests used the same retained Release binaries as the browser fixtures.

| Check | Result and coverage |
| --- | --- |
| Angular | 126 passed, 0 failed or skipped. Development and production builds passed. Includes catalogue integrity, permissions, route and progress tests. |
| [Theme rehearsal](../../scripts/review-theme1.py) | Both languages at nine sizes passed. Checks computed brand colours, headline line bounds, menu containment, primary and disabled contrast, selected period, search boundary and focus. |
| [Interactive guides](../interactive-guides.md) | 43 guides, 98 bilingual steps. 86 tour cases with 196 step visits and 126 entry checks passed. Populated waiting list and recommended sequence passed independently. Checked prerequisites, search, close and previous/next, completion, role loss, focus return, target visibility and absence of unintended writes. Retained the 12-lesson owner sequence with existing permission filters. |
| Tablet resize | The guide rehearsal included landscape-to-portrait 1024 × 768 → 768 × 1024 in the library and highlighted dialogs, using the existing stable-frame, focus and containment assertions. The score guide also covered 844 × 390. The earlier tablet failure did not recur locally. Recheck hosted rotation and device keyboards. |
| [Account menu](../../scripts/review-polish1.py) and [ACCESS1](../../scripts/review-access1.py) | Passed. Participant, helper, mixed duties, viewer, manager, administrator, owner and platform combinations, active indication, long names, keyboard, dismissal, help and logout. Verified scoped owner search, paging, staff and user details in both languages, verification, managed teams, paid simulation, invitation replay and denied direct access. No participant creation shortcut, unauthorized admin link or added directory action. |
| [Recovery](../../scripts/review-polish1-recovery.py) | Passed standalone, packaged startup, missing bundles, invalid or incompatible configuration/readiness, API failure, actual repeated initialization fault, manual retry, offline/online, backoff, visibility, language, simulated fresh and expired gates, original QR return and proof checks. Seven viewport sizes including 375 × 667. The local interceptor modelled hosting with external DNS blocked. The unchanged script owns the bounded retries and watchdog. |
| [Spectator](../../scripts/review-liga8.py) | Passed QR PNG/SVG/PDF, sharing interception, team, category, pitch, schedule, live score and clock, reconnect, groups, knockout, placement, large bracket, renamed slug and withdrawal. No unexpected Google requests. |
| [Match day](../../scripts/review-liga9.py) | Passed invitation, separate assignments, denial, score and correction, reduced motion, completion, offline reconciliation, retry, revocation, public frames, bracket progression and sporting audit. At 320 × 568 both scoring controls ended at y=443 with standard names and y=500 in the long-name and stress cases. Minimum tested goal height was 64 px. |
| Portable backend | 346 passed, 0 failed, 11 conditional skips out of 357 using CI's `LegacyImport!=true` filter. This excludes 12 legacy cases from the earlier 369-test count. Skips were five migration tests, one contact upgrade, two MySQL transactions, readiness, load and live Stripe. |
| Isolated MySQL | 5 current migration tests and 8 focused authorization/organization/staging tests passed with no skips. Disposable loopback database, serialized collections and cached image. The full MySQL application suite remains due on the exact combined release. |
| Release and recovery | 21 planner tests passed separately. All 57 release tests passed without skips against the verified package, including planner coverage, operation ordering, protected transport simulation, rollback and a network-disabled native MySQL dump, restore and canonical re-dump. |

**All 16 existing browser suites passed on final attempts.** The LIGA8 and LIGA9 results above belong to this set. The other journeys cover LIGA5 discovery, R2B, A, B, C, C-R1, accounts and verification, plus LIGA6 A, B1, B2, B3, C and E. These exercise tournament creation, categories, sites and pitches, registration management, waiting lists, fees, guest and signed-in paths, checkout, provider HTTP fixtures, refunds, captured mail and enquiries. They shared one development build per revision and used isolated SQLite sessions and local Edge. Disposable suite captures stayed separate from the canonical gallery. There were no live provider calls or deliveries.

### Findings and reruns

* A first layout sample read the previous container width immediately after resizing. The revised spacing preserves both translations. The final rehearsal measures actual text ranges after reflow, including mobile landscape. No document overflow was observed in the checked layouts.
* The first LIGA9 run identified an actual difference in disabled colours. The isolated controller correction restored the accepted pair without changing the LIGA9 assertion. One subsequent run sampled the scoring animation during reduced motion. A fresh run logged no animation, zero active effects and the requested reduced-motion setting and passed the same assertion.
* One discovery run dismissed the drawer when closing the nested selector with Escape. The same test passed on a fresh run. The issue did not reproduce consistently. Recheck the nested Escape path during integration.
* Forced software rendering produced 71 differing pixels along the curved language and menu borders in the 390 px sticky-header comparison. The header remained at y=0. Waiting for all fonts and transitions alone did not resolve the pixel comparison. Edge's default renderer passed the original pixel-for-pixel assertions and all 29 registration captures. No image tolerance was added.
* The sandbox blocked the first Edge launch. The permitted local reruns used the installed browser. Older rehearsals used output redirection and the existing mounted-field and settled-layout waits. No application role, permission, business assertion or historical gallery was altered to obtain a pass.

### Reproduction and package evidence

Use an isolated output directory under `artifacts/transient/THEME1/`. The final local root is `verified`. From `ligacup-web`, use the installed CLI to build with `--configuration development --source-map=false` and `--configuration production --source-map=false`, with output paths ending in `candidate` and `production` respectively. Use fresh destinations for a changed revision. Run `npm test` from the web project. For Python Playwright and Edge set `LIGACUP_REVIEW_OUTPUT` to the chosen root, `LIGACUP_REVIEW_API_DLL` to the current Release API DLL and `LIGACUP_REVIEW_WEB_DIST` to `candidate/browser`. Run the following separately from the repository root.

```powershell
python -B scripts/review-theme1.py
python -B scripts/review-polish1.py
python -B scripts/review-polish1-recovery.py
python -B scripts/review-liga5-guides.py --all
python -B scripts/review-liga5-guides.py --entry-points
python -B scripts/review-liga5-guides.py --sequence
python -B scripts/review-liga5-guides.py --queue
python -B -m unittest discover -s scripts/release -p test_planner.py -v
```

The retained local `verified/ops` runners redirect legacy paths, including ACCESS1's hardcoded build, to the candidate. Keep older outputs and the canonical gallery intact. Use a disposable capture target for any new review. The optimized payload probe reused the recovery simulator. The [release procedure](../deployment.md) remains authoritative for protected work.

The real planner compared `e48cc07` with the last retained component receipt and selected **full** with no pending migration. Changes include ACCESS1 authorization and POLISH1 operational files. The locally verified package had 115 non-entry web assets, API and ReleaseDb archives, the same ordered 18 MySQL migrations and .NET and ASP.NET Core 10.0.16. Local suffix `-9010-1`. Manifest SHA-256 `873933fdc51c99f2959e96e731972139d05eea6209e5b31356fd9eca2f61b0c2`. This was a temporary verification package. The retained manifest and plan do not constitute an installation receipt.

Offline verification matched 457 installed npm versions to the lock, 105 optional absences, 15 reviewed development names and 107 cached NuGet packages across seven projects. The offline npm tree resolved. The earlier LIGA9-INT result recorded zero npm production and NuGet findings, ten moderate and one high npm development advisories. Those findings are historical. No fresh online audit ran and no private package information was submitted. Obtain fresh results through authorized CI.

## Combined staging handoff

**POLISH1 + ACCESS1 + THEME1-INT · Combined Protected Staging Integration** is a future decision.

1. Record both visual decisions, then obtain explicit authorization for the exact revision, push, protected inventory and a quiet event-safe window. Recheck the installed web/API pair, compatibility, signed evidence, active sessions, data, uploads, migration history, backups and recovery capabilities. Stop on drift or missing evidence.
2. Run the combined regression suite, **full MySQL application suite against that exact release**, migration checks, authorization and privacy matrix and fresh authorized dependency audits. Verify the extra active staging owner's identity and purpose and the final owner roster before introducing real participant data. Review directory use, auditing needs, privacy notices, retention and children's data minimization.
3. Recalculate the protected plan against the actual installed components. Prefer one window only if compatibility, business preservation and recovery permit it. Do not force web-only mode. Keep payment simulation, email and guest recovery restrictions and the write-freeze warning threshold.
4. Qualify the initial holding entry, hosted ASPX GET and HEAD, HTTP 503, Retry-After 30, no-store, noindex, UTF-8 and matching body. The ordinary static visitor rewrite still returns HTTP 200. Verify anonymous, authorized and expired password gates, the original QR URL and a safe return after readiness. Keep the two failure states distinct. Entry delivery and JavaScript are prerequisites. No recovery screen can cover a first offline visit or a missing web server.
5. Confirm the final receipt, component identities, business data, uploads, workers and exact 18-migration history with zero pending. Recheck public and participant headers, role-aware menu, restricted tournament creation, owner directory, staff, all guide launchers, tablet resize and both languages. Obtain hosted practical acceptance from both reviewers separately.

Keep physical phones, outdoor readability, printed QR, native sharing, locking and background recovery, hosted capacity, event-day restrictions and full rehearsal on the [production qualification checklist](../production-qualification.md). Commercial rights and media, legal and accounting terms, merchant onboarding and CVR, Stripe webhooks, Vipps capture and refunds, financial discrepancies, capture timing and production activation remain separate. So do transactional and invitation mail, guest recovery, unattended scheduling, monitoring, failure notification, key custody, retention and deliverability. No external organizer onboarding or hosting redesign is included.

## STORAGE-R1 closeout

**Pending owner and brother review · 29 December 2026 UTC** · [Ownership and retention record](../storage/records/THEME1.json) · [File inventory with totals](../storage/records/THEME1.inventory.jsonl) · [Canonical gallery](THEME1-gallery/index.html)

The development maintainer ran `python -B scripts/storage_retention.py` before editing and `python -B scripts/storage_retention.py --closeout THEME1` after the local runs. The latter scanned 58,659 files. All 834 THEME1 artifact files are covered by 132 scopes, with zero empty scopes and zero skipped links.

| Measurement | Bytes |
| --- | ---: |
| Initial repository artifact tree | 18,228,200,633 |
| Closing repository artifact tree | 18,253,580,660 |
| Legacy paths | 14,360,189,910 |
| Transient paths | 3,893,390,750 |
| THEME1 scope and net growth | 25,380,027 |
| Review budget | 8,000,000,000 |
| Existing budget excess at closeout | 10,253,580,660 |
| Development drive free at closeout | 95,427,092,480 |
| Eligible for cleanup review | 0 |
| Permanent gallery outside the artifact tree | 2,530,689 |

Growth was approximately 0.14%, below both growth thresholds. The existing budget breach and 75–100 GB free-space band still require a retention review. Prioritize a read-only review of the 14.36 GB of legacy paths by owner, dependency and protected status before older transient builds and test outputs. The free-space band did not change. There was no cleanup, scheduling or transfer to another drive.

The initial layout, first implementation (`final`) and corrected (`verified`) builds remain held for reproduction. Browser tests reused the installed Edge, Python packages, web dependencies and ACCESS1 Release backend. Packaging isolated the publish intermediates to verify the exact target runtime and commit. Database and release fixtures used process-scoped temporary storage. No additional archive or database copy was retained. Both manifests and plans remain tied to their receipts and migration history.

All scopes remain held and unsuperseded. After acceptance, identify superseded builds and apply at least seven days from the decision, and fourteen days to any superseded screens. Completed traces and validated tooling have an earliest review date of 5 January 2027. Resolved failure traces wait until 28 January 2027. Rendering and intermittent interaction traces remain open without expiry. Keep canonical evidence, recovery points, active sessions, original assets, environments, fixtures and source changes intact. Expiry only starts review. Revalidate exact paths and dependencies and obtain explicit owner approval before any destructive cleanup.
