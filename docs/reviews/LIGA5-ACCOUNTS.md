# LIGA5-ACCOUNTS · Local owner review

Based on `856ba30` on `feature/ligacup-2.0`. The checkpoint is local. Hosted signup remains disabled. No hosted database, deployment, DNS, mailbox, payment service or retained tournament was used in validation.

[Open the Edge gallery](LIGA5-ACCOUNTS-screens/index.html) · [Read the redacted browser results](LIGA5-ACCOUNTS-screens/evidence.json) · [Account design, operation and recovery](../participant-accounts.md)

## Review path

The gallery contains 94 full-page screenshots from Microsoft Edge 159.0.4402.55 with synthetic adult contacts, clubs and competitions. Each screen was captured in Danish and English at 1440 and 390 CSS pixels. Selected forms and workspaces also have 768 px captures. The script checked horizontal overflow down to 320 px.

| Workflow | Evidence |
| --- | --- |
| Public account | [Personal details](LIGA5-ACCOUNTS-screens/02-create-account-da-1440.jpg) · [Mobile](LIGA5-ACCOUNTS-screens/02-create-account-en-390.jpg) · [Mandatory team](LIGA5-ACCOUNTS-screens/03-create-team-da-768.jpg) · [Review](LIGA5-ACCOUNTS-screens/04-review-en-1440.jpg) |
| Email verification | [Check inbox](LIGA5-ACCOUNTS-screens/05-check-email-da-390.jpg) · [Verified](LIGA5-ACCOUNTS-screens/06-verified-en-1440.jpg). The harness followed the locally captured link, supplied the password and checked that no session was created. |
| Dashboard | [Overview](LIGA5-ACCOUNTS-screens/13-overview-da-1440.jpg) · [Registrations](LIGA5-ACCOUNTS-screens/14-registrations-en-390.jpg) · [Tournaments](LIGA5-ACCOUNTS-screens/15-tournaments-da-1440.jpg) · [Account settings](LIGA5-ACCOUNTS-screens/16-settings-en-390.jpg) |
| Team management | [Edit](LIGA5-ACCOUNTS-screens/07-edit-team-en-1440.jpg) · [Active and archived profiles](LIGA5-ACCOUNTS-screens/08-my-teams-da-390.jpg). Two additional profiles were created, one edited and another archived. |
| Registration | [Choose two teams](LIGA5-ACCOUNTS-screens/09-select-teams-da-1440.jpg) · [Contact](LIGA5-ACCOUNTS-screens/10-contact-en-390.jpg) · [Quote](LIGA5-ACCOUNTS-screens/11-fees-da-1440.jpg) · [Receipt](LIGA5-ACCOUNTS-screens/12-receipt-en-390.jpg). Adding a profile inline preserved the first selection. |
| Waiting list | [Conditional fee](LIGA5-ACCOUNTS-screens/19-waiting-price-en-390.jpg) · [Queue](LIGA5-ACCOUNTS-screens/20-waiting-list-da-1440.jpg) · [Offer](LIGA5-ACCOUNTS-screens/21-offer-en-1440.jpg). With two occupied places, the third team consented to waiting. Raising capacity to three made an offer. The participant accepted, then cancelled. Occupancy returned to two. |
| Organizer | [Existing account without teams](LIGA5-ACCOUNTS-screens/01-organizer-da-1440.jpg). A separate participant was assigned TournamentManager through the existing membership endpoint. That session opened both workspaces. |
| Credential recovery | [New password](LIGA5-ACCOUNTS-screens/17-reset-da-390.jpg) · [Completed](LIGA5-ACCOUNTS-screens/18-reset-complete-en-1440.jpg). The prior access token returned 401. The new password worked, an authenticated password change signed the user out, and confirming a new address in English retained both memberships. |

The browser exercised Tab, Enter, Escape, selector focus return, missing team validation and preservation of both steps when moving backwards. These are targeted accessibility checks. A screen-reader audit remains open.

## Historical and security evidence

The organizer confirmed Fjordby Grøn and converted it to a sporting team. The participant changed the profile name to Fjordby Lime. The harness compared the entire organizer detail before and after the edit, including history, and found it unchanged. Registration and competition names remained Fjordby Grøn, with eight players and a DKK 350 entry fee. No payment state was recorded.

[ParticipantTests](../../LigaCup.Domain.Tests/ParticipantTests.cs) covers the signup gate, concurrent signup and creation, verification and reset replay, expiry, email ownership, rate limits, session and refresh revocation, unauthorized membership and registration access, manager removal races, owner protection, duplicate category submission, a second category, historical snapshots and guest non-claiming. Manager access was provisioned directly in a test fixture. No invitation acceptance route exists.

## Local results

| Check | Observed outcome |
| --- | --- |
| .NET 10 solution, Release | Built with zero warnings and errors |
| Portable suite with legacy importer excluded | 229 passed, 10 conditional skips for separate provider runs |
| Disposable MySQL 8.4 integration | 115 passed on the first full integration pass. All seven participant cases passed again on the Release build, including two subsequent additions. Counts overlap. |
| Native MySQL migration and recovery | Five passed on both builds, including restored R2B to ParticipantAccounts |
| Recovery tooling | Ten passed with the independent network-isolated MySQL restore and canonical re-dump |
| Release protections | Nine local checks passed. Three checks requiring a packaged release candidate were skipped. ReleaseDb reported the expected 12-migration MySQL history. |
| Angular | 60 tests passed. Development and production builds succeeded. |
| Edge | Account journey, R2A A–D and R2B passed on disposable loopback infrastructure. R2A covered organizer entry, allocation, scheduling, conversion and mixed registration. R2B covered playing conditions and public displays. |

### Reproduction

Use the repository SDK, installed npm dependencies and Microsoft Edge. Use Python with Playwright available on its module path. From the repository root run the following in PowerShell.

```powershell
dotnet build LigaCup.slnx -c Release
dotnet test LigaCup.Domain.Tests -c Release --no-build --filter "LegacyImport!=true"
Push-Location ligacup-web
npm test
npm run build -- --configuration production
npm run build -- --configuration development --output-path ../artifacts/accounts/web
Pop-Location
$env:LIGACUP_REVIEW_API_DLL = (Resolve-Path 'LigaCup.API/bin/Release/net10.0/LigaCup.API.dll').Path
$env:LIGACUP_REVIEW_WEB_DIST = (Resolve-Path 'artifacts/accounts/web/browser').Path
python scripts/review-liga5-accounts.py
$env:LIGACUP_REVIEW_SCREENS = (Resolve-Path 'artifacts/accounts').Path + '\regression'
python scripts/review-liga5-r2.py
python scripts/review-liga5-r2.py --mixed
python scripts/review-liga5-r2b.py
```

The account harness uses loopback ports 42901 and 52901 and a temporary SQLite file. The temporary server root, captures and SQLite data are discarded after the test. The browser harness never needs SMTP credentials. The [CI integration job](../../.github/workflows/ci.yml) contains the disposable Compose setup, provider filters and independent backup checks.

## Owner decisions

- Decide guest registration availability separately. This checkpoint preserves the guest endpoints and the existing public registration switch.
- Confirm the owner and manager permissions, cancellation policy and whether to support formal birth-year rules beyond the organizer's current category descriptions.
- Approve sender identity, support procedures for legacy users without verified mailboxes, delivery monitoring and retention schedules. Approve a protected test delivery mechanism before hosted account verification.
- Review the [deployment safeguards and follow-ups](../participant-accounts.md). The hosted eight-hour tester-expiry check is still outstanding. Stop here for owner review before any push, staging activation, deployment or LIGA6A work.
