# LIGA6B3-R1 · Registration and checkout

Local visual review, 27 December 2026. R1 follows `b89e84d` on accepted staging revision `469489e2223acf618feda78d0d731574cca61c6f`. No push, hosted changes, deployment, external payment sessions or funds. Production payments remain disabled. Staging permits simulation only. Integration awaits owner approval.

## Review the experience

[Open the local screenshot gallery](LIGA6B3-screens/index.html#registration-review) and switch between Danish and English. Each screen pairs a 1366 px desktop capture with a 390 px mobile capture. Select **320 px** on the mixed review, collapsed or expanded checkout and both organizer workspaces to inspect a narrower phone. Select an image for full size. The gallery uses unmodified Edge captures of the local Angular app and API with synthetic clubs and people. Processing was captured while holding back a real local response. The interrupted response is a separate simulator scenario. None of these images demonstrates external provider acceptance.

| Start here | Desktop | Mobile |
| --- | --- | --- |
| Danish registration review | [Review](LIGA6B3-screens/registration-review-da-1366.jpg) | [Review](LIGA6B3-screens/registration-review-da-390.jpg) |
| Ordinary submission | [Online payment disabled](LIGA6B3-screens/offline-review-en-1366.jpg) | [Free](LIGA6B3-screens/free-review-da-390.jpg) |
| Waiting for a place | [Guest review](LIGA6B3-screens/waiting-review-en-1366.jpg) | [Organizer details](LIGA6B3-screens/waiting-details-da-390.jpg) |
| Danish checkout | [Checkout](LIGA6B3-screens/checkout-da-1366.jpg) | [Checkout](LIGA6B3-screens/checkout-da-390.jpg) |
| Order details | [Full order](LIGA6B3-screens/order-expanded-en-1366.jpg) | [Collapsed at 320 px](LIGA6B3-screens/checkout-da-320.jpg) · [Expanded at 320 px](LIGA6B3-screens/order-expanded-en-320.jpg) |
| English confirmation | [Awaiting organizer](LIGA6B3-screens/awaiting-organizer-en-1366.jpg) | [Automatic](LIGA6B3-screens/automatic-confirmation-en-390.jpg) |
| Participant account | [English](LIGA6B3-screens/my-registrations-en-1366.jpg) | [Danish](LIGA6B3-screens/my-registrations-da-390.jpg) |
| Organizer | [Overview](LIGA6B3-screens/organizer-da-1366.jpg) | [Details](LIGA6B3-screens/registration-details-da-390.jpg) |
| Confirmation policy | [Danish](LIGA6B3-screens/confirmation-settings-da-1366.jpg) | [English](LIGA6B3-screens/confirmation-settings-en-390.jpg) |
| Guest recovery | [Request](LIGA6B3-screens/guest-recovery-en-1366.jpg) | [Exchange](LIGA6B3-screens/guest-exchange-da-390.jpg) |

### Try it locally

Use the existing .NET 10, Angular and Python Playwright setup with Edge. Use a clean development environment without provider or mail credentials. The harness binds the UI and API to 127.0.0.1 on ports 42631 and 52631. It uses a temporary SQLite database, local account mail and separate disposable browser profiles. The existing ignored Playwright dependency directory on this workstation can be used via `$env:PYTHONPATH="$PWD\artifacts\liga6b1-browser-deps"` when Playwright is not installed globally.

```powershell
dotnet build LigaCup.slnx -c Release
npm --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6b3/web
python scripts/review-liga6b3.py --owner-review
```

1. Narrow the guest window. **Vis ordreoversigt** should open the order above the payment controls. Check 350 kr. plus nine players at 45,25 kr. each. The total is 757,25 kr. The waiting team would pay 400 kr. on acceptance. Press **Opdater** and verify that the order stays open. Use **Skjul ordreoversigt** to collapse it.
2. Switch to **Betalingskort**, press **Betal nu** and open **Avancerede testmuligheder**. Fail the attempt, retry with MobilePay, cancel, then approve a test payment. No payment details or app are needed. Check the reference and the organizer confirmation message.
3. Use **Se stævne** to start a fresh review without submitting. Try U9, then U10 with no available places, then free U12. Check the two navigation links and the change between **Fortsæt til betaling** and **Send tilmelding**. To resume an earlier payment, return to its original tab or use **Se tidligere tilmelding** in the same tab.
4. In the organizer window, refresh **Holdtilmeldinger**, filter by **Betalt**, open the team and expand **Betaling**. Inspect history, manual confirmation and the separate sporting transfer. Close the details.
5. In **Deltagere → Tilmeldingsindstillinger**, scroll below the existing category terms. Under **Bekræftelse af tilmeldinger** choose automatic and press **Gem indstilling**. Previously paid teams stay unchanged. Under **Betaling** check the organization, simulation status, currencies and hold. Leave simulation enabled during the next step. Disabling it affects all tournaments in this organization.
6. In the participant window, use **Mine tilmeldinger** and **Gå til betaling** for the outstanding team. Approve, verify the confirmed allocation and return to the account. Open the cancellation prompt to review the refund warning. Return to **Holdtilmeldinger** to inspect the new status.
7. Close the organizer window to discard the session. For an automated replay run the script without arguments. It checks recovery through the local mailbox, retries, expiry, authorization boundaries and refunds. Screens go to ignored artifacts by default. Only `--record` refreshes the tracked gallery. `--check-preview` checks the three-window setup headlessly.

## Five R1 refinements and implementation decisions

1. All wizard steps share one wrapping navigation row. Each anchor has a 44 px minimum height and its own focus outline. The category selector lets the unit wrap separately at narrow widths.
2. The server quotes **checkoutEligible** from allocated currency totals and the organization's active, compatible merchant versions using the existing amount and currency rules. One supported payable currency is enough to continue. No external readiness calls run during quoting. Checkout still checks live readiness and the command revalidates the method. The review token binds this decision, so changed eligibility or allocation requires fresh review and renewed waiting consent before creation. When no place or queue is available, the wizard preserves the team and explains the conflict. Submission still requires a successful enrolled receipt before opening checkout.
3. At the existing 760 px breakpoint, a native button discloses the same order used on desktop. Its local expansion state survives status updates. Warnings, countdown, action and payment history remain outside. The compact view shows due or captured amounts by currency and lists refunds separately. Embedded organizer details retain the full order.
4. The owner settings appear after the existing tournament terms with independent save and activation actions. An owner-only GET reads the existing tournament policy without reconciling capacity. The same versioned writes and organization configuration remain in use. The operational overview retains capacity, filters, manual entry and team actions. Sporting roles receive no confirmation policy or financial controls.
5. Waiting and offered lines use the quoted fee at review and the team's stored price with any corrected player count thereafter. Only a known positive fee is displayed conditionally. Multiple waiting fees are grouped separately only when every amount is known. Allocated free teams keep their free label and zero total. Waiting fees create no current charge. An accepted offer follows the existing obligation rules.

## Checkout and financial authority

Submission still uses the reviewed quote, existing idempotency key and server prices. The paid flow replaces the completed form in browser history with `/checkout/{reference}`. Free, waiting-only and unenrolled registrations keep the ordinary receipt. Returning to checkout reads the same enrollment. A participant can return through their account. Guests can resume in the original tab and use the local email flow below. Organizer-entered registrations retain owner-controlled payment.

The summary shows the event snapshot, reference, category, participation status, quantity, unit rate and journal amounts by currency. Each currency settles separately. A new attempt requires explicit action. The return URL has no financial authority. Only the server can report money received.

| Server choice | What the user sees | Restrictions |
| --- | --- | --- |
| Existing simulator | Simulated card and eligible simulated MobilePay | Development, Testing and staging when enabled by the organization. Only the simulator writes results. The chosen presentation is journaled as a simulation event. |
| Stripe-hosted Checkout | Betalingskort / Debit or credit card | Eligible local sandbox only. The method describes the checkout route. Wallet availability and actual instrument selection belong to the hosted page. No independent Apple Pay, Google Pay or Link claims. |
| Direct Vipps MobilePay | MobilePay | Eligible local MT only, DKK and the existing amount bounds. Direct provider, independent of Stripe. |

[PaymentSummary](../../LigaCup.API/Payments/PaymentSummary.cs) applies current merchant and realm eligibility, configured currencies, amount rules, provider readiness and existing attempt state. The command path revalidates the choice. When just one method is available, the participant can continue without selecting a radio button. Provider identifiers remain internal to the protocol. Merchant references, configuration versions and operation keys stay out of participant copy. Earlier simulation entries without a chosen method remain generic.

All current checkout paths show **Testbetaling · Ingen rigtige penge** or its English equivalent. Simulations stay on LIGA CUP. Approve or cancel directly. The expandable section also covers pending, authorization without payment, refusal, expiry and interrupted response. An authorized amount can be completed in the simulator. No card numbers, CVVs, bank logins or wallet credentials are collected.

The configured 15-minute internal hold starts on checkout for provisional places. Reload uses the original server deadline and server clock. Countdown expiry requests fresh state. Capacity and queue order remain server decisions. A released team can see whether a new registration or waiting-list request is currently possible. No place is reclaimed. A valid retained allocation may retry. The Stripe session and MT approval windows remain independent. Ambiguous outcomes suppress new attempts and advise against paying twice. Bounded status reads after 5, 10 and 20 seconds supplement manual refresh. They do not provide durable reconciliation.

## Participation policy

Only the organization owner can save the versioned setting for the selected tournament. No row means manual confirmation. A policy edit has no effect on existing places by itself. The following rules apply in the writer transaction that posts a new capture through the shared workflow.

| Condition | Result |
| --- | --- |
| Manual, authorization only, unresolved operation, review flag or late capture | No automatic confirmation. Preserve the journal and existing capacity protections. |
| Automatic, current valid paid allocation | For each line in this capture require a submitted, allocated team, a published tournament, an open category with valid capacity and player count, a positive obligation, zero due and net captured funds equal to that obligation. |
| Eligible line | Move to Accepted once and append `confirmedAfterPayment`. Capacity already includes this team. A duplicate notice or command cannot confirm it again. |
| Free, waiting, offered, expired, declined, cancelled, withdrawn, already accepted, invalid or transferred to sporting play | No automatic transition. No fixture or sporting team creation. |

**Decisions for owner review.** The setting at the time of a new settlement applies even to a previously submitted unpaid registration. A settled line can confirm while another currency is outstanding. A closed category or changed terms require manual review. Later refunds or fee changes do not silently revoke a confirmed place. These are conservative implementation choices pending commercial policy. No deadlines, refund entitlements or automatic refunds were introduced.

## Registration workspaces

- **Mine tilmeldinger** separates the participation badge and financial summary, with an outstanding action or a details link. An old fee without enrollment is historical pricing. Cancellation explains that the organizer reviews refunds separately. Existing cancellation, place-offer and sporting restrictions still apply.
- **Holdtilmeldinger** shows owner-only payment state alongside participation. Payment filters combine with category, participation and text before sorting and pagination. Details retain management actions and group payment, contact, sporting, cancellation and history in expandable sections. The owner sees original and current amounts, captured, due and refunded sums, payment history and the existing authorized refund controls.
- [EntryPayments](../../LigaCup.API/Payments/EntryPayments.cs) reads scoped batches from existing obligations, changes, allocations and movements. Unfiltered organizer requests use page IDs. Financial filtering evaluates the scoped matches before paging. Query count does not grow per row, though memory scales with matches for a payment filter. No per-row provider lookups. The checkout does a fresh capability and balance check. Editors receive no financial projection and cannot filter by payment. Participant access requires the submitting account and continued access to all relevant teams.

## Guest access and LIGA6C

The existing guest key is preserved until successful recovery. The registration reference alone proves nothing. New guest enrollments bind the original contact digest. Legacy enrollments with recorded contact corrections are excluded from first-time recovery. Contact mismatch fails closed. Guest recovery requires an eligible online guest enrollment in the current realm and active organization. It cannot sign anyone in or recover an account-linked registration.

1. A request requires the reference and original email. Unknown and mismatched requests return the same empty 202 response. Throttling allows 12 requests/exchanges per IP in five minutes and a two-minute resend cooldown per registration.
2. A random 256-bit proof is bound to the recovery purpose, registration and realm. The database holds digests and deadlines. Issuance replaces the previous link. The local mailbox receives a 15-minute link with a fragment. Startup strips the fragment before runtime configuration and routing. A GET, preview or page load cannot redeem it.
3. Explicit confirmation exchanges the proof under the writer lock. Only one exchange succeeds. It rotates the old checkout credential to a registration-only 60-minute key. A subsequent exchange replaces that access. The original key never revives after rotation. Access travels in a header, with per-tab storage and memory fallback. The status/command path remains scoped and idempotent.

**Delivery boundary.** Only local Development/Testing with enabled accounts and public registration maps this workflow. The existing local account mail capture contains the complete link inside the disposable test environment. Do not retain or publish it. The in-memory queue can lose messages. Same-browser staging pickup cannot prove mailbox ownership and the approved account delivery path does not qualify guest links. Hosted recovery stays off. Keep the original guest tab open on staging. Save the reference and contact the organizer after tab loss before paying again.

**LIGA6C** must protect queued payloads, validate real recipient delivery and origin, cover key rotation, mailbox changes, abuse, retention, backup handling and redaction, and prove expiry-aware retries, concurrent workers, deduplication, restart recovery and monitoring. Qualify cross-device and app return with an actual mailbox. Link scanners must still be harmless. Tie payment, refund and participation messages to authoritative state. The on-screen summary is informational. Accounting receipts, durable notifications and the outbox remain open.

## MobilePay in Denmark

The provider announces the Denmark and Finland name change to Vipps on **12 January 2027**. The app and blue color continue. Keep MobilePay in Danish and English until the effective change. Recheck and replace approved presentation centrally in `core/payment.ts`, review the organizer settings and any related copy, then retest. Never relabel stored provider identities. [Official transition guidance](https://developer.vippsmobilepay.com/docs/knowledge-base/brand-change/).

The selectable method uses the [official blue artwork](https://developer.vippsmobilepay.com/img/logos/mobilepay-blue.svg) unchanged, locally served alongside a generic Font Awesome card icon. Both methods have equal prominence. LIGA CUP uses its own neutral **Betal nu / Pay now** action. A provider-branded button would require the official component or approved artwork, correct language and flow, comparable size and unaltered presentation. Never use such a button to pretend a simulation launches an app. [Brand guidance](https://developer.vippsmobilepay.com/docs/knowledge-base/design-guidelines/) and [button requirements](https://developer.vippsmobilepay.com/docs/buttons-and-widgets/buttons/).

Current payment hosts include `pay.mobilepay.dk`, `pay.mobilepay.fi` and `pay.vipps.no`. The current MT redirect allowlist remains `pay-mt.mobilepay.dk`, `pay-mt.mobilepay.fi` and `pay-mt.vipps.no`. Planned `pay.vipps.dk` and `pay.vipps.fi` do not establish future MT hosts. Reverify published hosts before changing either validator. Open the returned HTTPS URL in the top-level browser. Leave app switching to the operating system. Avoid embedded webviews, framing, app probing and constructed deep links. A return may use a different browser. [Official servers](https://developer.vippsmobilepay.com/docs/knowledge-base/servers/) and [landing page restrictions](https://developer.vippsmobilepay.com/docs/knowledge-base/landing-page/).

## Schema and release

SQLite `20261227153952_UnifiedCheckout` and MySQL `20261227153946_UnifiedCheckout` independently add two tables. `RegistrationConfirmation` has one versioned setting per tournament. `CheckoutRecovery` is keyed by enrollment. Neither migration backfills payment or participation data. Tournament deletion still blocks on registration history and removes the setting only for a deletable tournament.

The protected release workflow expects the accepted SharedPayments baseline and exactly this pending MySQL migration. Preserve the change-aware plan, approved maintenance window, encrypted backup, isolated restore, exact history, schema and row-inventory checks, installation checks and durable recovery procedures. Restore a matching database and file pair if necessary. Never downgrade a populated payment store. All rehearsal here was local.

## Validation

### R1 local checks

| Suite | Result |
| --- | --- |
| .NET 10 Release build and portable tests | Build passed with zero warnings and errors. 309 passed, 11 skipped, zero failures with `LegacyImport!=true`. The skips cover nine database-specific cases, the optional load benchmark and external Stripe smoke. |
| MySQL 8.4 registration integration | 127 passed, zero skipped or failed in a disposable local database. Filtered to database integration cases in RegistrationTests, excluding SQLite-only and legacy import cases. The temporary container and network were removed. |
| Angular | 83 tests passed, zero skipped. Development and production builds passed. |
| Edge checkout and registration | Passed on Edge 159.0.4402.78 with both languages. No page errors or external requests. The three-window owner preview also passed headless verification. |
| Other Edge journeys | Accounts, verification, reset, free receipts, mixed teams, offers and expiry passed. Registration and receipt checks passed with 29 captures. Organizer tests passed with 227 entries, 20 categories and 13 captures, including transfer, history and independent anonymous offer decisions. Simulator authorization, capture and owner refunds passed. Local Stripe and Vipps HTTP fixtures passed redirect, invalid URL, reload, cancellation and original-tab return checks. |
| Local evidence | 29 scenes and 126 real captures. The 320 px offline viewer loaded every image in both languages with matching links and dimensions and no horizontal overflow. |
| Migration integrity | No changes under `LigaCup.Infrastructure` from `b89e84d`. Both migration IDs and the model snapshots are unchanged. No schema or ledger additions. |

The [backend tests](../../LigaCup.Domain.Tests/UnifiedCheckoutTests.cs) cover changes in quote eligibility, owner access and version conflicts, duplicate settlement, confirmation timing, late payment, refunds and guest access. [Payment tests](../../LigaCup.Domain.Tests/PaymentTests.cs) follow the waiting price through an offer and acceptance. The [browser replay](../../scripts/review-liga6b3.py) checks free, offline, waiting, mixed and payable reviews. It forces a change in capacity before submission, requires renewed consent and drops the first successful response. Retrying with the same key leaves one entry. The mixed example charges DKK 757.25 now and excludes the DKK 400 waiting fee. A separate payment leaves EUR 50 due after DKK 350 settles.

The replay checks 320, 360, 390, 768, 1366 and 1920 px, plus 900, 1024 and 1200 px on organizer screens. Checks cover wrapping and focus across wizard steps, target sizes, overflow, one order, keyboard disclosure and its accessible relationship, status refresh while open, method selection, countdown, delayed and interrupted responses, cancellation, failure, expiry, recovery, confirmation and refunds. Screen-reader speech, physical phones, app switching and a formal accessibility audit remain unverified. Hosted environments and external providers were outside this run. Package, restore and release checks below belong to the baseline.

**Failures and corrections.** An initial restricted backend build exited without compiler diagnostics. A concurrent development rebuild also exited during compilation. Separate builds completed successfully. The public registration regression caught clipping of the longest category price at 320 px. The account replay caught a missing zero total on free receipts and missing historical pricing between offer expiry and capacity reconciliation. The picker now wraps the unit separately and both prices are retained. The organizer fixture timed out opening the 20-category list in five seconds under load. It passed with a 15-second listing wait. The free-line assertion now targets the individual price separately from the total.

### Original LIGA6B3 results at `b89e84d`

Results are split by suite and overlap. Do not add them together.

| Local check | Result |
| --- | --- |
| Release build and portable backend | No compiler warnings or errors. 308 passed, 11 skipped, no failures. Retired legacy import excluded under the CI filter. |
| MySQL 8.4 | 185 integration checks passed, zero skipped. A separate seven-case rerun included the final empty-tournament deletion safeguard. |
| Migration and recovery | Five migration checks and 11 recovery checks passed, including native dump and canonical restore. |
| Full local package | Manifest and archive verification passed. 40 release checks passed. The one skip was the container-only restore, separately exercised in the recovery suite. Both target simulations used local files. |
| Angular | 82 passed, zero skipped. Development and production builds passed. |
| EF and workflow | Both contexts report no pending model changes. Actionlint passed. |
| Dependencies | No production npm or transitive NuGet findings. The reviewed development-only npm baseline still contains 10 moderate and one high finding. |
| Browser | Edge 159.0.4402.78 verified 21 screens, two languages, six widths and 84 gallery captures. All 84 decoded in the offline viewer. The owner preview seed passed headless verification. |

[Backend scenarios](../../LigaCup.Domain.Tests/UnifiedCheckoutTests.cs) include a populated paid upgrade, persisted manual and automatic policies, mixed currencies, duplicate commands, restart, closure, cancellation, hold preservation and concurrent guest exchange. [Shared regression tests](../../LigaCup.Domain.Tests/PaymentTests.cs) exercise isolation, reassignment, refunds and participant access. [Browser replay](../../scripts/review-liga6b3.py) also checks an earlier unenrolled fee, a free registration, the two selected simulation methods, delayed and interrupted responses, a fresh guest device, a scanner, consumed proof, filter behavior and partial and full refunds.

The portable skips cover nine database-specific cases, the optional load benchmark and the external Stripe smoke test. Separate browser regressions exercised both payment-return HTTP fixtures, unsafe URL rejection, simulator authorization and refunds, accounts, verification, reset, discovery and the 227-entry organizer workspace including transfer, history and anonymous offer decisions. Synthetic simulator results cannot establish Stripe or MT acceptance.

The responsive suite checked 320, 360, 390, 768, 1366 and 1920 px for document overflow and dialog fit. The organizer table also includes 900, 1024 and 1200 px. It verified visible radio focus, arrow-key choice, checkout target heights of at least 44 px, status announcements in the DOM, timer reload, keyboard dismissal, back navigation and no duplicate registration after recovery. Text accompanies status colors. Calculated palette contrast is 11.27 to 1 for the primary action, 7.26 to 1 or higher for the checkout status badges and 5.14 to 1 for the blue focus outline against the page. Screen-reader speech, physical phone app switching, independent contrast certification and a formal accessibility audit remain unverified.

#### Issues encountered in the original LIGA6B3 verification

- The initial sandboxed run had 23 failures, including Windows Data Protection access. With the normal test host permissions, three failures remained in isolated route binding. Explicit service binding corrected them. Both subsequent full portable passes were green.
- The first visual run found a non-wrapping organizer setting at 320 px. Desktop inspection also caught mid-word table wrapping. The responsive layout now uses the space available inside the organizer panel. The browser scripts wait for tournament navigation before going Back and use the current manual registration, expandable section and offer status controls.
- An optional attempt to pipe a complete EF SQL export into the MySQL client failed at the earlier IndependentTournamentContacts updates, which lack statement delimiters in that concatenated export. Historical migrations were left untouched. Using the normal EF runner in a fresh disposable database, the accepted prefix upgraded to exactly the new head, existing rows matched, both new tables started empty and the rehearsal verified 34 indexes, 15 restricted foreign keys and seven enforced checks. Use the supported runner for migration.

## Open launch requirements

- [Stripe](LIGA6B1-stripe.md#deferred-stripe-acceptance) still requires actual public signed event delivery, gated hosted return in a separately approved setup, signed-in and manual sandbox acceptance, eligible wallets, natural expiration and late payment after capacity reassignment.
- [Direct Vipps MobilePay](LIGA6B2-vipps.md#external-acceptance-checklist) still requires authorized Danish MT access, actual creation, app approval, authorization, capture, cancellation, natural expiry, refunds, public webhooks, app and cross-browser return, authoritative external reconciliation and approved capture timing.
- [Shared launch gates](../backlog.md#payment-milestone-acceptance-criteria) include scheduled reconciliation independent of users, durable messages and receipts, discrepancy resolution and human-readable organizer refund entry in LIGA6D. Existing advanced owner test refunds still use minor units. Agree payment and reservation deadlines, cancellation, refunds and adjustment authority. Complete merchant onboarding, privacy, accounting, retention, incident and recovery review. Require validated isolated live configuration and explicit production approval.
