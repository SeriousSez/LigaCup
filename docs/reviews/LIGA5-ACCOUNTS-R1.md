# LIGA5-ACCOUNTS-R1 · local owner review

17 December 2026 · `feature/ligacup-2.0` · base `ce6b786` · implementation `73f57ef`

**Ready for owner review.** All three previously skipped candidate checks passed locally. No push, hosted changes, external mail or payment work occurred. The account schema and existing server pricing, receipt snapshots, capacity rules and sporting records are unchanged.

[Edge gallery](LIGA5-ACCOUNTS-R1-screens/index.html) · [Redacted browser results](LIGA5-ACCOUNTS-R1-screens/evidence.json) · [Account design and recovery](../participant-accounts.md) · [Roadmap](../backlog.md)

## Browser evidence

Microsoft Edge 159.0.4402.55 ran headlessly with temporary SQLite data and private local mail capture. The 134 full-page captures cover 30 views in Danish and English. Every view was checked at 1440 and 390 CSS pixels and for overflow at 320. Seven views also include 768-pixel captures, including the [first team](LIGA5-ACCOUNTS-R1-screens/03-create-team-da-768.jpg), [team navigation](LIGA5-ACCOUNTS-R1-screens/08-my-teams-en-768.jpg), [offer](LIGA5-ACCOUNTS-R1-screens/21-offer-da-768.jpg) and [mixed fees](LIGA5-ACCOUNTS-R1-screens/23-mixed-review-en-768.jpg).

| View | Desktop and mobile | What to check |
| --- | --- | --- |
| Signup | [DA 1440](LIGA5-ACCOUNTS-R1-screens/02-create-account-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/02-create-account-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/02-create-account-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/02-create-account-en-390.jpg) | 15–256 character hint and aligned visibility controls |
| First team | [DA 1440](LIGA5-ACCOUNTS-R1-screens/03-create-team-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/03-create-team-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/03-create-team-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/03-create-team-en-390.jpg) | Searchable year and country, optional format, level and squad size |
| Review | [DA 1440](LIGA5-ACCOUNTS-R1-screens/04-review-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/04-review-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/04-review-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/04-review-en-390.jpg) | Step three, separate email and telephone lines |
| Verification | [DA 1440](LIGA5-ACCOUNTS-R1-screens/05-check-email-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/05-check-email-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/05-check-email-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/05-check-email-en-390.jpg) | Step four, resend and sign-in options |
| Additional team | [DA 1440](LIGA5-ACCOUNTS-R1-screens/07-add-optional-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/07-add-optional-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/07-add-optional-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/07-add-optional-en-390.jpg) | Saved with all three optional fields empty |
| Profile edit | [DA 1440](LIGA5-ACCOUNTS-R1-screens/07-edit-team-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/07-edit-team-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/07-edit-team-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/07-edit-team-en-390.jpg) | Same controls and existing values |
| My teams | [DA 1440](LIGA5-ACCOUNTS-R1-screens/08-my-teams-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/08-my-teams-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/08-my-teams-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/08-my-teams-en-390.jpg) | Active and archived teams |
| Inline team | [DA 1440](LIGA5-ACCOUNTS-R1-screens/09-inline-team-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/09-inline-team-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/09-inline-team-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/09-inline-team-en-390.jpg) | First team selection retained |
| Review fees | [DA 1440](LIGA5-ACCOUNTS-R1-screens/11-fees-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/11-fees-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/11-fees-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/11-fees-en-390.jpg) | Two allocated places at DKK 350 each |
| Linked receipt | [DA 1440](LIGA5-ACCOUNTS-R1-screens/12-receipt-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/12-receipt-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/12-receipt-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/12-receipt-en-390.jpg) | Primary account link, copy action and tournament route |
| Overview | [DA 1440](LIGA5-ACCOUNTS-R1-screens/13-overview-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/13-overview-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/13-overview-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/13-overview-en-390.jpg) | Sidebar icons, lime selection and confirmed participation |
| My registrations | [DA 1440](LIGA5-ACCOUNTS-R1-screens/14-registrations-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/14-registrations-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/14-registrations-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/14-registrations-en-390.jpg) | Distinct teams, one confirmed and one pending |
| My tournaments | [DA 1440](LIGA5-ACCOUNTS-R1-screens/15-tournaments-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/15-tournaments-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/15-tournaments-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/15-tournaments-en-390.jpg) | Confirmed team with tournament link |
| Account settings | [DA 1440](LIGA5-ACCOUNTS-R1-screens/16-settings-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/16-settings-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/16-settings-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/16-settings-en-390.jpg) | Profile and password fields |
| Waiting only | [DA 1440](LIGA5-ACCOUNTS-R1-screens/19-waiting-price-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/19-waiting-price-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/19-waiting-price-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/19-waiting-price-en-390.jpg) | Conditional fee and explicit consent |
| Waiting receipt | [DA 1440](LIGA5-ACCOUNTS-R1-screens/19-waiting-receipt-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/19-waiting-receipt-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/19-waiting-receipt-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/19-waiting-receipt-en-390.jpg) | No fee due until acceptance |
| Offer | [DA 1440](LIGA5-ACCOUNTS-R1-screens/21-offer-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/21-offer-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/21-offer-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/21-offer-en-390.jpg) | Action required and localized response deadline |
| Mixed review | [DA 1440](LIGA5-ACCOUNTS-R1-screens/23-mixed-review-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/23-mixed-review-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/23-mixed-review-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/23-mixed-review-en-390.jpg) | DKK 400 allocated plus DKK 800 conditional |
| Mixed receipt | [DA 1440](LIGA5-ACCOUNTS-R1-screens/24-mixed-receipt-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/24-mixed-receipt-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/24-mixed-receipt-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/24-mixed-receipt-en-390.jpg) | Same split after submission |
| Declined | [DA 1440](LIGA5-ACCOUNTS-R1-screens/25-declined-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/25-declined-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/25-declined-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/25-declined-en-390.jpg) | Declined and active offers |
| Guest receipt | [DA 1440](LIGA5-ACCOUNTS-R1-screens/26-guest-free-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/26-guest-free-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/26-guest-free-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/26-guest-free-en-390.jpg) | Zero with currency, reference and copy action |
| Closed entries | [DA 1440](LIGA5-ACCOUNTS-R1-screens/27-expired-da-1440.jpg) · [EN 1440](LIGA5-ACCOUNTS-R1-screens/27-expired-en-1440.jpg) · [DA 390](LIGA5-ACCOUNTS-R1-screens/27-expired-da-390.jpg) · [EN 390](LIGA5-ACCOUNTS-R1-screens/27-expired-en-390.jpg) | Expired, declined and cancelled with historical fee labels |

## Workflow findings

- Signup rejected an empty first team. Back and step navigation retained the draft. The harness searched for 2017, selected it with Enter, dismissed the country picker with Escape and checked focus return. It also checked Tab, password reveal focus, the review heading and the dashboard heading. A screen-reader audit remains open.
- All profile forms use the [shared fields](../../ligacup-web/src/app/pages/account/fields.ts). The organizer defaults and API use [one catalogue](../../ligacup-web/src/app/core/playing-options.json). Existing custom profile values carry a legacy label and can be retained or explicitly replaced. Organizer custom presets remain available. No country-specific phone picker was present in the checkout. The participant and registration forms share international phone validation and use telephone autocomplete.
- The [existing organizer](LIGA5-ACCOUNTS-R1-screens/01-organizer-da-1440.jpg) worked without a personal team. A verified participant later gained an organization role and opened both workspaces in the same session. Team permissions remain independently scoped.
- The inline form rejected a second club. Teams on one registration must still share a club and country. Age remains an organizer and participant decision. The linked receipt opened the two entries directly and the tournament link returned to the relevant event. A fresh guest session received the original reference and copy flow.
- After organizer confirmation and conversion, renaming Fjordby Grøn to Fjordby Lime left the full organizer detail unchanged, including the registered and sporting names, eight players and DKK 350 fee. The participation labels describe allocation only. No payment status was added.
- At capacity two the next team waited. Raising capacity to three made an offer. The participant accepted and then cancelled, returning occupancy to two. At a separate event one place was allocated and two teams waited. After capacity increased, one offer was declined and the other expired after its actual one-minute deadline. Refreshing showed both outcomes without response buttons.

## Credentials and authorization

[Backend tests](../../LigaCup.Domain.Tests/ParticipantTests.cs) · [Frontend tests](../../ligacup-web/tests/participant.test.ts) · [Reset screen](LIGA5-ACCOUNTS-R1-screens/17-reset-en-390.jpg)

FIX1 supersedes the R1 minimum. The [current policy](../participant-accounts.md) counts 12–256 Unicode code points, preserves spaces and imposes no character-class mix. Blank passwords remain invalid. Existing PBKDF2 hashes and the login verifier are unchanged. The results and screenshots below describe the historical R1 build.

- The API rejected 14 and 257 characters at signup, platform provisioning, staff creation and admin reset. Short recovery and authenticated changes failed. A 15-character lowercase reset worked. A 256-code-point change with a supplementary character and trailing space worked, while removing the space failed authentication.
- A seeded 14-character legacy credential logged in and its stored hash stayed identical. Empty-database bootstrap rejected a short password and a subsequent restart preserved the existing account.
- Edge rejected 14 and 257 characters without clipping the input, accepted a 96-character credential and verified that both visibility controls returned focus. Account recovery invalidated the prior session. Authenticated change signed the user out. Email confirmation in English retained the teams and organization.
- Regression tests cover token purpose, expiry, replay and concurrent redemption, generic responses, rate limiting, access and refresh revocation, unauthorized team operations, manager removal, duplicate registrations, guest isolation and historical snapshots.

## Automated results

| Check | Result |
| --- | --- |
| Release solution build | 0 warnings, 0 errors |
| Portable .NET suite | 232 passed, 10 conditional skips covered by the separate provider and benchmark runs |
| MySQL 8.4 integration | 119 passed, 0 skipped |
| MySQL migration and recovery | 5 passed, 0 skipped, including restored R2B history upgraded through ParticipantAccounts |
| Dedicated MySQL concurrency benchmark | 1 passed, 80 requests and 0 failures across scores, reads and sign-ins |
| Python recovery tools | 10 passed, including isolated native restore and canonical re-dump |
| Angular | 63 passed, 0 skipped. Development and production builds passed |
| Edge regressions | Participant journey, R2A A+B, R2A C+D and R2B passed |
| Release protections | 12 passed, 0 skipped, including all three candidate cases |

Counts overlap across database providers. The retired SQLite importer was excluded using the repository CI filter. Existing regression assertions and launch gates remain in place.

## Credential-free release candidate

The [repository bundler](../../scripts/release/bundle.py) built `73f57ef4489f3e5d901d1419ce96f31f06c85f93-1-1` from the implementation commit with the production web build, self-contained win-x86 API and ReleaseDb. Both runtime packs are 10.0.16. The manifest SHA-256 is `5c19cb17cbfb97f49b819498ad80f65ea323d408041508d3a117d2323d7c594a`. Archives remain in the ignored local directory `artifacts/accounts-r1/candidate`.

The [candidate tests](../../scripts/release/test_release.py) use local file targets, simulated HTTP and database operations, synthetic configuration and disposable age keys. All three passed.

1. The candidate matched the reviewed 12-migration MySQL history ending at `20261217010747_ParticipantAccounts`.
2. Altered archive content, a wrong manifest digest, a wrong commit and a downgraded runtime were rejected.
3. Both simulated environments received identical application bytes. The encrypted backup yielded the previous release ID and media. Uploaded media and unmanaged owner files remained intact.

To repeat the browser runs, follow the [local commands](LIGA5-ACCOUNTS.md#reproduction) using the updated [account harness](../../scripts/review-liga5-accounts.py). To repeat the packaged checks from the implementation checkout with a fresh output directory, build the production frontend first and put `age` and `age-keygen` on PATH. The following PowerShell commands only build and test local files.

```powershell
$release = (git rev-parse HEAD) + '-1-2'
python scripts/release/bundle.py artifacts/accounts-r1/recheck $release
$env:TEST_CANDIDATE = (Resolve-Path artifacts/accounts-r1/recheck).Path
python -m unittest discover -s scripts/release -p test_release.py -v
```

## LIGA5-ACCOUNTS-INT

Owner approval is required before pushing because the branch automatically deploys to staging. No local candidate check remains outstanding. The local simulation does not establish hosted readiness.

- Follow the [hosted checklist](../participant-accounts.md#hosted-release-checklist). Confirm exact release, database identity and TLS, migration prefix, native encrypted recovery and media inventory before a controlled upgrade. Verify readiness and rollback. Use new synthetic fixtures and exclude retained tournaments 18, 25 and 26.
- Keep hosted signup, registration and offers closed pending separate release-bound approval. Staging lacks protected email capture. Provide an isolated capture path before hosted verification and recovery. Keep external mail off. Verify tester expiry at eight hours, effective client IP and rate limits, then close and verify the approved window.
- [Open roadmap items](../backlog.md) include SMTP authorization and sender verification, LIGA6C durable delivery and payload protection, manager invitations without personal team creation, accessibility, retention and deletion, abandoned-account and expired-token cleanup, privacy and registration terms, and LIGA5-GUIDES. LIGA6A remains deferred until after integration and separate authorization.
