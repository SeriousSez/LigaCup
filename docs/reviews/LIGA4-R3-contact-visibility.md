# LIGA4-R3 contact visibility

LIGA4-R3 builds on LIGA2C `18956e5e213275d221227c9bd506f55a90b6e299`. The two milestones have separate local candidates. The R3 package records its commit, migration history and archive checksums. [Local release manifest](../../artifacts/liga4-r3/candidate/manifest.json)

## Organization and tournament settings

An owner can use one email record for the general website, tournaments, both, or neither. Active and confirmed status gate both public channels. The primary website contact appears first on the general site. Several eligible addresses can be organization defaults. The purpose field remains independent of these settings.

A new tournament inherits the current defaults. Changing its checked addresses saves a tournament-specific selection. The heading identifies which mode is active, and **Restore organization defaults** returns the tournament to inheritance. An explicit assignment that becomes ineligible disappears from the public tournament without substituting a different address. The owner’s address editor remains permission-protected. The tournament directory serves no email addresses in its collection payload.

## Browser review

The existing general Contact navigation opens the homepage contact section at `/#contact`. Edge exercised both entry points, the organization editor, a new wizard, a saved private draft, the existing tournament editor, a published tournament and a results-only tournament. All records used synthetic addresses.

| Surface | Observed result |
| --- | --- |
| Homepage and general Contact destination | Only `office@example.test` is listed. [General website](liga4-r3-screens/website-da.png) |
| Organization settings | `teams@example.test` is eligible for tournaments with general website visibility off. [Owner settings](liga4-r3-screens/organization-en.png) |
| Practical information | Both addresses are available. A new tournament inherits the office default. A draft selecting only the tournament desk retained its override after reloading. [Danish mobile wizard](liga4-r3-screens/wizard-da.png) |
| Existing tournament editor | Restoring defaults selected the office. Choosing only the desk saved a tournament-specific override. [English tournament editor](liga4-r3-screens/editor-en.png) |
| Published tournament | Only `teams@example.test` appears. The results-only event using organization defaults displays the office. The directory response contains no desk address. [Tournament contact section](liga4-r3-screens/tournament-da.png) |
| Anonymous access | The draft detail API returned 404 and the organizer contact-options endpoint returned 401. |

## Schema and verification

Two booleans on the existing contact entity record tournament eligibility and default selection. The existing website and primary flags, confirmation status, purposes and assignment table are reused. The backfill transfers the former selection rule to the two tournament flags for previously public General and Tournament contacts. Only addresses previously eligible for the general website keep its visibility flag. Existing assignments and record IDs carry forward. Downgrading maps the flags conservatively where the old schema cannot express the new choices.

| Provider | New local migration |
| --- | --- |
| SQLite | `20261213003340_IndependentTournamentContacts` |
| MySQL | `20261213003352_IndependentTournamentContacts` |

The previous venue-map and organizer SQLite backups both passed the in-memory upgrade and MySQL import rehearsal. Tests cover private, pending, inactive and cross-organization addresses, several defaults, stale overrides, transitions back to inheritance and withdrawal. Notification delivery and recipient preferences remain outside this milestone.

All 174 backend tests passed with disposable MySQL 8.4 and the benchmark enabled. All 50 frontend tests, the production and development builds, the dedicated Edge scenario and the previous 108-check organizer journey passed. The two Practical information management buttons retained their 8 px gap in both languages across six viewport widths.
