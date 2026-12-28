# Participant testing on staging

## LIGA6E · Kun lokal gennemgang / Local review only

**Dansk** · LIGA6E er endnu ikke på staging. Brug [galleriet](reviews/LIGA6E-gallery/index.html) eller den lokale testinstallation med opdigtede oplysninger og adresser under `example.test`.

1. Vælg **Kontakt os** på forsiden uden at logge ind. Lad dato, spillested og antal hold stå åbne. Send først uden klubnavn. Ret fejlen, og indsend med klubnavn, kontaktperson og e-mail. Gem referencen. Den viser, at vi har modtaget henvendelsen. Den giver ingen adgang til private oplysninger.
2. Åbn **Kontakt** på ny. Vælg **Generelt spørgsmål** eller **Andet**. Kontrollér, at stævnefelterne forsvinder, og at kontaktoplysningerne for et bestemt stævne stadig findes på stævnesiden.
3. Log ind som ejer, åbn **Henvendelser**, søg på referencen, og åbn posten. Afprøv e-mail- og telefonlink uden at sende eller ringe. Gem **Under behandling**, filtrér listen og vælg derefter **Afsluttet**. Genindlæs og kontrollér status.
4. Vælg **Mailadresser**. Tilføj en aktiv, bekræftet driftsadresse til lokal test. Under **Interne beskeder → Hele organisationen** skal **Klubhenvendelser** starte uden markering. Vælg den og gem. Indsend en ny test, sammenlign mailhistorik og indbakke, og gentag uden markering. En testmail viser kun den lokale gengivelse.

**English** · LIGA6E is pending owner review. Use the [gallery](reviews/LIGA6E-gallery/index.html) or the [local setup](reviews/LIGA6E.md) with fictional data and addresses under `example.test`. The exercises below this section still describe the accepted staging site.

1. Choose **Get in touch** on the homepage while signed out. Leave the tournament details undecided. Try sending without a club name. Correct the error and submit with club, contact name and email. Keep the receipt reference. It grants no access and implies no booking or email delivery.
2. Reopen **Contact**. Choose **General enquiry** or **Other** and check the tournament fields disappear. Check the tournament directory link and the contacts on the event itself. Repeat on a phone in both languages.
3. Sign in as owner, open **Enquiries**, search by reference and check the details. Inspect email and telephone links without sending or calling. Save **In progress**, filter the inbox and then mark the enquiry **Closed**. Reload to check persistence.
4. In **Email addresses** add an active, verified operational test contact. Under **Organizer notifications → Organization default**, confirm **Club enquiries** starts unchecked. Select it, save and submit a fresh enquiry. Compare the local mail history with the inbox and repeat with the box cleared. Keep all other preferences unchanged. No external delivery is authorized.

**LIGA6C owner exercises** · Use your own isolated test tournament and synthetic data. The [local gallery](reviews/LIGA6C-gallery/index.html) previews messages. Staging business email and guest recovery remain off pending real mailbox qualification. Account mail has a separate route. Keep the original guest tab open.

## Dansk · konto og tilmelding

1. Åbn [staging](https://staging.ligacupfodbold.dk/) med den sædvanlige adgangskode. Vælg **Log ind → Opret konto**. Brug en unik adresse under `example.test` til denne test, opret et hold og vælg en ny adgangskode. Brug kun opdigtede oplysninger.
2. Vælg **Åbn testmail** i samme browser og tryk **Bekræft e-mail**. Selve åbningen af linket bekræfter ikke kontoen. Log ind første gang i den browser, hvor du bekræftede adressen. Ved almindelig brug med egen rigtig adresse skal du tjekke indbakke og uønsket mail. Vent mindst et minut, før du beder om en ny mail.
3. Find dit teststævne i oversigten. Vælg hold og række, udfyld kontaktoplysningerne og kontrollér pris og plads. Brug **Send tilmelding** uden onlinebetaling eller følg betalingsguiden nedenfor.
4. Afprøv ventelisten i en række med én plads og venteliste slået til. Besæt pladsen, tilmeld et andet hold med samtykke til venteliste og frigiv pladsen. Tjek tilbud og frist under **Mine tilmeldinger**. Acceptér eller afslå én gang. Tjek den nye status hos arrangøren.

Open [staging](https://staging.ligacupfodbold.dk/) with the usual staging password. Access lasts eight hours and the API session is tied to the installed API release. A frontend update keeps that session. After an API release or expired session, open [staging login](https://staging.ligacupfodbold.dk/staging-login.aspx) again and reload any older tabs. Signup, registration, waiting lists and organizer management are available whenever the site is running. No activation workflow, email list or tournament list is required.

## Try the website

1. Choose **Sign in → Create account**. Use an unused mailbox you control or a unique address under `example.test` and create your first team. Avoid real participant information and reused passwords.
2. For a real mailbox, check your inbox and spam folder. For synthetic addresses only, select **Open staging email** (Danish **Åbn testmail**). Open the link and choose **Verify email** (Danish **Bekræft e-mail**). A signed-in participant can continue to **My account**. Otherwise, sign in for the first time in the browser that confirmed the address. Use **My teams** to add more teams.
3. On the account overview, **Create tournament** opens the normal organizer wizard. A verified tester with no editable organization gets a separate staging organization on first use. The only owner added is the signed-in user. Existing organizers can use their normal workspace. Platform privileges, other organizations and team memberships stay separate.
4. Publish a tournament with an active category and open registration dates. Use the directory to register a team. For waiting lists, set capacity, enable waiting and consent to queueing when full. Free a place and check the participant dashboard for the offer. Use the organizer's **Registrations** page to review and manage entries. Fees are test prices. No payments are taken.
5. For recovery, sign out, select **Forgot your password?** and enter the verified address. Open the message in your inbox or private testmail and choose **Reset your password**. Sign in with the new password. Email changes and resends are available in account settings.

## Try simulated payments

### Dansk · afprøv betaling som ejer

1. Åbn [staging](https://staging.ligacupfodbold.dk/) med den sædvanlige adgangskode og log ind. Vælg et teststævne, du ejer, eller opret et. Brug en åben række med ledige pladser og et gebyr. Udgiv stævnet.
2. Gå til **Deltagere → Tilmeldingsindstillinger**. Under **Bekræftelse af tilmeldinger** skal du starte med **Manuel bekræftelse**. Indstillingen gælder kun dette stævne.
3. Under **Betaling** kan du vælge **Aktivér simulering**, hvis det er nødvendigt. **Aktivering og deaktivering gælder hele den viste organisation.** Du skal hverken bruge bankoplysninger, betalingskort, en ekstra betalingskonto eller et særligt tidsrum.
4. Åbn en anden browserprofil som deltager. Log ind med din testbruger, vælg stævnet og tilmeld et hold. Tjek beløbet og vælg **Fortsæt til betaling**. Vælg **Betalingskort** eller **MobilePay**, tryk **Betal nu** og **Godkend testbetaling**. Der overføres ingen penge.
5. Se **Mine tilmeldinger**. Betalingen er modtaget, men holdet afventer bekræftelse. Find holdet under **Holdtilmeldinger** som ejer, filtrér på **Betalt**, og bekræft pladsen manuelt. Overførsel til turneringen er en separat handling.
6. Vælg **Automatisk bekræftelse efter betaling** under **Tilmeldingsindstillinger**, og tryk **Gem indstilling**. Betal for et andet hold med en gyldig plads. Kontrollér begge statusser i de to profiler. Ændringen bekræfter ikke tidligere betalte hold med tilbagevirkende kraft.

På mobilen viser **Vis ordreoversigt** hold, reference og priser. Et hold på venteliste betaler først ved accept af en tilbudt plads. Gratis tilmeldinger, ren venteliste og tilmelding uden onlinebetaling bruger **Send tilmelding**. Gæster skal gemme referencen og beholde den oprindelige fane åben. Hvis fanen går tabt, så kontakt arrangøren før en ny betaling. Gendannelse af gæsteadgang via mail er ikke slået til på staging.

### English · test checkout as an owner

1. Open [staging](https://staging.ligacupfodbold.dk/) with the usual password and sign in. Select or create a test tournament you own. Publish it with an open, priced category that has places available.
2. Open **Participants → Registration settings**. Under **Registration confirmation**, start with **Manual confirmation**. This choice applies only to this tournament.
3. Under **Payment**, choose **Enable simulation** if needed. **Enabling or disabling simulation affects the entire named organization.** No bank details, payment credentials, additional payment accounts or temporary access windows are required.
4. In a separate participant browser profile, sign in with your test user, find the tournament and register a team. Check the fee and choose **Continue to payment**. Select **Debit or credit card** or **MobilePay**, then **Pay now** and **Approve test payment**. No money changes hands.
5. Check **My registrations** for a paid team awaiting confirmation. As owner, open **Team registrations**, filter by **Paid** and confirm the place manually. Sporting transfer remains separate.
6. In **Registration settings** select **Automatic confirmation after payment** and **Save setting**. Pay for another eligible team. Check both statuses in both profiles. Switching policy leaves previously paid teams unchanged.

On mobile, open **Show order summary** to inspect the teams, reference and fees. A waiting team owes nothing until it accepts a place. Free, waiting-only and offline registrations use **Submit registration**. Guests should save the reference and keep the original tab open. If the tab is lost, contact the organizer before paying again. Hosted guest recovery by email remains disabled.

The default hold is 15 minutes. Try **Cancel checkout** and retry. Under **Advanced testing**, try failure or **Authorize only**. Use **Approve test payment** to capture an authorization. After **Interrupt response**, check status before trying again. Owners can simulate refunds in team details. A partial refund of 1,000 minor units is DKK 10.00. Refunds leave confirmation unchanged.

### Dansk · kvitteringer og mailhistorik

1. Vælg den gennemførte testbetaling under **Mine tilmeldinger**. Åbn **Kvittering** i betalingshistorikken. Tjek reference, hold, valuta, beløb, restbeløb og status på betalingstidspunktet. Vælg udskrivning og derefter printer eller **Gem som PDF**. Kvitteringen er til orientering og er ikke en momsfaktura.
2. Som ejer åbner du holdets betalingsdetaljer under **Holdtilmeldinger**. Prøv først en mindre testrefundering og derefter resten. Testfeltet bruger øre for DKK, så 1000 svarer til 10,00 kr. Åbn hver ny kvittering som deltager og sammenlign den oprindelige kvittering efter begge refunderinger. Den og pladsbekræftelsen skal være uændrede.
3. Gå til **Mailadresser → Interne beskeder**. Ingen modtagere er valgt fra starten. Tilføj aktive testkontakter til drift, tilmelding eller betaling. Markeringen som bekræftet er ejerens oplysning. Den beviser ikke adgang til en rigtig postkasse. Brug ingen rigtige adresser til disse forsøg.
4. Vælg sprog og modtagere for tilmeldinger, betalinger og afvigelser. Tryk **Gem beskeder**. Vælg ét stævne, fjern **Brug organisationens valg** og gem uden modtagere for at slå interne beskeder fra dér. Slå arven til igen og gem. Offentlige kontaktadresser ændres ikke.
5. Vælg **Opdater** i **Mailhistorik**. Sammenlign hændelser, maskerede adresser og status. **SyntheticOnly** betyder, at der ikke er sendt en rigtig mail. Tilmeldinger, betalinger og pladser kontrolleres i selve tilmeldingen. Gæsteadgang via mail og udsendelse af tilmeldings- og betalingsmails er slået fra.

### English · receipts and notification history

1. Open a completed test payment in **My registrations**. Select **Receipt** in payment history. Check the reference, team, currency, amount, balance and posting-time participation status. Print to a printer or choose **Save as PDF** in the browser. This informational receipt is not a VAT invoice.
2. As owner open the payment details under **Team registrations**. Simulate a partial refund and then refund the balance. As participant open each refund receipt and reopen the first receipt after each refund. The original snapshot and the confirmed place should remain unchanged.
3. Open **Email addresses → Organizer notifications**. Subscriptions start empty. Add active operational, registration or payment test contacts using only reserved addresses. Marking a contact verified records your assertion. Verify real mailbox control separately before using a private financial recipient.
4. Select language and recipients for registrations, payments and discrepancies. Choose **Save notifications**. Select a tournament, clear **Use organization defaults** and save with no recipients to mute internal notices there. Select the checkbox again and save to restore inheritance. Public contact information is separate.
5. Select **Refresh** in **Notification history**. Check masked recipients, references, times, status and attempts. **SyntheticOnly** means no external submission. Check registration, payment and participation in the registration itself. For a waiting-list offer, fill a one-place category, queue another team with consent, release the place and check **My registrations**. Review the expiry and accept or decline once.

## Finding a tournament

In **Mine hold / My teams**, choose **Find stævner til dette hold / Find tournaments for this team**. You can also pick any active team in the [directory](https://staging.ligacupfodbold.dk/staevner/oversigt). Change any filter or clear all to return to the full list. These preferences never determine who may register.

Choose a city for a straight-line distance and nearest-first sorting. Anyone inside the staging gate can try this without a participant account. Choose **Enter manually** for your own location and optional coordinate pair. Names alone have no distance. A linked Google place requires Google Maps consent and **Use saved place** to fetch current coordinates. No device location is requested.

## Mail privacy

The staging password alone cannot recover another tester's account. Use a private browser profile per tester. Successful password sign-in to a verified account or completing verification binds recovery to that browser for up to 30 days through a Secure, HttpOnly, SameSite=Strict, host-only cookie. Changing credentials invalidates old bindings. Clearing cookies, using a different device or losing server protection keys can require signing in again. If the verification link opened in an email app’s embedded browser, complete the first sign-in there. A lost first-sign-in cookie before that login can require recovery in the confirming browser or a separately verified support reset. Never delete the pending security record to bypass that check.

Ordinary browsers request real transactional mail for valid non-synthetic addresses. An acknowledgement does not prove delivery. Wait a minute before resending. The address-change message follows the new address. Real links are never available in private testmail, even if SMTP fails.

LIGA6C encrypts queued proofs in the database. Only the requesting staging session can pick a synthetic message up, once, within ten minutes. Reset links expire after ten minutes. Initial verification needs an explicit click. Changing the email address still requires the current password when requesting and confirming the change. Keep credentials, cookies and links out of logs, traces and screenshots. See [account email](account-mail.md) for domains, sending limits and delivery checks.

## Release boundary

The verified staging environment selects these defaults at startup. The API checks the compiled release, host, web origin, password gate, staging MySQL target and TLS. The release workflow checks anonymous denial and protected availability before lifting the write freeze. Old activation files prevent deployment and the workflow no longer installs them. The commit and migration pins, directory ownership checks, encrypted backups, isolated restores, recovery receipts and history checks still apply. Production requires its own separate controls. Unrestricted delivery and real payments stay disabled.
