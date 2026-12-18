# LIGA-DEPLOY2 staging validation

18 December 2026 · Infrastructure only · Awaiting owner review

See the [architecture audit, classification and recovery runbook](../deployment.md). The [initial inspection](https://github.com/SeriousSez/LigaCup/actions/runs/50266855500), [encrypted tournament inventory](https://github.com/SeriousSez/LigaCup/actions/runs/50267050996) and [file audit](https://github.com/SeriousSez/LigaCup/actions/runs/50267246046) confirmed both FIX1 targets and all 13 migrations. The current staging database contained tournaments 18, 25, 26, 37, 38 and 39. The checks treated all six as protected.

## Releases and observed durations

All figures below are seconds. GitHub run creation through final update includes queuing and job overhead. CI includes packaging, dependency audits, regression suites and upload. Recovery preparation includes installed file verification. The restart interval runs from removing the offline page through API smoke. The API also remains offline during the frozen backup and file switch. Durations within the staging job exclude tools, artifact transfers and repeated preflight checks outside those phases.

| Run | Plan | CI | Package within CI | Staging | Total |
| --- | ---: | ---: | ---: | ---: | ---: |
| [FIX1 full](https://github.com/SeriousSez/LigaCup/actions/runs/50088753021) | embedded | [609](https://github.com/SeriousSez/LigaCup/actions/runs/50088753021/job/154428939194) | 19 | 2981 | 3598 |
| [Full transition](https://github.com/SeriousSez/LigaCup/actions/runs/50270558528) | 82 | [427](https://github.com/SeriousSez/LigaCup/actions/runs/50270558528/job/155052345896) | 14 | 681 | 1210 |
| [Backend only](https://github.com/SeriousSez/LigaCup/actions/runs/50274307200) | 86 | [446](https://github.com/SeriousSez/LigaCup/actions/runs/50274307200/job/155065059361) | 13 | 1010 | 1564 |
| [Frontend only](https://github.com/SeriousSez/LigaCup/actions/runs/50279264961) | 72 | [466](https://github.com/SeriousSez/LigaCup/actions/runs/50279264961/job/155081759450) | 5 | 519 | 1080 |

| Staging job | Recovery | File transfer | API restart | Migration | Verification | Encrypted artifact |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| [Full](https://github.com/SeriousSez/LigaCup/actions/runs/50270558528/job/155056287982) | 359.59 | 145.94 | 8.44 | 0 | 85.73 | 17215778558 |
| [Backend](https://github.com/SeriousSez/LigaCup/actions/runs/50274307200/job/155069192762) | 587.05 | 129.38 | 11.27 | 0 | 144.53 | 17218511387 |
| [Frontend](https://github.com/SeriousSez/LigaCup/actions/runs/50279264961/job/155085978506) | 339.46 | 36.11 | 0 | 0 | 23.80 | 17219672308 |

Each run is a single observation. The frontend release took 18 minutes including CI, compared with 59 minutes 58 seconds for FIX1. The backend-only run took longer than the new full run, particularly in recovery and verification. Runner conditions, FTPS throughput and transferred content varied. These measurements do not establish a general speedup. File verification and the real MySQL suites still account for substantial time.

## Installed pair

* Backend `c51804e1a845a1fefea611fcd2d2ebb897e218ba-50274307200-1` from artifact 17217855245. API archive SHA-256 `071153dfadc1ffd6b0b00217be1c408395b30e22ee2ff41fec8a5f7e07b3ba68`.
* Frontend `2bc1f55cde81ae27684395eaf99492d1b7f71ab1-50279264961-1` from artifact 17220100359. Browser archive SHA-256 `76ba668776732a0e82766035910cc30820c7f2f9f0c8c1b7586e470cd766b7e0`.
* Both use contract SHA-256 `5c843aaef9a3b801514124b66e60b3c50205489fcdba257957a8f2aabbf1b733`. An incompatible tag received HTTP 412 on staging.
* The initial deployment accumulated two commits since FIX1. The backend change added the per-worker staging readiness nonce. The web inventory remained `12e300b33655e5952c6ec69a944304be34cbe62094bbbd80b634ddbbd98d5479` at the full-transition revision. The next plan compared that older web revision and the newer API revision independently and selected only the HTML entrypoint change. Its API inventory remained `190b02f55f8d8a8cc72acd974d1542724864795e6580f314a7ed18271ce66874`. Each selective artifact contained only the requested application and the database checker.

### MySQL history

All three receipts recorded the same complete history on `ligacupfodbold_dk_db_staging`. Nothing was pending or applied.

```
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
20261217010747_ParticipantAccounts
20261217052333_TeamDiscovery
```

## Verification and limits

The protected full and API releases each independently restored and re-dumped the native MySQL snapshot. The frozen business comparisons on both releases matched across 24 tables, including all 13 users and password hashes, eight organizations, 14 memberships, nine managed teams, four registrations and six tournaments. Login timestamps and refresh tokens are excluded. Both encrypted backups were independently decrypted and checked against their receipts, the previous 378 API and 98 web files and all seven uploads. The web-only artifact contained the previous 98 web files and configuration without API files or SQL. Eighteen superseded browser bundles were retained in addition to the pre-existing inventory.

Edge 159 checked anonymous gate denial, participant signup, password limits, verification and reset via private staging mail, login, Min konto, Mine hold, existing team selection, discovery, submission, waiting list, confirmation, cancellation and offer acceptance. A separate observer received the live score change over SignalR for synthetic match 62. Workspace switching between two new synthetic organizations passed, including denial of cross-organization reads. Only newly created test accounts and tournament 40 were used for fixture writes. Its listing was withdrawn. Synthetic records remain for review.

Across the frontend release, 54 observations over 1068 seconds returned worker nonce `2fa7df2ce65d4ba19b3caa3d729859d3` and the same API identity and migration. Both original gate cookies and the same access token survived through the reload of the new entrypoint. Authenticated team and organization reads succeeded without renewal. This is sampled process continuity for the tested session. API deployments themselves invalidated the previous gate cookie as designed.

Local checks passed 234 portable backend tests with 10 conditional skips, 121 MySQL integration tests, five migration tests, 72 frontend tests, both Angular builds, workflow lint, full and selective package verification and the 33 release and recovery tests across the ordinary and disposable Docker runs. These suites overlap. The npm production audit was clean. The full audit matched the existing reviewed tooling baseline of 14 moderate and one high finding. Failure injection used temporary directories and isolated databases. No destructive hosted rehearsal ran.

Production remained disabled and its jobs were skipped. Staging retains normal password-gated access, application authorization and private test mail. [Existing launch, security, accessibility and retention work](../backlog.md) remains open.
