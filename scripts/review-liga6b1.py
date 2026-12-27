"""Local Angular regression. Intercept checkout HTTP in Edge. No calls to Stripe or synthetic Stripe UI."""
import importlib.util
import os
import re
import secrets
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("payments", Path(__file__).with_name("review-liga6a.py"))
payments = importlib.util.module_from_spec(spec)
spec.loader.exec_module(payments)
base = payments.base
base.OUT = base.ROOT / "artifacts/liga6b1"
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB = "http://127.0.0.1:42611"
base.API = "http://127.0.0.1:52611"


def review(pw, password, media, *, mobilepay=False):
    with pw.chromium.launch(channel="msedge", headless=True) as browser:
        for language, width in [("en", 1280), ("da", 320 if mobilepay else 390)]:
            en = language == "en"
            ctx = browser.new_context(viewport={"width": width, "height": 900}, timezone_id="Europe/Copenhagen")
            page = ctx.new_page()
            errors = []
            page.on("pageerror", lambda _: errors.append("page error"))
            page.goto(base.WEB)
            page.evaluate("lang=>localStorage.setItem('ligacup.language',lang)", language)
            handle, access = secrets.token_hex(16), secrets.token_hex(32)
            local = base.WEB + "/payment/" + handle + "/"
            status = "Outstanding"
            calls = []
            reference = "LC-TEST-2233"
            url = base.API + "/api/payments/" + reference
            provider = "vipps" if mobilepay else "stripe"
            checkout = ("https://pay-mt.mobilepay.dk/?token=fixture" if mobilepay else
                        "https://checkout.stripe.com/" + ("g" if en else "c") + "/pay/cs_test_fixture")
            destination = checkout

            def respond(route):
                nonlocal status
                request = route.request
                if request.method != "POST" or request.headers.get("x-checkout-access") != access:
                    errors.append("missing guest authorization")
                    return route.abort()
                action = request.post_data_json.get("action")
                calls.append(action)
                if action == "Checkout":
                    assert request.post_data_json["provider"] == provider
                    status = "Pending"
                elif action == "Cancel":
                    status = "Cancelled"
                balance = dict(amountMinor=35000, capturedMinor=35000 if status == "Paid" else 0,
                               dueMinor=0 if status == "Paid" else 35000, currency="DKK", refundedMinor=0)
                method = "mobilepay" if mobilepay else "card"
                data = dict(testMode=True, method=method, guest=True, history=[], title="Forårscup", state=status, revision="fixture", canAct=True, provider=provider,
                            checkout=handle if status in ("Pending","Authorized") else None, checkoutCurrency="DKK",
                            expiresUtc="2026-12-27T13:15:00Z", receipts=None,
                            redirect=destination if status == "Pending" else None,
                            lines=[dict(balance, name="Fjord IF Blå", category="U11", pricingModel="PerTeam",
                                        quantity=1, unitPriceMinor=35000, allocation="Submitted", creditMinor=0)],
                            totals=[dict(balance, providers=[dict(provider=provider, methods=[method], reservationMinutes=15)])])
                route.fulfill(json=data, headers={"access-control-allow-origin": base.WEB,
                              "access-control-allow-credentials": "true", "cache-control": "private, no-store"})

            page.route(url + "/*", respond)
            # Exercise the navigation and return without ever sending a network request to Stripe.
            def redirect(route):
                if route.request.url != checkout:
                    errors.append("unexpected destination")
                    return route.abort()
                route.fulfill(status=302, headers={"location": local + ("return" if en or mobilepay else "cancel")})
            page.route(re.compile(r"^https://"), redirect)
            page.goto(local + "return")
            expect(page.locator("section [role=alert]")).to_be_visible()
            assert not calls
            page.evaluate("""([handle,reference,access])=>sessionStorage.setItem('ligacup.return.'+handle,
                 JSON.stringify({reference,access,slug:'',manual:false}))""", [handle, reference, access])
            page.reload()
            panel = page.locator(".checkout")
            expect(panel.locator("h3")).to_have_text("Awaiting payment" if en else "Afventer betaling")
            page.evaluate("handle=>sessionStorage.removeItem('ligacup.return.'+handle)", handle)

            # A malformed resume URL must neither navigate nor save a guest capability.
            unsafe = (checkout.replace(".com/", ".com.invalid/"), checkout.replace("/pay/", "/other/"),
                      checkout.replace(".com/", ".com/other/../"))
            if mobilepay:
                unsafe = (checkout.replace(".dk/", ".dk.invalid/"), checkout.replace("-mt", ""),
                          checkout.replace(".dk/", ".dk:8888/"), checkout.replace("//", "//user@"))
            for destination in unsafe:
                status = "Pending"
                with page.expect_response(url + "/status"):
                    panel.locator(".refresh").click()
                expect(panel.locator("h3")).to_have_text("Payment pending" if en else "Betaling i gang")
                panel.locator("button.primary").click()
                expect(panel.locator("[role=alert]")).to_be_visible()
                assert page.evaluate("handle=>sessionStorage.getItem('ligacup.return.'+handle)", handle) is None
            destination = checkout
            status = "Outstanding"
            panel.locator(".refresh").click()
            expect(panel.locator("h3")).to_have_text("Awaiting payment" if en else "Afventer betaling")
            def shot(stage):
                assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1")
                panel.screenshot(path=base.OUT / (language + "-" + stage + ".png"), animations="disabled")
            if mobilepay:
                expect(panel.locator(".method")).to_contain_text("MobilePay")
                shot("due")
            with page.expect_request(checkout):
                panel.locator("button.primary").click()
            page.wait_for_url(local + ("return" if en or mobilepay else "cancel"))
            expect(panel.locator("h3")).to_have_text("Payment pending" if en else "Betaling i gang")
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1")
            assert access not in page.url and reference not in page.url
            page.reload()
            expect(panel.locator("h3")).to_have_text("Payment pending" if en else "Betaling i gang")
            if mobilepay:
                shot("pending")
                if en:
                    status = "Authorized"
                    panel.locator(".refresh").click()
                    expect(panel.locator("h3")).to_have_text("Payment authorized")
                    expect(panel.locator("button.primary")).to_have_count(0)
                    shot("authorized")
            if en:
                status = "Paid"
                panel.locator(".refresh").click()
            else:
                expect(panel).to_contain_text("MobilePay-testappen" if mobilepay else "Du forlod Stripe")
                panel.locator("button.outlined").click()
            expect(panel.locator("h3")).to_have_text("Paid" if en else "Annulleret")
            assert calls.count("Checkout") == 1 and not errors
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1")
            page.locator("section").filter(has=panel).last.screenshot(path=base.OUT / (language + "-return.png"))
            ctx.close()
        print("Verified", provider, "redirect, unsafe URL rejection, original-tab access, reload, cancellation and paid UI with HTTP fixtures.")


if __name__ == "__main__":
    base.main(review, with_media=False)
