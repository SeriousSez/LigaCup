# LIGA5-R2A · Final organizer usability refinements

15 December 2026 · Local owner review

## What changed

**Hold** now puts single entry, bulk entry and registration import above the team list. The compact form focuses the team name and accepts Enter. Import stays disabled when registration management is unavailable. The occupied and available figures use the same category, reservations and waiting-list priority as team entry. The roster count can differ from occupied places before registrations are transferred. Only organization members with edit permission receive these capacity figures.

**Puljer og format** shows how to enable automatic allocation, previews group sizes and hides the unassigned card whenever it is empty. The selector still allows manual reassignment. **Generer kampprogram** opens the schedule settings from the groups page. The primary button on the schedule page generates the matches. Replacement stays behind the existing confirmation when matches exist.

Danish and English labels distinguish participating teams from registrations. Bulk feedback uses the saved count returned by the API. Manual review and confirmation show the total participation fee for allocated places. Waiting-list amounts are conditional. Manual registration records no payment and sends no email.

## Edge screenshots

| Workflow | Evidence from the local application |
| --- | --- |
| Team entry and capacity | [Single team](LIGA5-R2A-screens/03-single.png) · [Mobile](LIGA5-R2A-screens/03-mobile.png) · [Eight added, nine occupied](LIGA5-R2A-screens/04-teams.png) |
| Groups | [Automatic allocation](LIGA5-R2A-screens/05-allocation.png) · [Three groups of three](LIGA5-R2A-screens/05-groups.png) |
| Schedule | [Generator](LIGA5-R2A-screens/06-generator.png) · [Nine generated matches](LIGA5-R2A-screens/06-schedule.png) |
| Registration | [Manual fee review](LIGA5-R2A-screens/11-quote.png) · [Transfer preview](LIGA5-R2A-screens/12-conversion.png) · [Conditional waiting-list fee](LIGA5-R2A-screens/19-mixed.png) |

## Local validation

- .NET and SQLite passed 206 tests. The portable run skipped 19 opt-in provider and benchmark tests. Checks included direct and linked teams, reservations, waiting-list priority, unlimited capacity, access restrictions, stale previews and fixture conflicts. No schema change or new migration.
- Frontend passed 57 of 57 tests, including rejected drafts, the API's saved count and a stale replacement flag on an empty schedule. Angular development and production builds passed locally.
- [Edge regression script](../../scripts/review-liga5-r2.py) passed A–D using disposable databases. A and B ran with public registration and offers off. A entered one team and imported eight names, moved a team out and back, and verified nine matches without simultaneous team or pitch conflicts. B reviewed 400 DKK plus 500 DKK, transferred two teams and verified two occupied places before and after transfer. C and D enabled public submission only on the disposable loopback API to verify mixed sources, waiting-list wording and category navigation. English and Danish labels and desktop, tablet and mobile layouts were checked.
- To reproduce, build the Angular development app into `artifacts/liga5-r2a/web`, set `LIGACUP_REVIEW_API_DLL` to the local API DLL, then run `python scripts/review-liga5-r2.py` and `python scripts/review-liga5-r2.py --mixed` with Playwright and Edge available.

## Management-only staging review for Sezer

**Future owner approval required.** No staging settings were applied. Keep the existing staging gate, release verification, backups and migration checks. Confirm the approved release contains these changes and the staging schema has the matching MySQL migration history, including `20261215121836_FlexibleParticipation`. Use one newly created synthetic parent tournament with an active category and a configured fee. Exclude tournament 18 and all retained data.

The private staging API file `appsettings.Staging.json` needs **both** top-level sections below in the same change. The release string and numeric ID are placeholders. Replace them with the exact installed and approved release ID and the positive ID of the approved synthetic **parent tournament**. A category or competition ID will not grant access to the parent.

```json
{
  "StagingRegistration": {
    "Enabled": true,
    "ApprovedRelease": "<verified-installed-release-id>",
    "TournamentIds": [123456789]
  },
  "Registration": {
    "Public": false,
    "Offers": false
  }
}
```

**Do not run the existing staging opener as written.** [The current operation](../../scripts/release/staging_registration_ops.py) writes only the first section, checks an earlier migration range and expects public registration to become enabled. [The API](../../LigaCup.API/RegistrationLaunch.cs) defaults both omitted flags to true inside an approved window. A separately approved management-only operation must verify the combined configuration, including higher-priority overrides, and expect public registration to remain off. Preserve its identity, backup, rollback and file ownership checks.

1. Verify the environment is `Staging`, the allowed API host is `staging.api.ligacupfodbold.dk`, the only allowed web origin is `https://staging.ligacupfodbold.dk`, and the designated staging MySQL connection uses `VerifyFull`. Apply only the approved private settings and restart the staging API under the approved procedure. The launch policy is read at startup. Verify readiness, release and migration again. Keep payments, checkout, payment credentials and email delivery disabled.
2. Enter through the release-bound tester gate, then sign in as an organizer with edit rights in the same organization. Verify the public listing keeps `registrationEnabled` false where a listing is published. With tester access, public registration review, quote and submission, offer access and participant offer decisions must remain unavailable. Verify manual registration is unavailable for any other synthetic event. Stop and close the window on any mismatch.
3. In **Holdtilmeldinger → Opret manuel tilmelding**, enter synthetic contact details and two teams with 8 and 10 players at 50 DKK each. Check the 900 DKK fee on review and confirmation. Confirm places, then use **Hold → Hent fra tilmeldinger → Overfør til turnering**. Verify that two registered teams still occupy two places. No publication or open public calendar is required.
4. Close the approved window by restoring the prior private configuration, removing only the verified temporary settings owned by this operation. Restart the staging API, recheck readiness and confirm manual writes, public submissions and offer routes are closed. Keep the tester gate in place.

**Outstanding — hosted eight-hour tester expiry.** The real elapsed-time expiry check remains pending. Local tests do not establish that result.

No push, deployment, staging access, production changes or LIGA6A work occurred.
