"""Exercise real local Angular, API and SQLite checkout with synthetic guest teams in Edge."""
import importlib.util
import os
import re
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("registration", Path(__file__).with_name("review-liga5a.py"))
registration = importlib.util.module_from_spec(spec)
spec.loader.exec_module(registration)
base = registration.base
base.ThreadingHTTPServer.request_queue_size = 64
base.WEB = "http://127.0.0.1:42601"
base.API = "http://127.0.0.1:52601"
base.OUT = base.ROOT / "artifacts/liga6a"
base.OUT.mkdir(exist_ok=True, parents=True)
os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST", str(base.OUT / "web/browser"))


def review(pw, password, media):
    with pw.chromium.launch(channel="msedge", headless=True) as browser:
        owner = browser.new_context(viewport={"width": 1366, "height": 960})
        auth, editor = registration.seed(owner, password, media)
        headers = {"Authorization": "Bearer " + auth["token"]}
        config = owner.request.get(editor, headers=headers).json()
        config["offerings"][2].update(pricingModel="PerPlayer", feeMinor=4525)
        assert owner.request.post(editor, data=config, headers=headers).ok
        admin = owner.new_page()
        admin.goto(base.WEB)
        admin.evaluate("localStorage.setItem('ligacup.language','en')")
        admin.evaluate("auth=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))", auth)
        admin.goto(base.WEB + "/admin/tournaments/review-spring/registrations")
        admin.locator("summary").filter(has_text="Simulated payments").click()
        admin.get_by_role("button", name="Enable simulation").click()
        admin.locator('dialog[open] button.primary').click()
        expect(admin.locator("summary").filter(has_text="Simulated payments")).to_contain_text("Enabled")
        errors = []
        for lang, width in [("en", 1366), ("da", 390)]:
            en = lang == "en"
            ctx = browser.new_context(viewport={"width": width, "height": 960}, timezone_id="Europe/Copenhagen")
            page = ctx.new_page()
            page.set_default_timeout(18000)
            page.on("pageerror", lambda e: errors.append(str(e)))
            page.goto(base.WEB)
            page.evaluate("lang=>localStorage.setItem('ligacup.language',lang)", lang)
            page.goto(base.WEB + "/review-spring/registration?category=" + str(config["offerings"][0]["id"]))

            def button(label):
                page.get_by_role("button", name=label, exact=True).click()

            def fill(label, value):
                page.get_by_label(label, exact=True).fill(value)

            def shot(name, language=lang):
                assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1")
                expect(page.locator(".guide-hint")).not_to_be_visible()
                panel.screenshot(path=base.OUT / (language + "-" + name + ".png"), animations="disabled")

            team = "Fjord IF Blå" if en else "Sundby IF Rød"
            fill("Team name" if en else "Holdnavn", team)
            if en:
                button("Add another team")
                page.get_by_role("combobox").nth(1).click()
                page.get_by_role("option", name=re.compile("U11")).click()
                page.get_by_label("Team name", exact=True).nth(1).fill("Fjord IF Grøn")
                page.locator("fieldset input[type=number]").last.fill("9")
            button("Continue" if en else "Fortsæt")
            fill("Club name" if en else "Klubnavn", "Fjord IF" if en else "Sundby IF")
            fill("Full name" if en else "Fulde navn", "Kim Prøve")
            fill("Email address" if en else "Mailadresse", "kim@example.test")
            fill("Telephone number" if en else "Telefonnummer", "+45 4444 0001")
            button("Review registration" if en else "Gennemse tilmelding")
            button("Submit registration" if en else "Send tilmelding")
            panel = page.locator(".checkout")
            expect(panel).to_contain_text("Awaiting payment" if en else "Afventer betaling")
            if en:
                expect(panel).to_contain_text("757.25")
            shot("due")
            panel.locator("button.primary").click()
            expect(panel).to_contain_text("Payment pending" if en else "Betaling i gang")
            shot("checkout")
            if en:
                page.reload()
                expect(panel).to_contain_text("Payment pending")
                panel.locator(".testing summary").click()
                button("Authorize only")
                expect(panel).to_contain_text("Payment authorized")
                panel.locator(".approval .primary").click()
            else:
                panel.locator(".approval .primary").click()
            expect(panel.locator("h3")).to_have_text("Paid" if en else "Betalt")
            shot("paid")
            ctx.close()

        page = admin
        page.reload()
        page.get_by_role("button", name="Fjord IF Blå", exact=True).click()
        page.locator(".finance-section > summary").click()
        panel = page.locator(".checkout")
        expect(panel.locator("h3")).to_have_text("Paid")
        panel.locator("summary").click()
        panel.locator("input").first.fill("1234")
        panel.get_by_role("button", name="Refund team").first.click()
        page.locator("dialog[open] .confirm-action").click()
        expect(panel.locator("h3")).to_have_text("Partially refunded")
        shot("refund", "en")
        panel.get_by_role("button", name="Refund remaining balance").click()
        page.locator("dialog[open] .confirm-action").click()
        expect(panel.locator("h3")).to_have_text("Refunded")
        assert not errors, errors
        print("Verified English desktop, Danish mobile, reload, authorization, capture, direct payment and owner refunds.")


if __name__ == "__main__":
    base.main(review, with_media=False)
