# ANGULAR22-INT | Combined staging proposal

**Local preparation only, 30 December 2026 UTC.** The owner accepted the [Angular application](ANGULAR22.md) at `2606381a9d145ab32716ac1804319e249172ac23` and its evidence at `01839d440785714a4ed41e406661dee14f725378`. That acceptance covers POLISH1, ACCESS1, THEME1 and the corrected discovery drawer locally. It grants no push, hosting, maintenance or production permission. The [comparison gallery](ANGULAR22-gallery/index.html) remains the visual reference.

## Accepted dependency boundary

Keep the [reviewed npm lock](../../ligacup-web/package-lock.json), including its 459 registry locations, and stable direct dependencies. The [input check](../../scripts/release/frontend.mjs) pins the manifest and lock with LF-normalized SHA-256. The eight paths below are the complete transitive prerelease decision. Any change, addition or resolution move requires review before updating the digests. Both source-map copies count.

| Exact path below node_modules/ | Version | Purpose and host |
| --- | --- | --- |
| `@angular/build/node_modules/@jridgewell/gen-mapping` | 0.4.0-beta.0 | Babel generator source maps in the builder on all development platforms |
| `@angular/compiler-cli/node_modules/@jridgewell/gen-mapping` | 0.4.0-beta.0 | Babel generator source maps in compiler tools on all platforms |
| `@emnapi/core` | 2.0.0-beta.2 | Optional Node-API bridge for Rolldown WASI bindings |
| `@emnapi/runtime` | 2.0.0-beta.2 | Optional handle and runtime support for that bridge |
| `@oxc-parser/binding-wasm32-wasi/node_modules/@emnapi/core` | 2.0.0-alpha.6 | Optional Oxc parser WASI bridge |
| `@oxc-parser/binding-wasm32-wasi/node_modules/@emnapi/runtime` | 2.0.0-alpha.6 | Optional Oxc parser WASI runtime |
| `gensync` | 1.0.0-beta.2 | Synchronous and asynchronous Babel transforms across build hosts |
| `get-tsconfig` | 5.0.0-beta.6 | TypeScript config discovery for rolldown-plugin-dts across build hosts |

WASI is a fallback for WebAssembly targets. Use native x64 binaries for Windows and Ubuntu. At each builder update check Babel core and generator, rolldown-plugin-dts, Rolldown and Oxc for compatible stable replacements. Recheck the resolved paths and actual consumers. Do not force an incompatible override. The [version and path record](ANGULAR22-evidence/verification.json) remains authoritative for this decision.

## ANGULAR22-R1 | Installer risk remains open

Keep npm 11.21.3 for this candidate pending a separate owner decision. [Node 24.24.0](https://nodejs.org/en/download/archive/v24.24.0) bundles that version and meets [Angular 22 requirements](https://angular.dev/reference/versions). Verify the launcher because Windows may select an older user-prefix npm. The inspected Linux distribution agrees with all 144 published npm package identities including npm itself. The isolated Windows npm matched the 1,944 published files. The [existing advisory analysis](ANGULAR22-evidence/installer.md) still applies. npm 11.21.3 and 12.2.3 both ship tar 7.5.22. Fresh matching returned 22 high, eight moderate and four low tar records plus a high promzard record and five moderate records in glob, minimatch and postcss-selector-parser. These are direct advisory matches, distinct from affected package counts. Neither installer is cleared.

The [pnpm 12.31.0 distribution](https://registry.npmjs.org/pnpm/12.31.0) materially reduces the observed JavaScript archive exposure. Its [native extractor](https://github.com/pnpm/pnpm/blob/v12.31.0/pnpm/crates/tarball/Cargo.toml) uses a [vendored Rust tar](https://github.com/pnpm/pnpm/blob/v12.31.0/Cargo.toml) based on 0.4.46. Its optional node-gyp 12.3.0 helper carries tar 8.1.12 with a [low Windows packing finding](https://github.com/advisories/GHSA-q375-c72j-q2hj). The 11.29.1 helper still has tar 8.0.2 with two high matches. The 12.x release lock also has Rust advisory matches. A complete linked dependency inventory and target-specific exposure remain unresolved. Never assume a native binary is free of vulnerabilities.

A signed Windows binary, downloaded directly and checked against the registry signature, integrity and available provenance, ran the isolated trial. The corresponding Linux package was inspected only. A hoisted [import](https://pnpm.io/cli/import) with translated Beasties and semver overrides and disabled scripts produced 431 distinct application resolutions versus 432 under npm. json-schema-traverse moved from 1.1.0 to 1.0.0 and the separate lru-cache 11.6.0 disappeared. Two optional WASI peers objected to alpha.6. All shared integrities matched. The frozen install, native loading, 127 tests and both builds passed. [pnpm audit](https://pnpm.io/cli/audit) reported no findings and 448 signatures across application and manager records. Its advisories object does not meet the npm comparator contract. Do not translate a missing vulnerabilities object into a pass.

The trial browser and ReleaseDb archives passed the existing frontend packaging and verification routines with 18 migrations. The unchanged comparator rejected the pnpm report because the required vulnerabilities map was absent. An independent npm signature check over distinct registry identities including optional platforms verified 430 common signatures and 243 attestations, two more of each on npm alone, and one additional signature without attestation on pnpm alone.

For a separate migration, review the changed resolutions, WASI peer bindings and lock paths first. Pin verified platform binaries independently of npm, keep project-local state and stores, and retain the hoisted test layout or declare the runner's direct esbuild requirement. Use a single reviewed frozen lock for developers, cache keys and CI. Verify provenance separately. Prove a fail-closed comparator against the real baseline, severity increases, range and advisory substitutions, missing data and production exposure. Requalify the complete package, native binaries and Linux run before adopting. No switch or risk acceptance is included here.

## Build and release safeguards

The validation job has read-only contents access, no persisted checkout token, no deployment environment or deployment credentials. Constrain registry URLs and SHA-512 before installation. Use [npm ci with lifecycle execution disabled](https://docs.npmjs.com/cli/v11/commands/npm-ci/#ignore-scripts), then verify the dependency tree, [signatures and available attestations](https://docs.npmjs.com/cli/v11/commands/npm-audit/#audit-signatures), production audit, full comparator and native imports before application tests. Preserve the existing advisory baseline and build budgets. Keep raw audit JSON in runner temporary storage only.

* Parcel watcher 2.6.0 builds only on explicit source requests. Require the platform watcher prebuild.
* esbuild 0.28.2 normally validates or retrieves a missing binary. Exercise a real transform without its fallback downloads.
* lmdb 3.5.9 and msgpackr-extract 3.0.7 normally probe prebuilds and can invoke node-gyp on failure. Require both prebuilds. Also load Rolldown and Oxc. fsevents is Darwin-only.
* Ubuntu x64 needs glibc watcher, GNU Rolldown and Oxc bindings, Linux x64 esbuild, LMDB and msgpackr packages, including the separate Vite binding. Preserve optional dependencies. Fail on missing binaries. No native header fetch or source compilation is required for these targets.

Integrity and signatures do not establish benign contents. npm processes archives before signature verification. Tests and builds still run code. There is no general egress allowlist or per-package sandbox. Keep installer exposure separate from the application gate and recheck supported releases before any release decision.

## Protected sequence

1. Require an explicit installer decision and approval of the exact integration SHA. Verify the live branch still allows a fast-forward from `89a1811`, the inventory-only subject, production disabled and the protected environment settings. Use only the approved tip for the integration ref. Never push the historical exception branch. Inventory-only validation builds and tests the full package without retaining a candidate or enabling deployment. A failed gate stops progression.
2. Require successful Linux CI. Read current frontend and API receipts, publication and file inventory, business records, uploads, both owners, all 18 applied migrations and pending state. Reconcile changes with the reviewers. Run the protected planner using the installed pair. Verify the exact immutable package, component hashes, commit, release, mode and manifest digest. Keep the staging pin and independent approval controls. No frontend-only assumption.
3. Obtain renewed authorization for revision, scope and maintenance window. The previous hour is void. Both reviewers must be available and tournament operations idle. Enforce encrypted backup, independent restore and protected forward recovery. Stop safely on failure and preserve recovery access. Use one combined staging deployment.
4. Qualify branded maintenance and unexpected startup, ASPX GET and HEAD, status and headers, original URLs and QR return, staging renewal, account menu, creation restrictions, participant and directory privacy, staff grants, theme, guides, registration and simulated checkout. Exercise spectators, helper scoring and completion, SignalR, tablet rotation, drawer focus, nested Escape and reduced motion. Close with file, publication, business record and upload comparisons. Synthetic fixtures only. Retain both owners pending separate verification. No external business email, real payment or production activation.
5. The [browser review](ANGULAR22.md) remains in force. Safari and iOS Safari 17 and later are targeted. Verify actual browser and WebView versions on older phones. Physical phones, venue QR scanning and independent owner and brother acceptance remain separate gates before production qualification.
