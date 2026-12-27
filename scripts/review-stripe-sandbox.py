"""Opt-in LIGA6B1 acceptance. Uses only synthetic registrations and Stripe-hosted test forms."""
import argparse
import os
import re
import sys
import traceback
import time
import uuid
from urllib.parse import urlsplit

from stripe_sandbox import Sandbox, Relay, CheckFailed, check, deliver, ROOT
from stripe_journal import snapshot, verify

sys.path.insert(0, str(ROOT / "artifacts/liga6b1-browser-deps"))
from playwright.sync_api import expect
from stripe_fixture import guest, run


def webhook(relay, db, kind, resource):
    event, raw, signature = relay.take(kind, resource)
    before = snapshot(db)
    check(deliver(raw + b" ", signature) == 400 and snapshot(db) == before,
          "Tampered payload was not rejected cleanly.")
    status = deliver(raw, signature)
    check(status == 204, f"Application returned HTTP {status} for {kind}.")
    after = snapshot(db)
    check(after[1] == before[1] + 1 and deliver(raw, signature) == 204 and snapshot(db) == after,
          "Webhook receipt or duplicate delivery check failed.")
    print("PASS  Signed " + kind + ", tamper rejection and replay.", flush=True)
    return event


def card_form(page):
    deadline = time.monotonic() + 25
    while time.monotonic() < deadline:
        for frame in page.frames:
            if urlsplit(frame.url).netloc in ("checkout.stripe.com", "js.stripe.com") and (
                    frame.url.startswith("https://") and frame.locator("input[autocomplete=cc-number]").is_visible()):
                return frame
        page.wait_for_timeout(200)
    raise CheckFailed("Stripe card form did not open.")


def checkout(api, browser, base, scenario):
    multi = scenario == "card"
    currency = "EUR" if scenario == "3ds" else "DKK"
    ctx, page, panel = guest(browser, base, multi=multi, currency=currency)
    with page.expect_response(lambda r: r.url.startswith(base.API + "/api/payments/") and
                              r.url.endswith("/command") and r.request.method == "POST") as response:
        panel.locator("button.primary").click()
    result = response.value
    check(result.ok, f"Local Checkout returned HTTP {result.status}.")
    reference = urlsplit(result.url).path.split("/")[-2]
    page.wait_for_url(re.compile(r"^https://checkout\.stripe\.com/[cg]/pay/cs_test_[a-zA-Z0-9]+([#?]|$)"),
                      wait_until="domcontentloaded", timeout=35000)
    sid = urlsplit(page.url).path.split("/")[-1]
    session = api.session(sid)
    items = sorted((i["quantity"], i["price"]["unit_amount"]) for i in session["line_items"]["data"])
    expected = [(1, 35000), (9, 4525)] if multi else [(1, 2500 if currency == "EUR" else 35000)]
    check(session["status"] == "open" and session["payment_method_types"] == ["card"] and
          session["currency"] == currency.lower() and items == expected and
          session["amount_total"] == sum(q * p for q, p in expected), "Incorrect hosted pricing or methods.")
    card_form(page)
    print(f"PASS  Hosted test form, {currency} {session['amount_total']/100:.2f} and line items.", flush=True)
    return ctx, page, session, base.API + "/api/admin/payments/review-spring/" + reference


def cancel(page, api, relay, db, session):
    page.locator("a[href*='/cancel'], [data-testid='business-link']").first.click(timeout=8000)
    page.wait_for_url(session["cancel_url"])
    expect(page.locator(".checkout h3")).to_have_text("Payment pending", timeout=15000)
    page.get_by_role("button", name="Cancel checkout", exact=True).click()
    expect(page.locator(".checkout h3")).to_have_text("Cancelled", timeout=15000)
    sid = session["id"]
    event = webhook(relay, db, "checkout.session.expired", sid)
    verify(db, api.session(sid), [], [event])
    print("PASS  Unpaid return, explicit cancellation, expiry and zero movement.", flush=True)


def submit(page, scenario):
    # Stripe's published interactive test scenarios. No card data touches LIGA CUP.
    numbers = {"decline": "4000000000000002", "card": "4242424242424242", "3ds": "4000000000003220"}
    form = card_form(page)
    check(urlsplit(page.url).netloc == "checkout.stripe.com", "Checkout origin changed.")
    form.locator("input[autocomplete=email]").first.fill("sandbox-coach@example.test")
    country = form.locator("select[name=country], #billingCountry").first
    if country.is_visible():
        country.select_option("DK")
    for field, value in [("cc-number", numbers[scenario]), ("cc-exp", "1234"), ("cc-csc", "123"),
                         ("cc-name", "Sandbox Coach")]:
        form.locator(f"input[autocomplete={field}]").first.fill(value)
    postal = form.locator("input[autocomplete=postal-code]").first
    if postal.is_visible():
        postal.fill("2100")
    optin = form.locator("input[name=linkOptIn]")
    if optin.is_visible() and optin.is_checked():
        optin.uncheck()
    form.locator("button[type=submit]").first.click()
    if scenario == "decline":
        expect(form.get_by_text(re.compile("declined", re.I)).first).to_be_visible(timeout=25000)
    if scenario == "3ds":
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            for frame in page.frames:
                if not frame.url.startswith("https://testmode-acs.stripe.com/"):
                    continue
                button = frame.locator("#test-source-authorize-3ds")
                if button.is_visible():
                    frame.wait_for_load_state("load")
                    # The simulator renders its buttons before the challenge finishes opening.
                    page.wait_for_timeout(1200)
                    button.click()
                    return
            page.wait_for_timeout(250)
        raise CheckFailed("3D Secure test challenge did not appear.")


def owner_request(owner, headers, admin, command=None):
    url = admin + ("/command" if command else "/status")
    if command:
        headers = {**headers, "Idempotency-Key": str(uuid.uuid4())}
    response = owner.request.post(url, headers=headers, data=command or {})
    check(response.ok, f"Organizer payment endpoint returned HTTP {response.status}.")
    data = response.json()
    check(data["testMode"] is True and data["provider"] == "stripe", "Unexpected payment provider.")
    return data


def refund(api, relay, db, session, events, owner, headers, admin):
    status = owner_request(owner, headers, admin)
    check(status["state"] == "Paid", "Organizer did not see a paid registration.")
    intent = session["payment_intent"]["id"]
    amounts = [1234, 2500, 71991] if len(status["lines"]) == 2 else [session["amount_total"]]
    for index, amount in enumerate(amounts):
        receipt, = status["receipts"]
        final = index == len(amounts) - 1
        command = dict(action="Refund", checkout=receipt["checkout"], revision=status["revision"])
        if not final:
            command.update(entryId=status["lines"][index]["entryId"], refundMinor=amount)
        status = owner_request(owner, headers, admin, command)
        check(status["state"] == ("Refunded" if final else "PartiallyRefunded") and
              status["totals"][0]["refundedMinor"] == sum(amounts[:index + 1]), "Refund total differs.")
        refunds = api.get("refunds?payment_intent=" + intent)["data"]
        check(sorted(r["amount"] for r in refunds) == sorted(amounts[:index + 1]), "Unexpected Stripe refunds.")
        match, = [r for r in refunds if r["amount"] == amount]
        events.append(webhook(relay, db, "refund.created", match["id"]))
        verify(db, api.session(session["id"]), refunds, events)
        print(f"PASS  {status['state']}, {receipt['currency']} {amount/100:.2f} refund, journal and places.",
              flush=True)
    check(not status["receipts"], "Unexpected refundable balance.")


def paid(page, api, relay, db, session, owner, headers, admin, case, restart_api):
    sid = session["id"]
    events = []
    before = snapshot(db)
    held = []
    if case == "card":
        submit(page, "decline")
        declined = api.session(sid)
        check(declined["status"] == "open" and declined["payment_status"] == "unpaid" and
              snapshot(db) == before, "Decline did not leave the original checkout unpaid.")
        print("PASS  Stripe decline, open Session, zero new movements.", flush=True)
        events.append(webhook(relay, db, "payment_intent.payment_failed", declined["payment_intent"]["id"]))
        check(snapshot(db)[0] == before[0], "Decline posted a movement.")
        # Pause the browser's own status read until we prove the signed event settled the ledger.
        page.route("**/api/payments/*/status", lambda route: held.append(route))
    submit(page, case)
    page.wait_for_url(session["success_url"], timeout=40000)
    current = api.session(sid)
    intent = current["payment_intent"]
    if case == "card":
        check(snapshot(db)[0] == before[0], "Browser reconciled before the webhook.")
        restart_api()
        print("PASS  Local API restarted between Stripe capture and webhook delivery.", flush=True)
    else:
        expect(page.locator(".checkout h3")).to_have_text("Paid", timeout=25000)
        verify(db, current, [], [])
        check(snapshot(db)[1] == before[1], "Expected delayed webhooks.")
        check(intent["latest_charge"]["payment_method_details"]["card"]["three_d_secure"]["result"]
              == "authenticated", "Stripe did not confirm authentication.")
        print("PASS  3D Secure authentication and status reconciliation before events.", flush=True)
    events.append(webhook(relay, db, "checkout.session.completed", sid))
    verify(db, current, [], events)
    events.append(webhook(relay, db, "payment_intent.succeeded", intent["id"]))
    verify(db, current, [], events)
    if case == "card":
        page.unroute("**/api/payments/*/status")
        for route in held:
            route.continue_()
    expect(page.locator(".checkout h3")).to_have_text("Paid", timeout=25000)
    page.reload()
    expect(page.locator(".checkout h3")).to_have_text("Paid", timeout=25000)
    print("PASS  Capture, original-tab return, reload and journal.", flush=True)
    refund(api, relay, db, current, events, owner, headers, admin)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--account-sha256", help="Pre-confirm the selected sandbox by account ID digest")
    parser.add_argument("--case", choices=["cancel", "card", "3ds", "all"], default="all")
    args = parser.parse_args()
    check(__debug__ and not os.getenv("CI"), "Manual local review only.")
    for name in list(os.environ):
        if name.upper().startswith(("STRIPE", "PAYMENTS__", "LIGACUP_REVIEW_", "DEBUG", "PWDEBUG")):
            del os.environ[name]
    api = Sandbox(args.account_sha256)

    def review(owner, headers, db, base, restart_api):
        for case in ("cancel", "card", "3ds") if args.case == "all" else (args.case,):
            print("Checking", case, flush=True)
            ctx, page, session, admin = checkout(api, owner.browser, base, case)
            try:
                if case == "cancel":
                    cancel(page, api, relay, db, session)
                else:
                    paid(page, api, relay, db, session, owner, headers, admin, case, restart_api)
            finally:
                ctx.close()
        print("Journal totals (movements, webhook receipts)", snapshot(db))

    with Relay().start() as relay, api.listen(relay) as config:
        run(config, review)


if __name__ == "__main__":
    try:
        main()
    except CheckFailed as error:
        print("FAIL ", str(error))
        sys.exit(1)
    except Exception as error:
        # Playwright exceptions may contain credentials, page text or an entire Checkout URL.
        frames = traceback.extract_tb(error.__traceback__)
        print("FAIL ", type(error).__name__, [(f.name, f.lineno) for f in frames if "scripts" in f.filename])
        sys.exit(1)
