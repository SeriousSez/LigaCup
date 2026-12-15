# LIGA5-R2 organizer review

15 December 2026 · Local branch `codex/liga5-r2` · Application checkpoint `b3b912d` · Baseline `feature/ligacup-2.0` at `efee31b`

[Browse all 25 Edge screenshots](LIGA5-R2-screens/index.html) · [Desktop](LIGA5-R2-screens/08-navigation.png) · [Mobile](LIGA5-R2-screens/08-390-spacing.png) · [English](LIGA5-R2-screens/17-english.png)

## Try it in Edge

Use the signed-in [Fjord Cup review window](http://127.0.0.1:42892/admin/tournaments/fjord-cup). Choose **Alle stævner** to switch events. **Dal Cup** is an empty U9 7v7 draft for trying **Hold → Puljer og format → Kampprogram**. **Eng Cup** contains the manual registration. The session uses temporary SQLite data and shuts down when its review tab closes. Public submissions and participant offers are off in this session. Use synthetic data only.

## What changed

Previously, the event and its category competitions had separate workspaces. Team entry and scheduling required finding and preparing a competition first. The five-step wizard now leads to a tournament overview. Dedicated editors reuse the planning forms. Sporting pages open a single category automatically or keep the chosen competition in the URL. A category can be prepared on its own. Publication, registration availability and sporting status are independent.

Address-only venues display the formatted address. Named venues and pinned versions remain supported. The 256 px sidebar groups related actions, remembers collapsed sections and uses a mobile drawer. The overview reads actual teams, registrations, places, groups, scheduled matches and pitches. Action rows use 12 px gaps and compact controls use 8 px.

## Acceptance evidence

| Scenario | Observed on isolated local data |
| --- | --- |
| A · [Teams](LIGA5-R2-screens/03-bulk.png), [groups](LIGA5-R2-screens/05-groups.png), [schedule](LIGA5-R2-screens/06-schedule.png), [standings](LIGA5-R2-screens/07-live.png) | Saved a five-step draft with an [unnamed venue](LIGA5-R2-screens/01-venue.png), nine places and a squad limit of 12. Added one team plus eight pasted names. Three groups of three produced nine round-robin matches on three pitches. Moved a kickoff to 11:00, published locally and finished a match 1–0 in the live console. The winner received three points. No commercial entries. |
| B · [Settings](LIGA5-R2-screens/14-settings.png), [quote](LIGA5-R2-screens/11-quote.png), [receipt](LIGA5-R2-screens/11-receipt.png), [conversion](LIGA5-R2-screens/12-conversion.png) | Manual entry on an unpublished event rejected 13 players. Eight and ten players at 50 DKK produced 400 and 500 DKK, totaling 900 DKK. Confirmed both places, converted once, checked repeat protection and generated two scheduled fixtures. |
| C · [Capacity](LIGA5-R2-screens/19-mixed.png), [sporting roster](LIGA5-R2-screens/20-mixed-teams.png) | In a separate loopback instance with public submission enabled, one direct team, one manual entry and one online entry used 3/3 places. Another online team waited with zero due. Conversion added two teams, then zero on retry. The public listing and organizer counts agreed. |
| D · [Published empty event](LIGA5-R2-screens/18-published-empty.png) | Published Park Cup with zero teams, groups and matches. Loaded its public page before adding the participants in C. U9 inherited per-player pricing and a squad limit. U11 explicitly used free participation with no squad limit. |

A and B used Edge forms. C and D combined API setup and assertions with Edge checks of the public page, organizer list, roster, category switching and navigation. Browser checks also covered active links, collapse persistence, draft protection, Back and Forward, Danish and English, and widths of 1440, 820 and 390 px. The Google Maps service itself was not exercised with a live key.

## Data and business rules

- SQLite migration `20261215121822_FlexibleParticipation` and MySQL migration `20261215121836_FlexibleParticipation` follow organizer registration management. They add pricing models, optional squad sizes and inheritance, source, unit amounts, original quantities and corrected quantities. Positive historical prices become per-team prices. Zero stays free. Currencies, team totals, player rosters and venue snapshots remain intact. Manual source is recovered from the original audit action. No payment rows were created.
- Original registration totals are reconstructed per currency from immutable team totals and initial waiting status. Current totals include allocated teams only. Before payment, a correction uses the original unit price, validates the limit and linked roster, updates the linked squad count and records an audit entry. Price edits and category transfers leave the original receipt intact. Monetary amounts use integer minor units with a maximum of 2,147,483,647 per team and wider sums.
- A linked team occupies its commercial place once. Direct names use one place each and create no debt. For legacy competitions shared by several categories, the oldest linked category owns unlinked roster teams regardless of display order. Queue priority and reservations apply. The last-place race allowed exactly one write. Bulk imports are atomic. Give distinct teams with identical names a suffix such as “IF 1” and “IF 2”.
- A missing direct squad count remains unknown. Limits apply when counts or players are added. Lowering a limit warns the organizer without deleting players. Historical entries have no inferred player count. Restore a verified backup for rollback after new pricing data exists because a schema downgrade would lose the added fields.

## Verification

| Check | Result |
| --- | --- |
| .NET and SQLite | 205 passed, 19 provider or benchmark cases skipped in the portable invocation. Security, organization isolation, stale revisions, idempotency, fee manipulation, bulk rollback, waiting lists and schedule conflicts covered. |
| MySQL 8.4.10 | Disposable loopback server. Initial integration run passed 86 of 93. Six imports and one migration-history expectation failed. Corrected Windows table-case handling and the expected migration list. All seven passed on rerun. Focused runs covered the new pricing, migration, staging scope, capacity, roster and shared-pitch scenarios. An explicit-ID fixture needed an insert and passed after correction. |
| Migration and recovery | 14/14 passed, including upgrades from older SQLite backups, immutable-source checks, MySQL dump, independent restore and upgrade. The concurrent login, read and score benchmark completed 80 requests with zero failures. |
| Frontend | 54/54 passed. Angular development and production builds passed. |
| Release | Built and verified the local win-x86 candidate for `b3b912d` with .NET 10.0.16. 15/16 Python tests passed, including simulated file recovery and archive tampering. The Docker-only restore test was skipped because Docker was unavailable. A separate native MySQL dump, restore and canonical redump matched using the release digest function. |

The Edge harness is [review-liga5-r2.py](../../scripts/review-liga5-r2.py). It uses the repository review server with an isolated development API, Playwright and Microsoft Edge. Run with `--owner` for interactive review or `--mixed` for C and D. The default run captures A and B. Use a development build at `artifacts/liga5-r2/web/browser` and set `LIGACUP_REVIEW_API_DLL` to the built API DLL.

## Hosted restrictions and owner decisions

The hosted message came from the closed LIGA5 registration switch. The server omits management commands when that switch is off. The registration calendar affects public submissions only. Authorized sporting management remains independent. A future management-only staging review needs separate owner approval for the protected switch, approved release and synthetic event allowlist. Within that approved scope, `Registration:Public=false` and `Registration:Offers=false` restrict the window to organizer work. Neither flag can open staging or production. Tester access, origin, host, TLS and organization checks remain in force.

**The hosted eight-hour tester expiry remains outstanding.** No hosted access, data restoration, deployment, push, email or payment occurred. Tournament 18, retained data and the production coming-soon site were untouched. Existing staging rehearsal scripts still describe the previously approved LIGA5 migration range. A future hosted change needs its own approved migration rehearsal.

## LIGA6A handoff

No LIGA6A implementation was found or started. Base payment requests on the allocated lines and current quantities at a specific registration revision. Separate free, outstanding and externally reconciled amounts from registration source. Keep idempotent transactions and balances by currency, with explicit allocation to teams. Preserve original receipts and payment records. After collection, quantity increases require a separate charge and decreases require a credit or partial refund. Recheck availability and the quoted revision before collecting. The owner still needs to decide when fees fall due, who can reconcile external payments and how to approve post-payment adjustments.
