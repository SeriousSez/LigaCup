# LIGA4-R2 organizer experience

**Local owner review · 12 December 2026.** A synthetic organizer created and published two cups in Edge, then prepared independent categories. The first cup was public before it had teams or fixtures. The 24 captures include the working wizard, the public rendering of a private draft, and a deliberately conflicting manual fixture. [Browser gallery](../../artifacts/liga4-r2/index.html)

## Starting point and review scope

The local development baseline and remote `feature/ligacup-2.0` both pointed to `2bede099d280d47613f7a4131abec8f9190f53ad`. Work took place on `codex/liga4-r2` in a linked worktree. The application candidate is bound to `7cfb985fbed82115198a60d9eabed43838a15672`. The later evidence commit contains the report and gallery.

The LIGA2B workspace and R1 refinement established the shared controls, guarded workspace and explicit-save conventions. LIGA4 added commercial listings and independent sporting links. LIGA4-R1 refined the public presentation. The hosted acceptance report records a successful 14:23 Copenhagen staging deployment, seven retained private drafts, and an 08:36 permanent-owner sign-in earlier that day. A fresh owner sign-in after the deployment remains outstanding. The approved staging migration is still `20261212064836_CommercialFoundation`. [LIGA2B](LIGA2B-administration-workspace.md) · [LIGA2B-R1](LIGA2B-R1-usability-refinement.md) · [LIGA4](LIGA4-commercial-foundation.md) · [LIGA4-R1](LIGA4-R1-commercial-refinement.md) · [Integration review](LIGA4-INT-integration.md) · [Hosted acceptance evidence](https://github.com/SeriousSez/LigaCup/actions/runs/48974676497)

## Organizer journeys

| Journey | Previous workflow | Revised workflow and observed result |
| --- | --- | --- |
| A · First cup | Create a sporting tournament, open its commercial editor, enter venue presentation and category terms, visit organization settings for missing contact details, then return to publish. | Created Fjord Park inside step 1 with two pitches, a parking image and directions. Entered one tournament name and date, added U9, U10 and U12, set a 150 DKK default and one 225.50 DKK override, saved and resumed the draft, configured a contact inline, uploaded the cover, previewed, and published. |
| B · Repeat cup | Enter the location again and reconstruct the address, directions and parking for the new event. | Selected the same venue for Fjord Return Cup. Its version supplied the address, two pitch codes, directions and parking. Entered the new date once and published. |
| C · Sporting preparation | Create a separate sporting tournament, remember which category it belongs to and link it from commercial administration. | Opened a category, prepared its competition, added four teams, assigned a group and generated fixtures on 6A and 6B. The compact table showed a warning after a manual overlap was introduced. Opened the live console and prepared a second independent category. |
| D · Editing | Changing shared terms could require editing individual rows. Re-entering venue text obscured which events had agreed the change. | Edited the directory address from Club Road 7 to 9. Both published cups initially retained 7. Adopted 9 in the first cup, changed its event date and raised its fee to 180 DKK. Its categories resolved to 180, 225.50 and 180 DKK. The second cup retained 7 after archiving. The archived venue disappeared from the new-event selector. |

**Repetition counted in these examples.** For three categories with one special fee, the paid amounts require two inputs instead of three, saving one fee entry. A saved venue eliminates the separate sporting/public venue-name entry on a new cup. In the repeat journey, one selection supplies at least four previously typed details (street, postcode, city and parking), plus the two pitch definitions and map link. Configuring the first public contact inline removes two route transitions, out to organization settings and back. Category preparation removes a separate tournament creation and manual association. The baseline already supported a public-title fallback and nullable category registration dates. Those existing defaults are more visible now and are excluded from the savings. These counts describe the exercised paths. Owner completion times have yet to be measured.

## Creation, editing and navigation

The five steps cover basics, categories, registration, practical information and publication. They share one in-memory form. Explicit save persists the last step and the complete event plan. The save records tournament, listing and categories through the organization write transaction. Changing steps keeps the current fields. Leaving a dirty form prompts for confirmation. A save reports success, a validation error, a network failure or a revision conflict. The browser retains the original create command and its idempotency key under the current account and organization if acknowledgement is uncertain. Replaying it can recover the committed draft. Saved drafts can be reopened in a later session. Unsaved input has no cross-device guarantee.

The administration sidebar groups planning, competition and public website tasks. Category workspaces link back to the parent event and its public preview. The organization tournament list omits the automatically prepared children. Old workspace routes and the advanced commercial editor remain available. The overview shows the event, venue, date, publication state, categories, registration window and missing information. Published events lead into category preparation. Each prepared category links to its own sporting workspace, with its team and fixture counts visible on the parent event. Publication readiness requires an active category and eligible contact for a commercial cup. Teams, groups and fixtures are independent. The directory groups upcoming, live and historical events and the commercial cards align their actions.

Category dropdowns offer youth ages, playing formats and levels. Organizers can enter custom values, override the suggested name, duplicate a category and edit their usual choices. Personal dropdown choices are stored for that account and organization in the current browser. Category selections and explicit names are saved with the event. An independent sporting competition is created on the first **Prepare competition** action. It receives its own teams, groups, results and knockout progression. Creating or publishing an offering alone creates no sporting records.

## Shared information and historical behavior

| Information | Authoritative value | Override and effect of later edits |
| --- | --- | --- |
| Public title | Tournament name | An explicit public title remains authoritative until cleared. |
| Start, time and end | Tournament start instant and optional listing end | Public categories resolve event dates at read time. Preparing a sporting category initially takes the event start. Its independent sporting settings control subsequent scheduling. Existing match times and results remain recorded. |
| Venue and address | Event references one immutable version of an organization venue | Event-specific public venue, address and directions take precedence. Editing the directory creates another version. Selecting it in an upcoming event explicitly adopts it. |
| Directions and coordinates | Versioned venue directions, organizer coordinates, Place ID or authored name/address | An explicit directions URL wins. Authored coordinates take precedence over a Place ID when generating a link. |
| Pitch and match location | Selected pitch codes on the event's venue version | Generation uses the selected active codes. Each fixture retains its assigned label and numeric compatibility slot. An authorized manual change affects the selected match. |
| Fee, currency and capacity | Event defaults for inheriting categories | Explicit category prices and capacities keep their own values. Legacy rows migrate as explicit. Prices persist as bounded integers. Danish and English accept either ordinary decimal separator. 150 DKK saves as 15000 øre. Supported currencies are DKK, EUR and SEK. |
| Registration window | Listing opening and closing instants | Each nullable category boundary falls back independently. Editing a shared boundary updates inheriting categories. |
| Contact | Active, verified public organization addresses eligible for general or tournament inquiries | Explicit selection narrows the eligible set. Removing eligibility takes the address out of public results immediately. Private and operational mailboxes remain separate. |
| Rules, parking, practical information and images | Tournament rules/cover, event parking override, versioned venue parking/map and facility notes | Clearing the parking override restores venue instructions. A venue update cannot change another event's pinned image or address. |

Organization venues have an identity, archive flag and revision. Immutable version content holds authored address fields, optional location and parking, and ordered pitches with string identifiers, display names, descriptions, formats and active flags. Inactive pitches are omitted from new selections. Archive preserves referenced versions. Historical free text is retained. The planner exposes the sporting location alongside the public override and offers an explicit adoption action for ambiguous legacy records. Organizers should review conflicting original values before selecting a venue version. No name-based merge or automatic geographic reconciliation runs during migration.

## Maps, privacy and runtime configuration

Maps loads only after the organizer selects **Search with Google Maps**. The official PlaceAutocompleteElement handles prediction sessions. The implementation uses a Danish region and geographic bias, permits international searches, and requests only the ID and location on selection. A Google map displays the returned location in memory. An organizer can supply corrected coordinates or a custom directions link. Public pages use ordinary directions links. Missing configuration, a loading error or an unsuccessful selection leaves manual editing available. [Autocomplete widget and session behavior](https://developers.google.com/maps/documentation/javascript/place-autocomplete-new)

The stored Google field is the Place ID. Place names, formatted addresses and coordinates returned by Google stay out of the venue record. Organizers supply their own durable name, address and any corrected coordinates. Returning to search refreshes a location from Google. Older or obsolete IDs can be replaced by selecting the place again and explicitly adopting the new venue version. There is no scheduled refresh of old IDs. Google recommends refreshing IDs older than twelve months. Keep the widget and map attribution visible. Review the applicable billing-account terms, attribution and site terms/privacy notice when enabling the service for staging. [Places policies](https://developers.google.com/maps/documentation/places/web-service/policies) · [Place ID lifecycle](https://developers.google.com/maps/documentation/places/web-service/place-id) · [EEA service terms](https://cloud.google.com/terms/maps-platform/eea/maps-service-terms) · [EEA permitted uses](https://cloud.google.com/terms/maps-platform/eea-places-api-permitted-uses)

An ignored `ligacup-web/public/maps.local.json` can supply the single `mapsBrowserKey` field for development. The browser runtime allowlist accepts only approved API origin, release identifier and optional browser key. During an authorized staging deployment the overlay takes `GOOGLE_MAPS_STAGING_API_KEY` with the existing `GOOGLE_MAPS_API_KEY` as fallback. No key was obtained for this review. A deployment-generated browser key is visible to the client. Configure website referrer restrictions, restrictions to Maps JavaScript API and Places API (New), quotas and monitoring in the owner's Cloud project. The credential-free candidate excludes the local file and deployment runtime configuration. Production configuration remains disabled. Gallery captures 03 and 04 show a controlled loopback adapter. Capture 05 shows the genuine missing-key fallback.

## Contact, media and private previews

Eligible organization email addresses can be selected in the practical step. Owners can configure a new address there and return with the draft intact. Mailadresser / Email addresses retains the full organization address manager. Managers who lack owner permission see whom to ask. No delivery service was added. The unconfirmed LigaCup mailbox was left inactive.

The shared upload control supports localized keyboard and touch actions, preview, replace, remove, errors and indeterminate progress during upload. PNG, JPEG, GIF and WebP files are limited to 5 MiB. The server verifies supported image signatures and uses scoped paths. The review used a generated pitch image. Anonymous requests for the draft cover and parking image returned 404, then 200 with PNG content after publication. Team editing supports presets, a custom colour control, current swatch and optional hexadecimal entry. Stored colours remain compatible.

The full-page preview uses the normal public tournament and match components with authorized data access, a private-mode banner and a return link. The ordinary anonymous draft endpoints remain closed. Organization scope, active membership, permission checks, revision checks and the command ledger still apply on protected routes. Tests cover foreign venue IDs, foreign version selection, anonymous access, stale revisions and replay. Existing security, organization isolation and publication regression cases are included in the full profiles.

## Schedule investigation

The previous round offset assumed that every round took a single time slot. When a round needed two or more slots, the following round could start while an earlier one was still being played. The regression case exercises that overlap and an existing booking that starts before the first generated slot. The generator advances a shared time cursor, checks the entire playing duration and reserves both pitch and teams. It considers existing matches in the competition and already scheduled prepared sibling categories in the same event. Saved string codes identify facilities across differently ordered selections. The revised generator leaves existing matches and results in place.

A focused generation panel sits above the compact schedule table. Manual changes can create overlaps and the current competition displays the affected pairs. This review reproduced a generator cause and separately demonstrated a manual conflict. The originating owner's specific schedule was unavailable for attribution. There is no organization-wide booking calendar across unrelated events. The owner should check the categories that share a facility when manually rescheduling.

## Migration, importer and recovery

SQLite migration `20261212184720_OrganizerPlanning` follows `20261212064814_CommercialFoundation`. MySQL migration `20261212184734_OrganizerPlanning` follows the hosted approval `20261212064836_CommercialFoundation`. New tables hold venues and immutable versions. Nullable references and explicit defaults preserve old graph identities, commercial values, match pitches, accounts and memberships. The importer recognizes older schema generations, imports venues before references, checks cross-organization links and recognizes organization-scoped venue media.

The populated downgrade and re-upgrade rehearsal checks tournament ID, slug, owner, commercial title, explicit price, team and match counts. The importer suite covers dry-run/import/verify, credentials, historical references, media reconciliation, failure rollback and independent MySQL recovery. Migration Down removes R2 columns and tables. Once staging receives R2 edits, recovery must use the verified predeployment backup and matching application files, with a plan to retain any post-backup writes.

## Verification

| Local check | Result |
| --- | --- |
| .NET Release solution build | Succeeded, zero warnings and zero errors in the recorded build. |
| SQLite/default regression profile | 156 passed, 11 conditional skips. The skipped MySQL, native recovery and benchmark cases ran in the fully enabled profile. |
| Full backend, MySQL 8.4 with integration, recovery and benchmark switches | 167 passed, zero skipped with xUnit test collections serialized. Two tests had failed at API database initialization on an earlier parallel run. The same cases passed on the rerun. The earlier initialization failure has no confirmed root cause. |
| Real MySQL database integration selection | 48 passed, zero skipped. Includes organization scope, revision, venue history and migration rollback coverage. Counts overlap the full backend profile. |
| Import and migration | The full profile exercised SQLite backup to real MySQL import, dry-run, verification, rollback, retained credentials and media. Both providers passed the populated downgrade/re-upgrade check. |
| Native recovery | 2 passed, including MySQL dump, restore and logical redump on independent local instances. |
| Angular regressions and builds | 50 passed, zero skips. Production and browser development builds succeeded. |
| Package audits | NuGet including transitives found zero vulnerable packages across all seven projects. Production npm reported zero. The full npm audit reported 14 moderate and one high development findings, all within the repository's existing advisory allowlist. |
| Release and credentials | 10 release-protection tests passed against the application candidate. Three local archives passed ZIP integrity checks. The browser/config text scan found zero Google key-shaped tokens. Local Maps and environment runtime JSON were absent from the archives. Candidate manifest SHA-256 is `845d3bfc223e5e313d8d0bf149d2883f9c30d7aeac2fb6cee924021c61b48d73`. |
| End-to-end Edge | A through D passed on Angular, the local API and a disposable SQLite database. All 24 requested numbered captures have valid PNG dimensions and working gallery links. The layout matrix covered venues, private preview, event overview, schedule and all five wizard steps. Nine surfaces × six widths (360, 390, 768, 1024, 1440, 1920) × Danish and English gave 108 checks. |

The browser exercised saved draft resumption, preset persistence, a missing Maps key, the controlled provider, private media denial, public access after publication, exact fees, venue adoption and archiving, two independent categories, generation and manual conflict feedback. All test organization data and media were synthetic. The full automated journeys were driven in English. Danish was exercised across the layout matrix and shared localization tests. The live owner window starts with a fresh empty organization.

## Hands-on owner review and remaining decisions

Open the [24-image gallery](../../artifacts/liga4-r2/index.html) for the captured journeys. On this workstation the local harness can open a fresh organizer session. From the R2 worktree run the following in PowerShell. It uses the existing local Playwright installation, opens Edge signed into a synthetic organization, and deletes the temporary database when the review tab closes. The built review frontend and Release API must be present. The normal gallery invocation omits `--owner-review`. The review server binds only to loopback.

```powershell
$env:PYTHONPATH = 'C:\Users\Sez\.codex\worktrees\liga4-commercial\LigaCup\artifacts\liga4\browser-tools'
python scripts/review-liga4-r2.py --owner-review
```

1. Try A through D without assistance. Check how readily a first-time organizer finds category overrides, a saved version, the contact action and the category competition. The full commercial editor remains available through its legacy route for advanced cases. It can still feel denser than the planner.
2. Confirm whether event-level playing dates plus independent sporting dates match multi-day operations. Public category dates currently follow the event. Changing the event date after sports preparation requires reviewing the independent competition and any scheduled fixtures. Confirm that explicit adoption of changed venue versions matches business expectations.
3. Verify the fresh permanent-owner sign-in on the already deployed baseline using the existing credentials. Confirm which address is actually monitored before authorizing its use. The automated test owner and its synthetic mailbox do not establish either fact.
4. Verify live Maps search, actual Google attribution and Denmark, Germany and Sweden results using an owner-authorized restricted staging browser key. Review EEA billing terms and public notices first. Live quota behavior and provider rendering were outside this local adapter run.

Business usability acceptance and live Google verification are open. The next milestone is **LIGA5 · Team Registration and Capacity Management**. Registration transactions, payments and email delivery are out of scope here.

## Later staging procedure

1. Obtain owner approval for the exact integration commit and MySQL migration. Recheck the development head, existing staging pin, previously approved publication decisions and permanent-owner access before any push. The repository has branch-driven automation, so coordinate the approved integration/push and manual staging dispatch with its existing guards. Keep production disabled.
2. Build the credential-free candidate once in CI. Verify the manifest, archive digests, media exclusions, expected migration chain and independent tests. Use the staging environment for the exact `APPROVED_STAGING_COMMIT` and `APPROVED_MIGRATION`. Reconcile the existing staging publication plan against its inventory through the established release workflow. The seven retained draft decisions are part of the baseline.
3. Confirm the staging key configuration if Maps is to be enabled. Generate staging runtime configuration through the existing deployment overlay. Keep keys out of workflow summaries, build output, the candidate and source control.
4. Use the release database plan and existing encrypted backup/restore verification before applying the approved migration. Verify the target identity and database history, then stage the same candidate bytes. Preserve the prior release manifest, backups and media digest inventory.
5. Check gated health, deployed SHA and migration history. Compare the seven original records, existing sporting graphs, membership and media references. Exercise a fresh disposable organization for private/public access, real Maps, event publication, saved pitches and independent categories. Obtain the owner's sign-in and hands-on decision. Retire only synthetic acceptance data generated by that authorized run.

## Changed-file inventory

The following paths are relative to the repository root and cover the application, migrations, tests and tooling since the approved baseline. The evidence commit also includes this report, the gallery index and the 24 numbered PNG files listed in the gallery.

| Directory | Changed files |
| --- | --- |
| `.github/workflows` | `release.yml` |
| `(root)` | `.gitignore` |
| `LigaCup.API/Endpoints` | `CommercialEndpoints.cs`, `EditingCommands.cs`, `OrganizerEndpoints.cs`, `TournamentEndpoints.cs`, `TournamentMedia.cs` |
| `LigaCup.API` | `Program.cs` |
| `LigaCup.ApplicationService/Contracts` | `Contracts.cs` |
| `LigaCup.ApplicationService/Mapping` | `DtoMapper.cs` |
| `LigaCup.ApplicationService/Services` | `MatchService.cs`, `RequestValidation.cs`, `TournamentService.cs` |
| `LigaCup.Domain.Tests` | `DatabaseFoundationTests.cs`, `OrganizationMigrationTests.cs`, `OrganizerPlanningTests.cs` |
| `LigaCup.Domain/Entities` | `Commercial.cs`, `EditRevision.cs`, `Entities.cs`, `OrganizationVenue.cs` |
| `LigaCup.Domain/Scheduling` | `FixtureSchedule.cs` |
| `LigaCup.Infrastructure` | `CommercialModel.cs`, `LigaCupContext.cs` |
| `LigaCup.Infrastructure/Migrations` | `20261212184720_OrganizerPlanning.Designer.cs`, `20261212184720_OrganizerPlanning.cs`, `LigaCupContextModelSnapshot.cs` |
| `LigaCup.Infrastructure/Migrations/MySql` | `20261212184734_OrganizerPlanning.Designer.cs`, `20261212184734_OrganizerPlanning.cs`, `MySqlLigaCupContextModelSnapshot.cs` |
| `LigaCup.Migration` | `DatabaseSnapshot.cs`, `MediaPlan.cs`, `TournamentImport.cs` |
| `ligacup-web` | `angular.json` |
| `ligacup-web/src/app` | `app.config.ts`, `app.routes.ts` |
| `ligacup-web/src/app/core` | `admin.guard.ts`, `command-retry.ts`, `commercial.ts`, `models.ts`, `organizer.ts`, `public-page.ts` |
| `ligacup-web/src/app/core/i18n` | `commercial.ts` |
| `ligacup-web/src/app/pages/admin` | `admin-setup.ts`, `commercial-editor.ts`, `contact-emails.ts`, `content-editor.ts`, `create-tournament.ts`, `event-planner.html`, `organization-tournaments.ts`, `roster-pages.ts`, `schedule-page.ts`, `tournament-overview.ts`, `venue-editor.ts`, `venue-map.ts`, `venues.ts`, `workspace-shell.ts`, `workspace.routes.ts` |
| `ligacup-web/src/app/pages/home` | `tournament-card.ts`, `tournament-list.ts` |
| `ligacup-web/src/app/pages/match` | `match-detail.ts` |
| `ligacup-web/src/app/pages/tournament` | `listing-detail.ts`, `tournament.ts` |
| `ligacup-web/src/app/shared` | `colour-picker.ts`, `image-upload.ts`, `match-card.ts` |
| `ligacup-web/src/environments` | `environment.production.ts`, `environment.ts` |
| `ligacup-web/tests` | `phase1.test.ts`, `workspace.test.ts` |
| `scripts/release` | `bundle.py`, `deploy.py`, `test_release.py` |
| `scripts` | `review-liga4-r2.py` |
