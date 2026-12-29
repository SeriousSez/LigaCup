# LIGA5-GUIDES-INT | Guide refinements and staging readiness

**Local candidate only · 29 December 2026 · Protected integration pending**

[Catalogue](LIGA5-GUIDES-INT-catalogue.json) · [Practical walkthrough in Danish and English](../staging-participants.md#liga5-guides) · [Maintenance checklist](../interactive-guides.md) · [Previous local review](LIGA5-GUIDES.md)

The application revision is `4faf70ab2457cec0440e62a082161f6c7b6e0f25` on `feature/ligacup-2.0`, following `5ae7644` and `a7b64a0`. The remaining changes are a browser test refinement, documentation and evidence. No push, staging writes or production changes took place.

## What users will see

In Administration open **?** and choose **Kom godt i gang som arrangør** or **Get started as an organizer**. Any available lesson can be opened or repeated. Entering a search returns to the complete authorized catalogue. The optional list reuses the ordinary cards, prerequisite reasons, routes and account-specific progress. A missing event or competition does not cause the guide to select or create one.

| Order | Existing lesson | Danish | English |
| --- | --- | --- | --- |
| 1 | `create` | Opret dit første stævne | Create your first tournament |
| 2 | `fees` | Opret rækker og deltagergebyrer | Set up categories and fees |
| 3 | `venue` | Spillested og baner | Venue and pitches |
| 4 | `confirmation` | Tilmelding og bekræftelse | Registration and confirmation |
| 5 | `registrations` | Administrér holdtilmeldinger | Manage team registrations |
| 6 | `transfer` | Overfør hold til turneringen | Transfer teams to competition |
| 7 | `setup` | Puljer og turneringsformat | Groups and competition format |
| 8 | `schedule` | Generér kampprogram | Generate fixtures |
| 9 | `publication` | Offentliggør dit stævne | Publish your tournament |
| 10 | `qr` | Del og udskriv QR-koder | Share and print QR codes |
| 11 | `helpers` | Invitér dommere og hjælpere | Invite referees and helpers |
| 12 | `live` | Administrér live-resultater | Manage live results |

The owner sees twelve. Managers and organization administrators see eleven because confirmation settings require the owner. Viewers do not get the editing sequence. Progress measures lessons read on this account in this browser, across tournaments. It does not certify that the user performed the operation. Clearing browser data loses that history. Older ambiguous shared history stays untouched.

The existing short modal guides keep the application inert while open. **Luk vejledning og fortsæt / Close guide and continue** dismisses the modal and focuses the highlighted element where possible. It neither activates the element nor records completion. Escape and × return to the launcher. **Done** is the explicit completion action. This gives users a clear way to resume work on the page they were reading about.

The enquiry lesson now says **Administrér henvendelser / Manage enquiries** and covers both clubs and website visitors. The inbox, delivery rules, identifier and revision are unchanged. All 42 guides and 96 ordered steps retain their identifiers and revisions, including the 13 original guides. The split remains 22 organizer, 7 participant and guest, 5 helper and 8 public and spectator guides. The [machine-readable catalogue](LIGA5-GUIDES-INT-catalogue.json) lists access, titles, target IDs, prerequisites, optional steps and the actual local coverage per guide.

## Implementation choices

The optional sequence is limited to administration, where editors can act on its lessons. Its total reflects permission filtering. I kept the existing native modal and added an explicit focus handoff. The short-screen adjustment responds to the reproduced overlap. Existing guide revisions remain valid because neither a new required step nor a change of business behavior was introduced. These are implementation choices pending owner review.

## Local validation

The results below overlap. Edge 159.0.4402.78 used isolated browser contexts, fictional records, a loopback API and disposable SQLite fixtures. Existing browser checks shared the candidate development build. Test mail stayed local and external payments were simulated.

| Check | Result and scope |
| --- | --- |
| Angular | 121 passed, 0 skipped. The new checks pin every accepted ID, revision and ordered step, localized enquiry wording, learning order and permissions. Development and production builds passed. |
| Catalogue | 84 of 84 runs, each guide once per language and once per size at 1366 × 768 and 320 × 568. All 192 ordered target observations matched, including optional targets present in the fixture. The test checks visibility, ancestor clipping and exposed area inside the spotlight outside the dialog. Completion, restart, Escape and focus return were exercised for each run. |
| Additional guide checks | Separate sequence and populated waiting-list runs passed in both languages. These are excluded from the 84. The sequence opens before choosing a tournament. Completing creation advances progress. Restarting or closing cannot add another credit. Opening format out of order after switching between two competitions preserves the selected slug. |
| Responsive checks | Representative account, registration management, duties, spectator, checkout and scoring screens were resized through 320 × 568, 360 × 640, 375 × 667, 390 × 844, 768 × 1024, 1366 × 768 and 1920 × 1080. The scoring dialog also ran at 844 × 390. Browser checks include reduced motion, dialog bounds, keyboard access, focus, named buttons and horizontal overflow. |
| Existing browser regressions | 16 passed, 0 skipped. LIGA5 discovery, R2B, A, B, C, C-R1, accounts and verification, LIGA6A, B1, B2, B3, C and E, LIGA8 spectator and LIGA9 helper. Coverage includes tournament setup, participant registration, waiting lists, simulated checkout, organizer administration and public withdrawal. |
| Portable backend | 342 passed, 11 skipped. The skips cover MySQL-specific migration, contention, load, isolation and visibility cases and the external Stripe sandbox. |
| MySQL and EF | 5 migration tests passed separately on the existing isolated service. Both LigaCupContext and MySqlLigaCupContext reported no pending model changes. All 18 migration IDs matched the accepted history. No new migration. |
| Release and recovery | 51 passed, 0 skipped against the temporary coordinated candidate, including disposable recovery and native dump and restore checks. No hosted database was used. |

The browser check caught a mobile team-selection label hidden behind the dialog. Short screens now scroll the target into available space and limit the panel height when necessary. The final run passed with that check enabled. Local walkthroughs covered creation, fees, fixture generation, publication, helper management, scoring and team registration. No assertion was removed. During concurrent runs, LIGA5-R2B, 5B, 5C-R1, accounts and 6B3 initially timed out on page or form controls. Reruns used separate fixtures, allowed startup to settle or ran in isolation. Two further attempts lost their browser while collecting the failure screenshot. The driver was stopped after checking it had no browser child. A later Edge run timed out on a login click and an additional network-idle wait in the retry harness conflicted with a request the test deliberately holds open. Removing that extra wait allowed the loading-state assertion to run. For the completed account suite the harness used headless Chrome 159.0.8154.113, waited for Angular bootstrap and logged exceptions directly. The original browser script could target the previous last row before Angular rendered an added team. The observed failure showed three player counts of eight and an unselected third category. Registration correctly rejected the incomplete entry. The [account regression](../../scripts/review-liga5-accounts.py) now waits for each indexed row and both selectors. It asserts the U9 selection before and after choosing each team and checks its name. No application behavior changed. The original assertions remained unchanged, including the 400 kr allocated fee and conditional 800 kr for the two waiting teams. Keep these timing failures for diagnosis.

The guide rehearsal watches requests during instruction. Normal reads, searches, capacity and payment status lookups, connection negotiation and session refresh are allowed. No unexpected write was observed in the monitored intervals. Fixture setup, registration, publication, role changes, assignment revocation and match commands were separate test actions. No real email, external payment or owner-created tournament was involved.

Tests also cover a missing optional step, a missing required action blocking completion, delayed appearance, browser Back, canceling navigation while keeping a draft, a shared profile switching accounts, loss of edit rights and helper revocation. These checks complement the role matrix and storage tests. They do not establish hosted role or session behavior. Browser geometry and focus checks provide no spoken screen-reader, physical phone or formal accessibility qualification.

## Dependency and compatibility evidence

From `049b8b9313624b1259a3a164af7f89c25f9962df` there are no C# code, migration, project, dependency manifest or lockfile changes. The guide work adds frontend presentation, context and browser-local state only. The API request contracts, authorization, sporting commands, financial behavior and notifications are unchanged. The entire 218-test MySQL application suite was therefore not repeated.

The offline npm tree passed. All 457 installed lockfile entries matched their versions and the 105 absent entries were optional. All 11 paths from the prior advisory list still resolve to their locked development versions. The seven .NET project asset files matched cached NuGet metadata for 107 distinct package versions and the local archives matched their recorded SHA-512 digests. These are consistency checks only. The [previous review](LIGA9-INT.md) reported zero npm production findings, ten moderate and one high development findings and zero direct or transitive NuGet findings. **No fresh online vulnerability audit ran.** No dependency metadata was sent to an alternative service. Use authorized GitHub CI for fresh findings.
## Release decision and remaining gates

The previous [GitHub staging run](https://github.com/SeriousSez/LigaCup/actions/runs/52536493786) succeeded and skipped production. Its signed deployment evidence identifies **both** the web and API releases as `049b8b9313624b1259a3a164af7f89c25f9962df-52536493786-1` with 18 applied migrations and zero pending. This is historical evidence only. No current installed identity, access gate or data state was inferred from it.

The repository planner selected **coordinated** locally against those two recorded identities, with an empty pending migration list. Eleven changed frontend files are included in the planner's shared contract input set. They are `app.ts`, `core/auth.service.ts`, `pages/account/{access.html,dashboard.html,dashboard.ts}`, `pages/admin/{notification-settings.ts,schedule-page.ts}`, `pages/day/{day.ts,invitation.ts}` and `pages/tournament/{listing-detail.ts,registration.html}` under `ligacup-web/src/app`. The classifier therefore requires a compatible replacement pair despite the unchanged backend. No planner rule was overridden.

The application package covered all 35 changed frontend source files and used the local-only suffix `-9006-1`. Its web, API and database tool archives verified against the manifest. The embedded identity, 112 non-index asset hashes, .NET and ASP.NET Core 10.0.16 runtimes, 18 migrations and contract fingerprint matched. The publish used an isolated output directory and the local package cache so existing build targets could be reused safely. No installable duplicate was retained.

- Local manifest SHA-256 `50abb54ab436e5d05aa279f3d2f213a349feb35ff5b54068bc05490daed62cb3`
- Contract SHA-256 `41a9a8dc18520e37daeb41750a0906703664fcfc10b9c8b2124023c4fad15c6d`
- The [migration history](../../scripts/release/registration_rehearsal.py) matches the previous receipt in order, from `20261211222458_InitialMySql` through `20261229093616_MatchDuties`.

**Release blocker.** Automatic approval review rejected the protected GitHub audit because dispatching the workflows and retrieving staging file, publication and business inventories could expose sensitive data. It requires explicit scope authorization. The inventory-only push also initiates protected work, so the branch remains local. The owner and brother must coordinate a quiet window before any API interruption or write freeze. Inspect live tournament activity again in the approved window. No interruption, maintenance duration, session continuity or subscription continuity has been measured for this candidate.

| Pending gate | Required evidence before acceptance |
| --- | --- |
| Authorized preflight | Follow the [protected process](../deployment.md). Read current installed manifests, running identities and migration history. Run CI and replan for the exact candidate. Check activity, protection, access, recovery readiness and smoke response contracts. Stop for unexpected drift, live play, a lock or an unexplained maintenance marker. |
| Preservation | Take the authoritative current inventory immediately before release. Include accounts, credentials, memberships, events, publication, allocations, registrations, sporting state and history, invitations, assignments, payments, refunds, notification history, enquiries, configuration and media. Preserve the installed pair. Verify encrypted native backup and independent restore where required. Keep all evidence private. |
| Deployment | Bind protected deployment to the reviewed SHA and plan. Measure frontend and API availability, warnings, write pause, sessions and subscriptions. Verify installed hashes and identities, shared contract, 18 applied and zero pending, gate, accounts, simulated checkout and isolation. Compare preserved data **before** creating any test records. |
| Hosted sessions | Use separate fictional and combined roles behind the existing site password. Check organizers, managers, viewers, administrators, platform administration, participants, guests, helpers and anonymous spectators. Exercise the sequence from an empty account, deliberate normal creation, switching events and organizations, private progress, search, prerequisites, guard cancellation, helper revocation, read-only completion, publication and withdrawal. Use the private synthetic invitation mechanism. |
| Hosted safety and visuals | Check actual highlights, scoring and checkout controls, request effects, keyboard, reduced motion, both languages, all seven sizes and landscape. Capture only the requested representative hosted views, sanitized and together in one gallery. Withdraw the new fictional tournaments, revoke synthetic assignments and compare prior publication states. |
| Human decision | Hand the [15-step walkthrough](../staging-participants.md#liga5-guides) to the owner and brother only after confirmed installation. Reserve printed QR, actual phones, outdoor readability, network and lock recovery and a full day rehearsal for them. Record their decision separately. Resume [production qualification](../backlog.md) after acceptance. |

No new hosted run, screenshots, preservation comparison or account and provider observations exist. Three small local preview images remain held separately from the [prior local gallery](LIGA5-GUIDES-gallery/index.html). The intended staging configuration remains simulator-only, with business SMTP, real helper invitations, visitor acknowledgement, hosted guest recovery, Stripe and Vipps MobilePay disabled. No changes were made to production, DNS, IIS, mail, payment providers or infrastructure.

## Storage and acceptance

The owner's brief accepted `5ae7644` and `a7b64a0` as the **prior local baseline** on 29 December 2026. The [prior record](../storage/records/LIGA5-GUIDES.json) starts its seven-day build review window on that date and identifies seven superseded interim logs, all held. The original gallery and historical closeout remain intact. This decision covers neither the current milestone nor practical acceptance.

The [retention record](../storage/records/LIGA5-GUIDES-INT.json) covers 62 held entries. The [file inventory](../storage/records/LIGA5-GUIDES-INT.inventory.jsonl) covers all 294 files in this milestone. All paths remain on hold. **Zero bytes** qualify for owner review.

| STORAGE-R1 measurement | Logical bytes |
| --- | ---: |
| Initial repository artifacts | 18,006,291,677 |
| Final repository artifacts | 18,014,876,364 |
| Net growth | 8,584,687 |
| This milestone | 8,584,687 |
| Legacy | 14,360,189,910 |
| Transient | 3,654,686,454 |
| Over the 8,000,000,000-byte budget | 10,014,876,364 |
| Free disk space at closeout | 96,264,925,184 |

The repository already exceeded its budget at the start. Keep one canonical gallery and reuse the installed browser, caches and test services. Completed traces and validated harnesses reach review on 5 January 2027. The corrected mobile visibility traces reach review on 28 January 2027. Hold unresolved timing diagnostics through investigation and for at least 30 days after resolution. Builds and local preview screens have no acceptance date yet. After owner acceptance their minimum review windows are seven and fourteen days respectively. Keep the interrupted MySQL fixture, recovery materials, unrelated changes and active environments on hold. No deletion or transfer is scheduled. Revalidate exact paths and obtain explicit owner approval before any cleanup.
