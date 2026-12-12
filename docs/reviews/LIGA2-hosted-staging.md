# LIGA2 hosted staging acceptance

**Passed on 12 December 2026.** The 33 approved changes were committed as `a05fa52` on top of the LIGA3D documentation checkpoint `1f16ec5`. The branch push triggered staging release `a05fa529ca0ec46b9746e98d9fbb73b8e5edaa6a-48931887077-1`. Independent CI, candidate validation and staging deployment succeeded. The production job was skipped and GitHub reported `PRODUCTION_ENABLED=false`. [Release jobs](https://github.com/SeriousSez/LigaCup/actions/runs/48931887077) · [Push CI](https://github.com/SeriousSez/LigaCup/actions/runs/48931887014)

| Hosted check | Evidence |
|---|---|
| Staging protection | An anonymous API request returned 403 and an anonymous frontend request redirected to tester sign-in. Both hosts issued secure host-only tester cookies. Runtime configuration matched the deployed release and staging API origin. Readiness confirmed the existing OrganizationFoundation migration. |
| Public site | Desktop Edge displayed the Danish slogan, switched to the English slogan and opened the directory. Mobile Chromium opened the navigation menu, selected the synthetic tournament and displayed its standings, fixtures and knockout stages. The hero retained the pitch artwork. |
| Administration | The existing synthetic administrator signed in, opened organization settings and loaded tournament setup. Mobile sign-in selected LigaCup Fodbold and reached the live console. |
| Live operation | The staging API generated group and knockout fixtures for a new synthetic tournament. A separate spectator browser joined its SignalR group, received the WebSocket update and displayed the increased home score without a refresh. |
| Preservation | Five existing public tournament graph fingerprints and three prior uploaded PNG digests matched their predeployment baseline before acceptance writes. A separate synthetic PNG upload was retrieved byte-for-byte and rendered on mobile. |
| Owner account | The application created the permanent account and verified its supplied credentials. The account has active Organization Owner membership and global Viewer. Tournament administration and the member directory were accessible. A settings write reached revision protection and returned 409. Both platform directories returned 403. The existing staging administrator retained access. |

## Recovery verification

The encrypted artifact ID and ciphertext digest matched the final staging evidence. Local in-memory decryption verified the SQL digest, prior deployment inventories, migration history, tournament records and archived media hashes. The archive predates post-deployment provisioning of the new owner. [Recovery artifact](https://github.com/SeriousSez/LigaCup/actions/runs/48931887077/artifacts/16599221506)

| SHA-256 | Value |
|---|---|
| Encrypted recovery file | `223fc0d20c8d5ac2a81154d1edc2d9e3bb56559ffa1dd3e29ab208c2016ea9f3` |
| Verified SQL dump | `d95273f9ab3dbcf0c038f3f06aed73a66d23e94b6905f898cb839cf828b7c9a4` |

## Hosted screenshots

| Desktop Edge | Mobile Chromium emulation |
|---|---|
| [Homepage](../../artifacts/liga2-host/desktop-home.png) | [Homepage](../../artifacts/liga2-host/mobile-home.png) |
| [English directory](../../artifacts/liga2-host/desktop-directory.png) | [Standings](../../artifacts/liga2-host/mobile-standings.png) |
| [Tournament setup](../../artifacts/liga2-host/desktop-setup.png) | [Knockout bracket](../../artifacts/liga2-host/mobile-bracket.png) · [Live console](../../artifacts/liga2-host/mobile-console.png) |

Screenshots are workstation-local. Hosted acceptance used synthetic tournament data and mobile emulation. The original videos stayed outside deployment and review assets. Media permissions and protected storage remain pending. Production provisioning is documented for a separately approved launch. LIGA2B administration restructuring remains the next milestone. [Owner provisioning procedure](owner-provisioning.md)
