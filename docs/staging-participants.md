# Participant testing on staging

Open [staging](https://staging.ligacupfodbold.dk/) with the usual staging password. Access lasts eight hours and the API session is tied to the installed API release. A frontend update keeps that session. After an API release or expired session, open [staging login](https://staging.ligacupfodbold.dk/staging-login.aspx) again and reload any older tabs. Signup, registration, waiting lists and organizer management are available whenever the site is running. No activation workflow, email list or tournament list is required.

## Try the website

1. Choose **Sign in → Create account**. Use a unique test address and create your first team. Avoid real participant information and reused passwords.
2. Select **Open staging email** (Danish **Åbn testmail**), then **Verify your email**. Enter the signup password and sign in. Use **My teams** to add more teams.
3. On the account overview, **Create tournament** opens the normal organizer wizard. A verified tester with no editable organization gets a separate staging organization on first use. The only owner added is the signed-in user. Existing organizers can use their normal workspace. Platform privileges, other organizations and team memberships stay separate.
4. Publish a tournament with an active category and open registration dates. Use the directory to register a team. For waiting lists, set capacity, enable waiting and consent to queueing when full. Free a place and check the participant dashboard for the offer. Use the organizer's **Registrations** page to review and manage entries. Fees are test prices. No payments are taken.
5. For recovery, sign out, select **Forgot your password?** and enter the verified address. Open the staging email in that browser and choose **Reset your password**. Sign in with the new password. Email changes and resends are available in account settings.

## Finding a tournament

In **Mine hold / My teams**, choose **Find stævner til dette hold / Find tournaments for this team**. You can also pick any active team in the [directory](https://staging.ligacupfodbold.dk/staevner/oversigt). Change any filter or clear all to return to the full list. These preferences never determine who may register.

Choose a city for a straight-line distance and nearest-first sorting. Anyone inside the staging gate can try this without a participant account. Choose **Enter manually** for your own location and optional coordinate pair. Names alone have no distance. A linked Google place requires Google Maps consent and **Use saved place** to fetch current coordinates. No device location is requested.

## Mail privacy

The staging password alone cannot recover another tester's account. Use a private browser profile per tester. Successful password sign-in to a verified account or completing verification binds recovery to that browser for up to 30 days through a Secure, HttpOnly, SameSite=Strict, host-only cookie. Changing credentials invalidates old bindings. Clearing cookies, using a different device or losing server protection keys can require signing in again. Without proof of ownership and without SMTP, a forgotten password cannot be recovered on a new device. Create a fresh test account if necessary.

Messages stay encrypted in bounded worker memory. Only the requesting staging session can pick a message up, once, by POST from the staging web origin within ten minutes. Reset links also expire after ten minutes. Verification requires the account password. The website hands the link to the form in memory. Keep credentials, cookies and message content out of logs, traces and screenshots. If the worker restarts or the message expires, request another after the one-minute cooldown. For verification, sign in with the unverified account and use **Resend verification**. Ordinary staging requests never submit mail externally. The owner can separately [review real email](account-mail.md) with two protected destinations. This does not change signup, registration, permission checks or testmail access. Both copies contain the same one-use link. Using one invalidates the other.

## Release boundary

The verified staging environment selects these defaults at startup. The API checks the compiled release, host, web origin, password gate, staging MySQL target and TLS. The release workflow checks anonymous denial and protected availability before lifting the write freeze. Old activation files prevent deployment and the workflow no longer installs them. The commit and migration pins, directory ownership checks, encrypted backups, isolated restores, recovery receipts and history checks still apply. Production requires its own separate controls. Unrestricted delivery and real payments stay disabled.
