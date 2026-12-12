# LIGA2B-INT approved administration integration

**Local integration, 12 December 2026. Staging requires explicit owner authorization.**

## What was integrated

| Component | Source |
| --- | --- |
| Development | Local `feature/ligacup-2.0` and the read-only remote branch lookup agreed on `a05fa529ca0ec46b9746e98d9fbb73b8e5edaa6a`. |
| Administration | The second merge parent is the approved `2d8c4c5933af` checkpoint, including LIGA2B and LIGA2B-R1. [Administration review](LIGA2B-administration-workspace.md) · [Refinement review](LIGA2B-R1-usability-refinement.md) |
| Concurrent owner work | The hosted acceptance report, owner runbook, shared API helper and staging and launch entry points existed as five uncommitted files in the primary worktree. The concurrent review confirmed their provenance. Verified copies were committed together as `6e631aa51e80` on top of development. [Historical hosted acceptance](LIGA2-hosted-staging.md) · [Owner runbook](owner-provisioning.md) |
| Local destination | Branch `codex/liga2b-integration` in `C:/Users/Sez/.codex/worktrees/liga2b-integration/LigaCup`. The two sets of changes touched disjoint paths. Git merged them without conflicts. |

All five copied files matched the primary originals byte-for-byte. The combined application and tests match the approved administration checkpoint. Workflows, release implementation and migrations match the development baseline. The integration adds this report. Historical hosted evidence describes the earlier LIGA2 deployment. The checks below ran against local fixtures.

## Permanent owner and preservation rehearsal

A fresh API build from `a05fa52` created a disposable SQLite database. The shared provisioning helper created a synthetic global Viewer with active Owner membership in LigaCup Fodbold, separately from the platform operator. The owner created a tournament, two teams, two players, a group and a fixture. A PNG uploaded through the API was embedded in the tournament rules.

The baseline API stopped. The integrated API started against the same database and uploads, with the bootstrap settings removed. All columns of the user, organization, membership and migration-history tables matched before sign-in. Rerunning the same provisioning helper with the existing password recognized the account. The rerun retained password hashes, roles, active flags and memberships. Successful authentication advanced the expected last-login timestamps. The helper verified organization administration, a real settings-revision rejection and HTTP 403 from both platform directories.

The owner signed in through the integrated browser UI, opened members and the compact schedule, and saw organization navigation. An anonymous browser displayed the existing rules image. The entire public tournament graph compared equal before and after the upgrade, and the original image bytes matched. This rehearsal used generated credentials, an independent local database and a temporary upload directory. [Upgrade result](../../artifacts/liga2b-int/owner-upgrade.log) · [Rehearsal script](../../artifacts/liga2b-int/owner-upgrade.py)

## Combined validation

| Check | Result |
| --- | --- |
| Backend and databases | Release build passed with zero warnings and errors. All 162 tests passed with real MySQL 8.4 and the benchmark enabled. Separate runs passed 43 database integration tests, three organization-isolation tests and seven migration tests. These are overlapping subsets. [Build](../../artifacts/liga2b-int/build.log) · [Full suite](../../artifacts/liga2b-int/backend.log) · [MySQL](../../artifacts/liga2b-int/mysql.log) · [Isolation](../../artifacts/liga2b-int/organization.log) · [Migration](../../artifacts/liga2b-int/migration.log) |
| Frontend | All 46 tests passed. Angular development and production builds passed. The initial production bundle measured 374.41 kB raw and 104.78 kB estimated transfer. [Tests](../../artifacts/liga2b-int/frontend.log) · [Production build](../../artifacts/liga2b-int/production.log) |
| Dependency audits | Seven NuGet projects including transitive packages and the production npm tree reported zero known findings. The full npm tree reported 14 moderate and one high development-tooling finding. All matched the checked-in reviewed policy. [NuGet](../../artifacts/liga2b-int/nuget.log) · [Production npm](../../artifacts/liga2b-int/npm-production-audit.log) · [Full audit policy](../../artifacts/liga2b-int/npm-audit-policy.log) |
| Browser | Chromium passed 336 responsive combinations across Danish and English. Workflows covered creation, navigation, roster and group management, match filtering, individual and bulk scheduling, draft retention and a real 409 conflict. They also covered shared selectors, calendar, menus, password controls, public tournament pages and live scoring through SignalR. The login matrix exercised 96 toggles with and without a validation error. [Browser run](../../artifacts/liga2b-int/browser.log) · [Mobile login](../../artifacts/liga2b-int/login-da-mobile.png) · [Desktop schedule](../../artifacts/liga2b-int/large-schedule-desktop.png) |
| Large fixture | 64 teams, eight groups, 256 players and 239 matches. The local browser displayed all rows in 313 ms. Five filter checks took 9–26 ms. A schedule-only save retained the sporting state of all 239 matches. |
| Release and recovery | Workflow lint passed. The local release suite exercised nine protections, including simulated staging and production targets, encrypted recovery, preserved uploads and failure handling. Two recovery tests passed, including a real MySQL dump, restore and comparison. The final candidate is rebuilt with the integration commit as its release ID. [Final package](../../artifacts/liga2b-int/package.log) · [Final release suite](../../artifacts/liga2b-int/release.log) · [Recovery](../../artifacts/liga2b-int/recovery.log) |

## Deployment boundary and handoff

The read-only GitHub Actions variable check returned `PRODUCTION_ENABLED=false`. The public coming-soon website and hosted credentials were untouched. Browser checks used desktop Chromium and mobile emulation. Hosted acceptance of this integration is pending. [Production switch](../../artifacts/liga2b-int/production-switch.log)

After explicit staging authorization, verify that the remote development tip is still the validated ancestor and push the exact integration commit to `feature/ligacup-2.0`. A push triggers staging automatically. If development has advanced, integrate the new tip and revalidate first. The primary worktree still contains the original five concurrent files. The staged release can be initiated from the integration worktree. After deployment, verify owner sign-in and separation of privileges, the existing tournament and media inventory, administration and public flows, live delivery, recovery evidence and continued production disablement. LIGA4, Public Sales Website and Tournament Publication, follows successful hosted acceptance.

## Deferred usability work

- Custom team colour picker.
- Direct team logo uploads.
- More compact platform account management.
- Minor action menu and spacing refinements.
- Pitch-based scheduling calendar.
- Scheduling conflict detection.
- Further live console usability improvements.
