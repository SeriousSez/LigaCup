# LIGA4-R2B final organizer usability refinement

12 December 2026 · Local owner review · `codex/liga4-r2`

The organizer can search for a venue or street, verify its address, move the entrance marker and reuse the saved venue in another tournament. Each tournament controls its own public location map. The exact private preview and published listing share the same location component and data projection. [Browser gallery](../../artifacts/liga4-r2b/index.html)

## Owner walkthrough

1. In the signed-in Edge window, open **Nyt spillested / New venue**. Search by venue name or street, choose a suggestion and check the filled fields against the club’s records. Confirm the details, drag the marker to the entrance and save. Manual entry remains available from the same form. **Advanced** holds the optional custom directions URL.
2. Add two pitches. Open settings on one and select a playing format, enter a description or change its active state. Use **Flyt op / Move up** to reorder. Existing custom formats remain editable. A tournament can reuse the venue version, pitches and parking instructions.
3. In the practical-information step, inspect the default public contacts. Adjust the checked addresses to select a tournament-specific set. Owners can configure an existing organization address or add a new one inline. Editing contact settings keeps the current tournament draft in place.
4. Toggle **Vis kort på stævnesiden / Show map on tournament page** in the first step. Open private preview, then publish. The address opens directions in either state. With the option enabled, a visitor can load the map and see the entrance marker. Parking artwork has its own link. Compare a one-category event with a multi-category event to see the card widths.

## Google Maps verification

A genuine Microsoft Edge session on `http://127.0.0.1:42162` typed a Copenhagen venue name and a street address into the Google autocomplete widget. Both selections filled address fields. The test independently supplied Parken’s published details, dragged an actual Google advanced marker and checked the saved Place ID and organizer-chosen coordinates. A second venue resolved from a manually typed address. Both an authenticated preview and an anonymous published page showed a marker after the visitor loaded the map. The two featured screenshots retain Google's on-screen attribution. [Live search](../../artifacts/liga4-r2b/32-live-search.png) · [Moved marker](../../artifacts/liga4-r2b/33-live-marker.png) · [Parken’s contact address](https://www.parkenstadion.dk/kontakt)

The owner’s Google Cloud screenshot showed **Websites** selected. The six entries were `http://127.0.0.1:4200/*`, `http://127.0.0.1:42162/*`, `http://localhost:4200/*`, `https://ligacupfodbold.dk/*`, `https://www.ligacupfodbold.dk/*` and `https://staging.ligacupfodbold.dk/*`. The nine selected APIs were Maps JavaScript API, Places API (New), Routes API, Maps Embed API, Maps Elevation API, Address Validation API, Directions API, Places UI Kit and Roads API. R2B uses the first two. Manual-address lookup uses Places text search and requests only the location. The directions action opens a Google Maps URL. The hosted origins were reviewed from the screenshot. The end-to-end Google exercise ran on loopback. [Google API security guidance](https://developers.google.com/maps/api-security-best-practices) · [Places text search](https://developers.google.com/maps/documentation/javascript/place-search)

Google’s widget supplies dropdown attribution. Search predictions stay inside the widget. Selected Places fields remain in a temporary editor object until the organizer independently checks the reusable facts against club records. Cancel discards that object. The organizer’s confirmed name and address and the Place ID can then travel with the saved venue version. An untouched Google location is resolved live when needed. A completed organizer drag supplies the coordinates stored for the entrance. Changing an address manually clears the old pin. The search widget and marker occupy separate modes. Visitor pages request Google Maps only after the load action, which explains the IP-address disclosure. [Places storage and attribution policy](https://developers.google.com/maps/documentation/places/web-service/policies) · [EEA Places guidance](https://developers.google.com/maps/comms/eea/places) · [Place IDs](https://developers.google.com/maps/documentation/places/web-service/place-id)

The staging workflow reads `GOOGLE_MAPS_STAGING_API_KEY` with `GOOGLE_MAPS_API_KEY` as its fallback. The staging overlay writes the browser setting at runtime. The local review serves the ignored configuration through a same-origin, no-store endpoint. The build excludes runtime and local Maps configuration. [Workflow](../../.github/workflows/release.yml) · [Staging overlay](../../scripts/release/deploy.py) · [Angular build configuration](../../ligacup-web/angular.json)

## Persistence and recovery

SQLite migration `20261212204051_TournamentVenueMap` and MySQL migration `20261212204102_TournamentVenueMap` add the required `Listings.ShowVenueMap` boolean with a false default. Existing events keep their clickable location. Older callers can omit the preference on update. A previous organizer snapshot can be upgraded in memory during SQLite-to-MySQL import.

Downgrading drops the map preference. Reapplying the migration initializes it to false. The populated rollback test checks the pinned venue version, street and wizard step. The previous-organizer backup test covers dry run, import and verification while comparing the original backup digest. Native MySQL recovery also exercises dump, restore and canonical redump. [SQLite migration](../../LigaCup.Infrastructure/Migrations/20261212204051_TournamentVenueMap.cs) · [MySQL migration](../../LigaCup.Infrastructure/Migrations/MySql/20261212204102_TournamentVenueMap.cs) · [Organizer recovery checks](../../LigaCup.Domain.Tests/OrganizerPlanningTests.cs) · [Historical backup checks](../../LigaCup.Domain.Tests/OrganizationMigrationTests.cs)

## Validation

| Check | Result |
| --- | --- |
| Release build of the .NET solution | Passed with zero warnings and zero errors |
| Full backend suite with MySQL 8.4 enabled | 169 passed, including authorization, organization scope, scheduling, persistence and publication |
| SQLite run | 157 passed. 12 checks require the disposable MySQL or recovery configuration |
| Dedicated MySQL integration run | 50 passed |
| Dedicated migration run | 8 passed |
| Native recovery | 2 passed |
| Frontend | 50 passed. Production and development builds passed |
| Desktop and mobile Edge | 108 Danish and English viewport checks across six widths from 360 to 1920 px. 33 linked captures verified |
| Credential-free local candidate | 10 release checks passed. Verified the actual local key was absent from the staged implementation, both browser builds, local review logs and all three candidate archives |

The local candidate manifest SHA-256 is `013e0e08e301f83e24061911edf89900f8fa338bad56bd009effefe27466ac4c`. The scoped provider and migration runs repeat cases from the full suite. [Candidate manifest](../../artifacts/liga4-r2b/candidate-faa5b2c9/manifest.json)

The browser journey covered manual creation, venue reuse, multiple pitches with different settings panels open, an existing address made eligible, adding a new address without losing wizard edits, explicit and default public contacts, privacy before map load, missing-key recovery, directions to the dragged pin, map toggling across previews and publications, single and multiple category cards, category independence, scheduling and conflict feedback. Administration form grids also use top alignment for their children. [Mobile pitch editor](../../artifacts/liga4-r2b/29-mobile-pitches.png) · [Contact selection](../../artifacts/liga4-r2b/30-contact-selection.png) · [Single category](../../artifacts/liga4-r2b/31-single-category.png)

## Handoff

Implementation checkpoint `faa5b2c9ba1396b9e49b5e38a6a4f2bb997584fa` follows R2A checkpoint `e300278f`. The review uses disposable local data and an isolated Edge profile. Closing the review tab ends the session. Owner acceptance remains open. Hosted deployment and production enablement require separate authorization. [Local review](http://127.0.0.1:42162/admin/org/create)
