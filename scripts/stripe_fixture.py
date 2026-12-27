"""Disposable LIGA6B1 host and synthetic participants for opt-in sandbox acceptance."""
import importlib.util
import re
import secrets
from pathlib import Path

from playwright.sync_api import expect


def run(config: str, review):
    """Run a local review against a fresh SQLite site, with an API restart hook."""
    spec = importlib.util.spec_from_file_location("payments", Path(__file__).with_name("review-liga6a.py"))
    payments = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(payments)
    base = payments.base
    base.WEB = "http://127.0.0.1:42611"
    base.API = "http://127.0.0.1:52611"

    def prepare(pw, password, site, restart_api):
        with pw.chromium.launch(channel="msedge", headless=True) as browser:
            owner = browser.new_context()
            auth, editor = payments.registration.seed(owner, password, None)
            headers = {"Authorization": "Bearer " + auth["token"]}
            listing = owner.request.get(editor, headers=headers).json()
            offers = listing["offerings"]
            offers[0].update(capacity=16)
            offers[1].update(capacity=16, currency="EUR", feeMinor=2500)
            offers[2].update(pricingModel="PerPlayer", feeMinor=4525)
            if not owner.request.post(editor, data=listing, headers=headers).ok:
                raise RuntimeError("Could not configure synthetic tournament fees.")
            activation = owner.request.post(
                base.API + "/api/admin/payments/configuration/stripe",
                headers=headers, data={"active": True, "currencies": ["DKK", "EUR"]})
            if not activation.ok:
                raise RuntimeError(f"Local Stripe sandbox activation failed (HTTP {activation.status}).")
            review(owner, headers, site.parent / "review.db", base, restart_api)

    base.main(prepare, with_media=False, stripe_test=config)


def guest(browser, base, *, multi=False, currency="DKK", method="Debit or credit card"):
    """Register a synthetic guest and stop at the payment button. Caller owns the context."""
    if currency not in ("DKK", "EUR") or (multi and currency != "DKK"):
        raise ValueError("Choose DKK for multi-team registration or DKK/EUR for one team.")
    context = browser.new_context(locale="en-GB", timezone_id="Europe/Copenhagen")
    try:
        listing = context.request.get(base.API + "/api/listings/review-spring").json()
        category = next(o["id"] for o in listing["offerings"] if o["currency"] == currency
                        and o["pricingModel"] == "PerTeam")
        page = context.new_page()
        page.goto(base.WEB)
        page.evaluate("localStorage.setItem('ligacup.language','en')")
        page.goto(f"{base.WEB}/review-spring/registration?category={category}")
        tag = secrets.token_hex(4)

        def click(label):
            page.get_by_role("button", name=label, exact=True).click()

        def fill(label, value):
            page.get_by_label(label, exact=True).fill(value)

        fill("Team name", "Fjord IF Blue " + tag)
        if multi:
            click("Add another team")
            page.get_by_role("combobox").nth(1).click()
            page.get_by_role("option", name=re.compile("U11")).click()
            page.get_by_label("Team name", exact=True).nth(1).fill("Fjord IF Green " + tag)
            page.locator("fieldset input[type=number]").last.fill("9")
        click("Continue")
        fill("Club name", "Fjord IF")
        fill("Full name", "Synthetic Coach")
        fill("Email address", f"coach-{tag}@example.test")
        fill("Telephone number", "+45 4444 0001")
        click("Review registration")
        click("Submit registration")
        panel = page.locator(".checkout")
        expect(panel).to_contain_text("Awaiting payment", timeout=30000)
        button = panel.locator("button.primary")
        option = panel.locator(".method").filter(has_text=method).first
        expect(option).to_be_visible()
        option.click()
        expect(button).to_contain_text("757.25" if multi else "350" if currency == "DKK" else "25")
        return context, page, panel
    except Exception:
        context.close()
        raise
