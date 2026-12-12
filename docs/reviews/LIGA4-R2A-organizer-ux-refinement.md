# LIGA4-R2A organizer UX refinement

12 December 2026 · Local owner review

The organizer can create a tournament in five steps, publish before adding teams, then switch directly between prepared sporting categories. This milestone continues from local checkpoint `9309f62` on `codex/liga4-r2`. The staging baseline remains `2bede099d280d47613f7a4131abec8f9190f53ad`, with `20261212064836_CommercialFoundation` as its approved migration. R2A introduces no schema migration. [Working browser gallery](../../artifacts/liga4-r2a/index.html) · [R2 baseline and architecture](LIGA4-R2-organizer-experience.md)

## Owner walkthrough

1. **Create and publish.** Start in the signed-in Edge review window. Enter a tournament name and date, open the venue dialog and add a facility and pitches. Create three categories, set a shared fee, change one price, add an eligible contact and check the private preview. Publish from review. The progress indicator distinguishes completed, current and remaining steps. Next gives way to publication on the last step. Save draft remains available for incomplete plans. The numbered steps also let an organizer visit a later section while drafting.
2. **Reuse a venue.** Create a second tournament and select the same venue. Inspect the address, pitches and parking instructions, then publish. The venue directory searches by name, address, postcode or city, shows pitch and event counts and expands to linked events. Archiving asks for confirmation. Editing a shared venue creates a new version. A separate action adopts that version for the selected event.
3. **Prepare independent categories.** From the tournament overview, prepare a category, add teams and generate fixtures. Prepare a second category. Switch categories from the sidebar and verify the team roster and match schedule change together. The parent event and date stay visible above the sporting category selector. The mobile drawer offers the same destinations. Existing tournament bookmarks and the advanced management links remain available.
4. **Edit shared information.** Change the shared fee and event date and adopt updated venue details. Check the inherited prices, the explicit category price and the second tournament's original venue information. A category can restore its shared fee, capacity and registration window together. Restoring venue parking removes the event-specific text.

The local harness uses a fresh SQLite database, a temporary owner account and synthetic football data. Closing the review tab ends that session and removes its data. To reopen it on this workstation, run the following from the R2 worktree. The harness requires the built review frontend, Release API, Edge, Python Playwright and the existing synthetic media tools.

```powershell
$env:PYTHONPATH = 'C:\Users\Sez\.codex\worktrees\liga4-commercial\LigaCup\artifacts\liga4\browser-tools'
python scripts/review-liga4-r2a.py --owner-review
```

## Interaction and inheritance decisions

| Area | Behavior to review |
| --- | --- |
| Wizard navigation | Creation keeps the organization sidebar across draft save and reload. Planning links opened from a tournament retain tournament context. Back, Next and Save draft have consistent positions. Validation names the missing information. Explicit save, replay keys, revision checks and the dirty-form guard use the R2 persistence model. |
| Venue entry | A native modal contains Google search, manual address entry, optional directions, parking and pitches. Escape dismisses an unmodified dialog and returns keyboard focus to its launcher. Existing draft fields stay in the surrounding planner. |
| Categories | Opening a new category collapses the previous row. Each summary identifies its age, format, level and availability. Edit, duplicate and remove preserve custom names, values and personal presets. |
| Registration | The shared maximum applies per category. Each summary resolves its price, capacity and registration boundaries. Explicit changes are identified in the row, and a single action restores the defaults. The backend continues to store exact integer minor units. |
| Practical information | The form lists the eligible default enquiry addresses, allows a narrower selection and supports inline contact setup for owners. Parking identifies its source venue. An event override and a restore action make the effective instructions explicit. Description, rules and cover controls expand on demand. |
| Publication | Review groups the event, pitches, categories, effective terms, contacts and practical information, with Edit actions. The publication state, registration availability and sports preparation are shown separately. Anonymous access and protected private preview use the existing server policies. |
| Team and fixture editing | The abbreviation has a written label in both languages. The colour controls occupy their own row. Fixture generation remains a separate expandable action above the compact schedule. |

## Scheduling findings

R2 generation already considered existing sibling bookings, but the manual schedule compared only the current competition's matches. A single event could therefore show a clear schedule in each category despite a shared pitch overlap.

The authorized pitch-planning response now includes scheduled fixtures for the parent and its automatically prepared siblings, scoped by organization. The schedule compares overlapping time intervals using the duration of the competition that owns each booking. It compares named pitches, with the numeric compatibility slot available for older fixtures, and checks for shared teams. Each warning names both categories, both pairs of teams, the pitches and the kickoff times. The schedule compares local edits with received bookings, fetches bookings when opened or refreshed, and reloads them when the window regains focus. A failed lookup offers a retry.

Warnings are advisory. Concurrent edits in other windows can become visible on refresh. Existing scores and fixture times are preserved. The lookup covers a single event and its prepared categories. Unrelated tournaments sharing a physical venue are outside this milestone.

## MySQL initialization investigation

The earlier R2 report recorded two first-use exceptions during parallel tests and a green serialized rerun. R2A added test-environment-only stack-frame diagnostics containing method names without exception payloads, arguments or connection strings. A real MySQL 8.4 run then reproduced the failure in `DatabaseFoundationTests.SimultaneousGoalsAndDuplicateDeletesApplyExactlyOnce` during application initialization. The trace reached the .NET dictionary concurrent-operations exception through `Dictionary.ContainsKey` in `MySql.Data.Common.Ssl.StartSSLAsync`, before the test's goal or delete operation.

The resolved Connector/NET package was `MySql.Data 26.10.0`. Its TLS implementation uses shared dictionaries for connection protocol selection and retry state. The source shows a retry dictionary lookup and a later removal under different synchronization. This agrees with the observed method chain. The original R2 failures did not retain that chain, so attribution of those particular failures remains uncertain. [Connector/NET 26.10.0 TLS implementation](https://github.com/mysql/mysql-connector-net/blob/26.10.0/MySQL.Data/src/common/Ssl.cs#L332-L376)

Only the MySQL integration and migration invocations in CI now serialize xUnit test collections. Each test still uses its own database, TLS remains enabled and the transaction scenarios still run concurrent writers. This mitigates parallel cold starts in the testhost. It cannot establish that the dependency's internal race has been corrected or that a hosted failure occurred.

## Google Maps verification

The candidate builder excludes both local Maps configuration and deployment runtime JSON. The staging workflow supplies the staging-specific browser secret when configured and falls back to the existing repository secret. The staging overlay writes only approved browser configuration fields. No secret value was requested or read. The gallery labels the controlled widget and map captures. Manual entry was exercised with a missing key. [Workflow](../../.github/workflows/release.yml) · [Overlay](../../scripts/release/deploy.py) · [Artifact safeguards](../../scripts/release/bundle.py)

For a separately authorized staging release, restrict the browser key to the staging site and the Maps JavaScript API and Places API (New). Confirm quotas, Google attribution and the site's privacy/terms configuration. Open the protected staging venue editor and verify that no Maps requests occur until search is requested. Select a Danish venue and an international venue, check the real interactive map, save an organizer-authored address and check public directions. Repeat with the service unavailable to confirm manual entry. Record success and redacted screenshots without request URLs, key values or credentials. The existing staging deployment and migration approval remain in place. [Google Maps security guidance](https://developers.google.com/maps/api-security-best-practices) · [Place Autocomplete](https://developers.google.com/maps/documentation/javascript/place-autocomplete-new)

## Validation and release boundary

| Check | Local result |
| --- | --- |
| Release solution build | Succeeded with zero warnings and zero errors. |
| SQLite/default regression profile | 156 passed. Eleven MySQL, native recovery or benchmark cases were conditional in this profile. |
| Fully enabled real MySQL profile | 167 passed, zero skipped. Includes organization isolation, scoped booking access, draft replay, publication and historical venue preservation. |
| MySQL integration and migration selections | 48 integration tests and 7 migration tests passed with zero skips. Selections overlap the full profile. |
| Native recovery and release protections | 2 native recovery tests and 10 release-protection tests passed. |
| Angular regressions and builds | 50 passed, zero skips. Production and development builds succeeded. |
| Dependency audits | Zero vulnerable packages in the NuGet transitive audit and zero in production npm. The existing npm development allowlist covered 14 moderate and one high finding. |
| End-to-end Edge | A through D passed on Angular, the local API and disposable SQLite. All 28 gallery images and links were checked. Nine surfaces at six widths from 360 to 1920 px in Danish and English passed 108 horizontal-overflow checks. |
| Credential-free candidate | Application revision `e728e2db77eb2a767b7212c31c126d3071661dab`. All three archives passed ZIP integrity checks. No runtime/local Maps configuration or Google key-shaped strings were found in packaged web/config text. The last MySQL migration is still R2's OrganizerPlanning. Manifest SHA-256 `63ec2a1f7f70418806b490d74e28533e4dc15cd3134efd25822bdff92100ea43`. |

The browser entered 150 DKK once and changed the U10 fee to 225.50 DKK. After changing the default to 180 DKK, the effective fees were 180, 225.50 and 180. The first event explicitly adopted Club Road 9. The second kept Club Road 7 after the venue was archived. Draft cover and parking images returned 404 to an anonymous client before publication and 200 after publication. Keyboard checks covered opening the venue dialog, Escape, return focus and the mobile menu. The duplicate-pitch rehearsal used the ordinary manual match command in a second category, then checked the warnings in the first category. An earlier viewport run timed out during navigation. The final complete run passed on the reviewed UI.

For a visual comparison, open the previous and current category and publication screens. [R2 categories](../../artifacts/liga4-r2/08-categories.png) · [R2A categories](../../artifacts/liga4-r2a/08-categories.png) · [R2 review](../../artifacts/liga4-r2/12-review.png) · [R2A review](../../artifacts/liga4-r2a/12-review.png) · [Sibling conflict](../../artifacts/liga4-r2a/26-sibling-conflict.png)

Hands-on usability acceptance belongs to the owner. Real Google service verification and the previously outstanding permanent-owner sign-in on the existing staging installation remain open. No external publication, deployment, hosted data change or LIGA5 work was performed. Production remains disabled.
