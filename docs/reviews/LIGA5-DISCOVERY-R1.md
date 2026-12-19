# Tournament discovery and the filter drawer

## Why Bjæverskov disappeared

Edge 159 on the password-protected staging build `2bc1f55` reproduced the report on 19 December 2026. The GeoNames entry and the anonymous browser POST both used Odense at 55.39594, 10.38831. The browser sent 250 kilometres, page 1, size 12, nearest first and no other category, team, date, environment or text criteria. Country limits the autocomplete, never the tournament set.

| Search on the original site | Total | Observed result |
| --- | ---: | --- |
| Upcoming, Odense, no limit | 2 | Both distances null |
| Upcoming, Odense, 250 km | 0 | Neither venue had a point |
| All periods, Odense, no limit / 250 km | 2 / 0 | Same two records |
| All periods, Bjæverskov venue search without location / with 250 km | 1 / 0 | Tournament 18, category 63 |

Both Bjæverskov Stadion and Coop idrætsanlæg exposed an address and a place ID with null latitude and longitude. The public map projection only retains the ID when there is no address override. Neither category linked to a different published competition. The original organizer place confirmation deliberately sets the two coordinates to null. A place ID can position a consented browser map, but the server needs a point in the saved tournament version. The owner's original session is unknown. No other filter was needed to reproduce this result.

[Server discovery](../../LigaCup.API/Endpoints/Discovery.cs) already uses unrounded great-circle distances, applies the radius to each matching category before paging, and sorts ties by date and ID. Missing and invalid points stay available without a radius, with no distance label. The correction explains this exclusion and shows how to repair the source. It leaves the calculation and retained records intact.

### Correcting a venue

Open the tournament’s **Venue and pitches** section. Check the version warning and the public address override. Only remove an override if the venue really is the correct site. Edit the venue, choose **Position marker**, drag the marker to the verified entrance, check the coordinates confirmation and save. Use the updated venue version for the relevant tournament and save the tournament. The venue library and previously selected snapshots are independent. Check a linked category's own published venue as well. A city centre is unsuitable as an exact venue pin.

## Browsing behavior

* Upcoming, date order and page one are the defaults. Period and search apply immediately. Opening the reusable [drawer](../../ligacup-web/src/app/shared/drawer.ts) copies the applied state. Reset clears the drawer controls while preserving the toolbar search and period. Escape, backdrop and Close discard pending edits. Show applies them. Clear all restores the defaults. Browse all explicitly selects All.
* The modal uses a native dialog, a scrollable middle region, fixed actions and a configurable width. Select menus measure space inside the scrollable region. The calendar expands inline. The directory alone gets the wider container. Card rows use CSS subgrid, including the price and action area.
* Preview requests use the same discovery POST with page one and size one. The footer reads the server total. Switching requests cancels the previous timer or subscription. Unknown counts have a plain action label. Errors in the main request have a retry action.
* Team changes replace the sports filters, country and origin and remove any radius, including a manual one. Date, registration availability, environment, period and search are independent. Restore reapplies the team preferences. Choosing no team clears inherited dimensions. Changing the origin resets distance and selects nearest first for a resolved point. Removing it restores date order. No filter edits a team or controls registration eligibility.
* Angular holds the latest applied state in memory for the current identity. Routing to details and returning preserves page, team, sort and filters. A fresh document starts from defaults or an explicit public `view` link. No history or persistent storage contains the team, coordinates or profile. Identity changes reset the search.
* The same [autocomplete](../../ligacup-web/src/app/shared/club-location.ts) serves optional club locations and discovery. It searches the existing country catalogue, including slash-separated aliases and Danish spellings. Only selection supplies coordinates. Google predictions supplement local results after consent and typing. An isolated iframe owns the SDK and session. The field checks the returned country and point, ignores stale replies and drops the SDK on withdrawal or completion. Only a place ID and independent club label persist for Google selections. Saved places can be resolved on demand. See the [Places data interface](https://developers.google.com/maps/documentation/javascript/place-autocomplete-data) and [attribution guidance](https://developers.google.com/maps/documentation/javascript/policies).

## Repeatable checks

The [Edge journey](../../scripts/review-liga5-discovery.py) uses a disposable loopback database, synthetic participants, 14 published fixtures and a simulated provider. Build the Release API and development web output into `artifacts/discovery/web`, then run the script with Python Playwright and Edge installed. It exercises Danish and English at 1920, 1440, 1024, 820, 390 and 320 CSS pixels. It also checks focus, cancellation, live totals, stale replies, profile overrides, language, pagination, back, forward, refresh, request failure and provider fallback. The simulation does not establish live provider availability.

[Backend tests](../../LigaCup.Domain.Tests/DiscoveryTests.cs) include a place-ID-only snapshot, a valid in-range point, an out-of-range point, a radius boundary smaller than the display precision, category-linked sites, address overrides and deterministic paging. [Frontend tests](../../ligacup-web/tests/discovery.test.ts) exercise the catalogue, filter transformations and privacy of the request body.

There is no new database migration or API schema. The change-aware planner includes Angular HTTP clients in the compatibility fingerprint. A changed fingerprint requires a coordinated API and web release even if the server filtering implementation is unchanged.
