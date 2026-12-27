"""Compare sandbox API results with the local LIGA CUP SQLite journal."""
import hashlib
import json
import sqlite3
from collections import Counter
from contextlib import closing, contextmanager
from pathlib import Path

# Stored enum values from LigaCup.Domain/Entities/Payments.cs.
CAPTURE, REFUND = 1, 2
PAID, CANCELLED, EXPIRED, PARTIALLY_REFUNDED, REFUNDED = 2, 4, 5, 7, 8


@contextmanager
def _journal(db_path):
    try:
        uri = Path(db_path).resolve().as_uri() + "?mode=ro"
        with closing(sqlite3.connect(uri, uri=True)) as db:
            db.execute("BEGIN")  # Keep all checks on one committed snapshot.
            yield db
    except (OSError, sqlite3.Error):
        raise RuntimeError("Could not read the local payment journal.") from None


def snapshot(db_path):
    """Return movement and webhook receipt counts for a duplicate-delivery check."""
    with _journal(db_path) as db:
        return db.execute("""
            SELECT (SELECT COUNT(*) FROM PaymentMovement),
                   (SELECT COUNT(*) FROM PaymentEvent WHERE EventKey GLOB 'webhook/*')
        """).fetchone()


def _expected(session, refunds):
    if (session.get("livemode") is not False or not str(session.get("id")).startswith("cs_test_")
            or session.get("mode") != "payment"):
        raise RuntimeError("Expected a sandbox Checkout Session.")
    pi = session.get("payment_intent")
    total, currency = session.get("amount_total"), session.get("currency")
    if not isinstance(total, int) or total <= 0 or currency not in ("dkk", "eur", "sek"):
        raise RuntimeError("Invalid sandbox checkout amount or currency.")
    if session.get("status") == "expired":
        if (refunds or session.get("payment_status") != "unpaid"
                or pi is not None and (not isinstance(pi, dict) or pi.get("amount_received") != 0)):
            raise RuntimeError("Expired checkout has unexpected financial activity.")
        return {}, (CANCELLED, EXPIRED)

    if (session.get("status") != "complete" or session.get("payment_status") != "paid"
            or not isinstance(pi, dict) or pi.get("livemode") is not False
            or not str(pi.get("id")).startswith("pi_") or pi.get("status") != "succeeded"
            or pi.get("amount") != total or pi.get("amount_received") != total or pi.get("currency") != currency):
        raise RuntimeError("Checkout and captured PaymentIntent disagree.")
    expected = {(CAPTURE, pi["id"]): total}
    refunded = 0
    for refund in refunds:
        key = (REFUND, str(refund.get("id")))
        if (not key[1].startswith("re_") or key in expected or refund.get("status") != "succeeded"
                or refund.get("payment_intent") != pi["id"] or refund.get("currency") != currency
                or refund.get("livemode", False) is not False
                or not isinstance(refund.get("amount"), int) or refund["amount"] <= 0):
            raise RuntimeError("Invalid or duplicate sandbox refund.")
        expected[key] = refund["amount"]
        refunded += refund["amount"]
    charge = pi.get("latest_charge")
    if refunded > total or isinstance(charge, dict) and charge.get("amount_refunded") != refunded:
        raise RuntimeError("Stripe charge and refund totals disagree.")
    state = REFUNDED if refunded == total else PARTIALLY_REFUNDED if refunded else PAID
    return expected, (state,)


def verify(db_path, session, refunds, events):
    """Require a settled attempt and durable receipts for the supplied event IDs."""
    expected, states = _expected(session, refunds)
    with _journal(db_path) as db:
        row = db.execute("""
            SELECT a.Id, a.State, a.AmountMinor, lower(a.Currency)
            FROM PaymentAttempt a
            JOIN MerchantConfiguration c ON c.Id = a.ConfigurationId
            JOIN PaymentEvent e ON e.AttemptId = a.Id
            WHERE e.EventKey = ? AND c.Provider = 'stripe' AND c.Mode = 1 AND c.Realm IN (0, 1)
              AND a.OpenRegistrationId IS NULL AND a.ReviewReason IS NULL
        """, ("resource/" + session["id"],)).fetchone()
        if not row or row[1] not in states or row[2:] != (session.get("amount_total"), session.get("currency")):
            raise RuntimeError("No matching settled local sandbox attempt.")
        attempt = (row[0],)
        count, done = db.execute("""
            SELECT COUNT(*), COUNT(CompletedUtc) FROM PaymentOperation WHERE AttemptId = ?
        """, attempt).fetchone()
        if not count or count != done:
            raise RuntimeError("Payment operations are missing or unresolved.")
        receipts = {key for key, in db.execute("""
            SELECT EventKey FROM PaymentEvent WHERE AttemptId = ?
              AND Outcome IN ('webhookVerified', 'webhookAlreadyApplied')
        """, attempt)}
        for event_id in events:
            # PaymentWorkflow.ReceiptKey hashes the JSON-encoded ID, including quotes.
            digest = hashlib.sha256(json.dumps(event_id).encode()).hexdigest().upper()
            if "webhook/" + digest not in receipts:
                raise RuntimeError("Expected webhook receipt was not committed.")

        movements, captures, line_refunds = Counter(), Counter(), Counter()
        for kind, ref, line, amount in db.execute("""
            SELECT Kind, TransactionReference, ObligationId, AmountMinor
            FROM PaymentMovement WHERE AttemptId = ?
        """, attempt):
            movements[kind, ref] += amount
            if kind == CAPTURE:
                captures[line] += amount
            elif kind == REFUND:
                line_refunds[line] += amount
        if movements != expected:
            raise RuntimeError("Journal transaction references or amounts disagree with Stripe.")
        if expected:
            # Submitted and Accepted places remain occupied even after a full refund.
            occupied = dict(db.execute("""
                SELECT p.ObligationId, p.AmountMinor FROM PaymentAllocation p
                JOIN PaymentObligation o ON o.Id = p.ObligationId
                JOIN RegisteredTeams t ON t.Id = o.RegisteredTeamId AND t.RegistrationId = p.RegistrationId
                JOIN Registrations r ON r.Id = p.RegistrationId
                WHERE p.AttemptId = ? AND t.Allocation IN (0, 3) AND r.Status IN (0, 1)
                  AND t.OfferingId IS NOT NULL
            """, attempt))
            if captures != occupied or any(amount > captures[line] for line, amount in line_refunds.items()):
                raise RuntimeError("Occupied places or line balances changed unexpectedly.")
