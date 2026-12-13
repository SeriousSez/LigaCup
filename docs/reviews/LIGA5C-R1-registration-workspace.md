# LIGA5C-R1 registration workspace and combined staging candidate

**Ready for final local owner review.** This candidate builds on the accepted LIGA5C checkpoint `858c671`. Hosted acceptance awaits owner authorization. Production registration is disabled.

## Owner walkthrough

Use the headed Edge window opened by `scripts/review-liga5c-r1.py --owner-review`. It holds the synthetic organizer session in its own browser profile. Open **Holdtilmeldinger**, expand **Kapacitet og venteliste (20)**, then open the settings on **U20 · B**. Search for **Elm** and open **Elm 01** to review a registration with 20 teams, a team contact override and long notes. Closing the review browser ends its disposable session.

| What to inspect | Browser evidence |
| --- | --- |
| Management groups, confirmation and destructive actions for one team or the whole registration | [Desktop detail](../../artifacts/liga5c-r1/desktop-actions.jpg) · [Mobile detail](../../artifacts/liga5c-r1/mobile-actions.jpg) |
| The final summary metric fills its row. Mobile cards have a compact field and direction control. Desktop retains sortable headings. | [Mobile summary](../../artifacts/liga5c-r1/mobile-metrics.jpg) · [Mobile sort](../../artifacts/liga5c-r1/mobile-sort.jpg) · [Desktop table](../../artifacts/liga5c-r1/desktop-table.jpg) |
| The capacity overview opens or closes independently of search and navigation. The initial view expands up to four categories and collapses larger events. Each tournament remembers the organizer’s choice for that browser tab. | [20-category overview](../../artifacts/liga5c-r1/desktop-overview.jpg) |
| Detail and editing bodies scroll under a fixed dialog header. The checks reached every enabled detail action, used the country selector and saved corrections on both viewports. | [Desktop edit](../../artifacts/liga5c-r1/desktop-edit.jpg) · [Mobile edit](../../artifacts/liga5c-r1/mobile-edit.jpg) |
| A blocked transfer identifies the destination, explains the capacity or waiting-list constraint and shows the original fee alongside the destination fee. | [Desktop transfer](../../artifacts/liga5c-r1/desktop-transfer.jpg) · [Mobile transfer](../../artifacts/liga5c-r1/mobile-transfer.jpg) |
| Each participant started with a separate empty Edge profile. Private organizer search returned 401. Both inspection and decision requests had no cookie or Authorization header. The URL contained no credential. | [Participant offer](../../artifacts/liga5c-r1/anonymous-offer.jpg) · [Accepted](../../artifacts/liga5c-r1/anonymous-accept.jpg) · [Declined](../../artifacts/liga5c-r1/anonymous-decline.jpg) |

**Tilmeldt / Registered** identifies an allocated place. **Plads bekræftet / Place confirmed** identifies the confirmed allocation, with the organizer’s action identified in history when applicable. Waiting, offers and temporary reservations retain separate labels. A receipt can acknowledge submission even if every team is waiting. Registration dates and manual creation history apply to all entries. Fees retain their historical amount and currency.

## Combined release

| Item | Local candidate |
| --- | --- |
| Source and release | `3294c57a9928e2d400f7825e16c81e20399db59b` · release `3294c57a9928e2d400f7825e16c81e20399db59b-5-5` |
| Manifest | SHA-256 `9f5abffa21c0cd19b7267dfe367b76266e11683d08bf1961f0384e9af28ff991`. The [local manifest](../../artifacts/liga5-combined-candidate/manifest.json) records the digests of `api.zip`, `web.zip` and `db.zip` alongside it. |
| Runtime | Windows x86 self-contained .NET and ASP.NET Core 10.0.16 |
| Latest MySQL migration | `20261213034310_OrganizerRegistrationManagement`. R1 adds no migration. |
| Hosted launch | Off by default. A valid staging opt-in binds to the verified release, approved synthetic tournament IDs, exact staging hosts and verified staging database. The release-bound tester cookie is independent of organizer authorization. [Staging acceptance and closure plan](LIGA5-staging-acceptance-plan.md) |

## Verification

| Check | Result |
| --- | --- |
| Release backend | 199 passed, 18 opt-in cases skipped in the default configuration, zero failed. |
| MySQL 8.4 | 44 affected registration, release-isolation and tester-session cases passed. The extended tester-session case also passed with an expired cookie and fresh login. The provider ran locally with serial xUnit collections. |
| Angular | 53 tests passed. Development and production builds succeeded. |
| Edge | 13 R1 captures with 227 synthetic entries and 20 categories. Organizer viewports were 1500 × 920 and 390 × 780. Participant decisions ran at 390 × 840. The previous registration, capacity and organizer walkthroughs also passed with 29, 16 and 22 captures respectively. [R1 gallery](../../artifacts/liga5c-r1/index.html) |
| Release archives and inventory | All 11 packaged release-protection tests passed using local fixtures. All three archive SHA-256 values matched the manifest. The packaged exporter returned one identical tournament from the contact, LIGA5A, LIGA5B and LIGA5C SQLite snapshots. All four database file hashes remained unchanged. |

Earlier schema-upgrade, encrypted restore and sporting-integrity results are recorded at the [accepted LIGA5C checkpoint](LIGA5C-organizer-registration-management.md). The hosted operator must verify the live baseline and rehearse the combined migration against an isolated restore before acceptance. The local browser used loopback services. The staging-mode HTTP tests used the real cookie and endpoint middleware with disposable database fixtures.
