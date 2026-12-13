# LIGA2C interaction consistency

**Owner visual acceptance · 13 December 2026.** The tournament directory now gives Create tournament the lime primary action, each workspace a forest secondary action, and each Actions menu an outlined trigger. In the publication step, the organizer can distinguish Preview, Publish, and disabled Publish before reading the readiness list. [Open the Edge gallery](../../artifacts/liga2c/index.html)

## Final staging candidate

The owner accepted the LIGA2C hierarchy with one correction in Practical information. The two outlined contact buttons now use the same wrapping action group as category editing. The gallery includes their desktop and mobile layouts. The final package records the integrated Git SHA, migration manifest and archive checksums. [Desktop contact selection](../../artifacts/liga2c/screens/18-contacts.png) · [Danish mobile contact actions](../../artifacts/liga2c/screens/40-mobile-contact-actions.png) · [Local candidate manifest](../../artifacts/liga2c/dialog-final-candidate/manifest.json)

Edge measured an 8 px gap in both languages at all six widths. At 360 and 390 px the second button wrapped below the first. At 768, 1024, 1440 and 1920 px the buttons shared one row. The organizer journey exercised both commands and passed all 108 viewport checks. The production frontend built successfully, all 50 frontend tests passed, and the interaction suite passed, including 96 password-reveal cycles and 100%, 125% and 200% zoom. The default .NET run passed 158 tests with 12 opt-in skips. The backend projects and migration files match the fetched development baseline.

The unsaved-changes dialog now uses the approved Danish and English descriptions and the short Continue editing, Discard and Save labels. Edge verified the three action variants, an 8 px gap, a single desktop row and wrapping at 320 px. Continuing preserved the draft, discarding restored the saved value, and saving persisted the edit before navigation. A simulated failed save kept the dialog and draft open for retry. [English desktop](../../artifacts/liga2c/screens/unsaved-en.png) · [Danish mobile](../../artifacts/liga2c/screens/unsaved-da.png)

## Original visual-review checkpoint

| Item | Reviewed value |
| --- | --- |
| Repository and branch | `SeriousSez/LigaCup` · `codex/liga2c-interaction-consistency` |
| Development baseline | `feb29a5f656af5eac0175418ffd9f8be30cf7d3a`, verified against the remote development ref before creating the isolated worktree |
| Implementation and staging-template revision | `150aef7cf0c80133587a00de8a0b32c0990031df` |
| Local candidate ID | `150aef7cf0c80133587a00de8a0b32c0990031df-2-1` |
| Candidate manifest SHA-256 | `ee4cbc6d527c117b50c3d0983e5e1bad58a5f700e8ade0a2ec4abdde162b60aa` |
| Latest MySQL migration in candidate | `20261212204102_TournamentVenueMap` |

The implementation follows the LIGA2 identity, the LIGA2B administration and password-control refinements, and the LIGA4 organizer and map decisions. Selection widgets, public tournament cards, video controls and the wizard retain their established interaction patterns. The report and curated gallery accompany the implementation in a separate review commit. [LIGA2 identity](LIGA2-visual-redesign.md) · [LIGA2B interaction findings](LIGA2B-R1-usability-refinement.md) · [LIGA4 organizer refinements](LIGA4-R2A-organizer-ux-refinement.md) · [LIGA4 map and public presentation](LIGA4-R2B-final-usability-refinement.md)

## Button contract for LIGA5 and LIGA6

| Use | Class or state | Fill · text · border | Example |
| --- | --- | --- | --- |
| Main decision in a section | `.primary` | `#C6FA57` · `#123326` · `#C6FA57` | Continue, save, publish |
| Important alternative | `.secondary` | `#123326` · white · `#123326` | Preview an event, open a live console |
| Supporting edit | `.outlined` | white · `#123326` · `#527564` | Duplicate a category, add a pitch or email |
| Dismissal or low-emphasis navigation | `.neutral` | white · `#35423A` · `#D3D9D4` | Back, cancel, reset filters |
| Destructive action | `.danger` | white · `#B42318` · `#E5B5B0` | Remove, archive or withdraw |
| Unavailable action | Native `disabled` or disabled fieldset | `#E9ECE8` · `#9CA59E` · `#E0E4DF` | Publish while required details are missing |

Use a native button for a command and an anchor with `class="action secondary"` and a real destination for navigation. Give one primary decision prominence per section. The wizard keeps Save draft available alongside Next and reserves the primary position for Publish on review. Existing public links in cards, tabs and navigation continue to look like those controls. Use the existing confirmation service for guarded actions. Its visual intent can distinguish publication from withdrawal while preserving Cancel as the initial focus.

Use `.compact` for dense tables, `.icon-button` for a named icon control, and `.action-full` for full width. Standard actions use a 44 px minimum height, 6 px radius, semibold text and a 1 rem inline inset. Compact actions use a 36 px minimum on a fine pointer and 44 px on a coarse pointer. Give icon actions a localized accessible name, a tooltip where helpful, and a recognizable glyph. The visual identity retains the white and off-white surfaces, charcoal text, existing crest, pitch artwork and gold accent.

For an asynchronous action, keep its label in the layout, bind the native disabled state and `aria-busy` to the operation, and guard re-entry in the handler. The shared busy indicator overlays the label and preserves its accessible name. Use localized status text for longer operations and explain missing prerequisites beside the affected action. Sign-in exercises the same guard for mouse, keyboard and repeated form submission.

## Changes to shared controls

- The former raised grey default, workspace-specific action links, washed-out opacity and separate schedule icon colours gave enabled controls inconsistent emphasis. Shared styles now supply the action surfaces, border, spacing, state colours and focus ring.
- Hover changes the fill and border. Press adds an inset edge. Neither changes geometry. The password reveal button shares a grid cell with its field, keeps the caret in the input, and inherits no global positioning transform.
- Confirmations retain their native modal and safe initial focus. Menus position before moving focus to an item on ArrowDown. The existing viewport sizing, Escape handling and focus return continue to work.
- Text fields, dropdown triggers and date pickers share their single-line metrics. The approved custom dropdown, calendar, browser colour input, checkboxes and file selection keep their existing APIs. Upload replacement and removal use separate action variants. Public map consent and retry share the action palette.
- Two nested link/button pairs became single router links. Organizer settings, preview, publication, roster editing, schedule actions, members, platform administration and confirmations keep their existing data services and authorization boundaries.

## Accessibility and browser evidence

The measured default text contrast ratios are 11.27∶1 for primary, 13.75∶1 for secondary and outlined, 10.54∶1 for neutral and 6.57∶1 for destructive. The 3 px blue focus ring measures 6.46∶1 against white. The approved subtle neutral and destructive borders measure 1.43∶1 and 1.82∶1 respectively against white. Labels, recognizable icons, focus indicators, the native disabled state and the confirmation wording carry information independently of these borders. Disabled text measures 2.13∶1 on its grey fill.

| Validation | Local result |
| --- | --- |
| Builds | .NET Release solution built with zero warnings and errors. Angular production and development builds passed. Production initial bundle was 456.45 kB. A scan of the built production JavaScript found no showcase route or showcase component marker. |
| Application tests | 50 frontend tests passed. The .NET default run passed 158 and skipped 12 opt-in cases. With disposable MySQL 8.4 and the benchmark enabled, all 170 passed. Coverage includes membership, organization isolation, draft handling and publication. |
| Organizer journey | Edge exercised venue creation and editing, tournament creation and draft resumption, pitch selection, category settings, contact selection, image upload, private preview, publication, roster and group management, schedule generation and conflicts. The journey passed 108 Danish and English page-width checks and captured 31 screens. Maps used the existing controlled adapter for this run. |
| Interaction regressions | Edge checked computed colours for all six states, hover/press bounds, focus, busy dimensions, duplicate form submission, alignment of search/select/date controls, keyboard dropdown and menu placement, cancelled deletion, category duplication, published listing withdrawal and a live score increment. |
| Devices and languages | The standalone control matrix passed in Danish and English at 360, 390, 768, 1024, 1440 and 1920 px. The existing password suite passed 96 reveal cycles across the same widths, both languages, and normal and validation-error states. Edge verified compact icon targets with an emulated coarse pointer and reduced-motion transitions. |
| Zoom | Native Edge zoom at 100%, 125% and 200% in disposable profiles. Assertions checked the CSS viewport, device pixel ratio and showcase reflow. |
| Release protections | All 11 release tests passed against the packaged candidate, including local staging and production simulations, recovery of prior files, and the generated ASPX encoding test. |

The browser gallery includes a matched administration-directory comparison from the baseline and candidate. The remaining captures come from actual pages with synthetic records. The review session opens the gallery, a signed-in organization directory and the interactive showcase in separate Edge tabs. The `/dev/interactions` route is included only by the Angular development build replacement. [Gallery](../../artifacts/liga2c/index.html) · [Local showcase while the session is running](http://127.0.0.1:42778/dev/interactions)

For a repeat review, build the Angular development configuration with output path `../artifacts/liga2c/browser-build` from `ligacup-web`, and build the .NET solution in Release mode. The `baseline` runner accepts the same development output from the baseline revision in `artifacts/liga2c/baseline`. With Python Playwright, Edge and FFmpeg installed, run `python scripts/review-liga2c.py` with `baseline`, `organizer`, `interactions`, `gallery`, or `owner` as the argument. Each browser journey provisions its own loopback API and disposable SQLite database. [Browser regression runner](../../scripts/review-liga2c.py)

## Staging access page

The accepted ASPX already contained the correct Danish Unicode text. The candidate makes its source unambiguous to classic ASP.NET with a UTF-8 byte order mark. The stage-only overlay reads UTF-8 strictly and emits UTF-8 with the mark. The ASPX page sets its response encoding, selects UTF-8 before reading posted form data, declares the HTML charset and specifies the form submission charset. The existing installed IIS access policy, cookie settings, authentication checks and production template are preserved. [Source template](../../scripts/release/staging-login.aspx) · [Overlay and hosted smoke check](../../scripts/release/deploy.py) · [ASP.NET file encoding](https://learn.microsoft.com/en-us/dotnet/api/system.web.configuration.globalizationsection.fileencoding)

IIS Express running ASP.NET 4.8 rendered the template locally. Its HTTP response declared UTF-8, Edge reported `document.characterSet === "UTF-8"`, and the button read **Åbn staging**. A local simulated credential rejection exercised **Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.** A temporary copy of the page rendered **æøåÆØÅ** through the same parser and browser. The browser intercepted the API request for this validation.

**Hosted acceptance remains pending owner deployment approval.** The staging smoke test fetches the actual anonymous login page, checks HTTP 200, the UTF-8 response charset, the HTML declaration, button text and validation copy. Existing gated-entrypoint, host-only cookie and anonymous denial checks also run. During visual acceptance, open the gate in a fresh Edge session, submit an incorrect synthetic value to read the validation message, then use the authorized tester flow. Screen readers, physical touch devices and a fresh live Google provider session were outside this local verification.

### Hosted acceptance after staging authorization

1. Match the staging release identity to the authorized Git SHA and verify the latest migration is `20261212204102_TournamentVenueMap`.
2. In a fresh Edge session, open the staging access page. Verify the HTTP charset and browser both report UTF-8, the submit button reads **Åbn staging**, and a rejected test value containing **æøåÆØÅ** displays **Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.**
3. Verify that anonymous requests for the application entrypoint and runtime configuration redirect to the gate and that the ungated readiness endpoint returns 403. Complete the authorized tester sign-in, and check both host-only gate cookies for Secure, HttpOnly, SameSite=Strict and Path=/. Check that the ordinary application sign-in and organization-role restrictions still apply behind the gate.
4. As a tester without organizer privileges, browse the homepage, filter the tournament directory, open a published event and verify a private draft is unavailable.
5. Sign in as a synthetic organizer, open the organization tournament directory, save and resume a draft, and open Practical information. Exercise Configure existing addresses and Add email address, confirm both fit and wrap in Danish and English at 360 and 390 px, and compare the desktop row. Open the private preview and the schedule or live console. Record the release SHA and results with the hosted acceptance evidence.


## Changed-file inventory

The implementation commit changes the following 54 paths. The review checkpoint also adds this report, `artifacts/liga2c/index.html`, and its 24 linked PNGs under `artifacts/liga2c/screens/`. Candidate archives, databases, logs and intermediate browser builds are local review outputs.

| Directory | Files |
| --- | --- |
| `ligacup-web/` | `angular.json` |
| `ligacup-web/src/` | `_action-states.scss`, `styles.scss` |
| `ligacup-web/src/app/` | `app.routes.ts`, `app.scss`, `app.ts`, `review.routes.ts` |
| `ligacup-web/src/app/dev/` | `interaction-showcase.scss`, `interaction-showcase.ts`, `review.routes.ts` |
| `ligacup-web/src/app/pages/admin/` | `admin-home.ts`, `admin-setup.ts`, `admin-users.ts`, `commercial-editor.ts`, `contact-emails.ts`, `create-tournament.ts`, `event-planner.html`, `event-planner.scss`, `live-console.ts`, `organization-panel.ts`, `organization-settings.ts`, `platform-organizations.ts`, `roster-pages.ts`, `schedule-page.scss`, `schedule-page.ts`, `tournament-management.ts`, `tournament-overview.ts`, `tournament-settings.ts`, `tournament-workspace.scss`, `venue-dialog.ts`, `venue-editor.ts`, `venue-map.ts`, `venues.ts`, `workspace-shell.ts`, `workspace.scss` |
| `ligacup-web/src/app/pages/home/` | `tournament-list.ts` |
| `ligacup-web/src/app/pages/login/` | `login.ts` |
| `ligacup-web/src/app/pages/match/` | `match-detail.ts` |
| `ligacup-web/src/app/pages/tournament/` | `tournament.ts` |
| `ligacup-web/src/app/shared/` | `action-menu.ts`, `admin-guide.ts`, `colour-picker.ts`, `confirm-dialog.ts`, `confirmation.ts`, `date-time-picker.ts`, `image-upload.ts`, `location-map.ts`, `password-input.ts`, `select-field.ts`, `status-toast.ts` |
| `scripts/release/` | `deploy.py`, `staging-login.aspx`, `test_release.py` |
| `scripts/` | `review-liga2c.py` |
