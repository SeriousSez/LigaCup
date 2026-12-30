# ANGULAR22 · Framework migration and dependency review

**Local owner review requested · 30 December 2026 UTC.** Angular 22 builds, and the normal application security gate passes without SECURITY1-R1. The application graph no longer contains either vulnerable CLI path. **Full permanent remediation remains open.** The current stable npm releases still bundle vulnerable archive tooling. Stable Angular build dependencies also require prerelease transitive versions. This candidate does not meet a strict prohibition on every prerelease anywhere in the graph.

[Compare the actual renders](ANGULAR22-gallery/index.html) · [Verification data](ANGULAR22-evidence/verification.json) · [Before and after graphs](ANGULAR22-evidence/graphs.json) · [Installer advisories](ANGULAR22-evidence/installer.md) · [Migration file list](ANGULAR22-evidence/files.md)

## Candidate identity and isolation

| Item | Value |
|---|---|
| Start, verified on checkout | `89a1811fb945dc843fdbaf5f82c9d26fa1a17f73` |
| Branch and location | `feature/angular22` in `C:/Repos/LigaCup-Angular22` |
| Framework commit | `486b1e49722701d8c2f48cb77e4798569b0e9427` |
| Package compatibility commit | `0c8fe633da176cd8aa5fc70d1ce157669b19e5ae` |
| Final implementation and tested release | `2606381a9d145ab32716ac1804319e249172ac23` |
| Documentation | A subsequent evidence-only commit records this exact candidate. Its parent is the tested revision. |

The development maintainer used a separate checkout, npm installation, build paths and isolated API and database fixtures. Git history, package caches, browser drivers, installed engines and the prior verified development output were reused where safe. No integration branch switch, shared node_modules, hosted operation, global tool upgrade, push, merge, live payment or external email occurred. The integration checkout's SECURITY1, POLISH1-ACCESS1-THEME1-INT, POLISH1, ACCESS1 and THEME1 reviews, deployment and interactive guide documentation, production qualification, storage policy and concurrent roadmap were consulted read-only. The accepted commit predates some local documentation. Its release policy and audit comparator remain the baseline.

## Supported inputs

The [update guide](https://angular.dev/update-guide?l=3&v=21.0-22.0), [compatibility matrix](https://angular.dev/reference/versions), [release policy](https://angular.dev/reference/releases), [framework changes](https://github.com/angular/angular/blob/22.3.x/CHANGELOG.md) and [CLI changes](https://github.com/angular/angular-cli/blob/22.3.x/CHANGELOG.md) informed this migration. npm registry metadata confirmed the stable versions and peer ranges. The compiler requires TypeScript ≥6.0 and <6.1. Node 24.19.0 satisfies the supported 24.x floor of 24.15.0. RxJS 7.8.2 remains in range.

| Package or tool | Accepted | Migrated |
|---|---|---|
| [Core](https://registry.npmjs.org/@angular%2fcore/22.3.4), common, compiler, forms, platform-browser, router, [compiler-cli](https://registry.npmjs.org/@angular%2fcompiler-cli/22.3.4) | 21.2.27 | 22.3.4 |
| [CLI](https://registry.npmjs.org/@angular%2fcli/22.3.2) and [build](https://registry.npmjs.org/@angular%2fbuild/22.3.2) | 21.2.33 | 22.3.2 |
| [TypeScript](https://registry.npmjs.org/typescript/6.0.3) | 5.9.3 | 6.0.3 |
| [Angular Font Awesome](https://registry.npmjs.org/@fortawesome%2fangular-fontawesome/5.1.0) | 4.0.0 | 5.1.0 with Angular 22 peer |
| SVG core and solid icons | 6.7.2, adapter also uses SVG core 7.3.1 | Same |
| RxJS, tslib, SignalR | 7.8.2, 2.9.1, 10.0.11 | Same |
| DOMPurify, QR generator, jsdom | 3.5.1, 2.0.4, 31.0.1 | Same |
| Node and declared npm | 24.19.0, 11.16.0 | 24.19.0, isolated 11.21.3 |
| esbuild, Vite, Rolldown | 0.28.1, 7.3.8, 1.0.0-rc.4 | 0.28.2, 8.3.8, 1.2.19 and 1.3.1 |
| Babel core, LMDB | 7.29.7, 3.5.1 | 8.1.0, 3.5.9 |
| Parcel watcher, msgpackr-extract, node-gyp-build-optional-packages | 2.6.0, 3.0.7, 5.2.2 | Same |

**Prerelease constraint.** No direct prerelease was chosen. Inspection after the official install found eight prerelease entries in the development graph, including optional platform dependencies. Babel 8's [generator](https://registry.npmjs.org/@babel%2fgenerator/8.1.9) pins gen-mapping 0.4.0-beta.0 in both compiler and builder subtrees. Babel also retains gensync 1.0.0-beta.2 from the previous toolchain. The builder pins rolldown-plugin-dts 0.30.1, which requires get-tsconfig 5.0.0-beta.6. WASI bindings require @emnapi/core and @emnapi/runtime 2.0.0-beta.2 and 2.0.0-alpha.6. Their stable lines do not satisfy these requirements. See the [exact paths](ANGULAR22-evidence/verification.json). No peer bypass or unsupported substitution was attempted. The clean install also warns about deprecated dts-resolver 3.0.0. Lifecycle scripts for @parcel/watcher, esbuild, lmdb and msgpackr-extract await explicit npm allow-list review. Normal scripts remained enabled. Windows builds and tests exercised the installed binaries. The Linux runner still needs qualification.

## Official and manual migrations

From `ligacup-web`, the installed CLI bootstrapped a temporary stable CLI 22 and ran the following command. The dirty-tree permission accommodated the two copied, untracked storage files. The application tree had no edits at the start.

```text
node node_modules/@angular/cli/bin/ng.js update @angular/core@22.3.4 @angular/cli@22.3.2 @fortawesome/angular-fontawesome@5.1.0 typescript@6.0.3 --allow-dirty
```

* The update rewrote the two manifests and applied the Eager migration to 92 components across 82 files. It explicitly retained the previous checking strategy. It added `withXhr()` to preserve the HTTP transport and interceptor order. Six templates received `$safeNavigationMigration` wrappers to preserve the previous nullable behavior, including the guide's below-target test. The complete [file list](ANGULAR22-evidence/files.md) includes the transient config edit.
* The canMatch snapshot, incremental hydration, duplicate model outputs and strict template migrations made no edits. The safe-navigation diagnostic migration suppressed two checks in tsconfig.app.json. That edit was reversed before validation. Strict injection, input access, template checks and strict TypeScript remain enabled. The existing ES2022 target, preserve module mode, JIT transform, jsdom tests, scheduling runner, application builder and budgets work unchanged.
* The CLI checked Karma instrumentation, trusted proxy headers and workspace configuration with no edits. This is a standalone browser application without SSR, hydration, Karma or a library target. No optional Vitest, library or builder conversion ran. The dev server now honors PORT first. Review any inherited environment value before serving.
* The manual router setting `paramsInheritanceStrategy: 'emptyOnly'` retains the Angular 21 behavior instead of inheriting all ancestor parameters. Existing route reuse and authentication guards remain in place. Strict compilation and usage review covered duplicate selectors and bindings, data attributes, optional chains, min/max inputs, removed factories, bootstrap and animation signatures, legacy routing and test APIs. No additional application API replacements were required. No form, service, localization, storage, guide ID, catalogue or sporting rule migration was needed.
* Source, configuration and test searches found no callers of removed checkNoChanges, createNgModuleRef, ComponentFactory or its resolver, Hammer integration, provideRoutes or AngularJS library helpers. Deprecated withFetch and reportProgress are unused. The discontinued experimental Jest and Web Test Runner builders, architect-cli, deprecated Webpack builders and SSR CommonEngine are absent from this workspace configuration. Style lifetime, navigation, transitions and dialog behavior were exercised in the browser runs.
* The [selector](../../ligacup-web/src/app/shared/select-field.ts) now focuses its trigger with preventScroll on toggle. WebKit 27.2 left the modal dialog focused after a pointer click on both versions, despite the accepted pointerdown fix. An open selector needs focus to receive Escape. A [rendered test](../../ligacup-web/tests/phase1.test.ts) reproduces clicks without automatic button focus and checks that only the second Escape propagates. The drawer, keyboard handlers and searchable list focus logic are intact.

## Application graph and security gate

The [full installed graphs](ANGULAR22-evidence/graphs.json) preserve dependency edges, versions and lock blob identities from `npm ls --all --json`, with a separate final production view. Both complete version-3 locks are in Git. The accepted graph had 562 resolved locations, 36 production and 526 development. Its clean Windows installation had 457 packages and 105 absent optional locations. The new one has 459, 37 production and 422 development. Zod 4.6.7 is now shared with Angular forms. The remaining node-fetch and fetch-cookie support client networking. npm-package-arg parses specifications. The remaining native binary loader is distinct from node-gyp.

```text
21   @angular/cli 21.2.33 → pacote 21.5.1 → tar 7.5.24
                          → same pacote → @npmcli/run-script 10.0.4
                                         → node-gyp 12.4.0 → same tar
22   @angular/cli 22.3.2  → neither chain
```

Before migration, `npm explain tar` identified two consumers of one development copy. The fresh original audit reproduced ten moderate and one high package findings, including the 33 tar keys. After migration, `npm ls tar --all` returned empty and `npm explain tar` reported no match. The lock and installed tree confirmed zero tar copies. Pacote, node-gyp, run-script, npm-registry-fetch, make-fetch-happen and npm-packlist are absent. The ten previously affected moderate packages were the older CLI, @sigstore/tuf, @tufjs/models, glob, ignore-walk, minimatch, npm-packlist, pacote, sigstore and tuf-js. Only the upgraded CLI remains. The existing Beasties and semver compatibility overrides are unchanged. The earlier failed tar 8 override was never applied.

| Fresh check | Result |
|---|---|
| Clean npm ci, normal scripts | 313 installed packages, 146 optional locations absent. All 459 resolutions use npm registry URLs and SHA-512. All 313 local versions and cached archive digests matched. |
| Production and full npm audit | Both exited 0 with zero findings at every severity. Repeated on the final revision. |
| [Release comparator](../../scripts/release/audit.py) | Passed against the unchanged [reviewed list](../../scripts/release/reviewed-npm.json). No staging exception, range addition or force resolution. |
| npm audit signatures | 313 verified registry signatures and 156 verified attestations. No claim of attestations for the remaining packages. |
| NuGet | Audit-mode all restore passed. Direct and transitive checks each cleared all seven projects. Verified 107 cached package archives against SHA-512 sidecars and restore content metadata, then verified their NuGet signatures. |

## Separate package manager finding

The [installer report](ANGULAR22-evidence/installer.md) assesses each advisory and dependent package. The Windows shim dispatches to npm 11.16.0 in the user prefix, which resolves tar 7.5.15. The adjacent Node distribution has npm 11.17.0 and tar 7.5.16. That distinction explains the earlier 7.5.16 observation. Fresh range matching returned 36 and 35 matches respectively, each including one critical issue.

The [previous CI run](https://github.com/SeriousSez/LigaCup/actions/runs/52647948927/job/162925835505) recorded Node 24.22.3 and npm 11.19.1. CI requests Node 24 and uses the runner's npm. The packageManager declaration alone does not pin it. SHA-512-checked published npm 11.19.1, [11.21.3](https://registry.npmjs.org/npm/11.21.3) and [12.2.3](https://registry.npmjs.org/npm/12.2.3) all bundle tar 7.5.22. The actual future runner installation is unknown. The local 11.21.3 installation confirmed npm, pacote, node-gyp and libnpmdiff resolve that same copy. Its 34 tar matches include all 33 original keys. The isolated tool's own full audit reported **four high and 19 moderate package findings**. No critical finding remained in that snapshot. Separate verification covered 144 signatures and 67 attestations.

The 11.x update reduces critical exposure while keeping the same npm major. The newer major also retains vulnerable tar. Neither qualifies as full installer remediation. No global installation, internal dependency, CI policy or npm archive was patched. Keep the installer issue open, recheck supported releases, and verify exact runner behavior before integration. No build-host tool ships in the release.


## Regression results

The [run record](ANGULAR22-evidence/runs.json) lists the checks, inputs, fixture filters and SHA-256 digests of the local traces. Tests used local fixtures and fresh runs. The final Angular, browser and packaging runs used `2606381a9d145ab32716ac1804319e249172ac23`. The .NET build and database runs used the isolated Release assemblies from this milestone. Their source and projects are byte-identical across the starting and final revisions. No backend result from the prior review is counted. Early build and focus investigations are excluded.

| Check | Passed | Skipped | Notes |
|---|---:|---:|---|
| Angular | 127 | 0 | All 126 existing tests and the new selector regression |
| Development and optimized builds | 2 | 0 | Separate browser directories, no relaxed budgets or diagnostics |
| Portable backend | 346 | 11 | 357 total in 8 min 50 s. Ten conditional database or environment checks and the Stripe sandbox test were skipped. |
| MySQL 8.4.13 application | 222 | 0 | Serial collections, loopback-only tmpfs fixture, 41 min 34 s |
| Migration selection | 5 | 0 | Same MySQL fixture, 55 s |
| Authorization and privacy selection | 8 | 0 | Access matrix, directory, managers, organizations and staging verification or recovery, 1 min 32 s |
| EF model checks | 2 | 0 | LigaCupContext and MySqlLigaCupContext both report no pending changes |
| Browser regression scripts | 16 | 0 | All returned success in Edge |
| Guide tours | 86 | 0 | All 43 guides in both languages |
| Guide entry checks | 126 | 0 | Plus populated queue and organizer sequence |
| Release and recovery | 58 | 0 | Existing 57 plus one new filename policy test |
| Planner run | 21 | 0 | Repeated subset of the 58 |

These totals overlap. The migration and focused selections are separate invocations with overlapping tests. The browser scripts include LIGA8 and LIGA9. Guide steps and focused rehearsals do not add independent application suites. Portable skips remain skips in that run. No live gateway, external email, hosted database or production credentials were used.

### What the checks exercised

* **Accounts and registration.** LIGA5 accounts, verification, discovery, R2B, A, B, C and C-R1 covered signup, team creation, verification and revoked or expired links, sign-in, session renewal, password reset, logout, participant dashboard, managed team selection and records, guest and signed-in entries, lists, waiting, allocation and independent anonymous decisions. The large listing used 20 categories and 227 entries.
* **Checkout and communications.** LIGA6A, B1, B2, B3, C and E covered team and player fees, simulated provider handoff, refusal of unsafe redirects, cancellation, reload, partial and completed payments, refunds, receipt and history, transactional messages and club enquiries. Providers used local HTTP fixtures.
* **Phase 2.** Domain and API tests covered restricted creation, categories, venues, pitches, teams, fixture generation, formats, standings, publication and sporting rules. LIGA8 exercised QR entry, selected teams, schedules, live clocks and scores, reconnection and reconciliation, groups, knockout, placement, league, withdrawal and changed slugs. LIGA9 exercised invitation replay, assignment and denial, helper sign-in, mobile scoring, corrections, completion and bracket progression. Conflict handling and sporting audit history were checked, including 52 audit rows with 14 helper operations. The reduced-motion goal check waited for the media query to take effect and retained the no-animation assertion.
* **ACCESS1 and POLISH1.** Browser navigation and server denials were both tested. External organizer onboarding and self-service organization creation remain disabled. Tournament creation is restricted. Permission-aware Administration links, participant boundaries, owner-only full directory, limited platform projection, staff management, cross-organization privacy and helper restrictions remain intact. The directory rehearsal used 121 fictional accounts. The account menu checks included containment, fallback identities, combined roles, keyboard operation and focus after dismissal.
* **Guides.** The [catalogue](../interactive-guides.md), 98 bilingual steps, stable IDs, selectors and persisted account progress are unchanged. The tours, entry points, queue, role checks and sequence covered 12 owner lessons, 11 for the administrator and 10 for the manager, prerequisite handling, search, recommendations, overlay targets, keyboard dismissal, focus return, independent lessons, competition changes and account isolation. The resize run included tablet rotation.
* **Harness.** Browser fixtures used private loopback ports, temporary outputs and explicit paths to the candidate and Release API. The runner waited for mounted controls, rendered team counts, loaded fonts, completed transitions and applied media preferences where needed. Those waits and extra viewport assertions were in the local runner. No existing test assertion was removed, no screenshot threshold changed and no fixed delay was added to make a failure pass. Historical browser scripts are unchanged. Preserve this local runner when reproducing the review.

## Browsers, responsiveness and visual comparison

Angular's [browser support table](https://angular.dev/reference/versions#browser-support) moves the Baseline date from 20 October 2025 to 7 May 2026. Local browser target resolution moved Chrome and Edge from 111 to 119, Firefox from 112 to 119, and Safari and iOS Safari from 16.4 to 17.0. Treat older iPhones limited to iOS 16 as outside this support target. On Android check the actual browser and embedded WebView update level. The desktop Chromium number does not establish a minimum Android OS version. Prefer current supported browsers for event staff and spectators. No new browser polyfill was introduced.

* Edge 159.0.4402.78 ran the full rehearsals. Edge, Chromium 148.0.7778.96, Firefox 162.0.1 and Playwright WebKit 27.2 all passed targeted Danish and English home, directory, keyboard and navigation checks. Chromium was reused. The missing or incompatible Firefox and WebKit engines were isolated for this review.
* At 390 × 844, 844 × 390, 320 × 568, 768 × 1024 and 1366 × 768 each engine verified pointer focus and opening the nested selector. The first Escape closed the selector with focus inside the open drawer. The second closed the drawer and returned focus to the opener.
* Representative Edge checks used 320 × 568, 360 × 640, 375 × 667, 390 × 844, 768 × 1024, 1366 × 768 and 1920 × 1080, with 844 × 390 and 1024 × 768 for landscape and rotation. Coverage included sticky navigation, heading and page overflow, custom controls, dialogs, guide positioning, account edges, standings, checkout buttons and long team names with three-digit scores. These are sampled views and engine tests. Physical phones, Safari on iOS, camera scanning at a venue, actual network conditions and owner usability review remain outstanding.
* THEME1 passed both languages across nine home and menu sizes. The forest `#102B20`, pitch `#285D36`, lime `#C6FA57`, sage `#E6EFE5`, workspace `#F0F5F0` and white surfaces remain unchanged. Measured ratios were 14.0 for navigation, 12.4 for primary action and guide edges, 7.17 for slogan, 6.35 for emphasis, 4.86 for supporting text, 4.95 for disabled labels and 5.62 for search focus. Independent accessibility certification is outside these regression checks.

### Focused visual evidence

The [single gallery](ANGULAR22-gallery/index.html) compares 13 actual views per revision with fictional data, using the accepted Angular 21 output and the corrected Angular 22 build. Each image links to its original resolution. The [pixel report](ANGULAR22-gallery/pixels.json) records dimensions, both SHA-256 digests, exact RGB differences and their bounds. Identical files are stored once. Both languages, three viewing modes, all 26 rendered image references and narrow layouts passed gallery checks.

Nine pairs were byte-identical, including the home pitch and header, directory, details, participant, administration, account menu, registration, spectator and maintenance. One pixel in the website user directory header changed from RGB (192, 244, 85) to (194, 246, 85). The checkout reference varied by 687 pixels and the live helper clock by 608. The guide differed by 3,811 pixels within its heading and controls. Inspection showed about one pixel of internal vertical alignment variation with stable outer bounds and no clipped targets. No visual redesign or screenshot tolerance adjustment was needed.

## Release compatibility and recovery

The original filename validator rejected 18 Angular 22 chunk names. The isolated [compatibility change](../../scripts/release/bundle.py) admits eight URL-safe hash characters for root-level `chunk-*.js` files. The [focused regression](../../scripts/release/test_release.py) failed before the change and passed afterwards. The existing path, file type and asset checks remain active. No workflow, IIS rule, authentication, API, SignalR protocol, MySQL schema or migration changed.

* The optimized `browser` output has a generated index and 92 other files. The local package check verified asset discovery, lazy scripts, runtime injection, manifest, archive contents, installed-file checks, maintenance content and exclusion of node_modules and development tooling. The simulated release ID is `2606381a9d145ab32716ac1804319e249172ac23-9023-1`. Its manifest SHA-256 is `88522b6c73f1998af6f2d081969fdf6ea3268154cf06c45f42e6337e85b68f96`. The [record](ANGULAR22-evidence/verification.json) includes both .NET 10.0.16 runtime requirements, three archive hashes and all 18 ordered MySQL migrations. The local SDK was 10.0.405. Disposable staging simulations included protected transport, partial transfer, recovery, installed-file verification and a native MySQL dump, restore and canonical redump.
* The planner selected **full** with zero pending migrations against the retained `1dddbcabf0b7136d86413d4dd09520907a611d81-52605506435-1` receipt. The compatibility digest moved from `2decc8571be0d7ddac00adc63653f032c122e5aa4c68f1bd2205f60e63e054ba` to `ea08570add0d7aec89a4227f43bed53e0255deaf3dca2f1c713ea17c83a19f4a`. Shared frontend paths such as app.config.ts affect the fingerprint. The comparison also spans application and release changes since that receipt. The retained receipt is a simulation input. No current hosted state is inferred.
* The POLISH1 rehearsal verified index startup, watchdog, script and asset loading, runtime config, invalid-success responses, readiness, missing main bundle, offline, hidden and visible tabs, repeated failure, version mismatch and prevention of reload loops. The standalone document works without Angular or the API. After 24 automatic attempts there were no more polls over ten simulated minutes. Manual retry remained available.
* Eight URL classes and three simulated proof routes covered planned and unexpected recovery, sensitive URL handling, unsafe destinations, stable QR refresh, original path, query and fragment restoration and renewed access after gate expiry. A mismatched release was held. The protected ASPX GET and HEAD contract remains 503 with Retry-After 30, no-store and noindex. Static fallback routes may return 200. If no first document arrives, client recovery cannot run. Hosted HTTP behavior still needs separate qualification under the [deployment policy](../deployment.md).

## Equivalent optimized measurements

The two production builds used the same project settings, with source maps off. Counts refer to disk files and byte lengths. The transfer row uses the CLI estimate. Timings are local observations.

| Measurement | Angular 21 | Angular 22 |
|---|---:|---:|
| Initial JS | 598,036 B in 24 files | 617,219 B in 1 file |
| Initial CSS | 13,964 B | 13,964 B |
| Total initial raw | 612,000 B | 631,183 B |
| Estimated initial transfer | 169.37 kB | 162.95 kB |
| Lazy JS | 83 files, 1,129,981 B | 83 files, 1,152,349 B |
| Complete browser output | 116 files, 2,454,499 B | 93 files, 2,495,720 B |
| Generated index | 19,569 B | 19,239 B |
| Standalone maintenance sample | 94,357 B | 94,357 B |
| CLI production build | 23.046 s | 26.160 s |
| Test reporter | 12.731 s for 126 | 10.875 s for 127 |
| Median first visible tournament | 705 ms | 615.75 ms |
| Median first contentful paint | 342 ms | 250 ms |
| Median JS heap after collection | 5,174,370 B | 5,191,858 B |

The builder consolidated initial JavaScript into one file. Initial JS grew by 19,183 bytes, about 3.2%. The combined initial output is below the existing 700 kB warning and 1 MB error limits. The output grew by 41,221 bytes overall. The single optimized compile took 3.114 seconds longer. The Angular 22 development build took 23.018 seconds. No budget or optimization adjustment was made.

Two opposite-order series in Edge alternated the optimized builds on a local fixture, six fresh starts each. First-card timings ranged from 593 to 1,402.8 ms and 568.4 to 2,050.8 ms respectively. The first load of each series was slow. Other test jobs shared this machine. The memory sample measures browser JS heap after collection only. These observations do not establish a speed or memory improvement.

## ANGULAR22-INT proposal

The local integration ref `feature/ligacup-2.0` advanced to `144ca35782a1e8e493416dc6590940c190d85e30` during this review. Its single commit since the accepted base changes ci.yml, release.yml, audit.py, deploy.py and rollout.py, and adds security1.py and test_security1.py. This checkout includes none of that SECURITY1-R1 delta. Later commits, uncommitted reviews and roadmap changes may exist. This comparison says nothing about whether an installation took place.

1. After owner review, resolve the installer and transitive prerelease decisions. Confirm a supported stable graph, the installer actually used by CI, its bundled libraries and its own audit. Repeat registry, signature, native script and Linux runner checks. Keep the application comparator unchanged and do not treat an expiring exception as a permanent resolution.
2. With separate integration authorization, compare both complete trees again from `89a1811`. Preserve subsequent legitimate application, workflow, recovery and release fixes. Reconcile documentation and local policies explicitly. Exclude the temporary staging exception, wiring and tests that authorize it. Keep independent gate tests. Review the small chunk validator change in the reconciled package.
3. Build from a clean reconciled SHA and repeat the full matrix including browser, database, privacy, audit, manifest, transport, compatibility and rollback checks. Confirm the application lock and normal release gate still pass. Verify the current grant and directory purposes before real participant data. Keep physical-device, owner and independent usability checks distinct.
4. Only with separate permission, obtain the actual installed component receipts and inventory. Recompute the plan, contract, migration history, backup and recovery needs against that exact pair. Preserve business data, uploads and rollback points. Request approval for the specific deployment revision, scope and maintenance window. Requalify gated HTTP responses, session and QR renewal, discovery, scoring, authorization, theme and guide resizing on the protected host. Keep production qualification separate, following the integration checkout’s `docs/production-qualification.md`.

## Implementation decisions and limits

The maintainer selected stable direct versions, the isolated npm 11.x line, explicit Angular 21 semantics, two focused compatibility fixes, loopback ports, temporary fixtures, the comparison sample and local browser installations within the migration scope. The eight transitive prerelease locations installed through the stable toolchain remain an unresolved deviation from the no-prerelease instruction. No policy waiver was made. Neither the installer findings nor these transitive versions have owner acceptance. Both uncertainties remain separate from the verified application fix.

The read-only inventory helper and STORAGE-R1 policy were absent from the accepted Git tree. Byte-identical local copies of `scripts/storage_retention.py` and `docs/STORAGE-R1.md` from the integration checkout support this review and remain untracked in this worktree. No unrelated policy or script is included in the release changes. Keep both local files and the existing SECURITY1 investigation intact.

## STORAGE-R1 closeout

The [pending record](../storage/records/ANGULAR22.json) and [file inventory](../storage/records/ANGULAR22.inventory.jsonl) cover 240 held scopes and 3,232 milestone files. The initial scan used `python -B scripts/storage_retention.py`. The closeout used `python -B scripts/storage_retention.py --closeout ANGULAR22`. All recorded scopes were present, with no linked paths skipped. Their byte sum equals the isolated growth. The maintainer owns these outputs pending review.

| Measurement | Bytes |
|---|---:|
| C drive free before the worktree | 117,241,937,920 |
| C drive free at closeout | 115,277,348,864 |
| Isolated starting artifacts, existing tracked files | 20,079,038 |
| Isolated ending artifacts, 3,460 files | 635,739,585 |
| Isolated artifact growth | **615,660,547** |
| Environments within growth | 587,455,471 |
| Research within growth | 259,908 |
| Transient outputs within growth | 27,945,168 |
| Additional node_modules outside artifacts | 262,330,002 |
| Additional Angular cache outside artifacts | 4,074,038 |
| Additional .NET bin and obj outside artifacts | 317,885,638 |
| New artifacts and these three local build areas | **1,199,950,225** |
| Permanent comparison gallery outside artifacts | 1,741,564 |
| Superseded or eligible for owner cleanup review | **0** |

The separate browser installations account for 380,004,037 bytes for Firefox and 195,036,972 for WebKit. Isolated npm accounts for 12,414,462. The artifact increase crossed the 10% reporting threshold. Including the three additional build areas, new output exceeded 1 GB. These logical totals exclude repository source, shared stores and unrelated activity. Free space remained in the routine monitoring band.

The integration checkout already had 18,770,518,555 artifact bytes at the initial read-only scan, 10,770,518,555 above the 8,000,000,000 review budget. Its separate later scan measured 18,786,661,808 bytes, including 14,360,189,910 legacy bytes. That is **10,786,661,808 bytes over budget**. The increase of 16,143,253 there coincided with other work. It is excluded from ANGULAR22 growth. The two artifact trees total 19,422,401,393 logical bytes, including the isolated checkout's existing tracked copies. The earlier SECURITY1 figure of 18,521,625,197 is historical.

Keep the one comparison gallery, evidence, installer investigation, active worktree and recovery references. Historical builds and raw captures remain held until owner acceptance and dependency review. Review old builds after seven days from acceptance, raw screens after fourteen, and the worktree fourteen days after merge. Keep active environments and unresolved traces on hold. Expiry starts review only. Revalidate exact paths and obtain explicit owner approval before any destructive cleanup. No backlog relocation, cleanup schedule or removal of existing evidence was performed.
