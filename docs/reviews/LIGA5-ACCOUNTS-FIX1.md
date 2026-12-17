# FIX1 participant authentication and registration

## Reproduction on protected staging

On 17 December 2026 Edge 159.0.4402.55 confirmed that web configuration, web release ID and API readiness all identified `050d5b96acfcc946243caff5c315fd39f9ac1a52-49988991686-1`. The API reported `20261217052333_TeamDiscovery`. A new synthetic participant had one team and no organization. The browser blocked tournament writes on the retained [category 63 registration page](https://staging.ligacupfodbold.dk/liga-cup/registration?category=63).

| Before FIX1 | Observed behavior and cause |
|---|---|
| Healthy login | The verified participant reached `/account`. Active teams and the category selector both loaded. The retained tournament supported team selection. |
| Direct `/admin` | The guard loaded memberships but always returned true after finding a stored identity. The empty overview accurately reported that this participant had no active memberships. An explicit admin return URL could also lead here. |
| Account dropdown | With availability working, the dropdown contained My account. Both the trigger and dropdown displayed the generated username because their templates bound directly to it. |
| Availability request blocked in Edge | The single startup request swallowed its error and left accounts disabled. Login used that flag to choose administration. Both menus hid My account. Registration skipped the profile and displayed the guest input. This reproduced all five symptoms. |
| Unverified participant or blocked team request | Both independently exposed the manual field. The form treated every result other than a successfully loaded, nonempty active team list as a guest. An empty or archived-only list followed the same branch. |

These are reproducible application paths. The original browser response and the owner's verification state are unknown. No owner credentials or changes were needed.

## Behavior after FIX1

See [identity, credential and routing rules](../participant-accounts.md). A successful organization context request governs administration access. The existing per-route permissions and API authorization still apply. The authenticated public header also serves as the participant workspace header, with the same actions on mobile. Sign-in from registration carries the original tournament and category. The staging verification proof stays in transient navigation information.

The registration wizard distinguishes initialization, verification, managed teams, an empty active list, guest, manual administration, expiry and recoverable failures. A new team started from an occupied row receives its own draft row. Contact overrides and existing categories survive creation. No changes were made to pricing, allocation, snapshots, registration keys, membership authority or schema.

## Regression coverage

The [frontend tests](../../ligacup-web/tests/account-routing.test.ts) exercise delayed permissions, role defaults, unsafe return URLs, availability recovery, refresh rotation, identity changes and name fallbacks. [Backend credential tests](../../LigaCup.Domain.Tests/ParticipantTests.cs) exercise provisioning, signup, reset, change, existing hashes and session invalidation. The [Edge journey](../../scripts/review-liga5-accounts.py) uses a disposable loopback database and synthetic accounts. It covers both languages, narrow screens, keyboard focus, failure and retry, hard refresh, an expired session, registration and archived teams. The [R2B check](../../scripts/review-liga5-r2b.py) finds the playing environment by name and waits for the expected event when consecutive filters have equal result counts.
