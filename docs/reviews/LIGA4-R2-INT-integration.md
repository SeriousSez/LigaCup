# LIGA4-R2-INT · Organizer integration and staging release preparation

## Integration decision

The owner accepted the organizer experience at `6f233d7f83dbb0e4debb31b8f84b58e8ba1c0ad2`. On 12 December 2026 the fetched `feature/ligacup-2.0` tip was `2bede099d280d47613f7a4131abec8f9190f53ad`. All 12 organizer commits descend from that tip. The local `codex/liga4-r2-int` branch fast-forwarded without conflict. Its application, migrations and workflows are identical to the accepted tree. The commit containing this handoff is the integration checkpoint. The local `artifacts/liga4-r2-int/candidate-evidence.json` binds its full SHA to the verified release manifest and archive hashes.

## Staging inventory and treatment

Staging readiness reported release `2bede099d280d47613f7a4131abec8f9190f53ad-48974676497-1`. A fresh encrypted, read-only database inventory finished at 21:38 UTC on 12 December. Both public directories returned zero entries. Anonymous listing and results endpoints returned HTTP 404 for each of the ten existing slugs. [Inventory run 49029452033](https://github.com/SeriousSez/LigaCup/actions/runs/49029452033)

| Tournament IDs | Organization | Publication | Sporting status | Teams | Fixtures | Completed fixtures |
| --- | --- | --- | --- | ---: | ---: | ---: |
| 1, 2, 4, 6 | 1, active | Unclassified | Draft | 10 | 8 | 0 |
| 3 | 1, active | Draft | Draft | 4 | 6 | 0 |
| 5, 7 | 2 and 3, inactive | Unclassified | Draft | 4 | 5 | 0 |
| 8 | 4, inactive | Unpublished | Draft | 0 | 0 | 0 |
| 9 | 4, inactive | Unpublished | Completed | 2 | 1 | 1 |
| 10 | 4, inactive | Unpublished | In progress | 2 | 1 | 0 |
| **Total** | **4 organizations represented** | **10 private** | | **22** | **21** | **1** |

Preserve all rows, dates, slugs, scores, organization ownership, memberships, media access and publication decisions. Preserve the two recorded media references on IDs 3 and 7. Keep retired organizations inactive. Existing listings receive a disabled map by default. These two migrations do not invoke commercial publication reconciliation. The protected inventory artifact `16640625947` contains the full URLs and fingerprints.

## Migrations and recovery

Hosted MySQL already has `InitialMySql`, `OrganizationFoundation` and `20261212064836_CommercialFoundation`. Two migrations follow in order.

| Pending MySQL migration | Effect on staging |
| --- | --- |
| `20261212184734_OrganizerPlanning` | Adds organization venues and immutable venue versions, listing venue and pitch selections, wizard progress, category inheritance and preparation flags, listing defaults and fixture pitch labels. Venue-version content carries pitches and parking. |
| `20261212204102_TournamentVenueMap` | Adds `Listings.ShowVenueMap` with default `false`. |

SQLite uses `20261212184720_OrganizerPlanning` and `20261212204051_TournamentVenueMap` for local databases. [MySQL organizer migration](../../LigaCup.Infrastructure/Migrations/MySql/20261212184734_OrganizerPlanning.cs) · [MySQL map migration](../../LigaCup.Infrastructure/Migrations/MySql/20261212204102_TournamentVenueMap.cs)

The latest available encrypted recovery artifact was `16617762947` from staging run `48974676497`. It predates the commercial migration and contains seven tournaments, 16 teams, 14 fixtures, one match event, four users and six memberships. Its API and web file inventories matched 378 and 57 entries respectively. All four protected upload checksums matched. [Staging recovery run](https://github.com/SeriousSez/LigaCup/actions/runs/48974676497)

The rehearsal restored the native archive inside network-isolated MySQL 8.4, applied the commercial migration to reconstruct the deployed schema, then applied both pending migrations. Every original column and row across all 16 baseline tables matched, including accounts, memberships, tokens, receipts, scores, media references and tournament identity. Generated down migrations reproduced the baseline. A second upgrade followed by native restoration also reproduced it. Finally, the original archive restored to its original digest.

| Recovery proof | SHA-256 |
| --- | --- |
| Encrypted recovery file | `33737344d11a1ec958daa2b334a735d3c0980a6d9788cd769d14495ae0378291` |
| Original SQL and canonical native restore | `46316d0c97a4344e02bd9a157ba828962ac0e170e0af25c27556b38a1cdfcab7` |
| Reconstructed commercial baseline, canonical native restore | `764c4ac413a9b4b4e81fccb99e91c188d4fa0a5c2b0bacaacd38a7480c1ce73d` |

The archive cannot recover changes made later to tournament 3 or tournaments 8–10. The live export establishes their current inventory and visibility. At release, the workflow must quiesce staging, take and restore-test a fresh native dump, archive the prior managed files and protected uploads, and upload the encrypted recovery artifact before applying either migration. If recovery is required after new organizer data has been written, use that release’s native recovery point and matching application files. The generated down scripts remove the new feature data. [Recovery verifier](../../scripts/release/recovery.py) · [Deployment sequence](../../.github/actions/deploy/action.yml)

## Regression evidence

| Check | Local result |
| --- | --- |
| Backend and providers | Release build passed with zero warnings. SQLite/default passed 157 with 12 environment-dependent skips. With real MySQL enabled all 169 passed. The focused real-MySQL run passed 50 and the migration/import selection passed 8. These runs overlap. |
| Import and recovery | Historical dry run, import and verification passed. Both native recovery tests passed. Populated commercial and organizer data survived downgrade and re-upgrade in the migration tests. |
| Web | 50 frontend tests passed. Production and browser-review builds passed. NuGet audit passed. npm reported zero production findings. Its full audit matched the existing reviewed tooling baseline of 14 moderate and one high. |
| Browser | Edge passed 108 Danish and English viewport checks. The organizer and genuine Google journeys produced 31 and 8 screenshots respectively. |
| Release protections | All 10 simulated protection tests passed. The API, web and database archives passed the release member policy and credential scan. The web archive contains the Maps SDK loader, Places autocomplete and text search, and advanced markers. The controlled adapter, local Maps configuration and genuine footage are excluded. |

Browser and service coverage included organization and role isolation, draft resumption, pinned venue snapshots, pitch and parking inheritance, category overrides, contacts, early publication, generation and team/pitch conflict detection. On the authorized `http://localhost:4200` origin, genuine Places searches populated a venue and a street address. Edge verified drag and save, the exact entrance marker in private preview and public pages, consent persistence across tournaments, cross-tab withdrawal, failure fallback and organizer-disabled maps. No provider requests preceded consent or viewport proximity. [Organizer tests](../../LigaCup.Domain.Tests/OrganizerPlanningTests.cs) · [Browser journeys](../../scripts/review-liga4-r2b.py) · [Accepted screenshot gallery](../../artifacts/liga4-r2b/index.html)

**Connector/NET TLS.** The previous investigation reproduced a concurrent dictionary exception in `MySql.Data 26.10.0` during `Ssl.StartSSLAsync` on parallel cold initialization. This run used the CI setting that serializes xUnit collections for MySQL while retaining concurrent transaction tests. The provider issue remains open independently of the green application checks. [Investigation](LIGA4-R2A-organizer-ux-refinement.md#mysql-initialization-investigation)

## Hosted Maps acceptance

The current protected staging runtime returned HTTP 200 with the expected API origin and deployed release. It has no Maps browser key. GitHub lists `GOOGLE_MAPS_API_KEY` at repository scope. No staging-specific override was configured. The candidate selects `GOOGLE_MAPS_STAGING_API_KEY` first and falls back to the repository secret when creating the staging runtime overlay. The owner’s restriction settings include the staging web origin, Maps JavaScript API and Places API (New). Hosted verification requires the authorized release. [Workflow](../../.github/workflows/release.yml) · [Runtime overlay](../../scripts/release/deploy.py)

1. Through the staging gate, verify readiness, release SHA, latest migration and presence of the runtime key using boolean-only output. Confirm the private media endpoints still return HTTP 404 to anonymous visitors.
2. Use disposable staging fixtures authorized for acceptance. In an organizer session, select a real Places suggestion, verify populated address fields, move the entrance marker and compare its saved coordinates in the draft preview. Verify anonymous access to the draft returns HTTP 404.
3. In a fresh anonymous browser, visit the first published map-enabled fixture. Check category order, the clickable address and zero Google requests, including after scrolling to the placeholder. Grant consent, check genuine attributed tiles and compare the marker coordinates to the saved entrance.
4. Visit a second enabled event on mobile. Check zero Google requests while the section is outside the lazy-load threshold, then automatic display near the viewport. Withdraw in another tab, revisit and verify the frame unloads and requests cease. Verify an organizer-disabled event has only the clickable address. Block the Google SDK in the test browser and confirm the directions fallback. Repeat in Danish and English at desktop and mobile widths. Retain screenshots and aggregate network counts without key-bearing URLs.
5. Compare the ten original records and their visibility to the encrypted reference inventory. Retire only the separately authorized disposable acceptance fixtures.

## Owner release decision

The repository gate currently has `AUTO_STAGING=true`, `STAGING_ENABLED=true` and `PRODUCTION_ENABLED=false`. Staging still pins the deployed commit and commercial migration. The integration commit carries `[staging-inventory]`, which selects read-only inventory on a development push and skips staging deployment.

1. Authorize a fast-forward push of the exact integration SHA to `feature/ligacup-2.0` for CI and inventory. Recheck the branch tip and inventory before changing staging approvals. A diverged branch requires a new candidate.
2. Authorize that SHA for staging only. Set `APPROVED_STAGING_COMMIT` to the full SHA and `APPROVED_MIGRATION` to `20261212204102_TournamentVenueMap`. Run `inspect-staging` and verify the two pending migrations above. Dispatch `staging` from the pinned development revision with `initialize_staging_markers=false`. Require a verified fresh recovery artifact and successful staging smoke checks.
3. Authorize the disposable staging fixtures for hosted Maps acceptance if that validation is to run. The two deferred visual items remain in the [visual backlog](../backlog.md).
