# LIGA3C · Staging-first deployment and production protection

12 December 2026. **Local release candidate verified. Hosted staging awaits setup. Production is blocked pending native approval protection and confirmation of its frontend root.** This milestone exercised local databases, local directories, and a disposable recovery key. It made no GitHub environment, Simply.com, DNS or hosted database changes.

## Checkpoints and legacy deployment

The 19 working-tree files matched the reviewed LIGA3B inventory on `feature/ligacup-2.0`. LIGA1 + LIGA3A is at `7f7f40f`. The local LIGA3B checkpoint is `80a80148dba9731106695d21c6e1a38e9f000cca`. LIGA3C follows that checkpoint as unstaged changes. [MySQL foundation](LIGA3A-mysql-foundation.md) · [Migration and security baseline](LIGA3B-migration-and-security.md)

| Legacy operation | Local replacement |
|---|---|
| Push to main or manual dispatch ran the FTP workflow with the newly retargeted credentials | Removed the legacy workflow. CI has no deployment secrets. Hosted release jobs require explicit enablement and authorized refs. |
| Separate API and frontend builds generated production secrets inside the API artifact and rewrote the Angular source | Package one candidate. Inject server settings on the deployment runner and load public frontend settings before Angular bootstraps. |
| Initial API, maintenance retry and frontend uploads targeted the legacy API/web directories | Use one verified FTPS client, fixed environment targets, application-specific markers and scoped file writes. |
| Cleanup removed the offline page in an unconditional step, including after failed uploads | Only the deployment that owns the exact maintenance marker can remove it. Smoke tests run while HTTP writes are gated. |
| Health recovery uploaded and deleted a marker under a hardcoded directory, downloaded arbitrary startup logs and printed their contents | Check release and database readiness over HTTPS. Failed checks stop the job. Operator recovery uses its scoped encrypted snapshot. |
| Health checked process availability, and production configuration selected SQLite | Hosted startup validates the MySQL session, schema, authentication settings and release. Hosted DDL belongs to the release tool. |

The old workflow may still be active **on GitHub** until the owner retires it. Disable it there and inspect pending runs before landing the replacement on the default branch. The current task left the remote repository untouched.

## Release flow

1. **CI** runs on pull requests, pushes to the two named branches, explicit dispatch and reusable calls from the release workflow. The job lints workflow syntax, audits dependencies, builds Release, runs SQLite and real MySQL suites, rehearses backup/restore, builds Angular and tests release controls. Official GitHub Actions use full commit SHAs. The runner uses read-only repository permissions and checkout does not persist credentials.
2. **Candidate** contains `api.zip`, `web.zip`, `db.zip` and `manifest.json`. Its identifier combines the 40-character commit SHA, workflow run ID and attempt. The manifest contains the UTC build time, ordered database migration IDs, runtime versions and all three SHA-256 archive digests. The build returns the immutable GitHub artifact ID and manifest digest as workflow outputs. The API and frontend each embed the release ID.
3. **Staging** downloads that artifact ID from the same run and verifies the manifest against the build output, commit and archives. It checks paths, configuration and the selected DB, obtains a verified recovery point, installs the candidate, checks readiness, deploys the frontend and runs smoke tests. Successful completion publishes the verified manifest digest.
4. **Review** is available for a fresh manually dispatched `promote` run from protected `main`. It requires successful staging of the same manifest. A secret-free job queries the native production environment protection settings. The staging and review summaries give the owner the release ID, commit, stage URL, build/test and audit status, applied migration IDs, confirmed staging backup and its artifact ID, rollback boundary, and known tooling advisories. A fresh production backup remains due before production migration.
5. **Production** waits on the native GitHub `production` environment. After the wait, it reads approval history for this run and requires a GitHub **User** listed on the current required-reviewer rule and an approval for the exact production environment ID. Missing rules, unsupported plan, API errors, team-only configuration, missing approval, rejected approval, reruns, or failed/skipped/cancelled staging prevent promotion. The job downloads the original candidate ID and verifies it again. The release-wide concurrency group spans staging, owner review and production, with cancellation of a running release disabled. GitHub may replace a queued run while another is active. [Environment settings API](https://docs.github.com/en/rest/deployments/environments#get-an-environment) · [Workflow approval history](https://docs.github.com/en/rest/actions/workflow-runs#get-the-review-history-for-a-workflow-run)

For a feature preview, manually stage `feature/ligacup-2.0`. For a production release, dispatch `promote` on approved `main`; the owner tests **that run's staging deployment** before approving. The production job has no build or publish command.

## Settings and destinations

The owner supplied the hosted names and MySQL server version 8.4.13-13. Verify them in the hosting account before activation.

| Setting | Staging | Production |
|---|---|---|
| Frontend | `https://staging.ligacupfodbold.dk` in `/staging` | `https://ligacupfodbold.dk` in the owner-confirmed frontend root |
| API | `https://staging.api.ligacupfodbold.dk` in `/staging.api` | `https://api.ligacupfodbold.dk` in `/api` |
| MySQL TCP endpoint | `mysql23.unoeuro.com:3306` | Same endpoint |
| Provider and expected database | `MySql` / `ligacupfodbold_dk_db_staging` | `MySql` / `ligacupfodbold_dk_db` |
| `ConnectionStrings__LigaCupMySql` from repository secret | `__MYSQL_CONNECTION_STRING__STAGING__` | `__MYSQL_CONNECTION_STRING__` |
| `Jwt__Key` | `JWT_KEY_STAGING` | `JWT_KEY` |
| `Admin__Username` | `ADMIN_USERNAME_STAGING` | `ADMIN_USERNAME` |
| `Admin__Email` | `ADMIN_EMAIL_STAGING` | `ADMIN_EMAIL` |
| `Admin__Password` | `ADMIN_PASSWORD_STAGING` | `ADMIN_PASSWORD` |
| `Jwt__Issuer` / `Jwt__Audience` | `LigaCup.Staging` / `LigaCup.Clients.Staging` | `LigaCup.Production` / `LigaCup.Clients.Production` |
| `ASPNETCORE_ENVIRONMENT` | `Staging` | `Production` |
| Explicit FTPS host, user and password | `FTP_SERVER`, `FTP_USERNAME`, `FTP_PASSWORD` | Same names |
| Additional secret | `STAGING_GATE_KEY`, independently generated 64 lowercase hex characters | No staging gate credential |

The two connection secret names are exact, including their leading and trailing underscores. Each deployment passes only the selected value as `DB_CONNECTION` to the release tool. It becomes `ConnectionStrings__LigaCupMySql` in that environment's IIS API configuration. The expected schema and host come independently from the target definition. Shared MySQL usernames are supported. Each application validates issuer, audience, signature, persisted session and account state. The local isolation test used a shared signing key and database to exercise rejection in both directions. Configure different signing keys and bootstrap accounts in practice.

| Variable | Scope and activation |
|---|---|
| `STAGING_ENABLED` | Repository variable. Set to `true` only after staging prerequisites have been met. |
| `AUTO_STAGING` and `STAGING_BOOTSTRAP_RUN_ID` | Repository variables. After a successful manual stage, record its run ID and opt in with `true`. Push-based staging checks the specified run's workflow, event, authorized branch, conclusion and successful staging job. Use a newer verified manual run if GitHub's retention period removes the evidence. |
| `PRODUCTION_ENABLED` | Repository variable. Keep unset until production protection, path, access, recovery and IIS checks are complete. |
| `CONFIRMED_FTP_HOST` | Environment variable containing the verified DNS name of the explicit-FTPS server. It must match `FTP_SERVER`. |
| `CONFIRMED_PRODUCTION_WEB_ROOT` | Production environment only. The exact FTP directory, including its leading slash. There is no default. The checker accepts `/` or one isolated, nonreserved directory component. A more complex layout requires a reviewed path change. |
| `APPROVED_MIGRATION` | Each environment independently. Set to the latest reviewed migration identifier. Current candidate uses `20261211222458_InitialMySql`. Review the whole pending prefix and the migration SQL before advancing it. |
| `RECOVERY_AGE_RECIPIENT` | Each environment's public age recipient. Keep the corresponding private key with the recovery operator outside GitHub. Verify key custody and decryption of a rehearsal archive and confirm the runner's installed age version supports the recipient. |

**Secret scope matters.** These workflow jobs explicitly map only their own authentication/database settings. A repository-level secret is available to other authorized workflows in the repository. Protect both release branches and workflow/action/script changes. For an account-wide production approval boundary, restrict production credentials to the protected environment under the same names, remove broadly accessible copies, and use directory-scoped FTPS credentials where the host permits. A shared FTP login with write permission to both sites still carries that authority outside this pipeline. No GitHub secret was created, moved, read or changed in this task.

## Owner setup before first staging

1. Review the local changes and retire the remote legacy workflow. After separately authorizing publication, put the new workflows on the default branch to make manual dispatch available. Preserve `main` as the stable protected release ref and authorize only `main` and `feature/ligacup-2.0` for staging.
2. Create GitHub environments named exactly `staging` and `production`. On production, configure a directly named human required reviewer, restrict deployment branches to protected `main`, and disable bypass. Configure prevention of self-review if another authorized reviewer is available. If native required reviewers are unavailable on the account plan, keep production disabled. The workflow token needs read access to environment settings and Actions review history. [GitHub deployment environments](https://docs.github.com/en/actions/reference/workflows-and-actions/deployments-and-environments)
3. Confirm the new site's Windows IIS application-pool architecture, ASP.NET Core Module V2, out-of-process hosting, HTTPS bindings, URL Rewrite and per-application configuration boundaries. The existing repository specified **32-bit IIS**. This implementation packages win-x86 and checks the PE architecture. The new webspace's pool configuration has not been inspected. Confirm FTP supports encrypted control and data channels, MLSD, and atomic rename over an existing file. Confirm IIS denies HTTP access to `.config` files.
4. Set the environment values in the tables. The FTP operator must place a plain `ligacup-target.txt` in each actual root. Its contents are the exact line below for that application. Place the production frontend marker only after confirming the directory and all sibling applications. The local simulation used `/` solely as a test case.

   | Application | Marker contents |
   |---|---|
   | Staging web | `Staging/web/staging.ligacupfodbold.dk` |
   | Staging API | `Staging/api/staging.api.ligacupfodbold.dk` |
   | Production web | `Production/web/ligacupfodbold.dk` |
   | Production API | `Production/api/api.ligacupfodbold.dk` |

5. Establish staging access for testers. Both staging IIS templates deny requests without the independent `X-LigaCup-Staging-Gate` credential and apply `X-Robots-Tag: noindex, nofollow`. For ordinary browser use, provision an authenticated tester gateway that strips incoming copies of the private header and injects its own value on both staging origins, including API preflights and SignalR connections. Preserve the expected Host header and use TLS to the origin. A trusted tester can also supply the private header directly over TLS using a restricted client. Keep it out of Angular, URLs and logs. Staging uses independent data, accounts and SignalR endpoints. This release has no external customer-notification or payment integration; provision staging with synthetic or authorized sanitized data only.
6. Confirm the runner can reach the expected MySQL host with certificate-verified TLS and obtain consistent logical dumps including triggers, events and routines. Confirm the backup encryption recipient and retention. Keep every external writer frozen during a production cutover. For an initial historical SQLite conversion, complete the separately authorized LIGA3B offline import **before the API first seeds an administrator**.
7. First dispatch `prepare` to run credential-free validation. When authorized for a hosted test, dispatch `staging` manually with only staging enabled. Review the evidence and conduct the owner acceptance test. Enable automatic staging only after that succeeds.

## Artifacts, runtime and configuration

The SDK pin is 10.0.405 with servicing-patch roll-forward. The builder checks for a win-x86 PE apphost, matching runtime target, both included .NET 10 frameworks at or above 10.0.16, and the corresponding runtime-pack entries in the published dependency manifest. It also compares the shipped `coreclr.dll` and Kestrel assembly to the restored NuGet packs. Both environments recheck the manifest/archives and runtime declarations. At each servicing release, advance the SDK and reviewed security floor together. [Microsoft .NET 10 downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) · [Runtime security advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)

Publishing excludes development settings, databases and runtime uploads, including the historical tracked upload files. Each archive member is checked for safe relative names and duplicate case-insensitive paths. Validation rejects environment-specific files, private keys, data directories, unexpected frontend roots and preconfigured IIS environment settings. The deployment runner constructs private overlay copies. The API reads secrets through IIS environment variables and validates the build's embedded release ID. Hosted startup checks the live database and its migration history before accepting requests. Development and test SQLite/MySQL startup retain their existing migration behavior.

The browser fetches `/runtime-config.json` before bootstrapping Angular. Its entire schema is `apiBaseUrl` and `release`. Unknown properties, redirected configuration fetches, mismatched origins, non-HTTPS API URLs, and malformed IDs stop startup. The bearer interceptor checks the parsed URL origin. Runtime configuration, IIS overlays, and recovery snapshots are separate from the immutable compiled candidate.

## Deployment and database safeguards

- FTPS validates the certificate and hostname, uses explicit TLS and protects the data connection. Every operation has a selected root and a matching marker. Related applications, media, symlinks reported by the server, traversal paths, conflicting unmanaged files and unknown frontend filenames block upload. Staging and production root operations use the same path checker. Remote synchronization writes individual files and reads them back for verification. The only explicit deletes are the two checked, release-owned API maintenance markers. An interrupted transfer can leave a private random `.config` temporary file. Inspect it during recovery.
- The database tool validates the connection string, exact TCP host, port, `VerifyFull`, independent expected schema, server version, actual `SELECT DATABASE()` and negotiated TLS cipher. An unknown history or a nonempty unversioned schema blocks DDL. It acquires a named database release lock. A retry rechecks the approved migration target and previously backed-up migration prefix. Schema creation or repair after partial MySQL DDL requires inspection.
- Preflight checks both previous per-file inventories and their checksums. Unmanaged collisions block the release. A first API installation must have an unused application root containing only its marker and optional logs/upload root. Existing unmanaged applications need a separate, owner-reviewed handover. On a managed API, a release-specific `app_offline.htm` must produce the expected HTTP 503 body. A second `release-readonly.flag` keeps the new API's mutating HTTP routes closed through the smoke tests.
- The release preserves the prior managed web and API files/configuration, their ownership inventories, the uploaded media tree and the database. It captures the database definition and data through a native TLS-verified MySQL 8.4 dump with a consistent transaction. A pinned MySQL 8.4 verifier with no external network restores that dump on a fresh instance, then dumps the restored database. The logical SHA-256 comparison covers all statements and row values. It normalizes one MySQL rendering difference: an explicit charset qualifier implied by the same collation on a leading character/text column declaration. The original SQL backup retains its raw bytes and its own SHA-256. A changed collation, column width, nullability or row still fails verification.
- After verification, the runner encrypts the SQL, previous release, media and recovery metadata with the environment's age public key. An immutable recovery artifact must upload successfully before migration. Private local overlays, option files and raw backups live in a temporary directory. Backup/upload/restore failures stop the job. Retain the encrypted artifact, matching evidence, candidate and decryption key under the owner's retention policy. The workflow requests 90 days on GitHub; export to approved durable storage before expiry.
- The database tool applies the approved EF migrations. The API is uploaded and brought online in read-only mode. `/api/ready` proves the environment, actual database readiness, exact migration level and compiled release ID. The frontend receives assets first and its index last. HTTPS checks compare the served index, entry assets, public runtime configuration and release marker, read the tournament list, and test staging denial with the gate missing. The write gate is removed after smoke success. The release then records evidence. An evidence-upload failure after writes reopen must be treated as a post-write incident.

## Recovery decisions

| Failure or recovery point | Operator procedure |
|---|---|
| Frontend transfer fails | Keep the API write gate in place. Check the environment marker, recovery artifact ID and failed paths. Decrypt the prior release in a private workspace. Verify its checksums and restore only the managed frontend files to that root, with the old index last. Preserve unrelated files, media and sibling applications. |
| API transfer or readiness fails | Inspect the release-owned offline/read-only markers. Keep or reinstate maintenance before replacing files. Restore the verified prior API files and its matching private runtime configuration if compatible with the current schema. Check the previous release ID and DB readiness before reopening. Avoid automatic log downloads or credential-bearing diagnostic output. |
| Migration fails | Keep writers offline and retain the failing schema and dump. Inspect EF history, DDL and backup evidence. MySQL DDL can persist across failure. Rehearse a forward repair on an isolated restore and obtain authorization before applying it. |
| Staging smoke fails | Production remains ineligible. Inspect the positive/negative access checks, target binding, public assets and DB-backed readiness. Repair or restore staging, then start a fresh reviewed release run. |
| Production smoke fails | Keep writes closed or immediately freeze intake if the gate status is uncertain. Save evidence, current DB state and uploads. Choose application rollback or forward repair based on verified schema compatibility. |
| Application rollback with current DB | Restore matching API/web release bytes and environment configuration through an approved production maintenance operation. Hosted readiness requires exact supported migration history. A prior binary with an older history needs a compatible forward-fix build. Confirm public reads, release ID and write-gate state. |
| Database recovery before accepting writes | Confirm no user or external writes occurred. Decrypt and verify the backup digest in private storage. Restore onto an isolated server, verify the expected schema, media and application behavior, and obtain explicit authority for the cutover. The dump contains its original database name; keep rehearsal physically isolated. |
| Database recovery after writes | Preserve a fresh consistent backup and media first. Reconcile registrations, scores, receipts, token revocations and uploads since the checkpoint. Prefer repair against current MySQL. A stale restore can discard those changes, including any future payment records. Database replacement requires explicit reconciliation and owner approval. |

For a managed rollback, the recovery archive's `api/` and `web/` directories contain the prior managed files and their `ligacup-files.json` records. The API upload tree is included separately within that tree. Verify the archive against the evidence's encrypted SHA-256, decrypt with the matching private key, and verify `database.sql` against `verifiedDump` in `recovery.json`. Only remove a marker after checking its exact release-specific contents and the decision about writes. No job recursively cleans a remote directory or automatically restores a previous database.

## Local validation

| Check | Result |
|---|---|
| Release build | Patched SDK 10.0.405. All seven solution projects built with zero warnings and errors. |
| SQLite/default backend | 145 passed. Ten opt-in cases were skipped in the default configuration, including the separate benchmark. |
| MySQL integration | 37 passed on loopback MySQL 8.4.13, including wrong actual database, unsupported migration history and DB-backed readiness. |
| LIGA3B migration/recovery | Six passed with native dump and restore enabled. |
| Environment isolation | Tested both directions with identical MySQL usernames, rejected wrong schemas/hosts/TLS, and rejected cross-environment HTTP tokens with otherwise shared auth infrastructure. |
| Frontend | 33 regression tests passed. Angular production build succeeded, 477.61 kB initial bundle, 124.83 kB estimated transfer. |
| Dependency checks | Strict all-transitive NuGet restore and audit passed. Production npm audit reported zero. Full npm audit reported the reviewed 15 development-tool package findings (14 moderate, one high, zero critical). CI compares package severities, advisory URLs/ranges and affected dependency edges against the reviewed baseline. |
| Workflow and release checks | actionlint 1.7.12 validated both workflows. Five release tests exercised promotion across an isolated shared directory layout, including conflicting IIS filename casing, wrong roots, missing settings, recorded approval, tampered manifest/archive, runtime floor, matching binaries, preserved media, staging access and recovery archive encryption/decryption. |
| Native release backup | Two tests covered a synthetic Unicode SQL fixture and negative comparisons. The fixture was dumped, restored into a second isolated MySQL container and re-dumped. Logical digests matched. Changes to values, collation, column length and nullability failed comparison. |

The rehearsal's manifest SHA-256 was `5f69d3803ede45486aa94d82e3bbe0ac79320a3fd7507869dd70d46cc5c39ffb`. Both included frameworks are **10.0.16**. Its local identifier uses run number zero and the LIGA3B base commit because LIGA3C is deliberately uncommitted. A real GitHub candidate identifies the exact committed tree, run and attempt.

| Local candidate archive | SHA-256 |
|---|---|
| API | `8950a8409071dbe577ca19a2f140ac50e74d0a44de6aa67fb69981a0d238e667` |
| Frontend | `98c5293a9c7a76b229bd1f64e1c6f6c83517c50e44df16736da2fdd12e3ec0ac` |
| Database tool | `b905d9b1bde761c148b566ba564a4ac0abab9de40084c138346959242cbed8d6` |

The file transport and hosted HTTP/DB endpoints were substituted in the two-environment simulation. Archive verification, extraction, IIS overlay generation, file writes and checksum readback, encryption/decryption, and the separate disposable MySQL restore used real implementations. GitHub plan features, real approval events, IIS behavior, the target architecture, FTPS support, hosted timing/permissions and production web root remain owner checks. Large media trees and databases require measured runner scratch space, archive retention and maintenance duration.

### Reproducing the checks

Use .NET SDK 10.0.405, Node 24, Python 3.11 or later, Docker, age/age-keygen and actionlint. Run the default Release and frontend checks and the README Compose integration suites. Run `Category=Migration` with `LIGACUP_TEST_CONTAINER` set. After building Angular, create the release under an unused directory, export `TEST_CANDIDATE` to that directory, and run the local release tests. The native restore test also uses the README's disposable test password and container name.

```powershell
dotnet build LigaCup.slnx -c Release
dotnet test LigaCup.Domain.Tests -c Release --no-build
# In ligacup-web run npm ci, npm test, npm audit --omit=dev, and npm run build.
# In a separate shell configure the disposable MySQL fixture from the README.
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter 'Category=DatabaseIntegration&Provider!=SQLite'
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter Category=Migration
$env:TEST_RECOVERY_DATABASE = '1'
python -m unittest discover -s scripts/release -p test_recovery.py -v
$localRelease = (git rev-parse HEAD) + '-0-1'
python scripts/release/bundle.py artifacts/local-candidate $localRelease
$env:TEST_CANDIDATE = (Resolve-Path artifacts/local-candidate).Path
python -m unittest discover -s scripts/release -p test_release.py -v
actionlint
```

## Changed-file inventory

| Area | Paths relative to the repository |
|---|---|
| Workflows | Removed `.github/workflows/deploy-to-simply.yml`. Added `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `.github/actions/deploy/action.yml`. |
| Build and repo | `global.json`, `LigaCup.slnx`, `.gitignore`. |
| API and database | `LigaCup.API/Program.cs`, `LigaCup.API/LigaCup.API.csproj`, `LigaCup.Infrastructure/Configuration/HostedDatabase.cs`, `LigaCup.ReleaseDb/LigaCup.ReleaseDb.csproj`, `LigaCup.ReleaseDb/Program.cs`, `LigaCup.Domain.Tests/ReleaseIsolationTests.cs`. |
| Frontend | `ligacup-web/src/main.ts`, `ligacup-web/src/environments/environment.ts`, `ligacup-web/src/environments/environment.production.ts`, `ligacup-web/src/app/core/auth.service.ts`, `ligacup-web/src/web.config`, `ligacup-web/tests/phase1.test.ts`. |
| Release scripts | Under `scripts/release/`: `bundle.py`, `deploy.py`, `transport.py`, `policy.py`, `recovery.py`, `audit.py`, `reviewed-npm.json`, `test_release.py`, `test_recovery.py`. Removed the legacy `scripts/verify-deploy-config.ps1` source-rewriting preview. |
| Documentation | `README.md`, `docs/reviews/LIGA3C-deployment-foundation.md`. |
