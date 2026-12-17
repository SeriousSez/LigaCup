# LIGA6A registration and payment handoff

For owner review only. No payment workflow, provider or collection policy has been authorized. Existing screens confirm participation and display prices. They do not prove settlement.

## Where an obligation could originate

| Existing path | Future financial boundary |
| --- | --- |
| Authenticated online | Link the financial line to the submitted entry. Verify the requesting user's current rights separately. Keep the submitting user and original team snapshot even if a manager leaves or archives the profile. Decide who may pay or see receipts. |
| Guest online | If retained, allow an entry without a user or managed team. Establish a separate, verified receipt and payment access mechanism. Knowing a reference or matching the supplied email is insufficient. Guest availability remains undecided. |
| Manual organizer | Preserve the organization, acting organizer and entry source. Decide whether the club pays later, the organizer records an offline settlement or a fee is waived. Each exception needs an authorized actor and reason. |
| Direct sporting team | No registration debt follows from creating a sporting team. Converting a registered entry must not bill it again. |
| Multiple teams | One registration can contain several categories, fees, contacts and allocation outcomes. Allocate amounts and subsequent adjustments by entry. Keep separate totals per currency. Partial cancellation or late acceptance can affect one line. |

[TeamRegistration and RegisteredTeam](../LigaCup.Domain/Entities/TeamRegistration.cs) hold the original receipt. Online covers both guest and authenticated submissions. Linked entries have managed team, submitter and profile fields. Preserve empty historical fields. The registration reference, operation hash and request hash support the existing submission workflow. A later financial operation needs its own idempotency and reconciliation history.

## Keep three independent records

1. **Registration** carries the party, tournament, source, status, event snapshot and submitted entries. The organizer's confirmation and historical participation survive later edits.
2. **Capacity** belongs to the entry. Submitted places, queue position, offers, reservations, accepted places and terminal outcomes determine occupancy under the existing rules. The registration header cannot represent every team's allocation.
3. **Financial activity** would record the payer, line, currency, authorized amount, receipts, reversals, adjustments and outstanding balance. A free place can be allocated with nothing due. Payment success alone must never allocate an expired place. A cancellation alone cannot prove a refund succeeded.

The [quote and submission logic](../LigaCup.API/Endpoints/RegistrationEndpoints.cs) recalculates the review and snapshots pricing on the server. Keep the original pricing model, integer minor-unit rate, quantity, fee, currency, original category, initial waiting status and event information. Never reprice a historical entry from a mutable listing or reusable team. Preserve the history even after sporting conversion, transfer or cancellation.

| Event | Handling to specify before implementation |
| --- | --- |
| Free or per team | A free line produces zero due and needs no collection. A per-team line uses one unit independent of squad size. |
| Per player | Use the entry quantity at the snapshotted rate. Squad corrections preserve the original count. Derive a separate debit or credit from the previous effective quantity and record who authorized it. |
| Waiting | Preserve the conditional quote and exclude it from the immediate total. An offer can reserve capacity while the recipient decides. Neither queueing nor an unaccepted offer constitutes a collected fee. |
| Offer accepted | Recheck eligibility and expiry atomically using the [capacity rules](../LigaCup.API/Endpoints/CapacityEndpoints.cs). Determine the financial consequence once for that entry, including previously agreed corrections. Decline or expiration releases capacity without adding a fee. |
| Cancellation or transfer | Preserve the original receipt and allocation changes. Resolve outstanding amounts, refunds and released places separately. Never silently replace the original fee or erase the history. |

For example, one free team, one team at DKK 250 and a waiting squad of eight at DKK 40 per player yield DKK 250 in allocated fees and DKK 320 conditional. Accepting the offer changes the eligible total to DKK 570. Correcting eight players to seven changes it by DKK −40. The recorded submission still shows eight players. None of these totals implies money received.

## Decisions for the owner

- Is payment due on submission, after organizer confirmation, on offer acceptance or by a later deadline? Who can confirm a place, and how long can it remain unpaid?
- Does checkout reserve capacity? Which clock wins if an offer or reservation expires while a payment succeeds? Decide whether late success requires manual reconciliation or automatic return.
- Who pays for multiple teams and how should a later offer, mixed currencies, failed line or partial settlement be handled?
- Who may correct quantities or change categories after payment? Decide cutoffs, repricing rules, additional collection, credits and waiver authority.
- Define withdrawal, organizer rejection, tournament cancellation and no-show policies. Specify refundable amounts, dates, fees, approvers, funding responsibility and handling of failed refunds.
- Decide guest availability and access, organizer versus platform responsibility, receipt identity, retention and financial visibility after role changes.

Before authorizing development, review examples covering retries, duplicate or out-of-order notifications, capacity races, late success, partial cancellation, correction after settlement and cross-organization denial. Durable message delivery belongs to LIGA6C.
