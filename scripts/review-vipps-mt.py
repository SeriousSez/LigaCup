"""Opt-in Danish MT review. No tunnel, hosted changes, secret files or provider UI automation."""
import argparse
import http.client
import importlib.util
import json
import re
import sqlite3
import ssl
import sys
import time
import uuid
from contextlib import closing
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "artifacts/liga6b1-browser-deps"))
from stripe_fixture import guest  # Shared synthetic registration form only.

spec = importlib.util.spec_from_file_location("payments", Path(__file__).with_name("review-liga6a.py"))
payments = importlib.util.module_from_spec(spec)
spec.loader.exec_module(payments)
base = payments.base
base.WEB = "https://127.0.0.1:42622"
base.API = "http://127.0.0.1:52622"


def require(condition):
    if not condition:
        raise RuntimeError("Review check failed")


def masked(label):
    import msvcrt
    require(sys.stdin.isatty() and sys.stdout.isatty())
    print(label + " (MT only) ", end="", flush=True)
    value = ""
    while True:
        ch = msvcrt.getwch()
        if ch in ("\r", "\n"):
            print()
            require(16 <= len(value) <= 512)
            return value
        if ch in ("\x03", "\x1b"):
            raise KeyboardInterrupt
        if ch == "\b" and value:
            print("\b \b", end="", flush=True)
            value = value[:-1]
        elif "!" <= ch <= "~":
            value += ch
            print("*", end="", flush=True)


def credentials():
    msn = input("Dedicated Danish MT test sales unit MSN (blank cancels) ").strip()
    require(re.fullmatch(r"[1-9][0-9]{3,9}", msn))
    require(input("Verify TEST and DKK in the portal. Type MT to proceed ") == "MT")
    return dict(Organization=1, Version=1, Environment="MT", Country="DK", Msn=msn,
                ClientId=masked("Client ID"), ClientSecret=masked("Client secret"),
                SubscriptionKey=masked("Subscription key"))


def audit(db, key):
    """Independently compare every committed capture/refund and adjustment key with MT."""
    headers = {"Ocp-Apim-Subscription-Key": key["SubscriptionKey"], "Merchant-Serial-Number": key["Msn"],
               "Vipps-System-Name": "ligacup", "Vipps-System-Version": "2.0"}

    def fetch(path, auth=None):
        with closing(http.client.HTTPSConnection("apitest.vipps.no", timeout=12)) as api:
            api.request("POST" if auth else "GET", path, headers={**headers, **(auth or {})})
            response = api.getresponse()
            require(response.status == 200)
            return json.loads(response.read())

    token = fetch("/accesstoken/get", {"client_id": key["ClientId"], "client_secret": key["ClientSecret"]})
    headers["Authorization"] = "Bearer " + token["access_token"]
    with closing(sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)) as sql:
        require(sql.execute("SELECT COUNT(*) FROM PaymentOperation WHERE CompletedUtc IS NULL").fetchone()[0] == 0)
        rows = sql.execute("""SELECT a.Id, a.ProviderReference, a.AmountMinor, a.Currency, a.ReviewReason
            FROM PaymentAttempt a JOIN MerchantConfiguration c ON a.ConfigurationId=c.Id
            WHERE c.Provider='vipps' AND c.Mode=1 AND c.Realm=0 AND a.OpenRegistrationId IS NULL""").fetchall()
        require(len(rows) >= 2 and len(rows) == sql.execute("SELECT COUNT(*) FROM PaymentAttempt").fetchone()[0])
        for attempt, reference, amount, currency, review in rows:
            ref = reference.split("/")[-1]
            require(re.fullmatch("[0-9a-f]{32}", ref) and currency == "DKK" and review is None)
            path = "/epayment/v1/payments/" + ref
            detail, history = fetch(path), fetch(path + "/events")
            require(detail["reference"] == ref and detail["amount"] == {"value": amount, "currency": currency})
            aggregate = detail.get("aggregate") or {}
            for kind, field, event, action in [(1, "capturedAmount", "CAPTURED", 3), (2, "refundedAmount", "REFUNDED", 8)]:
                total = sql.execute("SELECT COALESCE(SUM(AmountMinor),0) FROM PaymentMovement WHERE AttemptId=? AND Kind=?",
                                    (attempt, kind)).fetchone()[0]
                ops = sql.execute("SELECT ProviderKey, AmountMinor FROM PaymentOperation WHERE AttemptId=? AND Action=?",
                                  (attempt, action)).fetchall()
                expected = sorted((op.split("/")[-1], value) for op, value in ops)
                actual = sorted((e["idempotencyKey"], e["amount"]["value"]) for e in history if e["name"] == event
                                and e["success"] and e["reference"] == ref and e["amount"]["currency"] == currency)
                require(expected == actual and sum(v for _, v in actual) == total == aggregate.get(field, {}).get("value", 0))
    print("PASS  All MT operations closed. Provider history and journal agree.")


def exercise(args, key, pw, password, site, restart):
    with pw.chromium.launch(channel="msedge", headless=not args.review,
                            args=["--ignore-certificate-errors-spki-list=" + args.pin]) as browser:
        owner = browser.new_context()
        auth, editor = payments.registration.seed(owner, password, None)
        headers = {"Authorization": "Bearer " + auth["token"]}
        listing = owner.request.get(editor, headers=headers).json()
        listing["offerings"][2].update(pricingModel="PerPlayer", feeMinor=4525)
        require(owner.request.post(editor, data=listing, headers=headers).ok)
        config = base.API + "/api/admin/payments/configuration" + ("/vipps" if key else "")
        require(owner.request.post(config, data=dict(active=True, currencies=["DKK"]), headers=headers).ok)
        if not key:
            guest(browser, base, multi=True, method="Start checkout")
            restart()
            print("PASS  Local HTTPS, synthetic guest, DKK 757.25, simulation and restart. No MT requests.")
            return

        def post(url, **command):
            auth_headers = dict(headers)
            if command:
                auth_headers["Idempotency-Key"] = str(uuid.uuid4())
            response = owner.request.post(url + ("/command" if command else "/status"), headers=auth_headers, data=command)
            require(response.ok)
            result = response.json()
            require(result["provider"] == "vipps" and result["testMode"])
            return result

        def wait_for(url, state, seconds=100):
            deadline = time.monotonic() + seconds
            while time.monotonic() < deadline:
                view = post(url)
                if view["state"] == state:
                    return view
                require(view["state"] in ("Pending", "Authorized", "RefundPending", "ReconciliationRequired"))
                time.sleep(5)
            raise TimeoutError()

        for scenario in ["cancel", "approve"] + (["expiry"] if args.expiry else []):
            ctx, page, panel = guest(browser, base, multi=scenario == "approve", method="Pay with MobilePay")
            with page.expect_response(lambda r: r.url.startswith(base.API + "/api/payments/") and
                                      r.url.endswith("/command") and r.request.method == "POST", timeout=45000) as receipt:
                panel.locator("button.primary").click()
            require(receipt.value.ok)
            reference = urlsplit(receipt.value.url).path.split("/")[-2]
            url = base.API + "/api/admin/payments/review-spring/" + reference
            page.wait_for_url(re.compile(r"^https://pay-mt\.(mobilepay\.dk|mobilepay\.fi|vipps\.no)(?:/|\?)"), timeout=45000)
            if scenario == "cancel":
                pending = post(url)
                require(pending["state"] == "Pending" and re.fullmatch("[a-f0-9]{32}", pending["checkout"]))
                page.goto(base.WEB + "/payment/" + pending["checkout"] + "/return")
                panel.get_by_role("button", name="Cancel checkout").click(timeout=30000)
                wait_for(url, "Cancelled")
                print("PASS  MT creation, explicit termination and zero cash.")
            elif scenario == "expiry":
                print("Leave this test payment untouched for about ten minutes.", flush=True)
                time.sleep(595)
                wait_for(url, "Expired", 160)
                print("PASS  Natural MT expiry.")
            else:
                restart()
                print("Use the generated Danish test phone on the MT page and approve DKK 757.25 in the MT app.", flush=True)
                paid = wait_for(url, "Paid", 590)
                require(paid["totals"][0]["capturedMinor"] == 75725)
                print("PASS  MT approval, recovery across restart and confirmed capture.")
                post(url, action="Refund", revision=paid["revision"], checkout=paid["receipts"][0]["checkout"],
                     entryId=paid["lines"][0]["entryId"], refundMinor=1234)
                partial = wait_for(url, "PartiallyRefunded")
                post(url, action="Refund", revision=partial["revision"], checkout=partial["receipts"][0]["checkout"])
                require(wait_for(url, "Refunded")["totals"][0]["refundedMinor"] == 75725)
                print("PASS  Partial and remaining refunds confirmed.")
            ctx.close()
        audit(site.parent / "review.db", key)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("pem", type=Path)
    parser.add_argument("pin")
    parser.add_argument("--review", action="store_true")
    parser.add_argument("--expiry", action="store_true")
    args = parser.parse_args()
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.load_cert_chain(args.pem)
    key = credentials() if args.review else None
    base.main(lambda *parts: exercise(args, key, *parts), with_media=False,
              vipps_test=json.dumps([key]) if key else "", web_tls=tls)


if __name__ == "__main__":
    try:
        main()
    except (Exception, KeyboardInterrupt) as error:
        # Never print a traceback, browser URL, raw error, credential or API response.
        print(type(error).__name__, "Review incomplete. Check the dedicated MT unit for outstanding work before retrying.")
        sys.exit(1)
