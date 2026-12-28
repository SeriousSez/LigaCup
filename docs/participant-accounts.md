# Participant accounts and reusable teams

The [original account review](reviews/LIGA5-ACCOUNTS.md) and [R1 review](reviews/LIGA5-ACCOUNTS-R1.md) include the verification results, screenshots and owner decisions. All new account routes are gated. No launch settings or credentials ship in the base configuration.

## Identity and authority

The existing User, password hash, refresh-token rotation and JWT session validation remain the authentication boundary. A user may have zero teams and zero organizations. Public signup creates a user with the existing minimum platform role and a generated stable username. Sign-in accepts the email address. A change of address keeps the user ID and username. Existing accounts keep their existing identifiers, password hashes, platform permissions and organization assignments.

Only POST `/api/account/signup` requires a team at account creation. The endpoint accepts personal details, an optional adult telephone number, email, password and confirmation, language and one team. The server validates these independently, including the ISO country list. A single SQLite writer transaction or MySQL InnoDB write lock covers uniqueness checks, identity, team, first owner, initial profile revision and verification digest. The email is queued after commit. A retry or case variant of a used address returns the same accepted response without another account or team. New accounts reserve a unique normalized email key. Legacy rows remain nullable, and collision checks also cover usernames and original addresses. Ambiguous legacy addresses require support review.

New credentials require 12–256 Unicode code points and cannot be all whitespace. The API applies this to public signup, reset, authenticated changes, staff and administrative provisioning, administrative resets and initial provisioning on an empty database. Passwords are neither trimmed nor truncated. Paste and password managers are supported. No character classes are required. Sign-in and reauthentication check existing PBKDF2 hashes with no new length gate. An existing database skips initial account creation before checking any bootstrap password. Compromised-password screening and optional MFA are future security improvements.

After sign-in the client loads active organization memberships. Platform administrators and users with at least one active membership, including viewers and combined accounts, default to Administration. Everyone else opens My account. Unverified participants start in account settings to verify their email. A safe internal return path takes precedence, subject to the same route guards and API permissions. The registration sign-in links carry the tournament and category. Membership request failures offer a retry. Account feature availability never grants access to Administration.

Both workspaces use the same session. My account always opens the participant workspace. The administration menu uses the profile name, then email, a legacy username or a localized account label. Registration waits for availability, the signed-in profile and the active team list. An unverified participant can request verification. An account with no active teams can create one inline. Both can explicitly choose guest entry. Loading failures offer a retry and expired sessions require sign-in again. No private draft is kept across identities.

A successful login establishes identity. An unverified user can access account settings and request verification. The server requires verification for team and linked registration access. Existing organizers retain their organization access regardless of verification or team count. Platform users and staff can still be provisioned without any team. Future event, referee and helper assignments can use independent relationships to User.

| Authority | Allowed operations |
| --- | --- |
| Active team owner | Read membership and linked entries, edit the team, register, respond to offers, cancel eligible entries, remove a manager, archive |
| Active team manager | Read membership and linked entries, edit the team, register, respond to offers and cancel eligible entries |
| Organization role or platform administrator alone | Existing scoped organizer or platform operations. These roles confer no participant membership. |
| Guest | Existing public listing, registration and offer credential rules |

Membership is keyed by team and user. Every private team mutation reloads the relationship under the writer lock. Update, archive and manager removal require the current profile version. No route accepts a self-assigned role, adds an arbitrary member, promotes a manager or removes an owner. Platform deactivation and deletion protect the final active owner. Referenced accounts must undergo a retention review before deletion. Archived teams retain their memberships and historical participation, including pending decisions, and cannot be edited or newly registered.

### Invitations and transfers

Existing organization tooling provisions staff or assigns known users directly. It has no invitation lifecycle to reuse. Team manager invitations are deferred. Implement an owner-authorized pending invitation keyed by team, intended normalized address and role. Reuse account email delivery and the hashed token approach with a separate invitation purpose. Require a signed-in user with the verified target address, or an invitation-specific account provisioning path without a mandatory personal team. Recheck the issuer, team state, expiry, revocation and intended role at acceptance under the writer lock. Atomically consume the invitation, enforce unique membership and record the actor. Test forwarding, replay, revocation, simultaneous acceptance, archival and loss of owner privileges. Ownership transfer requires a separate explicit acceptance that establishes a successor before removing any owner.

## Profiles, registrations and competition

- ManagedTeam stores club, team name, country, team type, youth age group and optional club location, playing format, level and squad size. Legacy birth years remain read-only. See [team discovery](reviews/LIGA5-ACCOUNTS-R2.md) for private location handling and classification rules. ProfileRevisions records actor, timestamp and version. Additional creation keys are scoped to the creator. No player names, birthdays or addresses are requested.
- Team forms reuse the organizer [formats and levels](../ligacup-web/src/app/core/playing-options.json) and ISO country catalogue. The API embeds the same choices. An existing custom value stays selectable on that team and survives unrelated edits. A manager can explicitly clear it or choose a supported replacement. Historic revisions and entry snapshots retain prior values.
- TeamRegistration stores the shared club, country, adult contact and event snapshot. RegisteredTeam stores the entry, fee, player count, allocation history and optional managed team and submitting user IDs. The server captures the profile from the authorized team at submission. Changes to a profile cannot rewrite the receipt, entry or sporting team. Organizer corrections and transfers retain their existing audit trail.
- Team remains the sporting roster entity. Conversion uses the registration's name and applicable player count. No automated sync from the managed profile occurs.
- The public participant form lists active teams. One submission retains the existing shared club and country. Submit different clubs or countries separately. The organizer's age, level and format fields are descriptions. Participants review those requirements when selecting the category. No universal U-age formula is applied. Machine-enforceable eligibility would require explicit organizer rules.
- The server rechecks membership, active status, profile version, club and country, and recalculates the quote and allocation. A participant operation key is scoped to the account. A nullable unique team/category key handles concurrent submissions even with different operation IDs. Cancellation, decline or expiry frees the key. A transfer checks and updates it. Different offerings can use the same team.
- The dashboard queries membership-linked entries only. References, names and email addresses do not claim historical entries. Guest and manual paths create no accounts or profiles. The guest receipt hash retains the old serialization when the new optional fields are absent. When an authenticated user has no active profile, the existing guest entry remains available with a choice to create a profile inline.
- Linked receipts open `/account?view=registrations`. Each status is the individual team allocation. Confirmed describes a place only. Quotes and receipts retain server totals for allocated places and show conditional waiting-list fees separately by currency. No fee applies to a waiting team until acceptance.
- Participant cancellation and offer decisions reuse capacity transitions and reconciliation. The participant can act only on a linked entry in the expected state. A converted entry requires organizer withdrawal before cancellation. Public sports links depend on publication and available fixtures. Staging enables registration and offers for all eligible events behind its password gate.

## Recovery, verification and delivery

### Initial verification

The original participant implementation (`ce6b786`) checked the password on both verification and address change. The code and documentation show the check, without a separate design rationale. It required the browser confirming the email to also know the password. Simply dropping that check would let a person who pre-registered someone else’s address keep using their chosen password once the recipient confirmed an unsolicited link. Invalidating existing sessions alone would still allow a new login. See [research on account pre-hijacking](https://www.microsoft.com/en-us/research/publication/pre-hijacked-accounts-an-empirical-study-of-security-failures-in-user-account-creation-on-the-web/).

1. The browser takes the secret out of the fragment before startup. Opening a page, following the staging redirect or previewing a link never consumes it. Only the confirmation button posts to `/api/account/verify`. Replay, malformed and expired links share a recovery message. Never log the body or share a live link.
2. The API checks purpose, current address, uniqueness, expiry and active identity inside the serialized write transaction. It rejects a provisioned, privileged or organization identity without a matching authenticated session. Only an ordinary initial participant signup is eligible for signed-out confirmation.
3. When the current bearer and refresh credential both belong to the same live session as the verified user, the API rotates that session and revokes all earlier credentials. The client accepts the rotation only for its unchanged identity and session. Open account and registration tabs recheck the profile. A signed-out or unrelated browser receives no authentication credentials. An unrelated session stays separate.
4. For signed-out or unrelated confirmation, the server records a `FirstSignIn` digest in the existing account-token table and sets a separate random, host-only, HttpOnly, SameSite=Strict cookie, Secure on staging. No password hash changes. The first login needs both the password and this cookie on the confirming browser. Checking both, deleting the hold and issuing the session are atomic. Later logins work normally. The signup browser and any other earlier sessions cannot use a preselected password alone. If the recipient did not choose that password, use the normal reset flow on the confirming browser.
5. The cookie expires after 30 days. Expiry **does not unlock the password**. A missing cookie can require an ownership-checked reset. A password reset clears the hold and replaces the password. Never purge these holds as expired mail links, or downgrade to a login implementation that ignores them while they exist. Use the paired recovery point for a release rollback. Do not mix R1 and R2 API workers.

The local [verification review](../scripts/review-liga5-verification.py) runs Chrome and Edge with disposable SQLite and captured synthetic mail, including expiry and concurrent clicks. The API tests cover the same restrictions on SQLite and MySQL. The staging site has no clock override or token inspection endpoint.

### Account links and credentials

The API generates 32 random bytes for each link and stores a SHA-256 digest bound to its purpose. Verification and address confirmation expire after 24 hours. Password reset uses `Accounts__ResetMinutes` with a 30-minute default and a range of 1–60. The client reads the secret from the fragment, removes it from the visible URL, and submits it in a POST body. Links do not sign users in. Initial verification uses an explicit confirmation button. Requesting and confirming a change to an existing email address both require the current password. The old address remains active until confirmation. Reset is limited to unique verified mailboxes. Legacy users should verify in account settings while signed in. Users without access to an eligible mailbox require a separately verified support recovery process.

Successful proof consumption removes outstanding account links and invalidates every prior refresh credential in the same transaction. The JWT validator checks the persisted session, so old bearer tokens also fail. An authenticated password change requires the current password and signs out all devices. Privileged credential resets invalidate outstanding account links. Public requests for syntactically valid addresses return a generic response. Account endpoints for signup, recovery, confirmation and sensitive credential updates share a 15-request per minute IP limit. Sign-in has a separate limit of 40 per minute. Message issuance checks stored requests per user and purpose, allowing one per minute and checking for five within an hour. Consumed proofs are removed. Check effective client IP handling and shared limits across workers before public rollout.

### Configuration

| Setting | Meaning |
| --- | --- |
| `Accounts__Enabled` | Staging is always enabled behind the tester gate. Other environments default to false. Development requires explicit loopback-only server bindings and a loopback first allowed client origin. |
| `Cors__AllowedOrigins__0` | Trusted web origin used to construct local links. Hosted origins must match the configured site exactly. |
| Account mail | See the [staging SMTP policy and credential runbook](account-mail.md). Production account launch and delivery stay closed in this revision. Legacy release, time and sender flags cannot enable them. |

Development captures one JSON message per delivery under the API content root in `App_Data/account-mail`, outside the web root. The test harness uses a disposable directory. Unit tests use an in-memory sink. Treat capture files as sensitive until destroyed. No API reads them. Do not retain request bodies, tokens, credentials or sensitive links in logs, analytics or screenshots. The [LIGA6C outbox](reviews/LIGA6C-transactional-mail.md) stores a short-lived, authenticated ciphertext alongside a purpose-bound digest until submission or cancellation. The worker rechecks the grant, recipient and expiry before use. A successful password change or reset generates an independent security alert. A confirmed change of address alerts both the old verified mailbox and the new one. These alerts never include a credential.

[Staging](staging-participants.md) sends real transactional email from normal gated browsers. Reserved synthetic domains alone use session-specific private pickup. The ten-minute reset lifetime and browser binding remain in effect. See [sending limits and operational checks](account-mail.md).

## Migration and rollback

| Provider | Required predecessor | New migration |
| --- | --- | --- |
| SQLite | `20261215133604_PlayingConditions` | `20261217010743_ParticipantAccounts` |
| MySQL | `20261215133607_PlayingConditions` | `20261217010747_ParticipantAccounts` |

Both migrations add nullable account and registration columns and the AccountTokens, ManagedTeams, TeamMemberships and ProfileRevisions tables. Existing registrations remain unlinked, with no manufactured owners or verification timestamps. SQLite rebuilds the registered-team table to apply foreign keys. Back up the closed database before upgrading. Use disposable files or isolated MySQL 8.4 schemas for rehearsal. The legacy SQLite-to-MySQL importer is outside this milestone.

The native recovery test starts with populated R2B history, dumps it with mysqldump, restores it into an independent schema, checks the exact pending migration and applies it. It verifies account 22, the password hash and organization membership, no managed teams, the original tournament slug, category 57, sporting team 61, eight players, DKK 400 and fixture 77 with its 3–1 result. The source stays at R2B. The separate recovery verifier also restored and re-dumped a synthetic database with networking disabled.

### Hosted release checklist

1. Obtain owner approval before any push. The feature branch can trigger automatic staging deployment. Confirm the installed release, staging markers, exact database and TLS identity, migration prefix, publication inventory and upload hashes. Use independent test fixtures for deployment verification.
2. Require the exact approved commit and migration. Use the existing protected preflight and native encrypted recovery workflow. The rehearsal now expects only the account migration after R2B. It compares all old table columns and requires empty new tables and null legacy links. Stop if the prefix, inventories, uploaded media or recovery proof differ.
3. Keep the write freeze in place during cutover. Keep external mail and payments disabled. Verify readiness, expected history and application release identity before reopening. On failure maintain the write freeze, restore the verified native dump and matching application and media backup, and recheck inventory. A down migration discards participant data and is unsuitable for recovery.
4. Verify the password gate, account availability and normal [participant journeys](staging-participants.md). Staging does not use a private activation file.
5. Production requires separate approval, a verified sender and an independently protected production configuration. The release tooling here does not grant activation or change hosted settings.

## Retention and LIGA6A handoff

Archive profiles to preserve participation. Before a deletion workflow is enabled, decide retention for inactive signups, contact details, account tokens, profile revisions, registrations, competition history, delivery captures and backups. Plan scheduled cleanup of expired tokens and abandoned unverified accounts. Verify identity before erasure, transfer or archive owned teams, revoke credentials, preserve required competition records, and pseudonymize contacts where appropriate. Include backup expiry and recovery procedures in the policy. These controls do not establish GDPR compliance.

LIGA6A should consume server-calculated entry prices in minor units by currency, retain immutable receipt values and account for organizer corrections separately. Distinguish fee eligibility from settlement. Waiting-list prices are conditional, and reserved capacity must use the existing allocation transaction, expiry and retry semantics. Define the responsible payer, group versus individual billing, offer deadlines, cancellations, refund policy and reconciliation before implementation. This checkpoint includes no payment provider, transactions, payment dashboard or subscription logic.

LIGA5-GUIDES remains deferred. Cover account creation and verification, switching workspaces, team management, category and squad selection, fee review, waiting-list decisions, withdrawal limits and credential recovery after the participant and payment workflows are settled.
