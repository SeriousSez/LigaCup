# LIGA5-R2B · Indoor, outdoor and mixed football

15 December 2026 · Local review on `codex/liga5-r2` from `fa0056e`

**Ready for local review. Hosted work remains on hold.** The five-step wizard, dedicated management pages, existing sidebar, registration controls and sporting settings remain in place. All browser fixtures used synthetic data on loopback. [Review the saved matches and rejection response](LIGA5-R2B-screens/schedules.json).

## Organizer workflow and Edge evidence

| Area | Observed behavior in Microsoft Edge 159.0.4402.55 |
| --- | --- |
| [Venue](LIGA5-R2B-screens/01-venue.png) · [Halls](LIGA5-R2B-screens/02-halls.png) · [Mobile](LIGA5-R2B-screens/03-mobile.png) | One mixed venue has G and A outdoors and H1 and H2 indoors. H2 has artificial grass. Each facility retains its own code, name, optional format and active flag. Venue edits create another version. A saved event changes versions only through explicit selection. |
| [Step 1](LIGA5-R2B-screens/04-wizard.png) · [Dedicated editor](LIGA5-R2B-screens/07-tournament.png) | Select active pitches and halls and set tournament defaults. A new draft follows the selected facilities when every selected environment is known. A deliberate selection, including unspecified, takes precedence. Saved tournaments keep their settings. Venue names, dates, formats and history never supply classifications. |
| [Step 2 and category editor](LIGA5-R2B-screens/05-category.png) · [Mobile](LIGA5-R2B-screens/06-category-mobile.png) | Environment and surface choices inherit independently. Clear inheritance to override, including an explicit unrestricted choice. Surface preferences are informational and labelled as preferences. A strict requirement accepts any one of the checked surfaces. |
| [Indoor filter](LIGA5-R2B-screens/12-indoor-filter.png) · [Outdoor](LIGA5-R2B-screens/13-outdoor-filter.png) · [Mixed](LIGA5-R2B-screens/14-mixed-filter.png) · [English mobile](LIGA5-R2B-screens/15-filter-en.png) | Four upcoming events appeared without a filter. Indoor and outdoor each returned two, including Fjordby Cup. Mixed returned only Fjordby Cup. The unclassified Park Cup remained visible without a filter. |
| [Public categories in Danish](LIGA5-R2B-screens/17-public.png) · [English mobile](LIGA5-R2B-screens/16-public-en.png) | U9 plays indoor 4v4, U11 plays outdoor 7v7 on artificial grass and U13 inherits mixed 5v5. Fees, capacity and registration availability remain separate. |

**Directory policy for review.** Public summaries use effective active categories. A mixed category or a combination of indoor and outdoor categories produces a mixed event. One known environment plus unknown categories leaves the event summary unclassified. Indoor and outdoor filters require a matching or mixed category satisfying the other selected category filters. Mixed filters the event as a whole. Cards show common surface terms only when all visible categories agree. Without visible categories, the event environment applies.

**Football and futsal.** [The category presets](../../ligacup-web/src/app/core/organizer.ts) now include 4v4 alongside 3v3, 5v5, 7v7, 8v8 and 11v11. Custom playing formats remain available. `ParticipationOffering.PlayingFormat` describes team size or a custom format. [Tournament.Format](../../LigaCup.Domain/Entities/Entities.cs) controls the competition structure. Periods, duration, breaks, group and knockout settings and authored rules remain independent. Future futsal support could use a separate, explicitly chosen discipline on the competition and optional rule presets with organizer confirmation. Indoor selection changes none of these rules.

## Scheduling evidence

The [Edge rehearsal](../../scripts/review-liga5-r2b.py) created the venue and mixed wizard draft through the UI and used the local API for supporting setup, individual team entry, group allocation and fixture checks. Each group had four teams and six games. The checks compared every pair of overlapping matches across the event, including the five-minute interval after each ten-minute match.

| Scenario | Evidence |
| --- | --- |
| A · [Vinterbold](LIGA5-R2B-screens/08-indoor.png) | Six 5v5 matches used H1 and H2. Both the sports floor and indoor artificial grass were eligible. |
| B · [Engby Cup](LIGA5-R2B-screens/09-outdoor.png) · [Manual edit](LIGA5-R2B-screens/18-manual.png) | Six matches used A. Moving a match to natural grass G returned HTTP 400. Moving it to a free time on A returned 200. The manual picker disabled G. |
| C · [Fjordby Cup](LIGA5-R2B-screens/10-mixed.png) | Eighteen games across three categories. U9 used only H1/H2, U11 used only A and U13 used G, H1 and H2 around existing bookings. No team or pitch conflicts. |
| D · [Skovby Cup](LIGA5-R2B-screens/11-rejected.png) | With only G and A selected, generation for an indoor category returned HTTP 400 with a facility selection instruction. Zero matches were written. |
| [Changing conditions](LIGA5-R2B-screens/19-review.png) | Changing Engby Cup to require natural grass flagged all six fixtures. The API returned the same match objects as before the edit. The rehearsal then restored the artificial grass requirement. |

[Eligibility](../../LigaCup.ApplicationService/Services/TournamentPitches.cs) uses the selected, active facilities in the pinned snapshot. A specific environment or required surface needs positive verification. An unspecified field cannot prove a strict requirement. Mixed permits either environment. Unrestricted historical scheduling retains numbered slots when there is no configured pitch inventory. Unscheduled placeholders remain possible. Numbers always refer to the full tournament selection, including when a category can use only a subset. For categories sharing a competition in a plan, all applicable requirements must hold. Existing fixtures remain in place. Organizers can review and reassign them explicitly. Single and bulk edits, time-only changes and automatic generation share the server checks. [Occupancy](../../LigaCup.Domain/Scheduling/FixtureSchedule.cs) includes periods, breaks and the inter-match interval.

## Migrations and recovery

| Provider | Previous migration | New migration |
| --- | --- | --- |
| MySQL 8.4 hosting | `20261215121836_FlexibleParticipation` | [20261215133607_PlayingConditions](../../LigaCup.Infrastructure/Migrations/MySql/20261215133607_PlayingConditions.cs) |
| SQLite development and tests | `20261215121822_FlexibleParticipation` | [20261215133604_PlayingConditions](../../LigaCup.Infrastructure/Migrations/20261215133604_PlayingConditions.cs) |

Both migrations add three columns each to `Listings` and `ParticipationOffering`. On a listing, `Environment` and `Surfaces` default to zero. On a category, null inherits and zero explicitly clears. `RequireSurface` defaults to false and follows the parent when surfaces inherit. The API validates individual surface values and disallows an empty strict requirement. The stored mask uses natural grass 1, artificial grass 2, sports floor 4 and other 8. Environment values are unspecified 0, indoor 1, outdoor 2 and mixed 3. Individual pitches cannot be mixed or have a combination of surfaces. [Venue JSON](../../LigaCup.Domain/Entities/OrganizationVenue.cs) reads absent fields as unspecified. The migration leaves existing snapshots untouched and performs no classification backfill.

**Scenario E.** A native MySQL 8.4.10 dump of a populated synthetic R2A schema was restored to an independent schema and upgraded there. The source stayed at R2A. [The recovery test](../../LigaCup.Domain.Tests/MigrationTests.cs) and [shared assertions](../../LigaCup.Domain.Tests/PlayingConditionsTests.cs) checked publication, ID, slug, organization, exact venue JSON, category, linked sporting team, group, manual registration, 8 × 50 DKK pricing, the finished 3–1 result and repeat generation without duplication. The same assertions ran on an isolated SQLite backup. A separate copy of the existing local development database upgraded from OrganizationFoundation. All prior columns compared equal for two tournaments, 17 teams, four players, two groups and 52 matches. SQLite integrity and foreign-key checks passed. No source database or prior backup was replaced.

Before any hosted migration, freeze writes and retain a verified native MySQL backup, media, private configuration and previous release. Rehearse restore and upgrade on an independent MySQL instance. Compare migration history and business data before allowing writes. A partial DDL failure requires inspection and recovery from the verified backup. A downgrade drops the six new columns and cannot recover entered conditions. Restore the matching application and database together and reconcile any writes that followed the backup.

## Local validation

- Release .NET and SQLite passed 213 tests with 20 opt-in provider, recovery or benchmark cases skipped. Both Angular builds passed. Frontend tests passed 60/60, including [environment filters, inheritance and localization](../../ligacup-web/tests/playing-conditions.test.ts).
- MySQL 8.4.10 on loopback with TLS passed the final Release selection, 11/11. This includes provider-backed HTTP journeys, negative cases, a populated native dump and restore, readiness and exact migration history, plus shared domain and SQLite checks. A broader serial regression run on the development build passed 100/100 tests with legacy import scenarios excluded. The runs overlap. The Release selection includes the final parallel-start check and dedicated tournament cases.
- To repeat the Release selection, use a disposable loopback test server via `LocalMySqlDatabase`, set `LIGACUP_TEST_MYSQL=1`, the test port and password, and `LIGACUP_TEST_MYSQL_BIN` to the local client directory. Run the following from the repository root.

```powershell
dotnet test LigaCup.Domain.Tests -c Release --filter "FullyQualifiedName~PlayingConditions|FullyQualifiedName~PlannedMatchEditsProtectSharedPitchTeamDurationAndBreak|FullyQualifiedName~ResumableEventPinsVenueAndResolvesDefaultsWithoutChangingExplicitTerms|FullyQualifiedName~ReadinessChecksConnectedDatabaseTlsAndExactMigrationHistory" -- xUnit.ParallelizeTestCollections=false
```

- The [R2A Edge regression](../../scripts/review-liga5-r2.py) passed A–D, covering address-only venues, manual teams, allocation, fixtures, edits, live results, manual fees, registration conversion, waiting lists, navigation and responsive layouts. The existing mixed-source test enabled public submission only on a temporary local API. Offers remained off. R2B ran with both switches off. Live Google Maps autocomplete was not exercised with a service key.
- Reproduce the browser checks with a development Angular build under `artifacts/liga5-r2b/web/browser`, Playwright for Python, Edge and a built API. Set `LIGACUP_REVIEW_API_DLL` and `LIGACUP_REVIEW_WEB_DIST` to those local build paths. Run `python scripts/review-liga5-r2b.py`. For R2A, set `LIGACUP_REVIEW_SCREENS` to a separate local directory and run `python scripts/review-liga5-r2.py` with and without `--mixed`.

**CI issue for owner review.** A first broad MySQL run encountered four legacy SQLite import failures on the additional listing and offering columns before parallel tests stalled on the EF migration lock. The provider checks were rerun serially with legacy import scenarios excluded. Further SQLite-to-MySQL compatibility work is out of scope. The importer and [existing CI requirements](../../.github/workflows/ci.yml) are unchanged. The current workflow still invokes historical imports. Decide how to retire that legacy acceptance requirement before relying on hosted CI. Preserve independent MySQL migration, restore, readiness and organization checks.

## Subsequent LIGA5-INT staging requirements

1. Obtain owner approval for the exact checkpoint, push, release, migration range and protected staging window. Confirm the installed release and actual migration prefix first. If staging still ends at `20261213034310_OrganizerRegistrationManagement`, rehearse FlexibleParticipation and PlayingConditions in order. The locally built ReleaseDb manifest ends at `20261215133607_PlayingConditions`. Stop on any unexpected prefix.
2. The [existing registration rehearsal](../../scripts/release/registration_rehearsal.py) covers an earlier range. Prepare an approved rehearsal for this range, including R2 pricing data, pinned venue JSON, registrations, links, fixtures, results and organization boundaries. Verify backups, rollback, artifact digests, exact staging hosts, approved web origin, staging-only MySQL identity and verified TLS. Never restore deliberately deleted events.
3. Keep the release-bound tester gate enabled. Leave the registration window closed, with public submissions, participant offers, payments and external delivery disabled. Use new synthetic events only. Any separate management-only window must follow the [R2A restrictions](LIGA5-R2A.md) with both public and offer flags explicitly false. Avoid the old public-registration opener.
4. Verify readiness, final history, data inventory, organization isolation, DA/EN public pages and manual and automatic scheduling before acceptance. **The real hosted eight-hour tester expiry remains outstanding.**

No push, deployment, hosted configuration change, production access or LIGA6A work occurred.
