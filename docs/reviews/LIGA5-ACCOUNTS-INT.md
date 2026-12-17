# LIGA5-ACCOUNTS-INT · staging integration

17 December 2026 · Owner review before participant activation

## Source and controls

The [integration diff](https://github.com/SeriousSez/LigaCup/compare/856ba30a06e8e5b77030129d8fb51a292bce141d...14e3dcd61b0573bdd0a773461d652544336e13f9) includes the account implementation in `ce6b786`, accepted refinements in `73f57ef`, review checkpoint `1373a67` and staging safeguards in [14e3dcd](https://github.com/SeriousSez/LigaCup/commit/14e3dcd61b0573bdd0a773461d652544336e13f9). The non-force push to `feature/ligacup-2.0` used the existing inventory marker. Automatic staging remained enabled. The push skipped deployment while the candidate and publication inventory ran. No unrelated workspace files were included.

The source review covered account and membership isolation, credential policy, registration links, participant UI, both provider migrations, tests, release tooling and synthetic review evidence. The changed paths and content were screened for private settings, local message storage, keys, credential patterns, session cookies and account links. No credentials, real participant records or message payloads were identified. The release archives contain only the application, website and database utility. Site secrets are applied at deployment. Encrypted recovery archives are restricted operational data and must remain outside source control.

## Validation

| Scope | Result |
| --- | --- |
| Local .NET Release | 0 warnings, 0 errors. 233 portable tests passed. The ten conditional skips were covered by the dedicated database, migration and benchmark runs. Only the retired SQLite importer was excluded. |
| Local MySQL | 120 integration tests and five migration and native recovery tests passed. This includes populated R2B migration, identity, authorization, linked registrations and results. The counts overlap the portable suite. |
| Recovery tooling | 11 tests passed including independent MySQL restore and canonical redump, window controls, protected IDs, media and owner files. |
| Concurrent benchmark | 80 operations, 0 failures, 22.61 requests/s. P95 for eight sign-ins was 714 ms, for 36 reads 95 ms and for 36 score writes 994 ms. Local disposable database only. |
| Angular | 63 tests passed. Development and production builds passed. |
| Edge on loopback | Participant review produced 134 synthetic views. R2A A+B, C+D and R2B passed. Hosted participant transactions are pending approval. |
| Packaging | 12 protection tests passed including simulated staging and production, recovery and policy checks. Local manifest `10b782aecdf0d89b629d87f61fd0fbdfdd686c8af19d06750b332b074e24127a`. |
| Dependencies | All seven NuGet projects and production npm reported zero vulnerabilities. The existing full audit policy accepted 14 moderate and one high development findings. Updated development-only semver 7 to 7.8.6 without changing the audit baseline. |
| GitHub | [CI](https://github.com/SeriousSez/LigaCup/actions/runs/49958588152) and [candidate and inventory](https://github.com/SeriousSez/LigaCup/actions/runs/49958588367) passed. Downloaded both GitHub artifacts, verified their provenance, manifest, three archive hashes, members, embedded revision and runtime packs. Both included .NET and ASP.NET Core 10.0.16 for win-x86. |

## Baseline and rehearsal

The previous release was `856ba30a06e8e5b77030129d8fb51a292bce141d-49584011426-1`. Its previously attested package was independently extracted and verified against its manifest, runtime and migration history. The [encrypted publication inventory](https://github.com/SeriousSez/LigaCup/actions/runs/49956391776), [managed and media audit](https://github.com/SeriousSez/LigaCup/actions/runs/49956562455) and [unmanaged file audit](https://github.com/SeriousSez/LigaCup/actions/runs/49960066441) ran before installation. Only aggregate fingerprints were retained for owner files within the two verified staging roots. Server logs, target markers, management records and separately inventoried uploads are excluded.

The [rehearsal](https://github.com/SeriousSez/LigaCup/actions/runs/49960763609) used `mysql23.unoeuro.com:3306`, database `ligacupfodbold_dk_db_staging`. Hosted checks require VerifyFull, exact destination, MySQL 8.4 and a negotiated TLS cipher. The [native backup](https://github.com/SeriousSez/LigaCup/actions/runs/49960763609/artifacts/17074290873) was encrypted with age. The downloaded ciphertext and decrypted SQL matched their receipt hashes. SQL SHA-256 was `bbf76bd30d6a6bf82c332fa0617ed58556a4ff0ca25c9e3a823206fc50024d56`. The rehearsal restored an independent disposable MySQL server with Docker networking disabled, checked the canonical dump and applied the complete pending range.

The installed prefix in order was

```text
20261211222458_InitialMySql
20261212025453_OrganizationFoundation
20261212064836_CommercialFoundation
20261212184734_OrganizerPlanning
20261212204102_TournamentVenueMap
20261213003352_IndependentTournamentContacts
20261213021155_PublicTeamRegistration
20261213031016_CategoryAllocation
20261213034310_OrganizerRegistrationManagement
20261215121836_FlexibleParticipation
20261215133607_PlayingConditions
```

The only pending MySQL migration was `20261217010747_ParticipantAccounts`. The separate SQLite migration `20261217010743_ParticipantAccounts` is for development and tests. The restore preserved every pre-existing column across 21 table inventories including password hashes, IDs, contacts and memberships. The four new tables AccountTokens, ManagedTeams, ProfileRevisions and TeamMemberships were empty. New legacy user and registered-team fields remained null. No deleted tournaments were reintroduced. There were no historical entries or scores on this hosted database. Populated local migration tests provide the nonempty pricing and sporting preservation evidence.

The expected post-upgrade business fingerprint is `047eef18ecad0964494c0612542367e47691f3ae2405b148414e8bfd49508d83`. This comparison excludes refresh sessions and last-login times because authentication changes them. The frozen migration comparison includes those columns.

## Hosted deployment

[Deployment run](https://github.com/SeriousSez/LigaCup/actions/runs/49961289591) installed `14e3dcd61b0573bdd0a773461d652544336e13f9-49961289591-1` on [the protected website](https://staging.ligacupfodbold.dk) and [the protected API](https://staging.api.ligacupfodbold.dk/api/ready). Edge verified the runtime configuration, embedded web release text, API host, API readiness and latest migration. The [candidate](https://github.com/SeriousSez/LigaCup/actions/runs/49961289591/artifacts/17074916195) contains 378 API, 93 website and 71 database-tool files. The manifest SHA-256 is `36d9696d0c9cfbc7d7a17e9514f3b78d850f7cedbea6afdea169afc8fae19adf`.

The [encrypted recovery archive](https://github.com/SeriousSez/LigaCup/actions/runs/49961289591/artifacts/17076118824) was uploaded before the live upgrade. Its SHA-256 is `58ef9d2f39014b280f3c6cd8b34652866ffc58b3c6b5f286306532463107d01c`. A separate in-memory decryption checked the native dump, configuration checksums, both prior manifests, all 466 prior managed file hashes and seven uploads. The frozen restore repeated the isolated migration. The [deployment receipt](https://github.com/SeriousSez/LigaCup/actions/runs/49961289591/artifacts/17077647394) confirms the 11-entry prefix, one applied migration, 12-entry final history, exact staging database and successful smoke checks. The workflow verified the frozen data before and after migration. No live rollback was performed.

### Reconciliation

The [live comparison](https://github.com/SeriousSez/LigaCup/actions/runs/49969940060) matched every expected table and the business fingerprint above. The [publication inventory](https://github.com/SeriousSez/LigaCup/actions/runs/49970100204) matched the original digest `4b70892fa3501fdd57fa5610fa0c5d49442eaa08a171a0d021c43eb24acd319d`.

| Inventory | Before | After |
| --- | --- | --- |
| Users, organizations, organization memberships | 8, 5, 11 | 8, 5, 11 |
| Tournaments | 18, 25, 26 | 18, 25, 26 |
| Public listings and categories | 2 and 2 | 2 and 2 |
| Tournament 18 | v14, category 63 → competition 26 | Same version and link |
| Tournament 25 | v2, category 64, no competition | Same version and link |
| Registrations, entries and allocation changes | 0 each | 0 each |
| Sporting teams, players, groups, matches and match events | 0 each | 0 each |
| Venues, versions, contacts | 3, 4, 6 | 3, 4, 6 |
| Participant tables | Absent | Four empty tables |
| Managed API and website files | 378 and 88 | 378 and 95, all verified |
| Uploads | 7 | 7, identical paths and bytes |
| Unmanaged API files | 1 | 1, same digest |
| Web files outside current manifest | 394 | Original 394 plus 56 retired assets |

The [hosted file audit](https://github.com/SeriousSez/LigaCup/actions/runs/49970264657) verified every managed file, closed settings and disabled application stdout logging. The upload set SHA-256 remained `8c8b0cfed6d86559fb3ef2a01ed8944c2ad7d1ea6caceb24c2f930c92851b060`. The unmanaged API set remained `3bcbce9093a7b8333e15fcbcceb731be4f664e40e2dbc6329845707231f9781e`.

The first equality check flagged 56 extra unmanaged web files. The deployer only writes current managed assets and leaves old content-hashed files in place. To reconcile, I combined prior staged web manifests from encrypted recovery packages in deployment order with the [earlier LIGA5 archive](https://github.com/SeriousSez/LigaCup/actions/runs/49071424220/artifacts/16657464721) verified against its saved artifact digest. For each path I kept the last deployed checksum and excluded the then-current manifest. SHA-256 of the sorted path-to-checksum JSON reproduced the observed 394-file baseline exactly (`8fbadd969d3a87a99132a69557b1fee900c1eb9894fdf9ee96ae639ad24fa0a5`). All 394 paths stayed outside the new manifest. Adding exactly the 56 previous JavaScript and CSS assets now outside the manifest reproduced the 450-file hosted result (`d640434d16aa9ad47395913e491a4afecc930858c423c35ea6fc64ebcf612b2a`). No assets were removed.

The final GitHub check confirmed `AUTO_STAGING=true`, `STAGING_ENABLED=true`, `PRODUCTION_ENABLED=false`, the installed commit and migration pins, no participant or management approval and skipped production jobs. No production service or data was changed.

## Closed-window acceptance

[Hosted Edge evidence](LIGA5-ACCOUNTS-INT-screens/index.html) covers Danish and English at 1440 × 1000, 768 × 1024 and 390 × 844. Edge 159.0.4402.55 used the real staging login form, the public tournament directory and the existing synthetic owner's password. The owner reached administration without personal team onboarding, opened the five-step wizard without saving and located the existing archived venue with the archived filter. The original check expected a venue in the active list. Including archived venues correctly revealed the single retained fixture. No horizontal document overflow was detected. Some long organizer step labels wrap mid-word on narrower screens. No participant workflow or full screen-reader audit was performed on the host.

The platform administrator and synthetic Owner and Viewer signed in. Organization context and membership fingerprints matched. Requests by those synthetic users to a different organization were denied. Account availability was false and both retained listings had registration disabled. Nine POST paths covering signup, resend, recovery, verification, encrypted pickup, offers, quote and submission returned 403 outside staging access and 404 for an ordinary tester. No participant configuration was installed. No synthetic data was created during these checks.

## Client identity and request limits

On the protected platform diagnostic the application observed a non-loopback remote address. In the baseline requests, `X-Original-For` and `X-Original-Proto` were present. In the controlled comparison, `Forwarded`, `X-Forwarded-For` and `X-Real-IP` also reached the application. Those client-supplied values did not change the effective rate-limit partition. The diagnostic was unauthorized without a JWT and forbidden to the synthetic organizer. It reports only selected header names and a per-worker comparison value. No IP, header values, pseudonyms or session identifiers were retained in evidence.

Two independent staging sessions from this workstation shared one partition on one worker. Only IPv4 was available. This is consistent with the IP-based policy. A second independent egress network and behavior across multiple workers remain unqualified. The observations describe the headers reaching the app after IIS processing and do not establish which individual proxy supplied them. Keep the existing effective remote address. Do not configure broad forwarded-header trust. Verify the hosting provider's proxy chain and compare a second network on the same worker before making a trust change.

The sign-in route uses 40 permits per minute. At one request per second across the two sessions, early sequences of 41, 65 and 11 schema-invalid requests returned 400. Their timing did not establish a single fixed window. In the aligned run, 40 requests reached input validation, request 41 returned 429 and a single follow-up after 62 seconds returned 400 again. The bodies contained no credentials. These checks cover route throttling and recovery, without repeated password checks or parallel load. Successful real sign-in was verified separately.

The shared account policy is 15 requests per minute and the registration policy is 40. Local tests exercised throttling, resend cooldown and single use. Signup, verification, resend, recovery and registration limit checks remain pending on the host because those routes are closed. Use only approved recipients and stop at rejection. These limits are worker-local.

## Real tester expiry remains outstanding

The existing non-sliding eight-hour lifetime was used. On 17 December 2026 the staging API issued a tester session at 03:43:16 UTC and the web forms gate issued one at 03:43:17 UTC. Both authorized reads returned 200 immediately and again at 03:49:47 UTC using the original cookies. Expected expiry is 11:43:16 and 11:43:17 UTC respectively. Never shorten this check or extend the participant window.

On this workstation, from the repository root under the same Windows account, run `./artifacts/accounts-int/live.ps1 expiry` after 11:43:32 UTC (12:43:32 Copenhagen). The ignored local helper uses the saved user-encrypted cookies, disables redirects, checks 403 from the API and 302 to the staging login from the website, checks anonymous denial, then renews through the normal password routes and requires 200 on the same release. It writes only times and outcomes to `artifacts/accounts-int/expiry.json` and removes the encrypted replay file on success. A pre-expiry invocation checks the original sessions without renewing. A changed release, early rejection or worker/key loss can invalidate this evidence. In that case issue a fresh pair through the normal gate, verify before and after a complete eight-hour period and record the interruption.

## Proposed acceptance window · separate owner approval required

| Control | Proposed setting |
| --- | --- |
| Exact release | `14e3dcd61b0573bdd0a773461d652544336e13f9-49961289591-1` |
| Hosts | https://staging.ligacupfodbold.dk and https://staging.api.ligacupfodbold.dk only |
| Interval | 17 December 2026, 12:15:00–14:15:00 UTC, 13:15–15:15 Copenhagen. No rollover. Obtain fresh approval if missed. |
| Operator | Same authenticated staging operator, matching GitHub actor and triggering actor. Require the existing tester session plus an independent host-only tester proof. |
| Accounts | `lc-49961289591-coach@example.test` and `lc-49961289591-other@example.test` for two synthetic identities. Reserve `lc-49961289591-changed@example.test` for the email change. |
| Event | Only the new parent `liga5-int-49961289591-cup` in synthetic organization 7. The effective allowlist is empty. After approval, create this fixture while gates are closed and pin its sole generated numeric ID above 26. Check the listing, exact slug, parent status, organization and release before opening. Never include a retained ID or a child competition. |
| Delivery | Three addresses only. Encrypted in-process, one pickup, five minutes maximum, separate reader proof and local RSA private key. Two-minute reset lifetime. No external mail or plaintext token response. |
| Closing | Run the [staging procedure](../staging-participants.md) to remove roles, archive or retire only synthetic resources where supported, revoke sessions, close the matching overlay, destroy keys, remove the approval, verify denial with previous sessions and reconcile retained data, owner files and uploads. Record any retained fixture and reason. No database deletion scripts. |

Approval covers the listed scope only. The operator must supply the fresh proof hashes and public key through the protected workflow immediately before activation. No participant approval, keys or cookie have been provisioned. The ordinary staging tester gate remains in force. Queued or captured messages can be lost when a worker restarts. The [capture procedure](../staging-participants.md) documents the restrictions and one-time handling.

Hosted scenarios A–I await approval, including real signup, team ownership, multi-team pricing and historical snapshots, offers and expiry, organizer creation and scheduling, combined roles, account recovery and secure email changes, authorization, localization and keyboard checks. The organizer login, navigation, closed gates and cross-organization checks above are partial evidence only. A complete closeout and replay after activation remain outstanding. There are currently no new fixture resources, message payloads or activation settings to remove.

The [roadmap](../backlog.md) and [LIGA6A handoff](../LIGA6A-registration-handoff.md) keep live sender approval, durable delivery, account lifecycle, accessibility, guest policy, privacy, guides and payment decisions separate. No payment work, live mail, guide edits or production operations were performed.
