# LIGA4 commercial foundation

**Ready for local visual and architectural review · 12 December 2026**

The [LIGA4-R1 review](LIGA4-R1-commercial-refinement.md) records the refined commercial presentation, confirmed LIGA2B hosted acceptance, authorized local footage review and historical publication procedure.

Open the [interactive gallery](../../artifacts/liga4/index.html) to review the public website and organizer workflow side by side at desktop and mobile sizes. The gallery contains 41 actual Edge captures of Angular running against a local API and a disposable SQLite database. All depicted events, email addresses, covers and films are review fixtures.

## Baseline and release status

| Item | Evidence |
| --- | --- |
| Repository | `SeriousSez/LigaCup`. The primary checkout and the remote `feature/ligacup-2.0` pointed to `00250ddb970e691161ddb4fd482bd422b53f0fd2` at baseline and the remote still pointed there at final verification. |
| Previous acceptance | The LIGA2 hosted review was complete. For LIGA2B the candidate validation job succeeded. The staging job was still in progress at the last read-only inspection. Hosted LIGA2B acceptance is pending. [Integration review](LIGA2B-INT-integration.md) · [Staging run](https://github.com/SeriousSez/LigaCup/actions/runs/48942820111) |
| Local work | Branch `codex/liga4-commercial` in the separate `liga4-commercial/LigaCup` worktree. Implementation and candidate source commit `e88107fc039d029368d70adbc6a332b805f680ea`. The owner-provisioning changes and previous acceptance reports are in its baseline. |
| Hosted configuration | Read-only checks returned `PRODUCTION_ENABLED=false` and staging `APPROVED_MIGRATION=20261212025453_OrganizationFoundation`. This milestone ran locally. Integration, publishing, hosted migration and production activation require separate decisions. |
| Launch planning | The business launch target is before 1 February 2027. Registration and capacity management belong to LIGA5, followed by payments and confirmation delivery in LIGA6. |

## Event, offering and sporting competition

The existing tournament is an independently scheduled competition. Each competition already owns its teams, groups, fixtures, standings, match events and knockout bracket. A commercial listing uses one existing tournament as its anchor, retaining its organization, start date, default title and public slug. An optional public title and end date provide the marketing presentation. This works for a single competition and for an event whose U9 and U11 categories have separate match schedules.

A listing owns any number of ordered participation offerings. Each has a stable ID, display name, age, level, format, fee, currency, optional capacity and registration window, activation and manual closure. Each can point to the anchor, another competition in the same organization, or a competition to be allocated later. A different category can point to a different graph. An organizer can therefore publish a single event while planning several independent competitions. Category links appear when the linked competition itself is public. Deleting a linked competition clears the optional allocation and preserves the offering on a surviving listing.

Fees use 32-bit integer minor units with an explicit currency. For example, 35000 DKK minor units displays as 350.00 DKK in the visitor’s locale. DKK is the default. EUR and SEK are also supported. Each category keeps its own price and currency. Capacity is nullable, nonnegative and displays as *configured capacity*. A missing value means unspecified. Manual team entries have no effect on the availability calculation.

## Publication and availability

| Question | Authority and behavior |
| --- | --- |
| Can a visitor see it? | The listing must be Published and its arranging organization active. A new tournament and a legacy tournament without a listing both resolve to Draft. Unpublishing withdraws a listing at its existing slug. |
| Can the organizer prepare it? | Authenticated organization members with read permission can preview saved data privately. Members with edit permission can save drafts, publish, update and withdraw. Membership, organization activation and tournament ownership are checked server-side. |
| What does availability mean? | The API evaluates UTC times per offering, inheriting missing limits from the listing. Opening is inclusive and the deadline exclusive. Inactive, results-only, withdrawn, manually closed or expired entries are Closed. Before opening the state is NotYetOpen. During the window, zero capacity is Full and positive or unspecified capacity is Open. Public views omit inactive offerings. |
| What is the sporting state? | Draft, InProgress, Completed and Archived retain their sporting meanings. Publishing requires no fixtures. A results-only event can present a current live competition or a historical archive. It exposes no entry offerings. |

The server checks the public title, tournament dates, venue, eligible public contact and at least one active category for commercial publication. Input validation also covers monetary values, capacity, combined date windows, text lengths, HTTPS map links, tournament-scoped cover paths and cross-organization references. A commercial draft can be saved incomplete. A results-only listing only needs the public identity. A summary, cover, full address and descriptive copy improve the presentation. The workspace readiness checklist reflects the last saved configuration, and the server evaluates the submitted values again at publication.

## Public and organizer experience

The light homepage retains the crest, wordmark, pitch illustration and “Hvor fodboldglæden vinder”. The primary action opens upcoming events. Cards show details the organizer has supplied. The experience, about and contact sections work with the static pitch and without media configuration. The directory supports name, venue and address search, start-date filtering, upcoming or historical views and age, skill, format and availability filters. Combined category filters must match the same offering. Loading, failed request with retry, empty catalogue and empty search have distinct presentations.

The existing tournament slug opens commercial information immediately, including before fixtures exist. Visitors can compare categories, prices, capacity and dates, follow a published category’s results, read practical information and email a published contact. Schedules, live matches, standings, scorers, brackets and match details continue to use their existing sporting data. The site explains the registration milestone and offers real mail links. All customer-facing dates and amounts use the selected Danish or English locale. Organizer-provided names and descriptions appear verbatim in either language. An organizer can supply bilingual prose today. Independently managed translations would require localized content fields.

Inside the existing administration shell, a tournament has focused sections for publication, presentation, offerings, registration windows, enquiry contacts and saved private preview. The existing controls provide date and time entry, dropdowns, destructive confirmations and save feedback. Unsaved-change handling and stale-write checks apply. The authenticated API serializes editing commands using the existing transaction and receipt mechanism. Listing edits use a version and contact edits a revision. The organization settings permission governs recipient management independently of tournament editing. [Private draft](../../artifacts/liga4/private-draft-preview-desktop.png) · [Publication checklist](../../artifacts/liga4/draft-publication-checklist-mobile.png) · [Offerings](../../artifacts/liga4/participation-offering-management-desktop.png)

## Public access and contacts

The same published-tournament query controls both commercial discovery and the legacy public tournament projection. It gates the ID/slug used for match data, standings, fixtures, scorers, rules, parking and brackets. A guessed draft or withdrawn slug returns HTTP 404. Changes to a private tournament remain available through authenticated workspace routes. The public live hub gates joins and checks publication again under the write lock immediately before sending a match update. A client already connected at withdrawal stops receiving match data. Workspace notifications tell the client to refetch through current authorization. Existing downloads and information already seen by a visitor cannot be retracted.

Tournament images pass through a checked endpoint. New uploads have organization and tournament ownership in the path. A public cover, logo or embedded legacy image must be referenced by a readable tournament. The legacy resolver checks actual image paths within the stored content. Private image requests validate current session and membership. A staging tester cookie alone does not grant organization access. Public data and image responses use private/no-store caching.

An organization can have several addresses per purpose. Each record has an address, label, purpose, active state, explicit visibility, verification flag and a primary designation. An event can choose its own eligible contacts. Without assignments it inherits eligible organization contacts. Public projections only select active, owner-verified, explicitly public General or Tournament enquiry addresses from an active organization. The home contact section uses the arranging LigaCup organization's general enquiries. Private operational, registration and payment recipients can coexist. Existing account and private organization contact fields stay outside public projections. Verification here records an organizer decision. Automated mailbox verification, a structured enquiry inbox and outbound delivery are future work. The supplied branded mailbox is available for the owner to configure as `info@ligacupfodbold.dk`. [Organization emails](../../artifacts/liga4/organization-contact-emails-desktop.png) · [Event assignments](../../artifacts/liga4/tournament-contact-assignment-mobile.png)

## Historical classification and schema upgrade

The former public query returned every tournament. Its history cannot establish consent to publication. The additive migrations create the listing, offerings, contact records and assignments. They preserve existing IDs, slugs, team/player relationships, fixtures, results, events, media references, credentials, organization memberships and command receipts.

| Provider | New migration |
| --- | --- |
| SQLite | `20261212064814_CommercialFoundation` |
| MySQL | `20261212064836_CommercialFoundation` |

The reviewed SQL adds tables, keys, constraints and indexes. It performs no automatic classification. The importer accepts historical SQLite shapes, including backups from before organizations, and reconciles commercial and existing data and referenced images during migration to MySQL. The populated upgrade tests pass through the provider-specific organization schema. The approved MySQL starting point is `20261212025453_OrganizationFoundation`. [MySQL upgrade SQL](../../artifacts/liga4/mysql-upgrade.sql) · [Provider migrations](../../LigaCup.Infrastructure/Migrations)

**Historical links need a coordinated cutover.** Before rollout, the owner should inventory intended public tournament IDs, slugs, match links and image references, distinguishing real archives from drafts, synthetic data and private events. During the authorized staging cutover, open each approved archive in the organization workspace, select **Results only**, then **Publish**. Verify the original tournament, match and image URLs as an unauthenticated application user inside the tester gate. Drafts remain private by default. An old link returns 404 between migration and classification. Retain the reviewed slug list alongside acceptance evidence. Use the same reviewed classification at any later production cutover.

## Original recordings and protected playback

Both source files were located in the owner's Videos folder. Only local stream metadata was read. The originals remain intact.

| Recording | Offline inspection |
| --- | --- |
| `Liga Cup video fra d. 13.06.2026.MP4` | 36.1 seconds, H.264 and AAC, 1024 × 576 at 30 fps, 7,279,552 bytes |
| `Liga Cup video fra 30.08.2026.m4v` | 32.1 seconds, H.264 and AAC, 1024 × 576 at 30 fps, 7,940,047 bytes |

**The blocker is authorization to host identifiable footage of children for internal review.** Permission for public promotion and music rights also await owner confirmation. The gallery exercises the actual playback and encoding code with generated pitch animations. The original recordings and participant images were neither copied to the repository nor transferred. Editorial choice of excerpts from the actual recordings and review of the resulting image quality await consent.

The offline preparation tool accepts the two sources and a chosen six-second start point for each. It produces a 12-second silent H.264 fast-start hero, two silent full-length browser copies and three JPEG posters in a new private session folder outside the repo. Original audio stays in the source files. The browser supports a muted, looping, pausable desktop hero. Reduced motion, small screens and supported data-saving/slow-network preferences select the pitch illustration. Full videos load on request. Hero text sits on its own opaque panel. [Preparation tool](../../scripts/prepare-review-media.py) · [Synthetic video treatment](../../artifacts/liga4/synthetic-hero-video-desktop.png) · [Experience section](../../artifacts/liga4/experience-recordings-mobile.png)

The existing release-bound staging tester cookie protects the manifest, posters, films, HEAD and byte-range requests. The server serves six fixed filenames from an independent absolute directory named `private-media`. It rejects content-root, web-root, runtime-root and linked directories and files. Only Staging or explicitly enabled synthetic local development maps these endpoints. Production has no protected-film endpoint. Neither the frontend nor its runtime configuration contains a media credential. CI uploads only the candidate directory. The candidate builder and verifier reject private media directories, film extensions and unreviewed raster asset paths. The review gallery is local and ignored by Git.

## SEO and accessibility

Angular updates document titles, descriptions, canonical URLs, language and Open Graph data for published content. Public listings have stable slugs. The static HTML has generic LigaCup metadata. A crawler that does not execute Angular may only receive the generic preview, and unknown routes can receive the SPA shell with HTTP 200 while the data API returns 404. Per-listing crawler previews and crawler indexing were not verified. Private listing data never enters the public shell or discovery API. Staging retains the tester gate, noindex/nofollow and private/no-store responses.

The browser checks exercised labels, Tab, shared dropdown opening, Escape and focus return, touch-sized layouts, and reduced motion. Representative widths were 360, 390, 768, 1024, 1440 and 1920 px. The public home, directory and offering page fit each without horizontal overflow. Representative text contrast ratios from the implemented palette were 13.75:1 for forest on white, 6.63:1 for muted text on white and 11.27:1 for forest on lime. Covers are decorative beside the event title and have empty alt text. Playback buttons have dated accessible names. These checks cover one browser engine with mobile emulation.

## Validation evidence

| Check | Local result |
| --- | --- |
| Backend with real MySQL | 164 passed, zero skipped. Includes scope and revocation, publication and direct reads, legacy/live behavior, monetary and availability boundaries, importer, transaction and load tests. [Results](../../artifacts/liga4/backend.trx) |
| SQLite matrix | 153 passed. The 11 MySQL-specific cases skipped in this matrix ran in the full matrix above. [Results](../../artifacts/liga4/sqlite.trx) |
| Frontend | 47 passed. The Angular production build and the development browser build succeeded. |
| Backend build | Release build of the complete solution succeeded with zero warnings and zero errors. |
| Release and recovery | Nine release-protection tests passed against the local candidate, including artifact exclusion, simulated staging/promotion, tamper detection and recovery. Two recovery tests passed, including a real MySQL dump, restore and canonical comparison. Workflow lint passed. [Candidate manifest](../../artifacts/liga4/final-candidate/manifest.json) |
| Dependencies | Seven NuGet projects, including transitives, reported zero known findings. Production npm audit reported zero. The full npm tree reported 14 moderate and one high development-tool finding already covered by the repository's reviewed audit policy. [Full npm audit](../../artifacts/liga4/npm-audit.json) |
| Browser | 41 screenshots, desktop 1440 and mobile 390. Browser interactions covered private preview, saving, publishing, withdrawing and the resulting public 404, all four availability states, live match and archived results, empty directory/search, anonymous media denial, authorized 206 byte ranges, playback, pause and reduced-motion fallback. The full clips made no request until selected. [Gallery](../../artifacts/liga4/index.html) · [Commercial page](../../artifacts/liga4/commercial-tournament-mobile.png) · [Historical results](../../artifacts/liga4/historical-results-desktop.png) · [Live match](../../artifacts/liga4/live-match-mobile.png) |

Generated evidence lives under `artifacts/liga4` in this worktree. It is intentionally local. The checked-in browser harness can regenerate screenshots using Edge, Playwright, FFmpeg, the Release API and the development browser build. [Browser harness](../../scripts/review-liga4.py)

## Decisions before staging

1. Review the public layout, the workspace, the anchor/offer relationship and the archive policy. Confirm which historical links are intended for public access. Select the public branded mailbox, eligible event overrides and private notification recipients.
2. Finish LIGA2B hosted acceptance and reconcile any subsequent corrections. Recheck the development tip, approve the exact LIGA4 integration commit and authorize a staging push separately. A push to the development branch initiates staging.
3. Review the SQL and candidate manifest. During the authorized staging release, preserve the current files and uploads, take a native encrypted staging backup, verify a restore to an independent schema, then explicitly approve the MySQL migration `20261212064836_CommercialFoundation` for staging. The existing release workflow enforces its normal approval, database identity and backup requirements.
4. If internal footage review is authorized, verify on Simply.com a persistent absolute directory ending in `private-media` outside **every** IIS site root, release tree, upload tree and published artifact. Confirm the staging application identity can read it and public sites cannot map it. Configure only the staging environment variable `STAGING_REVIEW_MEDIA_ROOT`. The deployment script writes the API setting during the authorized release. Provision reviewed assets separately from the release. Repeat anonymous, signed-in, Range, noindex and direct-path checks on the host. A normal release replaces managed application files only. If the host cannot provide these boundaries, keep the static pitch.
5. Apply the reviewed archive classification, then check owner sign-in, contact privacy, legacy links, withdrawal and existing live subscriptions. Keep the production switch disabled. Production media requires its own separate approval and implementation decision.

## LIGA5 handoff

A registration should point to the stable offering ID, carry the arranging organization, and snapshot the selected price, currency and category terms. Allocate the registered team only to the chosen sporting competition, when assigned. Introduce capacity holds or confirmed registrations with an atomic, idempotent reservation transaction and an explicit cancellation/expiry rule. Decide how organizer edits or deletions are restricted once an offering has registrations. Define any conversion of manually entered sporting teams explicitly. Later payment records should reference the registration and its price snapshot. The owner should review these rules before team registration work starts.

## Changed-file inventory

Relative to `00250ddb970e691161ddb4fd482bd422b53f0fd2`. The local evidence directory is excluded from version control.

### Release and tooling

- `.github/workflows/release.yml`
- `.gitignore`
- `scripts/prepare-review-media.py`
- `scripts/release/bundle.py`
- `scripts/release/deploy.py`
- `scripts/release/test_release.py`
- `scripts/review-liga4.py`

### Domain, persistence and importer

- `LigaCup.Domain/Entities/Commercial.cs`
- `LigaCup.Infrastructure/CommercialModel.cs`
- `LigaCup.Infrastructure/LigaCupContext.cs`
- `LigaCup.Infrastructure/Migrations/20261212064814_CommercialFoundation.Designer.cs`
- `LigaCup.Infrastructure/Migrations/20261212064814_CommercialFoundation.cs`
- `LigaCup.Infrastructure/Migrations/LigaCupContextModelSnapshot.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261212064836_CommercialFoundation.Designer.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261212064836_CommercialFoundation.cs`
- `LigaCup.Infrastructure/Migrations/MySql/MySqlLigaCupContextModelSnapshot.cs`
- `LigaCup.Migration/DatabaseSnapshot.cs`
- `LigaCup.Migration/MediaPlan.cs`
- `LigaCup.Migration/TournamentImport.cs`

### API and application services

- `LigaCup.API/Endpoints/CommercialEndpoints.cs`
- `LigaCup.API/Endpoints/EditingCommands.cs`
- `LigaCup.API/Endpoints/ReviewMedia.cs`
- `LigaCup.API/Endpoints/TournamentEndpoints.cs`
- `LigaCup.API/Endpoints/TournamentMedia.cs`
- `LigaCup.API/Hubs/LiveHub.cs`
- `LigaCup.API/Program.cs`
- `LigaCup.API/StagingAccess.cs`
- `LigaCup.ApplicationService/Contracts/Contracts.cs`
- `LigaCup.ApplicationService/Services/TournamentService.cs`

### Backend tests

- `LigaCup.Domain.Tests/CommercialTests.cs`
- `LigaCup.Domain.Tests/DatabaseFoundationTests.cs`
- `LigaCup.Domain.Tests/MigrationFixture.cs`
- `LigaCup.Domain.Tests/OrganizationMigrationTests.cs`
- `LigaCup.Domain.Tests/OrganizationTests.cs`
- `LigaCup.Domain.Tests/Phase1ApiTests.cs`
- `LigaCup.Domain.Tests/Phase2ApiTests.cs`
- `LigaCup.Domain.Tests/StagingAccessTests.cs`

### Angular application and tests

- `ligacup-web/src/app/app.ts`
- `ligacup-web/src/app/core/api.service.ts`
- `ligacup-web/src/app/core/auth.service.ts`
- `ligacup-web/src/app/core/commercial.ts`
- `ligacup-web/src/app/core/i18n/commercial.ts`
- `ligacup-web/src/app/core/i18n/strings.ts`
- `ligacup-web/src/app/core/live.service.ts`
- `ligacup-web/src/app/core/models.ts`
- `ligacup-web/src/app/core/public-page.ts`
- `ligacup-web/src/app/core/tournament.store.ts`
- `ligacup-web/src/app/pages/admin/admin-home.ts`
- `ligacup-web/src/app/pages/admin/admin-setup.ts`
- `ligacup-web/src/app/pages/admin/commercial-editor.ts`
- `ligacup-web/src/app/pages/admin/contact-emails.ts`
- `ligacup-web/src/app/pages/admin/content-editor.ts`
- `ligacup-web/src/app/pages/admin/listing-preview.ts`
- `ligacup-web/src/app/pages/admin/tournament-management.ts`
- `ligacup-web/src/app/pages/admin/workspace-shell.ts`
- `ligacup-web/src/app/pages/admin/workspace.routes.ts`
- `ligacup-web/src/app/pages/home/directory.ts`
- `ligacup-web/src/app/pages/home/home.scss`
- `ligacup-web/src/app/pages/home/home.ts`
- `ligacup-web/src/app/pages/home/tournament-list.ts`
- `ligacup-web/src/app/pages/tournament/listing-detail.ts`
- `ligacup-web/src/app/pages/tournament/tournament.ts`
- `ligacup-web/src/index.html`
- `ligacup-web/tests/redesign.test.ts`
- `ligacup-web/tests/workspace.test.ts`

### Owner review

- `docs/reviews/LIGA4-commercial-foundation.md`
