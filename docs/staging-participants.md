# Participant testing on staging

Open [staging](https://staging.ligacupfodbold.dk/) with the usual staging password. Access lasts eight hours and the API session is tied to the installed API release. A frontend update keeps that session. After an API release or expired session, open [staging login](https://staging.ligacupfodbold.dk/staging-login.aspx) again and reload any older tabs. Signup, registration, waiting lists and organizer management are available whenever the site is running. No activation workflow, email list or tournament list is required.

## Try the website

1. Choose **Sign in → Create account**. Use an unused mailbox you control or a unique address under `example.test` and create your first team. Avoid real participant information and reused passwords.
2. For a real mailbox, check your inbox and spam folder. For synthetic addresses only, select **Open staging email** (Danish **Åbn testmail**). Open the link and choose **Verify email** (Danish **Bekræft e-mail**). A signed-in participant can continue to **My account**. Otherwise, sign in for the first time in the browser that confirmed the address. Use **My teams** to add more teams.
3. On the account overview, **Create tournament** opens the normal organizer wizard. A verified tester with no editable organization gets a separate staging organization on first use. The only owner added is the signed-in user. Existing organizers can use their normal workspace. Platform privileges, other organizations and team memberships stay separate.
4. Publish a tournament with an active category and open registration dates. Use the directory to register a team. For waiting lists, set capacity, enable waiting and consent to queueing when full. Free a place and check the participant dashboard for the offer. Use the organizer's **Registrations** page to review and manage entries. Fees are test prices. No payments are taken.
5. For recovery, sign out, select **Forgot your password?** and enter the verified address. Open the message in your inbox or private testmail and choose **Reset your password**. Sign in with the new password. Email changes and resends are available in account settings.

## Try simulated payments

**Version note.** The following navigation is for the [local LIGA6B3-R1 candidate](reviews/LIGA6B3-unified-checkout.md#try-it-locally). It has not been installed on staging. On the earlier LIGA6B2 staging revision, simulation controls are still in **Team registrations** and checkout starts from the receipt. Use the local preview for R1 review.

1. As organization owner, choose **Participants → Registration settings** (**Deltagere → Tilmeldingsindstillinger**). Below the category terms, **Registration confirmation** applies to this tournament only. Start with **Manual confirmation**.
2. In **Payment** (**Betaling**), check the organization name, currencies and reservation time. **Enable simulation** and **Disable simulation** affect the entire organization. Confirm the organization before changing the setting. Use the simulator only. It needs no merchant account, card details or app.
3. Use the separate participant profile or guest window. A payable place shows **Continue to payment** (**Fortsæt til betaling**). Free, waiting-only and offline registrations show **Submit registration**. A waiting team's quoted fee applies only if the team accepts a place. Check the allocated total separately.
4. On mobile, use **Show order summary** to inspect the teams and reference. Press **Refresh** and check that it stays open. Collapse it, choose a simulated method and press **Pay now**. The default 15-minute hold starts here. Try **Cancel checkout** and retry. Under **Advanced testing**, try failure or **Authorize only**. Use **Approve test payment** to capture an authorization. After **Interrupt response**, check status before trying again.
5. In **Team registrations** (**Holdtilmeldinger**), filter by payment status and open a team. Check payment history, manual confirmation and the separate sporting transfer. Return to **Registration settings** to enable automatic confirmation and save. Previously paid teams stay unchanged. Settle a different unpaid team and check that its eligible place is confirmed once.
6. The owner can simulate refunds in team details. A partial refund of 1,000 minor units is DKK 10.00. A refund leaves confirmation unchanged. Signed-in participants can return through **My registrations**. Guests should keep the original tab open and save their reference. If that tab is lost on staging, contact the organizer before paying again. Guest recovery by email is local only.

## Finding a tournament

In **Mine hold / My teams**, choose **Find stævner til dette hold / Find tournaments for this team**. You can also pick any active team in the [directory](https://staging.ligacupfodbold.dk/staevner/oversigt). Change any filter or clear all to return to the full list. These preferences never determine who may register.

Choose a city for a straight-line distance and nearest-first sorting. Anyone inside the staging gate can try this without a participant account. Choose **Enter manually** for your own location and optional coordinate pair. Names alone have no distance. A linked Google place requires Google Maps consent and **Use saved place** to fetch current coordinates. No device location is requested.

## Mail privacy

The staging password alone cannot recover another tester's account. Use a private browser profile per tester. Successful password sign-in to a verified account or completing verification binds recovery to that browser for up to 30 days through a Secure, HttpOnly, SameSite=Strict, host-only cookie. Changing credentials invalidates old bindings. Clearing cookies, using a different device or losing server protection keys can require signing in again. If the verification link opened in an email app’s embedded browser, complete the first sign-in there. A lost first-sign-in cookie before that login can require recovery in the confirming browser or a separately verified support reset. Never delete the pending security record to bypass that check.

Ordinary browsers request real transactional mail for valid non-synthetic addresses. An acknowledgement does not prove delivery. Wait a minute before resending. The address-change message follows the new address. Real links are never available in private testmail, even if SMTP fails.

Synthetic messages stay encrypted in bounded worker memory. Only the requesting staging session can pick a message up, once, within ten minutes. Reset links expire after ten minutes. Initial verification needs an explicit click. Changing the email address still requires the current password when requesting and confirming the change. Keep credentials, cookies and links out of logs, traces and screenshots. See [account email](account-mail.md) for domains, sending limits and delivery checks.

## Release boundary

The verified staging environment selects these defaults at startup. The API checks the compiled release, host, web origin, password gate, staging MySQL target and TLS. The release workflow checks anonymous denial and protected availability before lifting the write freeze. Old activation files prevent deployment and the workflow no longer installs them. The commit and migration pins, directory ownership checks, encrypted backups, isolated restores, recovery receipts and history checks still apply. Production requires its own separate controls. Unrestricted delivery and real payments stay disabled.
