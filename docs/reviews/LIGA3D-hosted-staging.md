# LIGA3D hosted staging

**Accepted on staging, 12 December 2026.** The first automatic release attempt deployed `27c3f3f87f857a2a414f9223bf4352782eb94c76-48925356439-1`. The staging API reported the exact release and migration `20261212025453_OrganizationFoundation`. The browser, organization authorization and recovery checks passed. [Protected staging site](https://staging.ligacupfodbold.dk) · [Final release evidence](https://github.com/SeriousSez/LigaCup/actions/runs/48925356439/artifacts/16596451971)

## Release and configuration

The development branch on GitHub and the clean pre-LIGA3D baseline both pointed to `99ccc8f0bb028160675a1d4d7713c44ccc0dd371`. The 55 implementation paths matched the accepted review inventory. The staging push advanced the branch to `27c3f3f87f857a2a414f9223bf4352782eb94c76` by fast-forward. [Implementation commit](https://github.com/SeriousSez/LigaCup/commit/27c3f3f87f857a2a414f9223bf4352782eb94c76) · [Automatic staging release](https://github.com/SeriousSez/LigaCup/actions/runs/48925356439)

The tester gate and application sign-in succeeded on the previous staging release, `dcbf79a2b9ac139ae4dda4d419c7f0ea3046e132-48915107220-1`. Its readiness response identified Staging at `20261211222458_InitialMySql`. The application account directory confirmed that the signed-in synthetic administrator was active, had the Admin role and had numeric ID **1**.

| GitHub setting | Operation |
|---|---|
| Staging `BOOTSTRAP_OWNER_USER_ID` | Set to the verified account ID, 1. |
| Staging `BOOTSTRAP_PLATFORM_ADMIN_USER_ID` | Set to the same verified account ID, 1. |
| Staging `APPROVED_MIGRATION` | Advanced from `20261211222458_InitialMySql` to `20261212025453_OrganizationFoundation`. |
| Repository release switches | Read back `AUTO_STAGING=true`, `STAGING_ENABLED=true` and `PRODUCTION_ENABLED=false`. |

SQLite revision `20261212025446_OrganizationFoundation` and its MySQL counterpart were reviewed before the push. The generated MySQL SQL backfills tournament and command-receipt ownership, maps historical account roles and derives each event's tournament from its match before enforcing the required relationships. [Implementation and local validation](LIGA3D-organization-foundation.md)

## Historical baseline

Before migration, the two staging tournaments had one fixture each, two previously uploaded PNGs and zero match events. A separate synthetic tournament supplied a goal and an idempotent command to verify through the upgrade. The original two tournaments were read through the public API. The comparison covers the complete published tournament graph except its derived tournament editing revision, whose inputs now include organization ownership.

| Tournament slug | ID before and after | Score before and after |
|---|---|---|
| `staging-check-48908155777` | 1 | 2–0 |
| `staging-check-48915107220` | 2 | 1–0 |
| `synthetic-liga3d-upgrade-48925356439` | 3 | 1–0, one goal recorded at minute 7 |

After deployment, all three graphs matched their pre-upgrade digests and all three existing public URLs rendered in the browser. The authorized LigaCup Fodbold administration returned all three original IDs. Both historical image URLs returned their original PNG bytes. Repeating the pre-upgrade synthetic goal command returned the original event ID and preserved the single event and 1–0 score.

## Recovery

The staging workflow rehearsed a restore on an independent, network-isolated MySQL 8.4 instance. Its dump and restored logical digest matched before the runner encrypted and uploaded the archive. The workstation staging recovery identity decrypted the uploaded artifact in memory. The raw SQL digest matched the recovery receipt, and both prior application inventories and the two historical PNGs matched their archived bytes. [Encrypted recovery artifact 16596247579](https://github.com/SeriousSez/LigaCup/actions/runs/48925356439/artifacts/16596247579)

| Recovery evidence | Verified value |
|---|---|
| Database | `ligacupfodbold_dk_db_staging` |
| Pre-upgrade history | `20261211222458_InitialMySql` only |
| Pending at backup | `20261212025453_OrganizationFoundation` |
| SQL content | User, team, tournament, match, event and command-receipt rows, all three baseline slugs, the synthetic goal and its original command key |
| Raw SQL SHA-256 | `bc588911de07b0ffcec7abe8615ef9b3aecd133f1fdfd6845b596119c08268bc` |
| Encrypted SHA-256 | `b6e87d828854931ef7395eb06017027c2395e63279fd90066bd9573a30d617d0` |
| Local encrypted copy | `%LOCALAPPDATA%\LigaCup\Staging\recovery-48925356439.age` |

After the release finished, the artifact ID, ciphertext digest and SQL digest matched the separate final release evidence. No plaintext database dump was written to the workstation.

## Deployment safeguards

Both the independent push CI and the release candidate validation passed on the first attempt. Workflow lint, backend audit/build/tests, the real MySQL suites and recovery rehearsal, frontend audit/tests/build, packaging and release simulations all succeeded. The staging job ran from 03:32:47 to 03:58:11 UTC. Its database identity and VerifyFull TLS checks, restore rehearsal, backup upload, candidate integrity checks and post-deployment checks passed. [Push CI](https://github.com/SeriousSez/LigaCup/actions/runs/48925356403) · [Candidate artifact 16595932447](https://github.com/SeriousSez/LigaCup/actions/runs/48925356439/artifacts/16595932447)

The browser verified that an anonymous API readiness request returned 403 and an anonymous frontend request redirected to tester sign-in. Signing in issued separate host-only, Secure, HttpOnly, SameSite Strict cookies. Staging served the correct runtime configuration with its noindex header. The approval and production jobs were skipped. Final GitHub readback showed `PRODUCTION_ENABLED=false`. All hosted database and website operations targeted staging.

## Organization and browser acceptance

| Hosted check | Observed result |
|---|---|
| Bootstrap and sessions | Account 1 signed in, renewed its application session with a rotated refresh token, appeared as the active platform administrator, and held Owner in LigaCup Fodbold. Both temporary staging bootstrap variables were removed and their absence verified. A fresh sign-in and renewal after removal confirmed both persisted grants. The approved migration remains configured. |
| Organization selection and settings | Desktop Edge automatically selected LigaCup Fodbold for the sole membership. The platform administrator created a temporary synthetic organization with an explicit owner, switched between both organizations, saved a synthetic contact setting and read back the persisted value. |
| Staff and membership | The owner created an ordinary synthetic viewer through the Angular UI, promoted it to tournament manager and revoked the membership after its successful tournament creation. |
| Access decisions | The viewer's tournament creation and attempted owner assignment returned 403. The private detail for the other organization's known synthetic tournament returned 404 in the viewer's own context. Selecting the foreign context returned 403. Its public tournament detail remained reachable from the tester session. |
| Ownership and retry | Attempting to deactivate the synthetic organization's sole owner returned 409 and the membership stayed active. Retrying the manager's original successful creation command after revocation returned 403 and the organization still contained exactly one tournament. |
| Tournament and live operation | An organizer created a separate synthetic tournament, a group and two teams, generated a fixture and registered a score. A separate Pixel 7 Chromium-emulated session joined the public SignalR group and received the live WebSocket update. The scoreboard updated without a refresh. [Synthetic staging tournament](https://staging.ligacupfodbold.dk/staging-check-48925356439) |
| Media and mobile administration | Desktop uploaded a synthetic PNG. The mobile browser retrieved the exact bytes and rendered the image. Mobile administrator sign-in, automatic organization selection and navigation to the fixture's live console also passed. |
| Cleanup | The temporary organization `synthetic-liga3d-2433086100` was deactivated after testing and the test staff membership was revoked. The bootstrap administrator again had one active organization. Synthetic tournament records remain available for future staging checks. |

## Corrections and limits

The initial workstation credential helper failed before reaching staging. The documented PowerShell/DPAPI reader succeeded and supplied only the staging sign-in fields to the test process. An initial browser run also stopped before scoring because the local test had misdecoded the scoreboard separator. The corrected test compared the Unicode en dash, waited for confirmation of the SignalR group subscription and then required an actual WebSocket update frame. The same synthetic fixture passed on retry. Both corrections were confined to the local acceptance harness. The deployed application and migration passed on the first release attempt.

Mobile coverage used Chromium device emulation. Hosted acceptance exercised the synthetic staging dataset. Production data, the public coming-soon website and physical mobile devices were outside the exercise. The next milestone is **LIGA2 — Visual Redesign and Brand Foundation**.
