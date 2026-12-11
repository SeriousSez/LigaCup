# LIGA1 and LIGA3A · LigaCup 2.0 MySQL foundation

11 December 2026. **Local foundation verified for review.** The Release API started on a loopback address against MySQL 8.4.13, applied its migrations and authenticated a disposable administrator. The real MySQL integration run covered 36 cases. The new Simply.com webspace, its database permissions and IIS configuration await LIGA3C.

## Repository baseline

The starting checkout was clean on `codex/scheduling-fixes` at `0a4763d`, matching its local remote-tracking ref. Local `main` and `origin/main` pointed to `803d1e1`. The two intervening commits were `1efdaa0` (schedule time and edit protection) and `0a4763d` (administration stabilization and mixed byes). The new local branch `feature/ligacup-2.0` starts at the stabilization tip. All milestone changes are unstaged for review.

The [application audit](ligacup-application-audit.md), [phase 1](ligacup-stabilization-phase1.md), [phase 2](ligacup-stabilization-phase2.md) and [bye-selection correction](ligacup-f02-bye-fix.md) establish which behaviors the database switch must preserve. The architecture puts scheduling, standings and clocks in Domain, EF-backed commands and token rotation in ApplicationService, mappings and migrations in Infrastructure, and authorization, idempotency and SignalR publication in the API. Angular retains its draft and conflict handling.

| Check | Before implementation | Final local validation |
|---|---|---|
| Backend Release tests | 123 passed, 0 skipped | 142 passed, 0 failed on the default run. Two additional MySQL-only contention tests run in the next row. |
| MySQL integration | Provider selection threw at startup | 36 passed, 0 failed, 0 skipped on MySQL Server 8.4.13. This includes shared HTTP scenarios also exercised by the default run. |
| Angular regressions | 32 passed | 32 passed |
| Backend Release build | Passed, 0 errors | Passed, 0 errors. The pre-existing NU1903 advisory appears in three projects. |
| Angular production build | Passed | Passed, 476.15 kB initial bundle |
| NuGet including transitives | One high advisory in three projects | Same package, version and advisory. Infrastructure and Domain reported zero. |
| npm including dev dependencies | 33 affected packages (17 moderate, 12 high, 4 critical) | Same counts and severities. The npm audit exit code was 1 on both runs. |

The SDK was 10.0.401, EF tooling 10.0.12, Node 24.19.0 and npm 11.16.0. Frontend validation used the installed dependencies and checked-in lockfile. Baseline verification used `dotnet test LigaCup.Domain.Tests -c Release`, `dotnet build LigaCup.slnx -c Release`, `npm test`, `npm run build -- --configuration production`, `dotnet list LigaCup.slnx package --vulnerable --include-transitive` and `npm audit`. The npm commands run in `ligacup-web`. Registry audits required outbound access. All application database traffic during validation was local.

## Provider decision

| Candidate | Dependency and maintenance evidence | Decision |
|---|---|---|
| Oracle `MySql.EntityFrameworkCore` 10.0.12 | Stable Oracle release dated 21 October 2026. The net10.0 asset requires EF Core and EF Core Relational ≥10.0.12 and MySql.Data ≥26.10.0. The restored graph resolved both EF libraries to 10.0.12 and MySql.Data to 26.10.0. | Selected and compiled with the existing SQLite provider. Real 8.4.13 runs verified migrations, generated IDs, split includes, counts, joins, case-folded login, conditional token updates, transactions and database locks. [Package and dependencies](https://www.nuget.org/packages/MySql.EntityFrameworkCore/10.0.12) · [Oracle support matrix](https://dev.mysql.com/doc/connector-net/en/connector-net-entityframework-core.html) |
| Pomelo `Pomelo.EntityFrameworkCore.MySql` 9.0.0 | Latest stable version found. MIT license. Its EF Relational range is ≥9.0.0 and ≤9.0.999. The computed net10.0 target on NuGet does not extend that dependency range. | Incompatible with the required EF major. The solution retains .NET and EF Core 10. [Package and dependencies](https://www.nuget.org/packages/Pomelo.EntityFrameworkCore.MySql/9.0.0) |

Oracle licenses the community provider under GPL-2.0-only with the Universal FOSS Exception. Local development used the community packages without a fee. The intended launch is an operator-hosted service. Before distributing a combined server binary or offering self-hosted club installations, settle GPL compliance or obtain commercial terms for proprietary distribution. The repository has no tracked top-level license file. Public visibility alone does not establish eligibility for the exception. [Oracle distribution terms](https://www.mysql.com/about/legal/licensing/oem/) · [Package license](https://www.nuget.org/packages/MySql.EntityFrameworkCore/10.0.12)

## Database selection and schema

- `Database:Provider` accepts `Sqlite` or `MySql`. The Development profile explicitly selects SQLite. Other environments supply their own selection and connection string. A missing or unrecognized selection fails startup.
- MySQL uses `ConnectionStrings:LigaCupMySql`. Configuration requires a single server, database, user and password. A remote server requires `SslMode=VerifyFull`. Set `Database:ExpectedName` independently of the connection secret to detect an environment mix-up before opening the connection. The API opens the named, provisioned database before running migrations. Configuration errors omit submitted values. Startup reports the provider and sanitized failure category. Administrator seeding takes its password from configuration and omits passwords from logs.
- SQLite uses `ConnectionStrings:LigaCupSqlite`. A relative file resolves from the working directory. Legacy files discovered at an alternative path require an explicit absolute selection. An unwritable destination fails. Confirm the file identity when upgrading an existing deployment.
- Both providers inject `LigaCupContext` into the existing services. `MySqlLigaCupContext` inherits shared relationships and adds the MySQL mappings. EF selects migrations and snapshots by concrete context type within the infrastructure assembly. The 18 SQLite migrations and existing snapshot retain their original contents.
- The MySQL baseline creates `Tournaments`, `Groups`, `Teams`, `Players`, `Matches`, `MatchEvents`, `Users`, `RefreshTokens` and `CommandReceipts`. EF history and the single-row write-lock table bring the total to 11 InnoDB tables. Integer keys use auto-increment. The receipt key holds the account identifier, separator and up to 100 operation characters. Revisions continue to be computed from content.
- The schema uses binary, case-sensitive, no-pad `utf8mb4_0900_bin` comparison. Slugs, usernames, token hashes and tournament/team names retain their unique indexes. Match lookup keeps its tournament/stage/round index. User lookup still applies explicit case folding. Team references from matches and events restrict deletion. Group deletion clears optional group references. Player deletion clears event attribution. Match deletion cascades events, and user deletion cascades refresh tokens.
- String fields keep the model bounds. Rules and parking use `longtext` for rich content, and receipt bodies can hold a complete JSON response. Apply application bounds during import because MySQL text columns can hold longer strings. Nullable IDs/timestamps and `tinyint(1)` booleans round-trip. The domain has no persisted decimal quantities.
- The provider's generated CREATE TABLE SQL omitted column collation clauses. The migration explicitly sets the selected database's charset and collation before creating application tables and requests InnoDB. Each test bootstrapped an empty Latin-1 schema. An independently executed EF-generated SQL script also yielded one history record and 11 InnoDB tables with the expected schema default. These operations need DDL privileges on the named schema. MySQL DDL can commit implicitly. Inspect a failed migration and restore or recreate the disposable target before retrying.

For a shared model change, scaffold and inspect **both** migrations. Both design-time factories support offline scaffolding and script generation. Run from the repository root with the EF 10 tool.

```powershell
dotnet ef migrations add ChangeName --context LigaCupContext --project LigaCup.Infrastructure --startup-project LigaCup.API --output-dir Migrations
dotnet ef migrations add ChangeName --context MySqlLigaCupContext --project LigaCup.Infrastructure --startup-project LigaCup.API --output-dir Migrations/MySql
dotnet ef migrations script --context MySqlLigaCupContext --project LigaCup.Infrastructure --startup-project LigaCup.API --output mysql-review.sql
```

## Transaction boundaries and time

The HTTP editing middleware acquires the writer reservation **before** reading a receipt or comparing a revision. The API buffers the response, commits the mutation and receipt together, then flushes queued SignalR updates. A duplicate with the same account, key and payload receives the saved response. A changed payload or stale revision receives HTTP 409. Request-scoped notification buffers disappear on rollback. A failed broadcast leaves the committed result available for reload or replay.

SQLite retains its immediate transaction. MySQL begins a READ COMMITTED transaction and locks a permanent InnoDB row with `SELECT ... FOR UPDATE`. Nested services participate in the owner's transaction. Login, token rotation, logout and bootstrap use the same writer protocol as editing commands. This protects commands across processes and connections and avoids lock upgrades between receipt lookup and insert. The database primary key remains the final receipt uniqueness constraint.

The lock acquisition path retries MySQL errors 1205 and 1213 up to three attempts with fresh transactions. Business code has not run at this point. Later failures unwind the transaction. The API maps lock contention to 503 and constraint conflicts to 409. An ambiguous commit requires a fresh request with the original operation key or an explicit state check. Blind command re-execution could duplicate an unkeyed increment. Receipt replay bypasses notification publication. SignalR delivery remains best effort across a process crash after commit.

A single writer intentionally preserves the previous serialization guarantee for the initial business. Public reads proceed concurrently. Load-test sustained event-day traffic before setting capacity targets. Organization ownership, scoped keys, memberships and parallel writes across independent tournaments remain future changes. A finer lock scheme will need a consistent ordering for operations spanning multiple tournaments, user sessions or receipts.

MySQL stores UTC values in `datetime(6)`. Writes normalize explicit local instants to UTC, interpret an unspecified database-bound timestamp as UTC and truncate sub-microsecond ticks. The tracked values and subsequent reads therefore agree for revision hashing. Reads restore `DateTimeKind.Utc`, and JSON emits `Z`. SQLite retains its date representation. The browser continues to convert a local selection to an ISO instant. Danish spring-forward and repeated autumn-hour offsets survived the HTTP/database round trip. A failed international-name test also demonstrated that schema charset alone was insufficient. The connector now explicitly uses `utf8mb4`.

## Local operation and test evidence

The [README local setup](../../README.md#local-mysql-84) includes credential generation, port overrides, startup, test and shutdown commands. Compose pins the official `mysql:8.4` image to digest `sha256:76f0358884cb92d9a086d24e5671c38048d3fef40f2588703d73eb55392d6b69`. Both services have authenticated SQL health checks and loopback-only ports. The development volume persists across shutdowns. The integration server uses tmpfs. Its account can allocate and dispose of per-fixture schemas under a test-only name prefix. The test harness has no option for a hosted server address.

| Area | Evidence from real MySQL |
|---|---|
| API and persistence | Separate Release/Kestrel process served health and public list requests and issued a token against `ligacup_dev`. Test hosts exercised normal DI and migrations on independent schemas. Tests checked persisted tournament creation/retrieval, groups, teams, players, matches and events, IDs, case-distinct Unicode names with emoji, foreign keys, unique indexes, delete actions and snapshot parity. |
| Authentication | Seed and create accounts, login, check Viewer/Editor/Admin policy boundaries, rotate and expire refresh tokens, race two refreshes, log out, change role, deactivate/delete an account and reset passwords. Subsequent requests exercised the JWT session check. |
| Tournament workflows | Group-stage, league, mixed bye and knockout fixtures, results, table points, clocks through pause/resume, announced stoppage, event creation/deletion, tournament deletion and preservation of other tournaments. Failed fixture replacement preserved custom venues, pitches, scores and matches. Existing broader competition edge cases remain in the application audit. |
| Concurrent edits and scores | Eight simultaneous increments, concurrent independent goals and repeated identical keys, duplicate deletes, schedule and settings races. Confirmed one accepted change per baseline, accurate score/event totals, identical replay bodies and conflicts on changed payloads. Requests had separate service scopes and connections. |
| Rollback, retries and notifications | Failure after an earlier bulk item restored all pitches and omitted its receipt. A second connection observed the committed receipt during broadcast. Replay and rollback emitted zero additional notifications. An injected broadcaster failure preserved the result. Holding the InnoDB row past the lock timeout exercised bounded acquisition retries, rollback and successful connection reuse. Two deliberately conflicting external transactions produced MySQL error 1213. The losing transaction rolled back both of its changes and the survivor committed. |
| Scope of verification | Generated and applied migration SQL locally, tested the default SQLite suite and Angular editing regressions. Independent workers under sustained load, mid-commit network failure and hosted IIS/MySQL were outside the executed checks. |

## Dependency and public-repository hygiene

The existing high NuGet finding is `Microsoft.Bcl.Cryptography` 10.0.2, transitively present in API, ApplicationService and tests. The before/after audits identify the same advisory. The npm audit includes runtime and build dependencies. Several findings concern Angular tooling and server-side rendering. Triage exposure and test patched versions before commercial release. No dependency manifest or lockfile changed on the frontend. [NuGet advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

The filename and redacted content review covered the tracked tree and 554 text blobs reachable from the 73 local history commits. The pattern scan covered private keys, common access-token formats, database credentials and populated configuration keys/passwords. Findings below omit values. A pattern scan cannot establish the absence of all secrets or identify individuals in uploaded images.

- History contains a nonempty development administrator password in `LigaCup.API/appsettings.Development.json`. The current development profile still includes a fixed signing key and an administrator email. Treat historical values as public. Rotate any reused credentials, move developer-specific authentication settings to user secrets and review the published email with its owner.
- Two tracked `.code-assistant` files include an approximately 1.55 MB generated project index and a trace. Three PNGs under `LigaCup.API/wwwroot/uploads/rules` are tracked. Review their provenance, privacy and live references before deciding whether to untrack them. New files in those locations are ignored. The frontend crest and default parking image are application assets.
- Filename checks found no tracked SQLite database, journal, production appsettings, environment file or log. The redacted history scan found no matches for its private-key, common access-token or password-bearing server connection-string patterns. Local ignored databases, logs and build outputs exist. Existing tracked assets and Git history were preserved.

## LIGA3B · SQLite-to-MySQL rehearsal

1. Identify the actual SQLite path and deployed schema revision. Quiesce writes and take a consistent SQLite online backup, or stop the writer and capture the database with its journals. Validate the backup with SQLite integrity and foreign-key checks. Record application version and checksums. Take a matching archive of uploaded files and IIS configuration. Rehearse restore on an isolated copy.
2. Run preflight checks on that copy for duplicate keys under target comparisons, case-folded logins, invalid references, overlong strings, zero/unsupported dates, UTC precision, and IDs referenced by application logic such as `FirstHomeTeamId`. Preserve historical tournaments, rich HTML, scores, penalties, clocks, group membership, roster attribution and match-event order. Compare microsecond-normalized instants.
3. Apply the MySQL schema to a fresh dedicated target, then import parents before children. Suggested order is Users and Tournaments, Groups, Teams, Players, Matches, MatchEvents, then allowed RefreshTokens and CommandReceipts. Preserve explicit IDs and all FK values, including nulls. Verify the next generated integer exceeds the imported maximum in each table. EF migration history and the writer row belong to the target migration.
4. Copy password-hash strings byte for byte. The existing PBKDF2-SHA256 verifier reads the algorithm, iterations, salt and derived key from the stored value. Prefer expiring sessions at cutover and requiring sign-in. If sessions must survive, explicitly preserve token hashes, user IDs, revocation/expiry instants and matching JWT issuer, audience and signing configuration within that environment. Keep staging identity separate. Reconcile receipt keys, request hashes, status, content type and response bodies so outstanding command retries retain their meaning.
5. Copy `wwwroot/uploads/rules` and any other referenced local media with hashes and relative paths. Reconcile rules/parking HTML URLs, embedded images and the frontend default parking asset. Inventory orphaned files separately. Compare per-table and per-tournament counts, IDs, FK anti-joins, unique keys, event/score relationships, standings, brackets and representative API responses. Record exceptions and differences before accepting a run.
6. Rehearse an idempotent restart against an isolated backup and a fresh target. During cutover use a write freeze, a final reconciled copy, a known release artifact and explicit environment identity checks. Before accepting new writes, rollback can restore the old artifact/configuration, SQLite copy and uploads together. After accepting MySQL writes, freeze again and reconcile or export the delta before switching back. A file-only rollback at that point would lose event-day changes.

## LIGA3C · staging and production

**Do not trigger the current workflow.** The owner reports that the GitHub FTP secrets now target the new webspace. The workflow still accepts both a push to main and manual dispatch, generates SQLite settings, uses old frontend/API upload paths and legacy origins, and hard-codes an API directory in its recovery and log-download commands. The health path returns process status without proving the database identity. This milestone made no workflow or hosting changes.

| Setting | Production | Staging |
|---|---|---|
| Frontend origin / directory | `https://ligacupfodbold.dk` / confirm the web root and co-hosted directory exclusions | `https://staging.ligacupfodbold.dk` / `/staging` |
| API origin / directory | `https://api.ligacupfodbold.dk` / `/api` | `https://staging.api.ligacupfodbold.dk` / `/staging.api` |
| `ASPNETCORE_ENVIRONMENT` | `Production` | `Staging` |
| `Database__Provider` | `MySql` | `MySql` |
| `Database__ExpectedName` | `ligacupfodbold_dk_db` | `ligacupfodbold_dk_db_staging` |
| Source for `ConnectionStrings__LigaCupMySql` | `secrets.__MYSQL_CONNECTION_STRING__` | `secrets.__MYSQL_CONNECTION_STRING__STAGING__` |
| Source for `Jwt__Key` | Existing `JWT_KEY` | Proposed separate `JWT_KEY_STAGING` |
| Sources for `Admin__Username`, `Admin__Email`, `Admin__Password` respectively | Existing `ADMIN_USERNAME`, `ADMIN_EMAIL`, `ADMIN_PASSWORD` | Proposed separate `ADMIN_USERNAME_STAGING`, `ADMIN_EMAIL_STAGING`, `ADMIN_PASSWORD_STAGING` |
| Proposed `Jwt__Issuer` / `Jwt__Audience` | `LigaCup.Production` / `LigaCup.Clients.Production` | `LigaCup.Staging` / `LigaCup.Clients.Staging` |
| FTPS connection | Existing `FTP_SERVER`, `FTP_USERNAME`, `FTP_PASSWORD` | Same new webspace, scope uploads and recovery to the staging directories |

The two database secret names above are the exact existing **repository** names. Map only the appropriate one to the application connection-string key in each environment. The staging authentication names are proposed additions, with independent values and an environment-specific bootstrap account. Validate presence and signing-key length before deployment, and fail staging preflight if its own secrets are missing. Check rejection of cross-environment tokens. Existing JWT validation enforces issuer, audience, signature and a persisted session. Changing issuer or signing key expires existing access sessions and should be coordinated with LIGA3B.

The provisioned database hostname is `mysql23.unoeuro.com`. The owner reports server build `8.4.13-13`, Windows/ASP.NET hosting and HTTPS on all four web hostnames. LIGA3C must separately verify database TLS trust and hostname validation, actual SQL grants, IIS bitness and artifact compatibility, HTTPS, CORS (`Cors__AllowedOrigins__0`), API `AllowedHosts`, and the Angular API base URL. Set the API host/CORS values for each environment from its own origins.

Parameterize **every** destination including offline markers, cleanup, retries, health checks and log recovery. Exclude co-hosted applications, uploads, logs, SQLite backups and secret configuration from file synchronization and artifact retention. Keep credentials server-side and out of Angular, downloaded artifacts and console logs. Run preflight and database readiness checks, perform a staging restore rehearsal and validate a rollback before production promotion. The existing config-preview script also assumes SQLite and requires revision in LIGA3C.

## Changed files

- `.gitignore`
- `compose.mysql.yml`
- `docs/reviews/LIGA3A-mysql-foundation.md`
- `LigaCup.API/appsettings.Development.json`
- `LigaCup.API/appsettings.json`
- `LigaCup.API/Endpoints/EditingCommands.cs`
- `LigaCup.API/Endpoints/RequestErrors.cs`
- `LigaCup.API/Program.cs`
- `LigaCup.ApplicationService/Security/AuthService.cs`
- `LigaCup.Domain.Tests/ByeSelectionApiTests.cs`
- `LigaCup.Domain.Tests/DatabaseConfigurationTests.cs`
- `LigaCup.Domain.Tests/DatabaseFoundationTests.cs`
- `LigaCup.Domain.Tests/LocalMySqlDatabase.cs`
- `LigaCup.Domain.Tests/MySqlTransactionTests.cs`
- `LigaCup.Domain.Tests/Phase1ApiTests.cs`
- `LigaCup.Domain.Tests/Phase2ApiTests.cs`
- `LigaCup.Domain/Entities/EditRevision.cs`
- `LigaCup.Infrastructure/Configuration/DatabaseConfiguration.cs`
- `LigaCup.Infrastructure/Extensions/ServiceCollectionExtensions.cs`
- `LigaCup.Infrastructure/LigaCup.Infrastructure.csproj`
- `LigaCup.Infrastructure/LigaCupContext.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261211222458_InitialMySql.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261211222458_InitialMySql.Designer.cs`
- `LigaCup.Infrastructure/Migrations/MySql/MySqlLigaCupContextModelSnapshot.cs`
- `LigaCup.Infrastructure/MySqlLigaCupContext.cs`
- `LigaCup.Infrastructure/WriteTransaction.cs`
- `README.md`
- `scripts/mysql-test-grants.sql`
