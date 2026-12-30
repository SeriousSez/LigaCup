# ANGULAR22 · Installer risk review

30 December 2026 UTC. This is a separate build-host assessment. The [application](../ANGULAR22.md) contains none of the npm CLI's bundled tar copies. No policy waiver is proposed.

## Archive tooling

The [npm advisory service](https://registry.npmjs.org/-/npm/v1/security/advisories/bulk) returned the union of applicable tar records for the versions below. Each row uses the returned advisory range and semver matching. A dash means no range match. The application previously used 7.5.24. The running npm 11.16.0 uses 7.5.15. Node's adjacent copy of npm 11.17.0 uses 7.5.16. The inspected npm 11.19.1, 11.21.3 and 12.2.3 packages use 7.5.22. The 8.2.3 column is a metadata comparison only. No replacement was installed. Every one of the original 33 advisory URLs also matches npm 11.21.3’s bundled copy.

Reachability depends on the operation, archive, runtime and caller. The installer processes third-party archives before the application can run its own checks. Directory containment and data integrity issues can affect future build inputs. Resource findings threaten build availability. No exploitation or hostile inputs were tested.

| Advisory | Severity | Range | 7.5.15 | 7.5.16 | 7.5.22 | 7.5.24 | 8.2.3 | Risk to a build host |
|---|---|---|---|---|---|---|---|---|
| [GHSA-23hp-3jrh-7fpw](https://github.com/advisories/GHSA-23hp-3jrh-7fpw) | critical | `<=7.5.18` | yes | yes | – | – | – | Unlimited decompression can exhaust the host during installation. |
| [GHSA-25mm-r35j-6hgm](https://github.com/advisories/GHSA-25mm-r35j-6hgm) | high | `>=7.5.22 <8.0.0` | – | – | yes | yes | – | Synchronous extraction can stall after an entry fails. |
| [GHSA-2h56-6pjq-xv8m](https://github.com/advisories/GHSA-2h56-6pjq-xv8m) | low | `<=8.1.5` | yes | yes | yes | yes | – | A checksum interpretation difference can hide payload entries from inspection. |
| [GHSA-343g-5v7x-x325](https://github.com/advisories/GHSA-343g-5v7x-x325) | high | `<8.0.0` | yes | yes | yes | yes | – | Long link targets can exhaust memory before extraction completes. |
| [GHSA-3wwj-8j6r-q339](https://github.com/advisories/GHSA-3wwj-8j6r-q339) | high | `>=7.5.5 <8.0.0` | yes | yes | yes | yes | – | Chained symbolic links can redirect writes outside the expected tree. |
| [GHSA-4pf9-5fpx-xmr6](https://github.com/advisories/GHSA-4pf9-5fpx-xmr6) | high | `>=7.5.5 <8.0.0` | yes | yes | yes | yes | – | An in-archive link can redirect a later link outside the target. |
| [GHSA-5mp5-f8vr-fwgg](https://github.com/advisories/GHSA-5mp5-f8vr-fwgg) | moderate | `<=8.0.3` | yes | yes | yes | yes | – | Oversized extended headers can cause inspection and extraction to disagree. |
| [GHSA-5qxq-cgm8-6j7r](https://github.com/advisories/GHSA-5qxq-cgm8-6j7r) | high | `<8.0.0` | yes | yes | yes | yes | – | Deep link targets can exhaust the extractor during path checks. |
| [GHSA-5vw7-xqq4-x9hg](https://github.com/advisories/GHSA-5vw7-xqq4-x9hg) | moderate | `>=7.0.0 <8.1.4` | yes | yes | yes | yes | – | Re-encoding long names can consume CPU. No archive rewriting step was identified. |
| [GHSA-6wwr-g865-f46r](https://github.com/advisories/GHSA-6wwr-g865-f46r) | high | `>=7.5.22 <8.0.0` | – | – | yes | yes | – | A nested symbolic link can escape the destination tree. |
| [GHSA-72fp-85cc-g945](https://github.com/advisories/GHSA-72fp-85cc-g945) | high | `>=7.5.22 <8.0.0` | – | – | yes | yes | – | Missing native Zstandard support can lead to process termination. The selected Node build exposes Zstandard. |
| [GHSA-7c32-79xj-j3jp](https://github.com/advisories/GHSA-7c32-79xj-j3jp) | high | `<8.0.2` | yes | yes | yes | yes | – | Even a small archive can exhaust the path reservation machinery. |
| [GHSA-8282-h5g3-523j](https://github.com/advisories/GHSA-8282-h5g3-523j) | moderate | `<=8.0.4` | yes | yes | yes | yes | – | Ignored ustar path prefixes can change the interpreted destination. |
| [GHSA-844h-fxvq-x544](https://github.com/advisories/GHSA-844h-fxvq-x544) | moderate | `<=8.0.4` | yes | yes | yes | yes | – | Different long-name precedence can defeat an earlier file review. |
| [GHSA-8x88-c5mf-7j5w](https://github.com/advisories/GHSA-8x88-c5mf-7j5w) | high | `<=7.5.17` | yes | yes | – | – | – | A negative entry length can stall archive processing. |
| [GHSA-9239-v992-p74f](https://github.com/advisories/GHSA-9239-v992-p74f) | high | `<8.0.0` | yes | yes | yes | yes | – | Decompression limits do not bound all memory use. |
| [GHSA-98v3-7xjr-fg83](https://github.com/advisories/GHSA-98v3-7xjr-fg83) | high | `>=7.5.22 <8.0.0` | – | – | yes | yes | – | An entry can block its own extraction indefinitely. |
| [GHSA-9hmx-4f52-v64x](https://github.com/advisories/GHSA-9hmx-4f52-v64x) | high | `<8.0.0` | yes | yes | yes | yes | – | Buffering can exhaust memory even under a compression ratio cap. |
| [GHSA-9pfw-68pj-348w](https://github.com/advisories/GHSA-9pfw-68pj-348w) | low | `<=8.1.2` | yes | yes | yes | yes | – | Key whitespace can change how metadata is interpreted. |
| [GHSA-ffhw-4r4q-5cwv](https://github.com/advisories/GHSA-ffhw-4r4q-5cwv) | high | `<8.0.0` | yes | yes | yes | yes | – | Global metadata can supply a link target despite validation. |
| [GHSA-fv35-hr65-fh5c](https://github.com/advisories/GHSA-fv35-hr65-fh5c) | moderate | `>=6.1.9 <8.0.0` | yes | yes | yes | yes | – | Drive-root handling can consume excessive CPU during extraction. |
| [GHSA-gvrf-jx37-rjv5](https://github.com/advisories/GHSA-gvrf-jx37-rjv5) | high | `<8.0.0` | yes | yes | yes | yes | – | Link resolution through a parent segment can bypass containment. |
| [GHSA-gvwx-54wh-qm9j](https://github.com/advisories/GHSA-gvwx-54wh-qm9j) | moderate | `<=7.5.16` | yes | yes | – | – | – | Malformed path data can terminate a package operation. |
| [GHSA-hjrx-998g-jwmr](https://github.com/advisories/GHSA-hjrx-998g-jwmr) | low | `<8.1.1` | yes | yes | yes | yes | – | Unconsumed sparse metadata can change apparent entry boundaries. |
| [GHSA-hqgx-p3r3-2cfg](https://github.com/advisories/GHSA-hqgx-p3r3-2cfg) | high | `<8.0.0` | yes | yes | yes | yes | – | Backslash handling can compromise containment on non-Windows runners. |
| [GHSA-jmj2-9c5q-vw73](https://github.com/advisories/GHSA-jmj2-9c5q-vw73) | high | `>=7.5.5 <8.0.0` | yes | yes | yes | yes | – | A dot suffix can defeat a link path check. |
| [GHSA-mhqm-9wj8-w7r4](https://github.com/advisories/GHSA-mhqm-9wj8-w7r4) | high | `<8.0.0` | yes | yes | yes | yes | – | A parent segment after an intermediate link can escape the target. |
| [GHSA-mpg7-vg3p-wc3m](https://github.com/advisories/GHSA-mpg7-vg3p-wc3m) | high | `<8.0.0` | yes | yes | yes | yes | – | Forged metadata can redirect Windows writes and compromise subsequent scripts. |
| [GHSA-p4w4-63wp-74wq](https://github.com/advisories/GHSA-p4w4-63wp-74wq) | moderate | `<=8.0.4` | yes | yes | yes | yes | – | A trailing slash can change the file type and expose unexpected entries. |
| [GHSA-p96f-8xj2-g85p](https://github.com/advisories/GHSA-p96f-8xj2-g85p) | moderate | `>=7.0.0 <8.0.0` | yes | yes | yes | yes | – | Metadata lengths can conceal file data from one reader. |
| [GHSA-ph3c-p786-j4rp](https://github.com/advisories/GHSA-ph3c-p786-j4rp) | high | `>=7.0.0 <7.5.24` | yes | yes | yes | – | – | Non-finite sizes can lose entries or terminate repacking. |
| [GHSA-q375-c72j-q2hj](https://github.com/advisories/GHSA-q375-c72j-q2hj) | low | `<=8.2.0` | yes | yes | yes | yes | – | Windows packing can retain a drive root. Local packing is outside normal CI. |
| [GHSA-qm2x-gh7j-rqqf](https://github.com/advisories/GHSA-qm2x-gh7j-rqqf) | moderate | `<=8.0.2` | yes | yes | yes | yes | – | After an invalid header the next file can inherit the wrong metadata. |
| [GHSA-qv2w-fc3h-pm27](https://github.com/advisories/GHSA-qv2w-fc3h-pm27) | high | `<8.0.0` | yes | yes | yes | yes | – | Competing length fields can change the interpreted payload. |
| [GHSA-r292-9mhp-454m](https://github.com/advisories/GHSA-r292-9mhp-454m) | high | `<=7.5.20` | yes | yes | – | – | – | Deep member selection can exhaust the call stack. |
| [GHSA-rgjp-p5j7-w36x](https://github.com/advisories/GHSA-rgjp-p5j7-w36x) | high | `>=7.5.0 <8.0.0` | yes | yes | yes | yes | – | Record parsing can miss or inject metadata fields. |
| [GHSA-vmf3-w455-68vh](https://github.com/advisories/GHSA-vmf3-w455-68vh) | moderate | `<=7.5.15` | yes | – | – | – | – | Reused size fields can conceal entries across readers. |
| [GHSA-w8wr-v893-vjvp](https://github.com/advisories/GHSA-w8wr-v893-vjvp) | moderate | `<=7.5.17` | yes | yes | – | – | – | Numeric metadata can crash parsing. |
| [GHSA-wpwg-r92p-fjjh](https://github.com/advisories/GHSA-wpwg-r92p-fjjh) | high | `<8.0.0` | yes | yes | yes | yes | – | NUL handling can change names or terminate an extraction. |
| [GHSA-xm6h-2993-3ch9](https://github.com/advisories/GHSA-xm6h-2993-3ch9) | high | `<8.0.0` | yes | yes | yes | yes | – | Link depth can exhaust process memory before a package is unpacked. |

## Other installer findings

The separately locked npm 11.21.3 installation has 144 dependencies in its audit summary. Its full audit reported 19 moderate and four high affected packages. These counts include dependent packages and overlap the archive analysis. There were no critical findings in that installation. The direct advisory rows below account for the remaining six unique non-tar keys.

| Library | Advisory | Range | Impact on tooling |
|---|---|---|---|
| glob | [GHSA-3g3m-2fjr-6pw4](https://github.com/advisories/GHSA-3g3m-2fjr-6pw4) | `>=9.0.0 <13.0.7` | Pattern walks may continue consuming filesystem resources after cancellation. |
| glob | [GHSA-qxr8-q827-836c](https://github.com/advisories/GHSA-qxr8-q827-836c) | `>=13.0.5 <=14.0.5` | Complex ignore patterns can consume excessive CPU while selecting files. |
| minimatch | [GHSA-g3hv-75wg-m249](https://github.com/advisories/GHSA-g3hv-75wg-m249) | `>=7.0.0 <11.0.1` | Path matching can exhaust CPU for expensive patterns. |
| minimatch | [GHSA-c859-jr93-m5j4](https://github.com/advisories/GHSA-c859-jr93-m5j4) | `>=7.4.0 <=11.0.7` | Escaped paths can match unintended files in package selection. |
| postcss-selector-parser | [GHSA-67xj-gfww-g738](https://github.com/advisories/GHSA-67xj-gfww-g738) | `>=7.0.0 <7.1.8` | Expensive selectors can consume CPU when evaluating dependency queries. |
| promzard | [GHSA-fc4x-77cm-c82f](https://github.com/advisories/GHSA-fc4x-77cm-c82f) | `<=4.0.0` | Untrusted initialization context can execute code. The release workflow does not run npm init. |

### Affected package paths

The table shows npm's own propagation, including multiple paths to the same underlying issue. All paths below are in the separate tool installation. Review the matching operation before using package initialization, publication, packing, diff, workspace globbing, signature tooling or native header installation. Prefer isolated ephemeral build workers with no deployment credentials, registry-only reviewed inputs, exact locks and verification of package and release bytes. Reassess the actual package manager shipped on each runner. Require a supported patched distribution before declaring installer remediation. These controls do not remove the advisories.

| Package | Version | Severity | Reported via |
|---|---|---|---|
| `@npmcli/arborist` | 9.9.4 | moderate | @npmcli/map-workspaces, @npmcli/metavuln-calculator, minimatch, pacote |
| `@npmcli/config` | 10.14.1 | moderate | @npmcli/map-workspaces |
| `@npmcli/map-workspaces` | 5.0.3 | moderate | minimatch |
| `@npmcli/metavuln-calculator` | 9.0.3 | moderate | pacote |
| `@sigstore/tuf` | 4.0.2 | moderate | tuf-js |
| `@tufjs/models` | 4.1.0 | moderate | minimatch |
| `glob` | 13.0.6 | moderate | minimatch, 2 advisory links above |
| `ignore-walk` | 8.0.0 | moderate | minimatch |
| `init-package-json` | 8.2.5 | high | promzard |
| `libnpmdiff` | 8.1.15 | moderate | @npmcli/arborist, minimatch, pacote |
| `libnpmexec` | 10.3.6 | moderate | @npmcli/arborist, pacote |
| `libnpmfund` | 7.0.29 | moderate | @npmcli/arborist |
| `libnpmpack` | 9.1.16 | moderate | @npmcli/arborist, pacote |
| `libnpmpublish` | 11.2.1 | moderate | sigstore |
| `minimatch` | 10.2.5 | moderate | 2 advisory links above |
| `npm` | 11.21.3 | high | @npmcli/arborist, @npmcli/config, @npmcli/map-workspaces, @npmcli/metavuln-calculator, @sigstore/tuf, glob, init-package-json, libnpmdiff, libnpmexec, libnpmfund, libnpmpack, libnpmpublish, minimatch, pacote, tar |
| `npm-packlist` | 10.0.4 | moderate | ignore-walk |
| `pacote` | 21.5.2 | moderate | npm-packlist, sigstore |
| `postcss-selector-parser` | 7.1.6 | moderate | 1 advisory link above |
| `promzard` | 3.0.1 | high | 1 advisory link above |
| `sigstore` | 4.1.1 | moderate | @sigstore/tuf |
| `tar` | 7.5.22 | high | 34 advisory links above |
| `tuf-js` | 4.1.0 | moderate | @tufjs/models |
