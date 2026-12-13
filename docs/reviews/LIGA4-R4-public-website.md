# LIGA4-R4 public website owner review

The local candidate on `codex/liga4-r4-public-site` introduces Sezer Sahin as the organizer behind LIGA CUP. The [Edge gallery](liga4-r4-screens/index.html) contains 11 captures of the homepage, both pages in both languages, mobile and tablet layouts, and both navigation menus. The [interactive review](http://127.0.0.1:42944/) uses a disposable database with synthetic tournaments and addresses. Closing its Edge review window ends the session.

| Public page | Danish | English |
| --- | --- | --- |
| About | [/om-liga-cup](http://127.0.0.1:42944/om-liga-cup) | [/about](http://127.0.0.1:42944/about) |
| Contact | [/kontakt](http://127.0.0.1:42944/kontakt) | [/contact](http://127.0.0.1:42944/contact) |

## Implementation

- Shared navigation, the wordmark, footer, authentication copy, metadata and public translations use **LIGA CUP**. Existing stored organization and tournament names remain owner-authored data.
- The four editorial URLs choose the page language on entry. Switching language takes visitors to the corresponding URL. The homepage retains its pitch hero and both legacy anchors, with links to the dedicated pages.
- About introduces the organizer and describes a tournament day for players, coaches and families. The crest and pitch graphic form the illustration. An explicit, currently empty media selection supports future approved imagery, video and an optional organizer portrait.
- Contact and the homepage read the general website addresses from `GET /api/contact`. Tournament contact lists continue to come from the individual listing. Empty and unavailable general-contact responses have dedicated states.
- The sole application backend change reserves the four new page addresses in tournament slug allocation. For example, a new tournament named “Kontakt” receives `kontakt-2` when available. Renaming a tournament onto an editorial address returns a field error. The migration manifest still ends at `20261213034310_OrganizerRegistrationManagement`.

## Validation

| Check | Local result |
| --- | --- |
| Angular | 53 tests passed. Development and production builds passed. |
| Public pages in Edge | Both languages at 320, 390, 820 and 1440 px. Direct load, refresh, Back/Forward, language switching, titles, canonical and Open Graph metadata, active navigation, menu keyboard behavior, old homepage anchors and horizontal overflow checks passed. |
| Contacts and slugs | Edge verified general-only, tournament-only and inherited addresses, a private operational address, empty and failed general-contact responses, and successful retry. The R3 organization/wizard regression passed. All four reserved names and rename attempts were checked on a disposable database. |
| Registration and waiting lists | The existing LIGA5A and LIGA5B Edge scenarios passed with 29 and 16 captures. They exercised single and multi-team entry, receipts, capacity, queue consent and place offers. |
| Backend | 199 portable tests passed with 18 opt-in skips. Separate MySQL 8.4 runs passed all 93 provider integration and 13 migration tests. These suites include staging tester sessions and production registration restrictions. |
| Release and recovery | All 11 packaged release tests and all 5 recovery tests passed using local fixtures. All three archive SHA-256 values matched the manifest. The archive scan checked 378 API, 84 web and 71 database-tool files. Web graphics comprised the existing crest, pitch SVG, parking diagram and favicon. The source and release scans found no tournament videos or review posters. |

The packaged application commit is `c21db3a17dd8cdfc2522e11f759f85413867c88f`. The SHA-256 of its local release manifest is `4c15f2885c72f7978b5829cc822e23b8d0f828b4123bb06a7a5bfd7ee993a167`. [Candidate manifest](../../artifacts/liga4-r4/candidate/manifest.json)

## Hosted baseline and outstanding decisions

The local and remote development heads matched at `82bce9b366df1482d11416da6219c34fc6c17d4a` before implementation. The recorded staging release is that commit with suffix `-49071424220-1`. Anonymous live checks returned 302 to staging sign-in and 403 from API readiness. The hosted registration closure receipt has `enabled: false`. Production deployment and registration remain disabled for this milestone. [Installed release](https://github.com/SeriousSez/LigaCup/actions/runs/49071424220) · [Registration closure](https://github.com/SeriousSez/LigaCup/actions/runs/49075898533)

- **Editorial approval.** Sezer should approve the provisional Danish introduction and its English equivalent. Confirm through the existing organization settings that the intended general address, `info@ligacupfodbold.dk`, is active, confirmed and selected for general website visibility before launch.
- **Media rights.** Keep supplied footage and identifiable stills out of publication until the organizer documents permission for the footage, participant likenesses (including any necessary guardian consent), and any music or other third-party material. A future portrait also needs Sezer’s approval and permission from its rights holder. Both pages are ready for review without photography.
- **LIGA5 acceptance.** The outstanding hosted work is the eight-hour tester expiry check, final closed-endpoint probes, fixture cleanup, business and publication comparisons, and byte-level upload audit. Commercial and sporting sign-offs are pending.
- **Release decision.** R4 is local and awaits owner review. Recheck the target’s tournament slugs against the four new paths before any authorized deployment. This milestone made no hosted writes, contact record edits or changes to payment or email delivery.
