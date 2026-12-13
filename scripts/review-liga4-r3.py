"""Verify tournament email visibility in Edge against disposable local services."""
import importlib.util
import os
from pathlib import Path

from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("review_base", Path(__file__).with_name("review-liga4.py"))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
out = base.ROOT / "artifacts/liga4-r3"
evidence = base.ROOT / "docs/reviews/liga4-r3-screens"


def review(pw, password, media):
    with pw.chromium.launch(channel="msedge") as browser:
        owner = browser.new_context(viewport={"width": 1280, "height": 900}, reduced_motion="reduce")
        auth, _, _ = base.seed(owner, password, media)
        page = owner.new_page()
        page.goto(base.WEB)
        page.evaluate("""a => {localStorage.setItem('ligacup.auth', JSON.stringify(a));
            localStorage.setItem('ligacup.language','en');localStorage.setItem('ligacup-guide-hint-dismissed','true')}""", auth)
        page.goto(base.WEB+"/admin/org/contacts")
        orgrow = page.locator("app-contact-emails .contact").filter(has_text="teams@example.test")
        orgrow.get_by_role("button", name="Edit").click()
        expect(page.get_by_label("Show on the general website and contact page")).not_to_be_checked()
        expect(page.get_by_label("Available for tournament contact selection")).to_be_checked()
        expect(page.get_by_label("Use as an organization default for tournaments")).not_to_be_checked()
        page.locator("app-contact-emails").screenshot(path=evidence/"organization-en.png")

        # A new tournament inherits the office default. Make an override in a saved draft.
        page.goto(base.WEB+"/admin/org/create")
        steps = page.locator(".steps button")
        steps.nth(3).click()
        picker = page.locator(".contact-choice")
        office = picker.get_by_label("office@example.test", exact=False)
        teams = picker.get_by_label("teams@example.test", exact=False)
        expect(office).to_be_checked()
        expect(teams).not_to_be_checked()
        expect(picker.get_by_text("Organization default addresses", exact=True)).to_be_visible()
        page.goto(base.WEB+"/admin/org/plan/review-draft?step=4")
        expect(office).to_be_checked()
        teams.check()
        office.uncheck()
        expect(picker.get_by_text("Selected tournament addresses", exact=True)).to_be_visible()
        with page.expect_response(lambda r:r.request.method=="POST" and "/organizer/events/" in r.url) as reply:
            page.get_by_role("button",name="Save draft",exact=True).click()
        assert reply.value.ok
        page.evaluate("localStorage.setItem('ligacup.language','da')")
        page.reload()
        expect(teams).to_be_checked()
        expect(office).not_to_be_checked()
        expect(picker.get_by_text("De valgte adresser vises offentligt", exact=False)).to_be_visible()
        page.set_viewport_size({"width":390,"height":844})
        picker.screenshot(path=evidence/"wizard-da.png")
        picker.get_by_role("button",name="Brug organisationens standardadresser").click()
        expect(office).to_be_checked()
        expect(teams).not_to_be_checked()

        page.evaluate("localStorage.setItem('ligacup.language','en')")
        page.set_viewport_size({"width":1280,"height":900})
        # The existing tournament contact editor uses the same inheritance and override rules.
        page.goto(base.WEB+"/admin/tournaments/review-spring/commercial")
        page.locator(".section-choice .trigger").click()
        page.get_by_role("option",name="Enquiry contacts",exact=True).click()
        editor = page.locator("fieldset.panel")
        editor.get_by_role("button", name="Restore organization defaults").click()
        expect(editor.get_by_label("office@example.test",exact=False)).to_be_checked()
        with page.expect_response(lambda r:r.request.method=="POST" and "/admin/commercial/" in r.url) as reply:
            editor.get_by_role("button", name="Save changes", exact=True).click()
        assert reply.value.ok
        editor.get_by_label("teams@example.test",exact=False).check()
        editor.get_by_label("office@example.test",exact=False).uncheck()
        expect(editor.get_by_text("Selected tournament addresses",exact=True)).to_be_visible()
        page.get_by_role("heading",name="Enquiry contacts").scroll_into_view_if_needed()
        editor.screenshot(path=evidence/"editor-en.png")
        # Save an actual change to this published event through the editor.
        with page.expect_response(lambda r:r.request.method=="POST" and "/admin/commercial/" in r.url) as reply:
            page.locator("button.primary").filter(has_text="Save").last.click()
        assert reply.value.ok

        visitor = browser.new_context(viewport={"width":1100,"height":800})
        public = visitor.new_page()
        def addresses(selector, expected):
            links=public.locator(selector+' a[href^="mailto:"]')
            expect(links).to_have_count(len(expected))
            assert sorted(links.evaluate_all("els=>els.map(e=>e.getAttribute('href').slice(7))")) == sorted(expected)
        public.goto(base.WEB)
        addresses("app-home", ["office@example.test"])
        public.locator('header a[href="/kontakt"]').click()
        addresses("app-contact", ["office@example.test"])
        public.locator("app-contact").screenshot(path=evidence/"website-da.png")
        public.goto(base.WEB+"/review-spring")
        addresses("app-listing-detail", ["teams@example.test"])
        public.locator("app-listing-detail .contact").screenshot(path=evidence/"tournament-da.png")
        public.goto(base.WEB+"/review-live")
        addresses("app-tournament", ["office@example.test"])
        for path in ["/api/contact","/api/listings","/api/listings/review-live","/api/tournaments/review-spring"]:
            result=visitor.request.get(base.API+path)
            assert result.ok and "teams@example.test" not in result.text(),path
        assert visitor.request.get(base.API+"/api/listings/review-draft").status==404
        assert visitor.request.get(base.API+"/api/admin/organizer/contact-options").status==401
        print("Edge passed: owner settings, DA/EN, new tournament defaults, saved draft override, contact editor, general contact navigation, tournament-only publication and anonymous access.", flush=True)


if __name__=="__main__":
    base.OUT=out
    base.WEB="http://127.0.0.1:42783"
    base.API="http://127.0.0.1:52783"
    out.mkdir(parents=True,exist_ok=True)
    evidence.mkdir(parents=True,exist_ok=True)
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST",str(out/"browser-build/browser"))
    base.main(review)
