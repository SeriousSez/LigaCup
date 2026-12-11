# LIGA3B · SQLite migration, recovery and security

12 December 2026. A synthetic SQLite backup containing three tournament formats was imported into local MySQL 8.4.13. Every expected application row and all three public detail projections reconciled. The same verification passed on an independent MySQL restore. Existing passwords worked, historical sessions were rejected and an authenticated retry returned its original receipt.

## Baseline and scope

The initial working tree on `feature/ligacup-2.0` matched the 28-file LIGA1 + LIGA3A inventory. The local checkpoint is `7f7f40fda04f391036a86b64e472d749449a9acc`, with parent `0a4763d`. Baseline reruns passed 142 default backend tests, 36 MySQL integration tests and 32 frontend tests. The checkpoint reported one high NuGet advisory and 33 affected npm packages. LIGA3B is a subsequent unstaged working-tree change. All database traffic for this rehearsal went to synthetic local databases. Infrastructure details below come from the owner. [LIGA3A baseline](LIGA3A-mysql-foundation.md)

## Running the importer

1. Stop all application writers, including background jobs and upload handlers. Capture the SQLite file using the SQLite online backup API or the SQLite shell's `.backup` command, for example `sqlite3 original.db ".backup 'snapshot.db'"`. Freeze and copy the matching API `wwwroot/uploads/rules` tree at the same boundary. Keep an existing empty directory if the source has no uploads. Record backup and media digests and keep a protected original. Copying a lone live WAL-mode database can omit committed changes.
2. Select a dedicated, pre-created, empty MySQL **database**. Keep the API offline to prevent startup seeding or other writers. The utility can create its own MySQL tables, or accept an already migrated empty application schema. It validates the supplied database name against both the connection string and the connected server. Use an account with visibility over the target schema and rights for its EF migrations, including the schema default collation. A loopback integration schema named `ligacup_it_rehearsal` falls within the Compose test account's grants.
3. Build the migration project. Set `LIGACUP_IMPORT_MYSQL` in the process environment and run the compiled DLL with `dry-run`, `import` and `verify` in that order. The example in the README shows the exact flags. Review warnings, particularly missing ownership assumptions, timestamp precision and orphaned files. For an absolute upload URL, supply the exact old application base, including any virtual directory. Supply the new base only for deliberate URL changes. Local media directories are the contents of the upload roots. The process never fetches a referenced URL. [PowerShell commands](../../README.md#migrating-a-local-sqlite-backup)
4. Save stdout to a different JSON report for each run. Keep reports private because asset paths can identify tournaments. Each report includes mode, stage, exit code, commit acknowledgement, severity-coded findings, expected and actual table/tournament counts, response comparisons, timestamp and URL transformation counts, file digests and media status. Preserve the frozen backup, both upload trees and the successful reports for the cutover decision.

| Exit | Meaning and operator action |
|---|---|
| 0 | The selected mode completed. Only a successful import sets `committed` to true. |
| 2 | Invalid CLI syntax. Usage goes to stderr before a plan exists. |
| 3 | Validation or reconciliation blocked the operation. Inspect the code and location and resolve the cause on an authorized working copy. |
| 4 | An operational or provider failure interrupted the run. The report identifies the stage and sanitized exception type or MySQL error number. Inspect target state before retrying, particularly after a connection loss at commit. |

## Schema, data and transaction boundary

The console project references the existing persistence model and application projections. API startup has no reference to the importer. The utility opens a standalone source file read-only and immutable, refuses sidecar files and uses SQLite's backup API to read the snapshot in memory. All source queries and projection work use that private copy.

Supported input is the complete SQLite migration chain from `20260910110941_InitialSchema` through `20261113000000_CommandReceipts`. Preflight checks the actual EF history, expected tables and mapped columns and rejects custom views/triggers, unknown versions and inconsistent integrity or foreign keys. For an older source, restore a disposable copy, review and run the SQLite upgrade on that copy, then create a fresh backup and rerun preflight. The target uses its own `20261211222458_InitialMySql` history and its own singleton `LigaCupWriteLock` row.

Preflight checks positive and unique numeric identifiers, the ability to generate another integer ID, nullability, scalar types, enum values, target string limits, UTC dates representable by MySQL and unique slug, tournament/team name and token keys. Username and email share a login namespace. Folding uses the target MySQL `LOWER` and the configured binary collation. Cross-account collisions block the import. Existing history and table names, unexpected target rows, views, triggers, routines, events, column names, storage engines and text collations are checked as applicable. A dry-run on a bare target stops before DDL.

Every EF foreign key is checked. Additional checks cover tournament ownership of groups, match participants, FirstHomeTeamId, event team participation and player attribution. Both nullable relationships and explicit IDs survive import. Dates preserve UTC wall time at MySQL microsecond precision. A seventh fractional digit is truncated and counted as a warning. Ambiguous dates and unrepresentable values block the run.

The utility creates an empty schema if required, acquires the existing database writer lock, checks emptiness again and inserts parents before children in batches of 250. All application inserts, readback and reconciliation share one InnoDB transaction. Schema creation uses MySQL DDL and can survive a failed import. Unknown or partially migrated schema contents block further imports and require inspection. There is no reset operation.

| Records | Treatment |
|---|---|
| Users | Preserve IDs, flags, roles, profile values, login timestamps and password hash strings exactly. |
| Tournaments, groups, teams and players | Preserve every mapped field, including rules, parking, grouping, sorts and adjustments, subject to the reported timestamp and URL transformations. |
| Matches and events | Preserve nullable participants, group, bracket stage, placeholders, rounds, fixture order, score, penalties, clocks, event and player IDs. |
| Refresh tokens | Expected target count is zero for all active, expired and revoked source sessions. API validation requires the persisted session hash, so old access tokens also fail, even with the same signing key. |
| Command receipts | Preserve the authenticated user-ID/key, uppercase request hash, status, content type and body. Incompatible or orphaned receipts block import. A newly authenticated user with the same ID can replay the same method, path, body and key. The stored response is historical and can contain an old revision or URL. Reload the current resource before editing. |
| EF and lock infrastructure | The target migration creates these. Source lock state, migration history and SQLite system tables are excluded from application inserts. |

Readback compares counts, primary-key sets and every mapped property with the expected snapshot. It also checks per-tournament child counts and the next MySQL AUTO_INCREMENT value for each generated integer key. Next IDs must exceed the maximum **imported** ID. Historical SQLite sequence gaps above that maximum are outside the import contract. An extra row, changed nullable link or scalar mismatch blocks success. The utility then builds both public tournament detail responses through the application service using a common instant for live clocks. This covers standings, ordering, player attribution, scorer lists, sanitized rules/parking and knockout participants/progression. Raw stored fields are checked independently of the rendered DTOs.

## Media

Rules and parking use HTML attributes referencing the API's `/uploads/rules/` route. The team logo field can point to the same files. The frontend default `/assets/parking.png` is part of the static build. AngleSharp identifies actual `src` and `href` attributes. Rewrites splice only the owned URL into the original text. Unrelated external origins and surrounding markup retain their content. Root-relative upload references can be inventoried without an old base. An absolute upload-shaped reference needs an explicit owner base to distinguish owned and external files.

Each source file receives a relative path and SHA-256 digest. Missing referenced files and conflicting existing destinations block the operation. Orphans are listed, retained in the source backup and excluded from the destination. Traversal components, linked paths and unsafe filenames are rejected. Use trusted, quiescent directories controlled by the operator. New files are copied to a temporary file in their destination directory, checked and moved with overwrite disabled. A matching existing file can be reused. Destination hashes are checked before SQL commit and by standalone verification.

SQL and filesystem operations have separate durability boundaries. A failure during media transfer can leave a subset of verified files in a private destination while application rows roll back. Correct the cause and retry the unchanged, frozen input against the empty target. An inconsistent existing file always requires operator review.

## Rehearsal evidence and recovery

The fixture creates disposable datasets with Danish and supplementary Unicode characters, league, groups-to-knockout and knockout-only formats, a running match, completed ties, a penalty winner, a partially populated final, player attribution, points adjustments, a high-precision timestamp, uploaded media and an external link. It obtains real login tokens and a real scoring receipt from the original SQLite-backed API before taking the backup.

| Table | Source | Verified target |
|---|---:|---:|
| Users | 1 | 1 |
| Tournaments | 3 | 3 |
| Groups | 1 | 1 |
| Teams | 6 | 6 |
| Players | 3 | 3 |
| Matches | 5 | 5 |
| MatchEvents | 3 | 3 |
| CommandReceipts | 1 | 1 |
| RefreshTokens | 1 | 0 by policy |

Tournament IDs 100, 200 and 300 each retained two teams, one player and one event. Their match counts were 1, 2 and 2. Three owned absolute rules URLs changed origin. All three parking references retained the same relative image and their unrelated external link. One referenced file was verified at its destination and one orphan remained at source. Verification detected a deliberately altered fixture order even with equal table counts.

| Rehearsed operation | Observed outcome |
|---|---|
| SQLite online backup and independent restore | The restored SQLite copy served the historical public detail and accepted the original password. The frozen backup's SHA-256 digest was identical before and after the migration and subsequent target writes. |
| Dry-run, import, independent verify | A bare target passed dry-run without creating its schema or upload directory. A separate CLI process also exercised all three modes and rejected a mismatched database name. |
| Failure during SQL import | A test-only match constraint rejected a row after parent inserts. Users and teams rolled back. After removing the injected constraint, the normal empty-target checks and the entire import passed on the same schema. |
| Interrupted media state | An unrelated destination file blocked execution and retained its contents. A pre-existing matching file was reused on retry. Removing the destination asset after import made verification fail. |
| Repeat, identity and auth | Re-import rejected populated tables. A new tournament received an ID above 300. Historical JWT and refresh both received HTTP 401. Fresh login with the old password authorized administration. Replaying the historical scoring request returned the exact stored reply and kept the score at 3. |
| MySQL backup and restore | The integration container ran native `mysqldump --single-transaction --no-tablespaces --set-gtid-purged=OFF` for the synthetic imported schema. Native `mysql` loaded the dump into a second empty schema. Full reconciliation against the same frozen SQLite/media backup passed. Credentials stayed outside command arguments. |
| Pre-write application rollback | With intake stopped, a separately configured API host opened the restored SQLite copy and served the historical tournament while the MySQL host served its imported counterpart. This rehearsed the provider/config rollback locally. The source copy retained its original session data. |

**Before accepting new writes**, stop both applications, retain the MySQL backup and media, and repoint the prior application release to the verified SQLite restore and matching asset tree. Check public tournament, media, score, login and environment identity before reopening. Choose explicitly whether restored historical sessions may resume and rotate or revoke them if necessary.

**After MySQL has accepted new writes**, an old SQLite snapshot can lose registrations, scores, receipts, token revocations and uploads. Freeze writers, retain the current MySQL logical backup and media, then prefer a compatible application rollback against current MySQL or a forward repair. For data recovery, restore MySQL to an isolated target and reconcile the post-cutover changes before reopening. Returning to SQLite at that point requires an approved, separately implemented and verified reverse migration or an explicit loss/re-entry decision. The rehearsal demonstrated divergence after a new MySQL tournament and sign-in. It did not reverse those writes.

## Concurrency measurement

Every editing command, login and token rotation acquires the same InnoDB row before reading mutable state. Independent tournaments therefore compete for one writer slot per database. Public reads do not take that lock. The benchmark used a dedicated loopback MySQL 8.4.13 container, an in-process ASP.NET Core test host, three score workers, three public detail workers and one sign-in worker. Startup, import, login warmup and final assertions were outside the timed interval.

| Operation | Requests | p50 | p95 | Maximum |
|---|---:|---:|---:|---:|
| Score increment | 36 | 156.6 ms | 570.2 ms | 612.3 ms |
| Public detail | 36 | 98.9 ms | 152.2 ms | 153.8 ms |
| Sign-in | 8 | 153.5 ms | 478.4 ms | 478.4 ms |

80 requests completed in 2.53 seconds, **31.64 requests/s**, with **zero failures** and all 36 increments persisted. Global InnoDB row-lock counters increased by 21 waits and 1,328 cumulative milliseconds on the otherwise idle server. These counters cover all row locks. This single synthetic run excludes IIS, WAN, browser rendering and hosted resource limits. Retain the current lock. Repeat with representative scale before deciding whether tournament-scoped coordination justifies changes to cross-tournament and authentication transactions.

## Security and owner actions

The high NuGet finding was Microsoft.Bcl.Cryptography 10.0.2. Untrusted JSON or CBOR validation can consume excessive CPU. LigaCup processes JSON and uses JWT authentication. Repository inspection establishes dependency exposure, without establishing that every affected parsing path is reachable. The direct application-service override to 10.0.16 is the first patched .NET 10 version and resolves the shared dependency for all consumers. The final NuGet audit returned zero identified vulnerable packages in all six projects. [Microsoft security advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

The complete checkpoint path graph below is factored at shared nodes. Each arrow lists all immediate children on a path to the affected package. Domain and Infrastructure had no path. Reproduce from the checkpoint with `dotnet nuget why LigaCup.slnx Microsoft.Bcl.Cryptography`.

| From | Children on affected paths |
|---|---|
| LigaCup.Domain.Tests | LigaCup.API, LigaCup.ApplicationService |
| LigaCup.API | LigaCup.ApplicationService, Microsoft.AspNetCore.Authentication.JwtBearer 10.0.12 |
| LigaCup.ApplicationService | Microsoft.AspNetCore.Authentication.JwtBearer 10.0.12, Microsoft.IdentityModel.Tokens 8.22.0, System.IdentityModel.Tokens.Jwt 8.22.0 |
| Microsoft.AspNetCore.Authentication.JwtBearer 10.0.12 | Microsoft.IdentityModel.Protocols.OpenIdConnect 8.19.2 |
| Microsoft.IdentityModel.Protocols.OpenIdConnect 8.19.2 | Microsoft.IdentityModel.Protocols 8.19.2, System.IdentityModel.Tokens.Jwt 8.22.0 |
| Microsoft.IdentityModel.Protocols 8.19.2 | Microsoft.IdentityModel.Tokens 8.22.0 |
| System.IdentityModel.Tokens.Jwt 8.22.0 | Microsoft.IdentityModel.JsonWebTokens 8.22.0, Microsoft.IdentityModel.Tokens 8.22.0 |
| Microsoft.IdentityModel.JsonWebTokens 8.22.0 | Microsoft.IdentityModel.Tokens 8.22.0 |
| Microsoft.IdentityModel.Tokens 8.22.0 | Microsoft.Bcl.Cryptography 10.0.2 |

**Patch the runtime separately.** The local tests executed on .NET 10.0.14. The same advisory covers runtime versions through 10.0.15. Install a supported patched .NET 10 SDK/runtime and ASP.NET Core servicing update on developer/build machines. For the proposed self-contained API artifact, inspect its runtime pack and verify 10.0.16 or a later patched version before promotion. For framework-dependent deployments, verify the host runtime. Hosted versions were outside this rehearsal.

**Rotate reused credentials.** Development settings now contain the provider, local SQLite path and logging. Use the README's per-developer user secrets or `Jwt__Key`, `Admin__Username`, `Admin__Email` and `Admin__Password` environment settings. Without a persisted development signing key the API generates one per run. Treat any historically tracked signing key or administrator password as public. Replace each reused signing key, reset the affected **stored account password** and revoke affected sessions. Changing the bootstrap password only provisions a missing account. Review any reuse of admin identities across environments. The Git checkpoint and earlier history still exist.

### npm remediation

The initial audit reported 33 affected packages (4 critical, 12 high, 17 moderate). The final full audit reports 15 (0 critical, 1 high, 14 moderate) and exits 1. The final production dependency audit excluding dev packages reports **zero** and exits 0. DOMPurify moved to 3.5.1, the Angular framework and compiler to 21.2.27 and the Angular CLI/build to 21.2.33. A clean same-major peer resolution produced the lockfile after incremental resolution conflicted with the old exact Angular peer versions. Installation from that lockfile, the regression suite and the production build passed.

All four critical package entries cleared at that severity. The critical worker-pool advisory cleared with piscina 5.3.2 and also cleared the inherited critical classification on @angular/build. Windows process spawning updated to cross-spawn 7.1.2 and Express proxy handling to proxy-addr 2.0.8. The runtime changes address DOMPurify, router and the SignalR Node WebSocket dependency. The package and advisory tables below distinguish shipped dependency metadata from actual browser behavior.

The remaining leaf findings concern tar, css-what, glob and minimatch. The Angular CLI pins pacote 21.5.1 and the builder pins beasties 0.4.1. Registry checks found that the latest compatible tar 7, css-what 7, glob 13 and minimatch 10 still fall in affected ranges. The package and trust-metadata consumers constrain these majors. Keep build inputs and archives trusted and build in an isolated runner without deployment credentials. Track upstream compatible backports or test a coordinated Angular CLI/build upgrade in a separate branch, including package retrieval, Windows builds, CSS inlining and frontend tests. Blind cross-major overrides and audit suppression would invalidate this verification.

## Validation and repeatability

| Check | Result |
|---|---|
| Backend Release solution build | Succeeded, zero warnings and errors. Oracle provider and EF Core remain at 10.0.12. |
| Complete default backend suite | 142 passed. Opt-in MySQL, migration and benchmark tests are exercised separately. |
| MySQL integration category | 36 passed, zero skipped. Some shared HTTP cases also run on SQLite. |
| Migration category | Six real local cases, including CLI execution, HTTP auth, receipt replay, media, data errors, transactional failure, SQLite restore and native MySQL dump/restore. |
| Benchmark | One opt-in case passed. |
| Frontend | Clean npm installation, 32 regression tests passed, Angular production build succeeded. Initial bundle 476.76 kB, estimated transfer 124.56 kB. |
| Audits | Full and production npm counts above. NuGet including transitives clear. |
| Repository | Whitespace checked across tracked and new source files. LIGA3B is unstaged. The deployment workflow, hosting and GitHub secrets were outside the changes. |

The default test run uses SQLite. For the other runs, use the README Compose setup and loopback integration account, then run the following in PowerShell from the repository root. Supply the actual integration container ID from that Compose project. The dump test skips when the container is unspecified. The benchmark is opt-in and should run alone. This rehearsal used a distinct Compose project on loopback port 33485.

```powershell
dotnet build LigaCup.slnx -c Release
dotnet test LigaCup.Domain.Tests -c Release --no-build
# Set the local integration password and port as documented in the README.
$env:LIGACUP_TEST_MYSQL = '1'
$env:LIGACUP_TEST_CONTAINER = docker compose --env-file .env.ligacup-mysql -f compose.mysql.yml --profile test ps -q integration
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'Category=DatabaseIntegration&Provider!=SQLite'
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'Category=Migration'
$env:LIGACUP_BENCHMARK = '1'
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'Category=Benchmark' --logger 'console;verbosity=detailed'
```

**Limits.** The importer holds the SQLite snapshot and object graphs in memory. Measure memory, disk space, backup sizes, DDL permissions and maintenance-window duration on a representative authorized copy before a real cutover. It targets the known EF schema and application upload conventions, with one old and one new API base. Custom storage, hand-modified schemas and assets in arbitrary CSS or scripts need separate inventory. A report compares the frozen state before new writes. A successful synthetic rehearsal establishes neither hosted compatibility nor recovery of an unsaved live change.

## LIGA3C deployment preparation

Keep the existing workflow inactive. Its main-branch push and manual-dispatch triggers can still operate on legacy deployment paths with the newly retargeted FTP account. The production Angular environment still contains the legacy API origin. The following mappings are the required inputs to a future replacement.

| Setting | Production | Staging |
|---|---|---|
| Frontend and directory | https://ligacupfodbold.dk · confirm web root and co-host exclusions | https://staging.ligacupfodbold.dk · `/staging` |
| API and directory | https://api.ligacupfodbold.dk · `/api` | https://staging.api.ligacupfodbold.dk · `/staging.api` |
| Database server | `mysql23.unoeuro.com`, owner reports 8.4.13-13 | Same server |
| `Database__Provider` / `Database__ExpectedName` | `MySql` / `ligacupfodbold_dk_db` | `MySql` / `ligacupfodbold_dk_db_staging` |
| Secret for `ConnectionStrings__LigaCupMySql` | `__MYSQL_CONNECTION_STRING__` | `__MYSQL_CONNECTION_STRING__STAGING__` |
| FTPS host, user, password | `FTP_SERVER`, `FTP_USERNAME`, `FTP_PASSWORD` | Same repository names, staging directory boundary |
| Secret for `Jwt__Key` | `JWT_KEY` | Proposed independent `JWT_KEY_STAGING` |
| Secrets for `Admin__Username`, `Admin__Email`, `Admin__Password` | `ADMIN_USERNAME`, `ADMIN_EMAIL`, `ADMIN_PASSWORD` | Proposed independent `ADMIN_USERNAME_STAGING`, `ADMIN_EMAIL_STAGING`, `ADMIN_PASSWORD_STAGING` |
| Environment / proposed JWT issuer and audience | `Production` / `LigaCup.Production` / `LigaCup.Clients.Production` | `Staging` / `LigaCup.Staging` / `LigaCup.Clients.Staging` |

1. Build the static frontend and self-contained API once with a patched runtime. Identify both artifacts by commit, release version and digest. Load the public API origin at runtime and inject server-side configuration after artifact selection. Limit CORS to each frontend origin. Keep secret values outside build logs, browser bundles and artifacts.
2. Automatically deploy to staging under an environment-specific concurrency group. Serialize database migration, FTPS transfers, offline markers, retries and recovery for that environment. Keep every path, health probe and cleanup scoped to its own app. Exclude uploaded files, backups and sibling applications from synchronization.
3. Require the exact stage-specific database identity, verified TLS, runtime patch, issuer/audience/key and bootstrap settings. Missing staging auth configuration must fail that deployment. Verify a staging token is rejected by production validation and vice versa. A new bootstrap identity alone does not disable imported production accounts. Use synthetic or specifically authorized sanitized staging data and independent accounts/passwords.
4. Retain the prior release manifest and a tested backup of the selected database and uploads. Freeze writes for any initial conversion, run dry-run/import/verify separately from ordinary application startup, approve the result and retain its report. Smoke-test DB-backed readiness, a historical public tournament, image fetch, login, authorized staging score update/replay and SignalR. Initialize the production smoke plan with read-only checks before opening writes.
5. Protect production with a mandatory manual environment approval after the staging soak and restore evidence. Promote the exact successful staging artifact digests with production runtime settings. Record release, database migration level, asset manifest, approval and rollback point. Before new writes the verified source restore is available. After writes, use the current MySQL recovery plan above.

## Changed files

| Area | Paths relative to the repository root |
|---|---|
| Utility | `LigaCup.Migration/LigaCup.Migration.csproj`, `Program.cs`, `ImportReport.cs`, `DatabaseSnapshot.cs`, `MediaPlan.cs`, `TournamentImport.cs` (all under `LigaCup.Migration/`) |
| Solution and application | `LigaCup.slnx`, `LigaCup.ApplicationService/LigaCup.ApplicationService.csproj`, `LigaCup.ApplicationService/Mapping/DtoMapper.cs`, `LigaCup.ApplicationService/Services/TournamentService.cs`, `LigaCup.API/appsettings.Development.json` |
| Rehearsals | `LigaCup.Domain.Tests/LigaCup.Domain.Tests.csproj`, `MigrationFixture.cs`, `MigrationTests.cs`, `MigrationLoadTests.cs` (all under `LigaCup.Domain.Tests/`) |
| Frontend | `ligacup-web/package.json`, `ligacup-web/package-lock.json` |
| Documentation | `README.md`, `docs/reviews/LIGA3B-migration-and-security.md` |

## npm audit inventory

### Package exposure and compatibility

Each row shows the resolved versions at the checkpoint and in the reviewed lockfile. “Inherited” entries in the audit arise from affected dependencies. The npm severity totals count package entries, including these parents.

| Package | Relationship and use | Before → after | Final audit | Exposure in LigaCup |
|---|---|---|---|---|
| @angular/build | Direct dev | 21.2.23 → 21.2.33 | moderate · inherited | Compiles the static site and inlines critical CSS. Its critical baseline classification came from the worker-pool dependency. |
| @angular/cli | Direct dev | 21.2.23 → 21.2.33 | moderate · inherited | Local and CI builds use the CLI. Its MCP server, package installation and update commands are separate tool surfaces. |
| @angular/router | Direct runtime graph | 21.2.23 → 21.2.27 | clear | The browser uses links and route matching. All three advisories concern server rendering. LigaCup builds a static SPA. |
| @hono/node-server | Transitive dev | 2.1.1 → 2.1.11 | clear | HTTP adapter under the Angular CLI MCP SDK. The application serves its API through ASP.NET Core. |
| @modelcontextprotocol/sdk | Transitive dev | 1.30.0 → 1.32.1 | clear | CLI MCP support. Neither the application nor the normal Angular production build starts an MCP server. |
| @sigstore/tuf | Transitive dev | 4.0.2 → 4.0.2 | moderate · inherited | CLI package verification through sigstore. Indirect minimatch exposure during package operations. |
| @tufjs/models | Transitive dev | 4.1.0 → 4.1.0 | moderate · inherited | TUF pattern matching in CLI package verification. Its minimatch range retains the affected major. |
| beasties | Transitive dev | 0.4.1 → 0.4.1 | moderate · inherited | Angular critical CSS inlining parses project styles at build time. Current Angular 21 builder pins 0.4.1. |
| body-parser | Transitive dev | 2.3.0 → 2.4.0 | clear | Express request-body handling in Node tooling. The deployed backend uses ASP.NET Core. |
| brace-expansion | Transitive dev | 5.0.9 → 5.1.4 | clear | Build tooling expands glob patterns, normally repository-controlled. |
| cross-spawn | Transitive dev | 7.0.6 → 7.1.2 | clear | Development tooling starts subprocesses, including on Windows. The build host is the relevant boundary. |
| css-select | Transitive dev | 6.0.0 → 6.0.0 | moderate · inherited | Build-time selector engine under beasties. Version 6 requires css-what 7. |
| css-what | Transitive dev | 7.0.0 → 7.0.0 | moderate | Critical CSS parsing of build inputs. Current dependencies require 7.x and the fixes start in 8.x. |
| dompurify | Direct runtime graph | 3.4.17 → 3.5.1 | clear | The browser sanitizes rich HTML for rules, parking and pasted content. LigaCup configures allowlists and never enables SAFE_FOR_TEMPLATES. |
| fast-uri | Transitive dev | 3.1.7 → 3.1.9 | clear | Transitive URI handling during schema validation in tooling. No deployed Node validator. |
| glob | Transitive dev | 13.0.6 → 13.0.7 | moderate | Build and packaging file matching. Inputs normally come from the checkout. The fixes require a later major. |
| hono | Transitive dev | 4.13.7 → 4.13.24 | clear | CLI MCP HTTP routing/static serving. No Hono listener in the shipped site. |
| ignore-walk | Transitive dev | 8.0.0 → 8.0.0 | moderate · inherited | npm package file inventory in the CLI packaging chain, with minimatch 10. |
| ip-address | Transitive dev | 10.7.0 → 10.7.7 | clear | Address parsing in tooling and proxy support. The deployed API has its own server stack. |
| minimatch | Transitive dev | 10.2.6 → 10.2.6 | moderate | Patterns in local packaging and trust metadata. Dependencies pin ranges below the fixed major. |
| npm-packlist | Transitive dev | 10.0.4 → 10.0.4 | moderate · inherited | Package file discovery through ignore-walk. This is part of tooling package operations. |
| pacote | Transitive dev | 21.5.1 → 21.5.1 | moderate · inherited | Angular CLI package retrieval and extraction. Angular 21 pins 21.5.1. The 21.x line constrains tar to 7. |
| piscina | Transitive dev | 5.2.0 → 5.3.2 | clear | Angular runs workers during builds. The critical advisory concerned worker options, which normally come from build configuration. |
| proxy-addr | Transitive dev | 2.0.7 → 2.0.8 | clear | Express proxy address processing in tooling. Hosted traffic terminates at IIS/ASP.NET Core. |
| qs | Transitive dev | 6.16.0 → 6.17.2 | clear | Query parsing/stringifying in tooling. The browser and API use their own HTTP implementations. |
| sigstore | Transitive dev | 4.1.1 → 4.1.1 | moderate · inherited | Package signature verification via TUF in CLI package operations. |
| source-map-js | Transitive dev | 1.2.1 → 1.3.0 | clear | Bundling and development source-map processing. Build inputs can reach the parser. |
| tar | Transitive dev | 7.5.22 → 7.5.24 | high | CLI dependency archive extraction and build/install tooling. A manipulated dependency archive could reach this code on the build host. |
| tuf-js | Transitive dev | 4.1.0 → 4.1.0 | moderate · inherited | CLI package verification and metadata processing through @tufjs/models. |
| undici | Transitive dev | 6.28.1, 7.29.0, 8.12.4 → 6.29.2, 7.30.1, 8.14.1 | clear | Node HTTP and WebSocket code used by development/test tools and node-gyp. Browsers use native networking. |
| vite | Transitive dev | 7.3.6 → 7.3.8 | clear | Angular development server and build integration. Editor-launch and dev file-serving features concern development hosts. |
| ws | Transitive runtime graph | 7.5.13 → 7.5.15 | clear | SignalR installs the Node WebSocket adapter in the production graph. The Angular browser client uses the native WebSocket API. |
| zod | Transitive dev | 4.3.6 → 4.6.6 | clear | Schema validation under CLI/MCP tooling. LigaCup does not ship a Node validation service. |

### Advisory ranges and available releases

Links identify individual registry advisories. For each reported interval the release column gives the first **published stable release above the affected installed version and outside that interval**, independently for each affected release line. A complete fix for the package must clear all its rows. The last column checks the final lockfile against that specific range. Different rows for one advisory can describe different major versions.

| Package and advisory | Severity | Affected interval | Affected installed → available release | Final affected versions |
|---|---|---|---|---|
| @angular/router [GHSA-ff3f-86qr-9cv3](https://github.com/advisories/GHSA-ff3f-86qr-9cv3) | high | `>=21.0.0 <21.2.24` | 21.2.23 → 21.2.24 | clear |
| @angular/router [GHSA-62vg-58rm-qff7](https://github.com/advisories/GHSA-62vg-58rm-qff7) | high | `>=21.0.0 <21.2.25` | 21.2.23 → 21.2.25 | clear |
| @angular/router [GHSA-57xq-rjx2-v5xh](https://github.com/advisories/GHSA-57xq-rjx2-v5xh) | high | `>=21.2.0 <21.2.25` | 21.2.23 → 21.2.25 | clear |
| @hono/node-server [GHSA-rmxm-3fg6-px4f](https://github.com/advisories/GHSA-rmxm-3fg6-px4f) | moderate | `>=1.19.10 <2.1.3` | 2.1.1 → 2.1.3 | clear |
| @hono/node-server [GHSA-jpvv-r467-5p4w](https://github.com/advisories/GHSA-jpvv-r467-5p4w) | moderate | `>=2.0.0 <2.1.6` | 2.1.1 → 2.1.6 | clear |
| @hono/node-server [GHSA-qv5m-9pm6-hqp3](https://github.com/advisories/GHSA-qv5m-9pm6-hqp3) | moderate | `>=2.0.0 <2.1.6` | 2.1.1 → 2.1.6 | clear |
| @modelcontextprotocol/sdk [GHSA-22jm-h49p-29qw](https://github.com/advisories/GHSA-22jm-h49p-29qw) | high | `>=1.24.0 <1.32.0` | 1.30.0 → 1.32.0 | clear |
| @modelcontextprotocol/sdk [GHSA-46jr-4wx8-v453](https://github.com/advisories/GHSA-46jr-4wx8-v453) | high | `>=1.3.0 <1.32.0` | 1.30.0 → 1.32.0 | clear |
| @modelcontextprotocol/sdk [GHSA-rvq5-wwqv-78pq](https://github.com/advisories/GHSA-rvq5-wwqv-78pq) | moderate | `>=1.6.0 <1.32.0` | 1.30.0 → 1.32.0 | clear |
| @modelcontextprotocol/sdk [GHSA-f897-62hf-6gxq](https://github.com/advisories/GHSA-f897-62hf-6gxq) | high | `>=1.10.0 <1.30.1` | 1.30.0 → 1.30.1 | clear |
| @modelcontextprotocol/sdk [GHSA-6prh-2h8m-c8cw](https://github.com/advisories/GHSA-6prh-2h8m-c8cw) | moderate | `<1.32.0` | 1.30.0 → 1.32.0 | clear |
| @modelcontextprotocol/sdk [GHSA-6qxp-vccf-f47h](https://github.com/advisories/GHSA-6qxp-vccf-f47h) | high | `>=1.12.0 <1.31.0` | 1.30.0 → 1.31.0 | clear |
| body-parser [GHSA-27r3-jxmh-p828](https://github.com/advisories/GHSA-27r3-jxmh-p828) | high | `>=2.0.0 <2.4.0` | 2.3.0 → 2.4.0 | clear |
| brace-expansion [GHSA-q2hr-2g5m-vwhr](https://github.com/advisories/GHSA-q2hr-2g5m-vwhr) | moderate | `>=4.0.0 <5.0.12` | 5.0.9 → 5.0.12 | clear |
| brace-expansion [GHSA-qhr7-859c-m2p7](https://github.com/advisories/GHSA-qhr7-859c-m2p7) | high | `>=4.0.0 <5.0.11` | 5.0.9 → 5.0.11 | clear |
| brace-expansion [GHSA-6j4f-fj2g-mc7p](https://github.com/advisories/GHSA-6j4f-fj2g-mc7p) | high | `>=4.0.0 <5.0.10` | 5.0.9 → 5.0.10 | clear |
| cross-spawn [GHSA-ghv9-86vm-4v8m](https://github.com/advisories/GHSA-ghv9-86vm-4v8m) | critical | `>=7.0.0 <7.1.0` | 7.0.6 → 7.1.0 | clear |
| cross-spawn [GHSA-m6qr-m48x-3xhh](https://github.com/advisories/GHSA-m6qr-m48x-3xhh) | high | `>=7.0.4 <7.1.0` | 7.0.6 → 7.1.0 | clear |
| cross-spawn [GHSA-w3gc-668g-rf8f](https://github.com/advisories/GHSA-w3gc-668g-rf8f) | high | `>=7.0.0 <7.1.1` | 7.0.6 → 7.1.1 | clear |
| css-what [GHSA-4x64-245j-54h4](https://github.com/advisories/GHSA-4x64-245j-54h4) | moderate | `>=3.0.0 <8.1.0` | 7.0.0 → 8.1.0 | 7.0.0 |
| css-what [GHSA-2xp8-p559-r942](https://github.com/advisories/GHSA-2xp8-p559-r942) | moderate | `>=2.0.0 <8.1.0` | 7.0.0 → 8.1.0 | 7.0.0 |
| css-what [GHSA-9j36-46c5-8qff](https://github.com/advisories/GHSA-9j36-46c5-8qff) | moderate | `>=3.0.0 <8.1.0` | 7.0.0 → 8.1.0 | 7.0.0 |
| dompurify [GHSA-qm7q-q8h9-jg8q](https://github.com/advisories/GHSA-qm7q-q8h9-jg8q) | moderate | `<3.4.18` | 3.4.17 → 3.4.18 | clear |
| dompurify [GHSA-hrxw-jjj6-2g2j](https://github.com/advisories/GHSA-hrxw-jjj6-2g2j) | high | `<3.5.0` | 3.4.17 → 3.5.0 | clear |
| fast-uri [GHSA-hrr3-gc8f-f4qj](https://github.com/advisories/GHSA-hrr3-gc8f-f4qj) | moderate | `>=3.0.0 <3.1.8` | 3.1.7 → 3.1.8 | clear |
| fast-uri [GHSA-w74x-v6f9-j3xg](https://github.com/advisories/GHSA-w74x-v6f9-j3xg) | moderate | `>=3.0.0 <3.1.9` | 3.1.7 → 3.1.9 | clear |
| fast-uri [GHSA-xhq7-xmqj-769h](https://github.com/advisories/GHSA-xhq7-xmqj-769h) | low | `>=3.0.0 <3.1.9` | 3.1.7 → 3.1.9 | clear |
| fast-uri [GHSA-wjr9-j795-jxcr](https://github.com/advisories/GHSA-wjr9-j795-jxcr) | moderate | `>=3.1.3 <3.1.9` | 3.1.7 → 3.1.9 | clear |
| fast-uri [GHSA-333x-w4r6-6crp](https://github.com/advisories/GHSA-333x-w4r6-6crp) | low | `>=3.0.0 <3.1.9` | 3.1.7 → 3.1.9 | clear |
| glob [GHSA-3g3m-2fjr-6pw4](https://github.com/advisories/GHSA-3g3m-2fjr-6pw4) | moderate | `>=9.0.0 <13.0.7` | 13.0.6 → 13.0.7 | clear |
| glob [GHSA-qxr8-q827-836c](https://github.com/advisories/GHSA-qxr8-q827-836c) | moderate | `>=13.0.5 <=14.0.5` | 13.0.6 → 14.0.6<br>13.0.7 → 14.0.6 | 13.0.7 |
| glob [GHSA-c6wh-w8c3-cv3g](https://github.com/advisories/GHSA-c6wh-w8c3-cv3g) | moderate | `<=14.0.5` | 13.0.6 → 14.0.6<br>13.0.7 → 14.0.6 | 13.0.7 |
| hono [GHSA-5r4p-p66f-jhc7](https://github.com/advisories/GHSA-5r4p-p66f-jhc7) | moderate | `>=4.12.4 <4.13.11` | 4.13.7 → 4.13.11 | clear |
| hono [GHSA-4m76-xfj5-7975](https://github.com/advisories/GHSA-4m76-xfj5-7975) | moderate | `<4.13.16` | 4.13.7 → 4.13.16 | clear |
| hono [GHSA-h7mg-cq63-vhpq](https://github.com/advisories/GHSA-h7mg-cq63-vhpq) | moderate | `>=4.1.4 <=4.13.15` | 4.13.7 → 4.13.16 | clear |
| hono [GHSA-46wx-v44x-9hh2](https://github.com/advisories/GHSA-46wx-v44x-9hh2) | moderate | `<4.13.16` | 4.13.7 → 4.13.16 | clear |
| hono [GHSA-4h7h-rv7c-7m2v](https://github.com/advisories/GHSA-4h7h-rv7c-7m2v) | moderate | `>=4.5.1 <=4.13.15` | 4.13.7 → 4.13.16 | clear |
| hono [GHSA-3gg2-335m-rxc6](https://github.com/advisories/GHSA-3gg2-335m-rxc6) | low | `>=3.12.0 <=4.13.15` | 4.13.7 → 4.13.16 | clear |
| ip-address [GHSA-j6r3-76f7-8jcv](https://github.com/advisories/GHSA-j6r3-76f7-8jcv) | moderate | `<=10.7.0` | 10.7.0 → 10.7.1 | clear |
| ip-address [GHSA-h3mg-xc3c-68pw](https://github.com/advisories/GHSA-h3mg-xc3c-68pw) | moderate | `<=10.7.0` | 10.7.0 → 10.7.1 | clear |
| ip-address [GHSA-rxp7-6hxx-x8q5](https://github.com/advisories/GHSA-rxp7-6hxx-x8q5) | moderate | `<=10.7.3` | 10.7.0 → 10.7.4 | clear |
| minimatch [GHSA-g3hv-75wg-m249](https://github.com/advisories/GHSA-g3hv-75wg-m249) | moderate | `>=7.0.0 <11.0.1` | 10.2.6 → 11.0.1 | 10.2.6 |
| minimatch [GHSA-c859-jr93-m5j4](https://github.com/advisories/GHSA-c859-jr93-m5j4) | moderate | `>=7.4.0 <=11.0.7` | 10.2.6 → 11.0.8 | 10.2.6 |
| piscina [GHSA-67c8-pqhq-4rmx](https://github.com/advisories/GHSA-67c8-pqhq-4rmx) | critical | `>=5.0.0 <5.3.2` | 5.2.0 → 5.3.2 | clear |
| proxy-addr [GHSA-jqcg-44mw-7w3h](https://github.com/advisories/GHSA-jqcg-44mw-7w3h) | critical | `>=1.1.0 <2.0.8` | 2.0.7 → 2.0.8 | clear |
| qs [GHSA-6pq8-jhm2-2vcw](https://github.com/advisories/GHSA-6pq8-jhm2-2vcw) | moderate | `>=6.7.0 <=6.16.0` | 6.16.0 → 6.16.1 | clear |
| source-map-js [GHSA-68fv-2mgg-jv7q](https://github.com/advisories/GHSA-68fv-2mgg-jv7q) | high | `>=1.0.0 <1.2.2` | 1.2.1 → 1.2.2 | clear |
| tar [GHSA-25mm-r35j-6hgm](https://github.com/advisories/GHSA-25mm-r35j-6hgm) | high | `>=7.5.22 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-mhqm-9wj8-w7r4](https://github.com/advisories/GHSA-mhqm-9wj8-w7r4) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-jmj2-9c5q-vw73](https://github.com/advisories/GHSA-jmj2-9c5q-vw73) | high | `>=7.5.5 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-hqgx-p3r3-2cfg](https://github.com/advisories/GHSA-hqgx-p3r3-2cfg) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-gvrf-jx37-rjv5](https://github.com/advisories/GHSA-gvrf-jx37-rjv5) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-6wwr-g865-f46r](https://github.com/advisories/GHSA-6wwr-g865-f46r) | high | `>=7.5.22 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-4pf9-5fpx-xmr6](https://github.com/advisories/GHSA-4pf9-5fpx-xmr6) | high | `>=7.5.5 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-3wwj-8j6r-q339](https://github.com/advisories/GHSA-3wwj-8j6r-q339) | high | `>=7.5.5 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-98v3-7xjr-fg83](https://github.com/advisories/GHSA-98v3-7xjr-fg83) | high | `>=7.5.22 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-wpwg-r92p-fjjh](https://github.com/advisories/GHSA-wpwg-r92p-fjjh) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-rgjp-p5j7-w36x](https://github.com/advisories/GHSA-rgjp-p5j7-w36x) | high | `>=7.5.0 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-qv2w-fc3h-pm27](https://github.com/advisories/GHSA-qv2w-fc3h-pm27) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-p96f-8xj2-g85p](https://github.com/advisories/GHSA-p96f-8xj2-g85p) | moderate | `>=7.0.0 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-mpg7-vg3p-wc3m](https://github.com/advisories/GHSA-mpg7-vg3p-wc3m) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-ffhw-4r4q-5cwv](https://github.com/advisories/GHSA-ffhw-4r4q-5cwv) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-7c32-79xj-j3jp](https://github.com/advisories/GHSA-7c32-79xj-j3jp) | high | `<8.0.2` | 7.5.22 → 8.0.2<br>7.5.24 → 8.0.2 | 7.5.24 |
| tar [GHSA-72fp-85cc-g945](https://github.com/advisories/GHSA-72fp-85cc-g945) | high | `>=7.5.22 <8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-ph3c-p786-j4rp](https://github.com/advisories/GHSA-ph3c-p786-j4rp) | high | `>=7.0.0 <7.5.24` | 7.5.22 → 7.5.24 | clear |
| tar [GHSA-xm6h-2993-3ch9](https://github.com/advisories/GHSA-xm6h-2993-3ch9) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-9hmx-4f52-v64x](https://github.com/advisories/GHSA-9hmx-4f52-v64x) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-9239-v992-p74f](https://github.com/advisories/GHSA-9239-v992-p74f) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-5qxq-cgm8-6j7r](https://github.com/advisories/GHSA-5qxq-cgm8-6j7r) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| tar [GHSA-343g-5v7x-x325](https://github.com/advisories/GHSA-343g-5v7x-x325) | high | `<8.0.0` | 7.5.22 → 8.0.0<br>7.5.24 → 8.0.0 | 7.5.24 |
| undici [GHSA-3wwx-pv8p-q78v](https://github.com/advisories/GHSA-3wwx-pv8p-q78v) | moderate | `>=7.28.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-pmjh-fq2x-6v4x](https://github.com/advisories/GHSA-pmjh-fq2x-6v4x) | moderate | `>=7.11.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-r53p-7pc4-xj5r](https://github.com/advisories/GHSA-r53p-7pc4-xj5r) | low | `>=7.0.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-rfgv-xxqx-mfg5](https://github.com/advisories/GHSA-rfgv-xxqx-mfg5) | high | `>=7.0.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-3xpg-4rpp-hhhm](https://github.com/advisories/GHSA-3xpg-4rpp-hhhm) | moderate | `>=7.15.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-2jfj-6hjv-fm6j](https://github.com/advisories/GHSA-2jfj-6hjv-fm6j) | moderate | `>=7.0.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-2gqq-gqf2-x968](https://github.com/advisories/GHSA-2gqq-gqf2-x968) | low | `>=7.1.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-w293-vg96-wgc3](https://github.com/advisories/GHSA-w293-vg96-wgc3) | high | `>=7.24.1 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-8436-99hf-9mmv](https://github.com/advisories/GHSA-8436-99hf-9mmv) | low | `>=7.0.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-rx4f-c7p8-82vq](https://github.com/advisories/GHSA-rx4f-c7p8-82vq) | moderate | `>=7.0.0 <7.29.1` | 7.29.0 → 7.29.1 | clear |
| undici [GHSA-4qv8-2p9j-2685](https://github.com/advisories/GHSA-4qv8-2p9j-2685) | moderate | `>=7.0.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-4qv8-2p9j-2685](https://github.com/advisories/GHSA-4qv8-2p9j-2685) | moderate | `>=6.5.0 <6.29.1` | 6.28.1 → 6.29.1 | clear |
| undici [GHSA-f72v-6w45-q472](https://github.com/advisories/GHSA-f72v-6w45-q472) | moderate | `>=7.15.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-xjj6-f33q-929c](https://github.com/advisories/GHSA-xjj6-f33q-929c) | high | `>=7.18.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-xjj6-f33q-929c](https://github.com/advisories/GHSA-xjj6-f33q-929c) | high | `>=6.23.0 <6.29.1` | 6.28.1 → 6.29.1 | clear |
| undici [GHSA-4w7w-5xrc-9h26](https://github.com/advisories/GHSA-4w7w-5xrc-9h26) | high | `>=7.0.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-2m5v-pch6-74hx](https://github.com/advisories/GHSA-2m5v-pch6-74hx) | high | `>=7.0.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-2m5v-pch6-74hx](https://github.com/advisories/GHSA-2m5v-pch6-74hx) | high | `>=4.0.0 <6.29.1` | 6.28.1 → 6.29.1 | clear |
| undici [GHSA-qrxm-fqhp-jwvm](https://github.com/advisories/GHSA-qrxm-fqhp-jwvm) | high | `>=7.0.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-qrxm-fqhp-jwvm](https://github.com/advisories/GHSA-qrxm-fqhp-jwvm) | high | `>=4.2.1 <6.29.1` | 6.28.1 → 6.29.1 | clear |
| undici [GHSA-9fm3-97px-rjf6](https://github.com/advisories/GHSA-9fm3-97px-rjf6) | moderate | `>=7.0.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| undici [GHSA-9fm3-97px-rjf6](https://github.com/advisories/GHSA-9fm3-97px-rjf6) | moderate | `>=5.15.0 <6.29.1` | 6.28.1 → 6.29.1 | clear |
| undici [GHSA-55wc-3pg8-jfw6](https://github.com/advisories/GHSA-55wc-3pg8-jfw6) | moderate | `>=7.15.0 <7.30.1` | 7.29.0 → 7.30.1 | clear |
| vite [GHSA-698v-4r3x-3vcv](https://github.com/advisories/GHSA-698v-4r3x-3vcv) | moderate | `>=7.0.0 <=7.3.6` | 7.3.6 → 7.3.7 | clear |
| vite [GHSA-r825-w8mm-5pxw](https://github.com/advisories/GHSA-r825-w8mm-5pxw) | moderate | `>=7.0.0 <=7.3.6` | 7.3.6 → 7.3.7 | clear |
| vite [GHSA-587h-7wmj-h5pm](https://github.com/advisories/GHSA-587h-7wmj-h5pm) | high | `>=7.0.0 <=7.3.6` | 7.3.6 → 7.3.7 | clear |
| vite [GHSA-9jrq-w75r-8gcw](https://github.com/advisories/GHSA-9jrq-w75r-8gcw) | low | `>=7.0.0 <=7.3.6` | 7.3.6 → 7.3.7 | clear |
| vite [GHSA-rq7h-c2jc-7f22](https://github.com/advisories/GHSA-rq7h-c2jc-7f22) | moderate | `>=7.0.0 <=7.3.6` | 7.3.6 → 7.3.7 | clear |
| ws [GHSA-37g9-w4hg-h9qr](https://github.com/advisories/GHSA-37g9-w4hg-h9qr) | high | `>=7.0.0 <7.5.14` | 7.5.13 → 7.5.14 | clear |
| zod [GHSA-mrhx-c7xc-m3w5](https://github.com/advisories/GHSA-mrhx-c7xc-m3w5) | high | `<4.6.6` | 4.3.6 → 4.6.6 | clear |
