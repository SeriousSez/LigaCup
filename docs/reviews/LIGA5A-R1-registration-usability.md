# LIGA5A-R1 registration usability

The organizer wizard and public registration now use the same numbered stepper. In registration, completed steps provide a way back to edit the draft. Review and submission still require validation. An ambiguous submission locks backward navigation until the participant retries with the original operation key.

## Participant experience

New registrations default to Denmark. The existing searchable country picker shows local names in Danish or English and stores an uppercase ISO 3166-1 alpha-2 code. Both the API and frontend use the same catalogue of 249 assigned codes. The organizer list displays localized names for codes and preserves historical free-text values. The club identifier remains an optional API and model field for integrations. The participant form collects the club name, country, adult contacts and optional notes. [ISO country codes](https://www.iso.org/iso-3166-country-codes.html)

Prices stay together in the category picker, review and receipt. Long team names, labels and fee rows can wrap. The public listing now says “Rækken er fuldt booket.” or “This category is fully booked.” A conflict during registration still explains how to change the selection and preserves the draft.

After an attempted step, correcting a field immediately updates the warning to the next problem or clears it. The API identifies rejected team contact fields by team index, so the participant returns directly to the affected step. The confirmation includes a copy-reference button and localized clipboard feedback.

## Reference and privacy

New references have the form `LC-7K4M-9P2X`. The API draws eight characters using a cryptographic random generator. The alphabet omits 0, 1, I, L and O. It checks each candidate while holding the existing database write lock, with the global unique index as the storage guarantee. Eight occupied candidates cause a retryable HTTP 503 and roll back the registration. An identical retry checks the existing operation first and returns its original receipt.

The database primary key and hashed UUID idempotency key remain independent of the customer reference. A reference grants no private access. The organizer list requires authenticated organization-scoped permission. Previously issued references and their receipts retain their original values. This refinement requires no schema migration.

## Header investigation

In Edge, the live header's top edge stayed at viewport coordinate 0 throughout scrolling on desktop and mobile. When Edge captured a full page while scrolled, the first 45 pixels of the visible header matched the image at the document scroll offset. At the top of that same image the pixels differed. The review harness now scrolls to the top before a full-page capture and restores the previous position afterward. The application header keeps its existing sticky positioning. [Desktop after scrolling](../../artifacts/liga5a-r1/en-scrolled.jpg) · [Mobile after scrolling](../../artifacts/liga5a-r1/da-scrolled.jpg)

## Local verification

| Check | Result |
| --- | --- |
| Release backend suite | 180 passed, 16 conditional skips |
| Registration on real MySQL | All 16 passed, including collision retry and exhaustion, last-place contention, idempotent retries, ISO validation, authorization and historical prices |
| Angular | All 53 tests passed. Development and production builds succeeded |
| Edge | 29 screenshots using synthetic data at 320, 390, 1280 and 1440 CSS pixels. The two-team desktop and single-team mobile journeys verified actual clipboard contents, country selection, draft retention and correction of validation messages |
| Largest fee on a narrow phone | Category picker, review and receipt kept DKK 21,474,836.47 intact alongside a long team name at 320 px |
| Release protections | All 11 passed against the local candidate from `906681b`, including simulated deployment and recovery in temporary directories |
| Production gate | The route isolation tests verified the public POST routes are absent in Production and Staging |

The gallery includes both locales, a revised quote, a lost acknowledgment, recovery from a capacity conflict, localized organizer rows and a server-rejected team email corrected before the final narrow-screen receipt. [Open all browser evidence](../../artifacts/liga5a-r1/index.html)

The local owner session uses the development bundle, a temporary SQLite database and a synthetic organizer in Edge. Closing the review tab ends the session. To reproduce the gallery, build the Release API and the Angular development bundle into `artifacts/liga5a-r1-build`, then run `python scripts/review-liga5a.py`. Pass `--owner-review` for the interactive session. The harness accepts `LIGACUP_REVIEW_API_DLL` when the API has a custom build output path.
