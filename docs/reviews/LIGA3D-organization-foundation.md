# LIGA3D organization ownership and permissions

12 December 2026. Local review on `feature/ligacup-2.0`. The checkout began clean at `99ccc8f0bb028160675a1d4d7713c44ccc0dd371`. A read-only GitHub branch lookup returned the same SHA. The milestone changes are local and uncommitted. Hosted staging still requires separate review and explicit migration authorization.

## Ownership and migration

The shared database now holds organizations with a unique, permanent slug, display name, optional description and contact address, active flag and UTC creation/update times. Each tournament has one required organization foreign key. Its ID and globally unique public slug retain their existing meaning. Each membership connects an account and an organization with an active flag, organization role and UTC timestamps. A unique index enforces one membership per account per organization.

| From | Relationship | Enforcement |
|---|---|---|
| Organization | Many tournaments and memberships | Required tournament FK with restricted organization deletion. Membership uniqueness on organization and user. |
| Tournament | Groups, teams, matches and the optional initial home team | Child ownership follows the tournament. The initial home team, either fixture participant and optional group must belong to that tournament. |
| Team | Players | A roster belongs to the tournament team. Moving a player requires the same tournament and zero attributed events. |
| Match event | Match, team and optional player | Composite FKs require a shared tournament and the player's team. The event stores the tournament ID to enforce both parents. The command also verifies that the team participates in the match. |
| Command receipt | Originating account and organization for tournament commands | The account/key PK and request hash retain retry identity. The persisted organization binds the response to its original scope. |

The migrations create `LigaCup Fodbold` with slug `ligacup-fodbold`, backfill all tournament and historical receipt ownership, map account roles, and enforce the new foreign keys. A match event derives its tournament from its existing match. New tournaments receive the organization authorized for the current request. The seed ID appears in the historical migration and importer seed checks. Tournament services use the persisted relationship.

| Provider | Previous revision | New revision |
|---|---|---|
| SQLite | `20261113000000_CommandReceipts` | `20261212025446_OrganizationFoundation` |
| MySQL | `20261211222458_InitialMySql` | `20261212025453_OrganizationFoundation` |

Both provider histories remain intact. SQLite builds temporary unique parent indexes so EF can validate existing rows while copying tables. MySQL adds nullable ownership columns, populates them, makes the required columns non-null and adds indexes and FKs. The generated MySQL upgrade SQL was inspected and executed using the native client in an independent local schema. MySQL DDL can commit before a later statement fails. The supported rollback uses the verified pre-upgrade backup and matching release and media.

## Permissions

| Actor | Administration reads | Tournament and live writes | Accounts, settings and membership |
|---|---|---|---|
| Public visitor | Public tournament DTOs and feed | None | None |
| Organization viewer | Selected organization's tournament index and details | None | Own context |
| Tournament manager | Same | Create, edit, delete, schedule, score, manage rosters and upload public images | Own context |
| Organization administrator | Same, plus organization member list | All organization tournaments | Create staff or assign existing users as viewers or tournament managers. Can change or deactivate those memberships. |
| Organization owner | Same | All organization tournaments | Update organization settings and manage every organization role. Can assign another owner. |
| Platform administrator | Platform account and organization directories | Requires a separately authorized membership | Create organizations with a designated active owner, change organization status, create and manage platform accounts and privileges. |
| Referee | Reserved for future assignment-specific policies | None assigned by this milestone | No referee membership is issued. |

Organization membership administration cannot grant a platform account role. For ownership transfer, promote the successor, then demote or deactivate the prior owner. Both actions use the same writer lock as global account changes. Final-owner protection covers role changes, membership deactivation, account deactivation and account deletion, including owners of inactive organizations. Current member revisions protect against stale forms.

Historical editors become tournament managers, viewers become viewers and administrators become organization administrators. The legacy `Editor` account value remains readable for session compatibility. Tournament access comes exclusively from membership. The migration clears historical platform administration. A fresh ordinary staff account uses the global viewer role. The platform users page identifies separately authorized platform administration.

## Bootstrap

Confirm active numeric user IDs for the business owner and platform administrator. The two designations may identify different people. Startup seeds an initial ordinary account only when the user table is empty and initial credentials are supplied. A migrated installation uses its existing password hashes and accounts. Local bootstrap accepts `Bootstrap:OwnerUserId` and `Bootstrap:PlatformAdminUserId`. A genuinely fresh database's first account has ID 1. The operator must explicitly designate both roles.

Bootstrap runs in one writer transaction. The application refuses startup when a required designation is missing, malformed, ambiguous or inactive. Grants apply only when the initial organization needs an owner or the platform needs an administrator. The test explicitly rolls back a valid owner designation paired with an invalid platform designation. Existing owners retain authority on restart. The designated platform account's outstanding refresh sessions are revoked when promoted. Keep signing keys and seed passwords in the existing secret store. Remove bootstrap settings after success. [Local instructions](../../README.md#organizations-and-bootstrap)

## Private operations, replay and public visibility

Private endpoint metadata selects the required permission. The API resolves an active membership from the authenticated account and the selected organization. `X-Organization-Id` requests a context. With a single active membership, an omitted header selects it automatically. Multiple memberships require an explicit choice. Platform operations use the current account record and record the actor, method and path in the application log.

The request-scoped EF context filters tournaments, groups, teams, players, matches and events by the verified organization. The private index and slug detail use these filters directly. Foreign records disappear from private queries. Existing child validation checks tournament/group/team combinations in payloads. Out-of-scope resources yield the same lookup or validation response as an unavailable resource. A failed membership or permission check returns 403.

Writes acquire the existing SQLite writer reservation or MySQL database-wide writer row, recheck the JWT session and current membership, then check receipts and editing revisions. A revoked user cannot recover an old successful response. A user with editing access in two organizations cannot reuse a receipt across them. The mutation and its receipt commit before SignalR publication. The organization administration commands use serialized writes and membership/settings revisions. Slug uniqueness is checked globally, and set-based mutations use parent or row IDs already authorized inside the same transaction.

Publication continues to include every tournament, including historical draft and archived records. Organization deactivation suspends its private administration. Its existing public pages and media remain reachable under the tournament slug and original URLs. The public DTOs and SignalR messages contain tournament data. Memberships, account lists and organization contact settings have dedicated private endpoints.

The hub exposes only public tournament groups. An already-connected client can continue receiving the public match feed after membership revocation. A future private hub must authorize subscriptions and evict subscriptions or revalidate delivery when access changes. New public rules and parking image uploads require editing rights, select a server-controlled organization subdirectory and generate a new filename. Replacing an image changes the authorized tournament's reference. There is no client-selected file overwrite or deletion API. Existing public URLs continue to resolve. Future private files need non-static storage and an authorized download handler.

## Administration and import

The Angular administration index selects a single organization automatically, remembers a multi-organization choice per account within the browser session, and shows its name and the user's role. Private navigation verifies the selected organization's tournament list. Viewers can browse their index and open public spectator pages. Owners and administrators can maintain memberships and provision permitted staff. The platform users page includes organization creation with an initial owner and activation controls. Public routes, the existing draft system, conflict handling and live scoreboard continue to use their existing paths.

The standalone importer accepts the complete prior LIGA3B SQLite history or the current history. It verifies historical table and column names and upgrades the old snapshot in memory. An older installation must first upgrade a disposable copy to the LIGA3B revision and make a consistent standalone backup. Unknown histories or extra schema objects require review. The utility copies organizations and memberships with their original keys, then tournament data, supported receipts and referenced media. It restores the optional initial-home-team link after both sides exist. Source password hashes survive unchanged and source refresh sessions are excluded. Compare before signing into the destination, which would change account timestamps and session state.

Only an empty target or a current schema with its pristine migration seed can accept an import. Import replaces that seed inside its transaction. Preflight checks composite references, mapped values, field bounds, login identities and safe media paths. Verification compares every mapped field, IDs, table and tournament counts, public graphs, next IDs and media digests. Native dump/restore, rollback, repeat protection, failed-transaction recovery and legacy in-memory upgrade are part of the local test runs. [Importer and recovery procedures](LIGA3B-migration-and-security.md)

## Local verification

| Check | Local result |
|---|---|
| .NET Release, SDK 10.0.405 | All seven projects built with 0 warnings and 0 errors. |
| Default backend run, including SQLite | 150 passed, 0 failed, 11 opt-in tests skipped in this run. The real-provider, migration and benchmark runs below exercised the opt-in cases. |
| MySQL 8.4.13 integration | 42 passed, 0 failed or skipped, using the CI provider filter and a disposable loopback database. |
| Migration and importer suite with MySQL | 7 passed, 0 failed or skipped. Coverage includes legacy SQLite import and native dump/restore. Suite filters overlap, so their counts are reported independently. |
| Native MySQL upgrade SQL | Applied the generated SQL to a disposable schema at the preceding MySQL revision. Verified both history rows, the historical administrator's organization role and removal of platform authority, and the backfilled receipt. |
| MySQL benchmark | 1 passed. All 80 requests succeeded in 4.19 seconds in the recorded workload. |
| Angular regression and production build | 36 tests passed with 0 failures or skips. Production build passed, with 484.87 kB of initial files and 126.74 kB estimated transfer. |
| Local Edge browser, Angular and SQLite API | Passed sign-in, automatic single selection, owner settings, staff creation and promotion, platform organization creation and switching between two organizations. |
| Dependency audits | NuGet audit restore passed. The transitive vulnerability scan reported zero known vulnerable packages across all seven projects. The production npm audit reported zero vulnerabilities. |
| Release and recovery | 8 release simulations passed on the locally packaged candidate. 2 recovery tests passed against independent local MySQL servers. |
| Workflow and repository | `actionlint` passed. Git whitespace and new-file text checks passed. |

The MySQL and SQLite upgrade fixtures start at their respective prior revisions and verify a populated graph, including an initial home team, group, roster, score, attributed event, media reference, receipt, password hash and all three legacy roles. The two-organization HTTP tests cover stale JWTs, revocation before retry, independent memberships, role escalation, owner contention, inactive organizations, foreign player and match operations, public access, static image retrieval and real SignalR WebSocket delivery. Existing suites cover fixture generation, mixed byes, brackets, clocks, standings, rotations, conflicts and post-commit notification behavior.

Early rehearsals caught a SQLite table-rebuild ordering error and provider differences in set-based edits. The migrations establish the parent indexes before SQLite copies data. Tournament deletion removes matches under the writer lock and player transfer uses the already-verified row and team keys. The finalized suites exercise those cases.

## Hosted staging handoff

1. Review the uncommitted changes and both provider migrations. Obtain explicit authorization for the staging migration. An eligible development push can trigger deployment.
2. Confirm the designated active accounts in the staging database through the operator's trusted account inventory. In the **staging GitHub environment**, configure `BOOTSTRAP_OWNER_USER_ID` and `BOOTSTRAP_PLATFORM_ADMIN_USER_ID`. These values feed the release tool. The installed staging IIS access policy stays stable.
3. After authorization, set the staging `APPROVED_MIGRATION` to **`20261212025453_OrganizationFoundation`**. Keep the staging credential gate, expected database identity `ligacupfodbold_dk_db_staging`, verified TLS, encrypted recovery recipient, durable backup upload and independent restore rehearsal. Keep `PRODUCTION_ENABLED=false`.
4. The release plan checks historical relationships and both designations before maintenance. Apply checks again after backup and verifies migration history under the existing release lock. The recovery receipt binds the planned IDs to the approved release. Bootstrap grants occur under the application writer lock. After assignment, subsequent releases use the stored grants.
5. On the authorized release, check readiness at the new migration, tester sign-in, owner and staff access, historical tournament URLs, scores, public WebSocket updates and an existing uploaded image. Verify encrypted backup retrieval. If a MySQL DDL or bootstrap step fails, keep writes frozen and use the prior release's recovery procedure before retrying.

Hosted data and browser acceptance remain pending separate staging authorization. Local verification used synthetic organizations and the prior staging schema. The load rehearsal measures this workstation. It does not establish event-day capacity. [Staging evidence and recovery handoff](LIGA3C-hosted-staging.md)

## LIGA2 and Phase 1

Use the scoped administration and existing public slugs for **LIGA2, Visual Redesign and Brand Foundation**. For the Phase 1 sales website, define publication and sales visibility independently from tournament playing status and organization activation.

Registration offerings and fee rules should belong to the arranging organization and its tournament. A registration should reference the offering, participating club information and registering coach or contact. A visiting club can register without acquiring an organization account. Keep the tournament-specific team and roster as historical snapshots. Tie payments, refunds and confirmations to the registration and verify their arranging organization server-side. Scope enquiries to the arranging organization and, when relevant, the tournament. Derive analytics from those same relationships.

External club onboarding, invitation delivery, subscriptions, billing, payments, public registration, reusable club directories, analytics, referee assignments, white labelling, custom domains, third-party federation integrations and expansion remain deferred.

## Changed-file inventory

55 changed or new files, grouped by directory.

### .github

- `.github/workflows/release.yml`

### LigaCup.API

- `LigaCup.API/AuthorizationPolicies.cs`
- `LigaCup.API/Endpoints/EditingCommands.cs`
- `LigaCup.API/Endpoints/OrganizationEndpoints.cs`
- `LigaCup.API/Endpoints/TournamentEndpoints.cs`
- `LigaCup.API/Endpoints/UserEndpoints.cs`
- `LigaCup.API/Program.cs`

### LigaCup.ApplicationService

- `LigaCup.ApplicationService/Security/InitialAccount.cs`
- `LigaCup.ApplicationService/Security/UserService.cs`
- `LigaCup.ApplicationService/Services/MatchService.cs`
- `LigaCup.ApplicationService/Services/TournamentService.cs`

### LigaCup.Domain.Tests

- `LigaCup.Domain.Tests/ByeSelectionApiTests.cs`
- `LigaCup.Domain.Tests/DatabaseFoundationTests.cs`
- `LigaCup.Domain.Tests/MigrationFixture.cs`
- `LigaCup.Domain.Tests/MigrationTests.cs`
- `LigaCup.Domain.Tests/OrganizationMigrationTests.cs`
- `LigaCup.Domain.Tests/OrganizationTests.cs`
- `LigaCup.Domain.Tests/Phase1ApiTests.cs`
- `LigaCup.Domain.Tests/Phase2ApiTests.cs`
- `LigaCup.Domain.Tests/TournamentSchedulingTests.cs`

### LigaCup.Domain

- `LigaCup.Domain/Entities/CommandReceipt.cs`
- `LigaCup.Domain/Entities/Entities.cs`
- `LigaCup.Domain/Entities/Organization.cs`
- `LigaCup.Domain/Enums/Enums.cs`

### LigaCup.Infrastructure

- `LigaCup.Infrastructure/LigaCupContext.cs`
- `LigaCup.Infrastructure/Migrations/20261212025446_OrganizationFoundation.Designer.cs`
- `LigaCup.Infrastructure/Migrations/20261212025446_OrganizationFoundation.cs`
- `LigaCup.Infrastructure/Migrations/LigaCupContextModelSnapshot.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261212025453_OrganizationFoundation.Designer.cs`
- `LigaCup.Infrastructure/Migrations/MySql/20261212025453_OrganizationFoundation.cs`
- `LigaCup.Infrastructure/Migrations/MySql/MySqlLigaCupContextModelSnapshot.cs`
- `LigaCup.Infrastructure/OrganizationBootstrap.cs`

### LigaCup.Migration

- `LigaCup.Migration/DatabaseSnapshot.cs`
- `LigaCup.Migration/TournamentImport.cs`

### LigaCup.ReleaseDb

- `LigaCup.ReleaseDb/LigaCup.ReleaseDb.csproj`
- `LigaCup.ReleaseDb/Program.cs`

### Repository root

- `README.md`

### docs

- `docs/reviews/LIGA3D-organization-foundation.md`

### ligacup-web

- `ligacup-web/src/app/app.config.ts`
- `ligacup-web/src/app/app.routes.ts`
- `ligacup-web/src/app/core/admin.guard.ts`
- `ligacup-web/src/app/core/api.service.ts`
- `ligacup-web/src/app/core/auth.service.ts`
- `ligacup-web/src/app/core/command-retry.ts`
- `ligacup-web/src/app/core/i18n/strings.ts`
- `ligacup-web/src/app/core/tournament.store.ts`
- `ligacup-web/src/app/pages/admin/admin-home.ts`
- `ligacup-web/src/app/pages/admin/admin-setup.ts`
- `ligacup-web/src/app/pages/admin/admin-users.ts`
- `ligacup-web/src/app/pages/admin/live-console.ts`
- `ligacup-web/src/app/pages/admin/organization-panel.ts`
- `ligacup-web/src/app/pages/admin/platform-organizations.ts`
- `ligacup-web/src/app/shared/admin-guide.ts`
- `ligacup-web/tests/organization.test.ts`

### scripts

- `scripts/release/deploy.py`
