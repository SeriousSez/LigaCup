# Participant testing on staging

Open [staging](https://staging.ligacupfodbold.dk/) with the usual staging password. Access lasts eight hours and the API session is tied to the installed API release. A frontend update keeps that session. After an API release or expired session, open [staging login](https://staging.ligacupfodbold.dk/staging-login.aspx) again and reload any older tabs. Signup, registration, waiting lists and organizer management are available whenever the site is running. No activation workflow, email list or tournament list is required.

## Try the website

1. Choose **Sign in → Create account**. Use an unused mailbox you control or a unique address under `example.test` and create your first team. Avoid real participant information and reused passwords.
2. For a real mailbox, check your inbox and spam folder. For synthetic addresses only, select **Open staging email** (Danish **Åbn testmail**). Open the link and choose **Verify email** (Danish **Bekræft e-mail**). A signed-in participant can continue to **My account**. Otherwise, sign in for the first time in the browser that confirmed the address. Use **My teams** to add more teams.
3. On the account overview, **Create tournament** opens the normal organizer wizard. A verified tester with no editable organization gets a separate staging organization on first use. The only owner added is the signed-in user. Existing organizers can use their normal workspace. Platform privileges, other organizations and team memberships stay separate.
4. Publish a tournament with an active category and open registration dates. Use the directory to register a team. For waiting lists, set capacity, enable waiting and consent to queueing when full. Free a place and check the participant dashboard for the offer. Use the organizer's **Registrations** page to review and manage entries. Fees are test prices. No payments are taken.
5. For recovery, sign out, select **Forgot your password?** and enter the verified address. Open the message in your inbox or private testmail and choose **Reset your password**. Sign in with the new password. Email changes and resends are available in account settings.

## Try simulated payments

1. Sign in through the usual [staging gate](https://staging.ligacupfodbold.dk/). Use your own organization or create a separate staging tournament as described above. Set an open registration period and a category with a per-team or per-player price. Publish the tournament.
2. As organization owner, open the tournament’s **Registrations**, expand **Simulated payments** and confirm activation. This applies to new registrations across the selected organization. Existing registrations remain unchanged. No live merchant, card or banking details are needed.
3. Use a second browser profile for the participant. Open the public tournament and register a team as a guest or verified team manager. For per-player pricing, enter the squad size. Choose an available place. A free or queued team has nothing to pay.
4. On the receipt, check the amount and choose **Start checkout**. Try a failure and retry, then simulate success or authorize and capture. The provisional hold is 15 minutes. To test a lost response choose **Interrupt response**, then refresh the payment status. Keep the guest tab open. Signed-in participants can return via **My account**.
5. In registration details the owner can inspect payment history and simulate a refund. In this interim screen a partial refund of 1,000 minor units is DKK 10.00. The remaining-refund action reverses the rest. No money changes hands.

## Finding a tournament

In **Mine hold / My teams**, choose **Find stævner til dette hold / Find tournaments for this team**. You can also pick any active team in the [directory](https://staging.ligacupfodbold.dk/staevner/oversigt). Change any filter or clear all to return to the full list. These preferences never determine who may register.

Choose a city for a straight-line distance and nearest-first sorting. Anyone inside the staging gate can try this without a participant account. Choose **Enter manually** for your own location and optional coordinate pair. Names alone have no distance. A linked Google place requires Google Maps consent and **Use saved place** to fetch current coordinates. No device location is requested.

## Mail privacy

The staging password alone cannot recover another tester's account. Use a private browser profile per tester. Successful password sign-in to a verified account or completing verification binds recovery to that browser for up to 30 days through a Secure, HttpOnly, SameSite=Strict, host-only cookie. Changing credentials invalidates old bindings. Clearing cookies, using a different device or losing server protection keys can require signing in again. If the verification link opened in an email app’s embedded browser, complete the first sign-in there. A lost first-sign-in cookie before that login can require recovery in the confirming browser or a separately verified support reset. Never delete the pending security record to bypass that check.

Ordinary browsers request real transactional mail for valid non-synthetic addresses. An acknowledgement does not prove delivery. Wait a minute before resending. The address-change message follows the new address. Real links are never available in private testmail, even if SMTP fails.

Synthetic messages stay encrypted in bounded worker memory. Only the requesting staging session can pick a message up, once, within ten minutes. Reset links expire after ten minutes. Initial verification needs an explicit click. Changing the email address still requires the current password when requesting and confirming the change. Keep credentials, cookies and links out of logs, traces and screenshots. See [account email](account-mail.md) for domains, sending limits and delivery checks.

## Release boundary

The verified staging environment selects these defaults at startup. The API checks the compiled release, host, web origin, password gate, staging MySQL target and TLS. The release workflow checks anonymous denial and protected availability before lifting the write freeze. Old activation files prevent deployment and the workflow no longer installs them. The commit and migration pins, directory ownership checks, encrypted backups, isolated restores, recovery receipts and history checks still apply. Production requires its own separate controls. Unrestricted delivery and real payments stay disabled.
