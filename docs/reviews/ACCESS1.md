# ACCESS1 · Restricted administration and website users

**Local candidate for owner review** · Implementation `01d3c64` on feature/ligacup-2.0. No update to staging or production.

[14 application screenshots](ACCESS1-gallery/index.html) · [Danish and English walkthrough](../staging-participants.md#access1) · [Guide maintenance](../interactive-guides.md) · [Roadmap](../backlog.md)

The owner can look up public signups before their first tournament. Tournament creation is limited to owners and administrators in the active LIGA CUP organization. Only its owners get the full participation view. Every active owner in that organization has the same permission, including an old test owner if one is still active. **Verify the owner and operator roster before using real participant data.** See the [synthetic account review](#synthetic-account-review).

## Pre-change audit at 8eabffa

Recorded before implementation. The local branch contains a745b9d and 8eabffa on top of 1dddbca. The last installation in the local LIGA5-GUIDES-INT and POLISH1 records is `1dddbcabf0b7136d86413d4dd09520907a611d81-52605506435-1` for both components. No new hosted inspection. The storage baseline was 18,100,877,269 bytes. Preserve unrelated working changes and prior evidence.

| Entry | Existing behavior and exposure |
| --- | --- |
| Signup, verification, profile, recovery | AccountEndpoints creates an opaque lc- identity with global Viewer, a first managed team and a version-one profile revision. Verification and team ownership confer no organization role. Mine stævner reads participation entries. Team manager removal affects only team rights. |
| Staging | AccountLaunch restricts staging to the protected release, gate and origin. Once verified, a tester without editing membership can POST /api/account/staging-organization directly. This provisions an isolated organization and Owner. Dashboard panels 0 and 3 call it or select an existing editing membership and open /admin/org/create. Local and production lack this route. This is a genuine path to self-service administration. |
| Creation | The Angular guard, home, tournament list and creation guide use edit rights. Both POST /api/admin/tournaments and POST /api/admin/organizer/events/0 inherit Edit, including tournament managers and owners of test organizations. A nonzero event or tournament update requires an existing scoped row. Category preparation and registration conversion also call EnsureCompetition to insert a linked tournament when missing. Check these side effects too. |
| Operations | Editing, publication, venues and matches use current scoped authorization. Financial settings use owner authorization. The account menu already checks organization context or platform role and the separate match-day choices. Direct routes reload context. The guide catalogue separately filters recommendations and lessons. The public directory, about and enquiry pages offer discovery and staff-assisted planning. No subscription or external hosting signup found. |
| Delegation | There is no open organization invitation acceptance endpoint. PUT members requires a current active account and organization. Owners can grant all organization roles. Administrators may manage only viewers and managers. New staff get global Viewer. Membership revisions, the serialized writer and final-owner safeguards cover changes. An accepted MatchDuty binds the verified account and assigned scope, never membership. |
| Platform and bootstrap | Platform account mutations, platform organization creation with an active designated owner and activation are independently privileged. Organization roles cannot confer platform authority. Bootstrap uses explicit IDs and the stable ligacup-fodbold slug. The website already selects its organization via Website:OrganizationId. JWT validation checks the current session, editing rechecks under the writer lock and resolves live membership before command replay. |
| Directory boundary | Platform UserService.GetAllAsync materializes the complete directory. It cannot serve the owner. Public account signup is the service population per owner clarification. A separate bounded projection can use persisted signup evidence, without adding a tenant model or deriving affiliation from email. |

## Restricted operating mode

[Program](../../LigaCup.API/Program.cs) registers a single [OrganizerPolicy](../../LigaCup.API/AuthorizationPolicies.cs). Its release default is `External = false` on local, staging and production builds. Site identity requires the configured `Website:OrganizationId` (existing default 1), the stable slug `ligacup-fodbold` and an active organization. No user identity is embedded in the policy. There is no client switch, public activation API, new database flag or personal entitlement.

* The account API maps the former staging operation only for a staging launch **and** explicit external mode. A verified account on the restricted staging fixture receives 404. No organization or membership is created. The preserved option has a separate positive isolation test. The dashboard no longer includes the promotion, its action or navigation for any role.
* The write path checks the live account/session and organization membership, validates the requested organization, enters the existing serialized editing path and enforces current authority before returning a stored command response. `CreateTournament` protects tournament POST. `SaveEvent` distinguishes numeric zero (including 00) from edits to an existing scoped event. Preparing a missing category competition or converting registrations into a new one also requires creation permission. Managers can still transfer to a competition already prepared by an authorized creator. Existing draft editing, authorized publication, scoring and commercial policies remain in force.
* Organization context supplies `canCreateTournament`, `canViewWebsiteUsers` and `isWebsite`. Navigation, route guards, planning actions and guide eligibility consume the context. The shared POLISH1 account menu continues to use actual administration context and separate match-day choices. Team membership alone grants neither destination. Combined roles can show both. Server decisions apply to direct HTTP requests even when an old tab still shows a control. An already displayed response cannot be recalled remotely.
* The revised site offers discovery, participation and staff-assisted club enquiries. The audit found no other public invitation to subscribe, create a branded site or self-provision an organizer. Contact topics, inbox and spectator access remain available.
* A future owner-authorized release can explicitly configure the policy in the server composition root. The test opt-in restores the prior editor rule and the gated staging provisioning experiment. It does **not** implement production onboarding or restore a participant promotion. Review external account partitioning, financial authority and role semantics before that decision. Requalify both modes, including isolation, direct calls, guides and release checks. Keep the directory tied to LIGA CUP.

### Authority after ACCESS1

Each row describes only the stated grant. Team work and registration require their own account, team and event eligibility. A helper invitation grants no team or staff role. Anonymous visitors retain public discovery, spectator access and existing eligible guest flows. No row permits self-service organization creation.

| Acting grant | Create tournament | Match operations | Website users | Staff and access | Platform accounts and organizations |
| --- | --- | --- | --- | --- | --- |
| Anonymous or participant | No | No | No | No | No |
| Assigned helper | No | Assigned duties only | No | No | No |
| Viewer | No | Read only | No | No | No |
| Tournament manager | No | Existing editing scope | No | No | No |
| LIGA CUP administrator | Yes | Existing editing scope | No | Viewer and manager only | No |
| LIGA CUP owner | Yes | Existing editing scope | Full site view | All organization roles | No |
| Another organization's owner or administrator | No | Own organization only | No | Existing scoped authority | No |
| Platform administrator alone | No | No implicit sporting rights | Directory and team profiles | Requires membership | Yes |

Platform staff can create organizations using the existing protected operation with an active designated owner. Platform role plus site membership combines independently granted rights. A platform administrator acting in the context of a different organization must leave that context to query the site directory.

[Medarbejdere og adgang / Staff and access](../../ligacup-web/src/app/pages/admin/organization-panel.ts) retains `/admin/org/members`. Name and email come from stored LIGA CUP member profiles. A username provides identity when a name is missing. Other organizations receive the previous username identity without the new profile fields. This prevents a test owner adding a known username to discover private names and addresses. The view separates account status from membership status. Existing-account grants and employee creation retain scoped revisions, active-account checks, current and proposed role checks, and last-active-owner protection. New staff have global Viewer. Membership editing submits only the intended access fields. Deactivating a membership preserves the account and historical attribution. A new site owner gains directory access, so grant that role deliberately.

## Website population and privacy

[Brugere / Users](../../ligacup-web/src/app/pages/admin/website-users.html) at `/admin/org/users` uses the existing account models. [Server queries](../../LigaCup.API/Endpoints/WebsiteUsers.cs) are distinct from the unrestricted platform account query. No migration, ownership table, backfill, account transfer or data removal was needed.

1. The pre-launch business rule treats ordinary public account signups as service users. Today's signup creates an opaque 35-character lc- identity and a first team with a random 32-character creation key and version-one profile revision attributed to the signup account. Both signals are required. Later team commands use 64-character operation digests. The directory includes unverified and deactivated signups, accounts with no tournament entries and signups that also receive staff or match duties. The signup evidence survives archiving the first team.
2. Global administrators, internal employees, bootstrap accounts, helper-only identities and test organizations do not enter by role, username prefix, invitation or membership. A fictional registration made through the real public flow is indistinguishable from an ordinary signup and remains visible. Incomplete historical evidence is omitted. Revisit this rule before a teamless public signup, identity format change, historical import, deletion of profile revisions or external customer onboarding.
3. The `WebsiteUsers` read policy requires the active site and a current owner or platform administrator. A foreign organization header fails closed. List and detail apply the same population predicate. Arbitrary IDs outside it return 404 after authorization. Searches use a no-store POST body to keep names and email addresses out of query strings. The detail read also uses no-store. There is no bulk export or browser-side download of the account table.
4. Both audiences see account name, email, creation date, verification and active state, plus current unarchived managed teams. These are service-level participant profiles. Team membership and tournament participation are different relationships. The owner sees entries personally submitted by the account, even when several team entries share an order. No inference from a contact address or another manager's activity. Counts refer to individual team entries. Team names, age groups, format and club are sufficient without player records.
5. The site owner sees tournament/date, registration and allocation states, relevant payment, refund and receipt references and accepted, unrevoked duty summaries. Both registration and tournament must belong to the site. Duties check the tournament organization. The payment read reuses the existing batched entry projection for those scoped IDs. Platform-only sessions receive no registration counts, payment or duty payload. The tournament link opens existing authorized registration management.
6. No passwords, hashes, tokens, proofs, session data, card data, provider secrets, unrelated organization records, phone, invented last-login data or new activity tracking. No personal fields were added to public DTOs or SignalR. Existing platform-only **Brugerkonti / Accounts**, participant verification and recovery remain separate. The new view has no reset, resend, impersonation, activation, deactivation or write controls. Delegating them would need distinct permission, privileged-account protection, audit, confirmation and mail-delivery decisions.

### Production questions for the owner

Approve who may hold the LIGA CUP Owner role, review the synthetic accounts below and decide whether anyone else needs a narrower support permission. Before real users, confirm the purpose and lawful basis of support lookups, privacy notice and contact process, retention of unverified and closed accounts, children’s data minimization, access reviews, rights requests, and whether a restricted audit of directory reads is required. Align erasure requests with attribution, payment and receipt retention. Keep private request-body logging disabled. The release preserves existing audit and retention behavior. This work does not certify GDPR compliance.

## Synthetic account review

**No hosted change proposed for immediate execution.** The reported identity `staging-c08134410d8d` was observed as an active Owner by the owner. A literal search of available project history, application and rehearsal source, review notes and local plaintext evidence found no corroborating username-to-ID mapping. No credential material or encrypted recovery contents were opened for this investigation. The prefix does not establish identity, age or disposability.

| Candidate and evidence | Dependencies and proposed disposition |
| --- | --- |
| Reported staging Owner | Hold. Creation timestamp, actual user ID, full memberships, platform role, source milestone, authorship of tournament and scoring records, payment, notification and current qualification dependencies remain unverified. If it is a site owner, it will have directory access. Do not equate this name with ID 1. |
| Original staging operator | [LIGA3C](LIGA3C-hosted-staging.md) documents staging operations on 12 December 2026 including a fixture, score and media. [LIGA3D](LIGA3D-hosted-staging.md) confirms a pre-existing active synthetic Admin, ID 1, on release 48915107220. Release 48925356439 explicitly assigned it both bootstrap roles in the organization foundation transition. Removing bootstrap configuration did not revoke either role. Historical tournaments, scoring and command receipts survive. This is a plausible explanation for an additional owner, without a verified name match. Retain the operator and test continuity before considering any reduction of site access. |
| Permanent owner | [LIGA2](LIGA2-hosted-staging.md) records separate global Viewer and active site Owner privileges, both platform directories forbidden and the earlier administrator retained. Protect both distinct roles under the [owner procedure](owner-provisioning.md). |
| LIGA3D temporary organization and test staff | The named `synthetic-liga3d-2433086100` organization was deactivated and the viewer promoted to manager had its membership revoked. A tournament and retry history remained. Leave inactive records intact. No additional removal suggested. |
| Other isolated owners, staff and helpers | Local LIGA2B hosted notes record a different synthetic Viewer/Owner exercising settings in an isolated organization. LIGA9-INT records five users and one inactive membership, no new owner or organization. Review only verified residual active test grants for future membership deactivation after confirming dependencies. Preserve inactive grants, fixture identities and result history. Ordinary signups retain any independently assigned participant and duty rights. |

For a future explicitly approved staging review, reconcile the exact account ID, creation time if available, current and inactive memberships, final-owner status, independent platform access, sign-in and qualification dependencies. Check administrative and sporting attribution, command receipts, managed teams, duties, registrations, payment and refund history, notification attribution and pending work. Confirm the continuing operator and permanent owner can sign in independently. Present a per-ID proposal to the owner before changing any access. Prefer revoking only a confirmed obsolete membership. No account deletion, audit rewriting or scheduled cleanup.

## Local journeys and usability

The [ACCESS1 rehearsal](../../scripts/review-access1.py) combines real localhost HTTP requests with rendered Edge screens. It creates temporary identities and captures test mail locally. It uses API setup and sign-in, then seeds browser auth from the login response. The separate account and verification suites also exercise the browser forms. All names, fees and references in the gallery are fictional.

| Journey | Observed outcome |
| --- | --- |
| Participant | Signed up with a team and unsolicited role and organization fields, verified and signed in with no organization. Created a second managed team, entered Fjordlys Cup and completed a simulated 350 DKK payment. The account showed team and participation information, no promotion, Administration or My matches. Creation, staff, platform and directory requests were denied. Direct routes returned to the account. |
| Owner | A site owner with no platform rights created a fictional draft, reviewed staff and opened the editor, searched for the participant and inspected both teams, entry, payment and receipt. Fee capture and participation confirmation remained separate. Platform account access returned 403. Owner assigned tournament duties. Isolated API tests verified exclusion of a foreign event, payment and accepted duty for the same participant. |
| Helper | Rejected acceptance by the wrong account and reuse of the proof. A helper-only account accepted without a team, saw My matches and no administration. Direct user and creation reads or writes were denied. The LIGA9 rehearsal covered assigned scope, clock, goal, finish, reconnect, retries, revocation, spectator frames, knockouts and sporting audit. A verified participant independently accepted a duty and retained team access without administration. The owner could read that duty. |
| Platform | The privileged account opened platform accounts and organizations. The combined owner/operator also published the rehearsal event. With membership revoked, the platform account retained platform operations and only the limited website projection. Selecting another organization did not expose LIGA CUP data. |
| Authorization tests | [AccessTests](../../LigaCup.Domain.Tests/AccessTests.cs), participant, membership and match-day tests cover anonymous and forged requests, current role checks, both creation APIs, conditional competition creation, foreign headers and IDs, revocation while signed in, unauthorized role or account state changes, last-owner safeguards, invitation misuse and command retries. Restricted and explicitly enabled staging fixtures are separate. |

The catalogue has **43 guides and 98 bilingual steps**. Existing progress identifiers remain intact. Reviewed `workspace`, `create`, `users`, `signup`, `account` and `my-entries`. Added the two-step read-only `website-users` guide. The recommended organizer sequence contains 12 lessons for owners, 11 for administrators and 10 for managers in LIGA CUP. Creation and directory guidance follow actual grants. Tours do not execute actions.

Local Edge 159.0.4402.78 checks covered **320 × 568, 360 × 640, 390 × 844, 768 × 1024, 1366 × 768 and 1920 × 1080**. Both languages passed on staff listing and editing, directory, long-name search and detail. Checks included document width, action names, wrapping, keyboard focus on the filter and return to the selected user, status text, next/previous at 320 px and minimum 24 px control dimensions. The membership checkbox has a larger label target. Menu checks covered navigation, identity fallbacks, long names, focus, guide entry, combined roles and logout. All 14 gallery targets resolved and decoded, and both gallery languages fit all six widths. Device emulation and these checks do not certify accessibility. Retain physical phone, assistive technology and outdoor match-day review.

## Local query observations

The final disposable SQLite rehearsal used one actual public signup and 120 additional fictional signup-shaped records, plus unrelated staff and helper fixtures. Dashboard totals were 121 signups, 91 verified, 30 unverified, 107 active and 14 inactive. Each row below uses 10 timed calls after one warm-up, including the loopback browser request and JSON parsing. Bytes are compact UTF-8 JSON, excluding headers.

| Operation | Median ms | Maximum ms | Bytes |
| --- | ---: | ---: | ---: |
| Page 3 with team and entry counts | 14.56 | 17.32 | 3,609 |
| Full name | 9.63 | 11.61 | 283 |
| Email | 10.97 | 15.59 | 283 |
| Verified accounts | 17.24 | 18.52 | 3,620 |
| Detail with two teams, an entry, simulated payment, receipt and duty | 13.83 | 18.06 | 826 |

Code inspection shows three list operations after authorization, covering summary, filtered count and ordered projection with database-side counts. Pages hold 20 rows ordered by creation time and ID. Search permits up to 200 characters and five validated account filters. The detail uses one shared page number for independently ordered collections, reads at most 21 rows per collection to detect a next page and batches payment calculations for up to 20 entry IDs. No per-person service calls. No complete account entity or team history snapshot goes into the response. Substring matching and aggregate counts can scan more rows as the service grows. Case matching depends on the database provider. Existing indexes and all 18 accepted MySQL migrations remain unchanged. Review actual query plans if demand warrants it. Local timings give no hosted capacity estimate.

## Validation record

All runs are local. Results overlap and should be read separately. No dependency, schema, package source, public contract or hosted configuration change.

| Check | Result and scope |
| --- | --- |
| Full portable Release | 346 passed, 0 failed, 23 conditional skips out of 369. Includes the final permission, profile and conversion changes. Skips comprised 10 migration tests, 7 organization migration tests, 1 contact migration, 2 MySQL transactions, 1 database readiness, 1 migration load and 1 live Stripe sandbox test. Provider and migration runs below exercise current applicable cases separately. No retired import, load or live Stripe qualification. |
| MySQL 8.4.13 application | 221 passed, 0 failed or skipped. Fresh CI application filter with serialized collections and isolated databases on loopback. Covers authorization, participant and helper flows, sporting commands, registrations, waiting lists, payment simulation, notifications, enquiries and readiness. |
| MySQL migration | 5 passed, 0 failed or skipped under the current CI migration filter. Existing upgrade and preservation checks ran separately from the application suite. |
| Final MySQL access checks | 8 passed, 0 failed or skipped on the final assembly. Includes the new conditional category creation and conversion test, site-only staff profile projection, website entry/payment isolation, organization tests and staging in both policy modes. The full database run started before the narrower foreign profile projection and the additional conversion test. All changed successful staff reads were exercised again. |
| Angular | 126 passed, 0 failed or skipped, including guide integrity and role combinations. Development and optimized production builds passed. Release backend build had no warnings or errors. |
| Guide browser runs | 86 tour journeys at desktop and mobile, 126 entry point checks, the populated waiting list and recommended sequence passed. Tested access loss, personal progress isolation, delayed and missing markers, history, incomplete drafts and resizing. |
| Previous browser regression set | All 16 passed on final attempts. LIGA5 discovery, R2B, A, B, C, C-R1, accounts, verification. LIGA6 A, B1, B2, B3, C and E covered simulated checkout, HTTP provider fixtures, partial payments/refunds, captured notifications and contact enquiries. LIGA8 covered spectator updates, reconnect, groups, brackets, renamed slugs and withdrawal. LIGA9 covered helper assignment, scoring, revocation and audit. No live providers or delivery. Earlier suites reused the initial ACCESS1 browser build. Final affected surfaces also ran against the corrected candidate. |
| POLISH1 and ACCESS1 | Account menu, standalone maintenance and recovery, and ACCESS1 passed on final runs. Repeated recovery using the optimized browser build. Tested missing bundles, unavailable and incompatible API, invalid success response, offline and hidden tabs, backoff, language, keyboard, simulated gates, QR return and proof privacy. No new hosted acceptance. |
| Release and recovery | 57 passed with no skips including native MySQL dump, restore and canonical re-dump on an isolated network-disabled fixture. Local promotion and transport simulations only. |

### Failures and corrections

* An initial focused run failed two staging cases when the sandbox denied Data Protection access. The permitted local rerun passed. The first legacy browser launch lacked the existing Playwright path. Reusing the installed environment resolved it.
* The first 320 px pass caught a 21 px checkbox. The membership target was enlarged and rechecked. Two full tour attempts exposed a target dialog extending below 375 × 667 after resize. Bottom positioning now uses the current layout. All tours passed after the change.
* The first R2B browser journey stopped on a startup recovery page. It passed on rerun. B3 and E needed the same local waits for mounted controls as POLISH1. An added denial test in the LIGA9 harness reused the match URL variable, leading to an invalid test URL. Separate variables restored the full journey. The combined-role browser run submitted a search during a pending page change. Waiting for the enabled control and checking the submitted term fixed the test. Business assertions remain in place.
* No fresh online advisory result. Existing approval boundaries prohibit sending private dependency metadata without permission. The offline npm tree resolved cleanly, with 457 installed versions matching the lock, 105 absent optional entries and 15 reviewed development names checked. The initial local NuGet check compared two different hash fields. Comparing archives against their .nupkg.sha512 sidecars and restore hashes against package metadata verified 107 distinct cached packages across seven projects. This checks local consistency only. The previous LIGA9-INT review reported zero npm production and zero NuGet findings, with 10 moderate and one high npm development advisories. Keep a fresh authorized advisory check in protected qualification.

### Local release evidence and reproduction

The real planner compared `01d3c64929149243aaa7ef02898a8b31a6f9f814` with the locally retained prior component receipt. Result **full**, no pending migrations. The local package verified web, API and database archives, 115 browser assets, the unchanged ordered 18-migration history and .NET 10.0.16 runtime requirements. Manifest SHA-256 `9c34b765aa331930711c8511ed0d899a8a7198056a10eb671f75bcf48838fc56`. The transient archive was built and verified inside a temporary directory. Retained plan, manifest and logs are local reference evidence only. Subsequent changes were confined to rehearsal scripts and documentation. No release was pushed, installed, promoted or scheduled.

Use the current Release API and the installed Angular dependencies. Build development and production from `ligacup-web` into `../artifacts/transient/ACCESS1/candidate` and `../artifacts/transient/ACCESS1/optimized` respectively with source maps off. Set `LIGACUP_REVIEW_API_DLL` to the Release API DLL, `LIGACUP_REVIEW_OUTPUT` to the ACCESS1 transient root and `LIGACUP_REVIEW_WEB_DIST` to its candidate/browser directory. With existing Python Playwright and Edge, run `python -B scripts/review-access1.py` from the repository root. Omit `--capture` to keep the canonical gallery intact. See [guide checks](../interactive-guides.md) for additional runs and the [CI filters](../../.github/workflows/ci.yml) for separate database scopes. Retain the protected environments and never aim these fixtures at a live service.

## Owner decisions and THEME1 handoff

The implementation uses a reviewed server release decision, existing Owner grants, the current public signup evidence, 20-row pages, a read-only directory, and team-entry counts. It omits optional team/registration filters, phone and last-login tracking, and new account actions. These choices await owner review alongside the layout, role matrix and synthetic-account holds. The participant site retains enquiries and the existing payment, team and match workflows. Future internal financial dashboards and analytics stay on the roadmap. External plans, subscription billing, white-label sites, club CMS, multi-merchant and organizer self-service are deferred indefinitely.

Next, after owner review, **THEME1 · Brand Identity and Colour Refinement** can sample the actual production coming-soon palette, explore stronger forest green and lime, darker headers and heroes, subtle sage surfaces and the corresponding account, maintenance and recovery treatments. Retain readable forms, data tables and compact mobile scoring. No palette extraction or theme implementation occurred. Only after THEME1 acceptance should the combined POLISH1, ACCESS1 and THEME1 staging candidate be considered. Rerun the planner against the actual installed components and check protected compatibility, recovery, authorization and event-day clearance before any deployment decision.

## STORAGE-R1 closeout

**29 December 2026 UTC · Pending owner review.** [Ownership and retention record](../storage/records/ACCESS1.json) · [File-level inventory](../storage/records/ACCESS1.inventory.jsonl) · [Canonical gallery](ACCESS1-gallery/index.html)

| Measurement | Bytes |
| --- | ---: |
| Initial artifact tree at 8eabffa | 18,100,877,269 |
| Closing artifact tree | 18,228,200,633 |
| Legacy paths | 14,360,189,910 |
| Transient paths | 3,868,010,723 |
| ACCESS1 scope and total growth | 127,323,364 |
| Review budget | 8,000,000,000 |
| Excess | 10,228,200,633 |
| Free on development drive | 95,612,768,256 |
| Eligible for cleanup review | 0 |
| Permanent gallery outside artifact tree | 1,237,863 |

`python -B scripts/storage_retention.py --closeout ACCESS1` scanned 57,825 files. The 76 declared scopes covered 1,112 artifact files. No empty scopes or skipped links. All scoped sizes were rechecked. Growth was about 0.70%, below both growth thresholds. The existing budget breach and 75–100 GB free-space band still require a retention review. The development maintainer holds all outputs. The initial local release build remained active in the long MySQL run, so final backend tests and browser checks shared a separate 110,372,841-byte build. Earlier and corrected development and optimized web builds remain held for reproduction. Existing local SDKs, browser, dependencies and cached database image were reused. Disposable rehearsal databases and isolated package verification directories were scoped to their test processes. No retained database copy, new recovery point, duplicate historical gallery or release archive was added.

The plan and manifest retain the prior component receipt and 18-migration reproduction dependency. Completed test traces and validated local runners have a seven-day review window, resolved failures thirty days, and builds seven days after future acceptance. All are held, with no supersession decision pending acceptance. Review legacy and older transient paths by owner and dependency first. Preserve active environments, originals, session data, fixtures and recovery evidence. Expiry only starts review. Require a fresh inventory, exact path and dependency checks and explicit owner approval before any removal. Nothing is scheduled or moved to another drive.
