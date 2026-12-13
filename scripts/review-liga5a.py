"""Exercise public registration in Edge with a disposable loopback API and synthetic organizer."""
import argparse
import html
import importlib.util
import os
import re
import uuid
from pathlib import Path

from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("liga_review", Path(__file__).with_name("review-liga4.py"))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
out = base.ROOT / "artifacts/liga5a"
shots = []


def capture(page, name, label):
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1"), name
    filename = name + ".jpg"
    page.screenshot(path=out / filename, full_page=True, animations="disabled", quality=83)
    shots.append((filename, label))


def seed(ctx, password, media):
    auth, _, _ = base.seed(ctx, password, media)
    headers = {"Authorization": "Bearer " + auth["token"]}
    listing = ctx.request.get(base.API + "/api/listings/review-spring").json()
    url = base.API + "/api/admin/commercial/" + str(listing["id"])
    config = ctx.request.get(url, headers=headers).json()
    config["offerings"][2]["opensUtc"] = None
    config["offerings"][0]["capacity"] = 3
    assert ctx.request.post(url, data=config, headers=headers).ok
    return auth, url


def open_event(ctx, language):
    page = ctx.new_page()
    page.goto(base.WEB)
    page.evaluate("""lang => {localStorage.setItem('ligacup.language',lang);
        localStorage.setItem('ligacup-guide-hint-dismissed','true')}""", language)
    page.goto(base.WEB + "/review-spring")
    expect(page.locator("app-listing-detail .options")).to_be_visible()
    return page


def gallery():
    cards = "".join(f'<figure><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(label)}"></a>'
                    f'<figcaption>{html.escape(label)}</figcaption></figure>' for name, label in shots)
    (out / "index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>LigaCup · Public registration</title>
<style>body{font:16px system-ui;color:#183a2b;background:#f7f8f2;max-width:90rem;margin:auto;padding:2rem}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,22rem),1fr));gap:1.4rem}
figure{background:white;margin:0;padding:1rem;border-top:3px solid #264d37}img{width:100%;height:18rem;object-fit:contain}
figcaption{margin-top:.7rem}</style><h1>Public team registration</h1>
<p>Edge captures from the local synthetic tournament. Select a capture to see the full page.</p><main>"""
                                    + cards + "</main></html>", encoding="utf-8")


def review(pw, password, media):
    with pw.chromium.launch(channel="msedge") as browser:
        owner = browser.new_context(viewport={"width":1440,"height":920})
        auth, editor = seed(owner, password, media)
        headers = {"Authorization": "Bearer " + auth["token"]}
        errors = []
        for lang,width in [("en",1440),("da",390)]:
            en = lang == "en"
            ctx = browser.new_context(viewport={"width":width,"height":900}, timezone_id="Europe/Copenhagen")
            page = open_event(ctx, lang)
            page.on("pageerror", lambda error: errors.append(str(error)))
            def shot(name, title):
                capture(page, lang + "-" + name, title + (" · English desktop" if en else " · Danish mobile"))
            def click(label):
                page.get_by_role("button", name=label, exact=True).click()
            def fill(label, value):
                page.get_by_label(label, exact=True).fill(value)
            action = "Register team" if en else "Tilmeld hold"
            expect(page.get_by_role("link", name=action)).to_have_count(2)
            shot("event","Tournament, eligible actions and unavailable categories")
            page.get_by_role("link", name=action).first.click()
            page.get_by_role("combobox").click()
            shot("categories","Category selection")
            page.keyboard.press("Escape")
            click("Continue" if en else "Fortsæt")
            expect(page.get_by_role("alert")).to_be_visible()
            shot("validation","Incomplete team")
            team_label = "Team name" if en else "Holdnavn"
            fill(team_label,"Fjord IF Blå")
            shot("single","Single team")
            if en:
                click("Add another team")
                page.get_by_role("combobox").nth(1).click()
                page.get_by_role("option",name="U11",exact=False).click()
                page.get_by_label(team_label,exact=True).nth(1).fill("Fjord IF Grøn")
                page.get_by_role("checkbox").nth(1).check()
                fill("Full name","Alex Prøve")
                fill("Email address","alex@example.test")
                fill("Telephone number","+45 4444 0002")
                shot("multi","Two teams in different categories")
            click("Continue" if en else "Fortsæt")
            fill("Club name" if en else "Klubnavn","Fjord Prøveklub")
            fill("Country" if en else "Land","Danmark")
            fill("Full name" if en else "Fulde navn","Kim Prøve")
            fill("Email address" if en else "Mailadresse","kim@example.test")
            fill("Telephone number" if en else "Telefonnummer","+45 4444 0001")
            shot("club","Club and responsible adult")
            review_label = "Review registration" if en else "Gennemse tilmelding"
            click(review_label)
            expect(page.get_by_role("heading",name=review_label)).to_be_visible()
            shot("review","Review and entry fees")
            alternate = 390 if en else 1440
            page.set_viewport_size({"width":alternate,"height":900})
            capture(page,lang+"-review-alternate","Review and entry fees · "+("English mobile" if en else "Danish desktop"))
            page.set_viewport_size({"width":width,"height":900})
            click("Back" if en else "Tilbage")
            expect(page.get_by_label("Club name" if en else "Klubnavn",exact=True)).to_have_value("Fjord Prøveklub")
            click("Back" if en else "Tilbage")
            expect(page.get_by_label(team_label,exact=True).first).to_have_value("Fjord IF Blå")
            if en:
                expect(page.get_by_label(team_label,exact=True).nth(1)).to_have_value("Fjord IF Grøn")
            click("Continue" if en else "Fortsæt")
            click(review_label)
            expect(page.get_by_role("heading",name=review_label)).to_be_visible()
            if en:
                config = owner.request.get(editor, headers=headers).json()
                config["offerings"][0]["feeMinor"] += 500
                assert owner.request.post(editor, data=config, headers=headers).ok
                click("Submit registration")
                expect(page.get_by_role("alert")).to_contain_text("fee or event details changed")
                shot("changed","Revised fee requires another review")
            if en:
                # The API commits the first request but the browser loses the acknowledgment.
                def lose_ack(route):
                    committed = route.fetch()
                    assert committed.ok
                    route.abort("failed")
                page.route("**/registration", lose_ack, times=1)
                click("Submit registration")
                expect(page.get_by_role("button",name="Retry this submission")).to_be_visible()
                expect(page.get_by_role("button",name="Back",exact=True)).to_be_disabled()
                click("Retry this submission")
            else:
                click("Send tilmelding")
            expect(page.locator(".reference")).to_have_text(re.compile(r"^[A-F0-9]{24}$"))
            shot("confirmation","Confirmation and next steps")
            ctx.close()

        # The third remaining U9 journey loses its place to an independent submission after review.
        race = browser.new_context(viewport={"width":1280,"height":900})
        page = open_event(race,"en")
        page.get_by_role("link",name="Register team").first.click()
        page.get_by_label("Team name",exact=True).fill("Fjord IF Hvid")
        page.get_by_role("button",name="Continue").click()
        for label,value in [("Club name","Fjord IF"),("Country","DK"),("Full name","Mika Test"),
                            ("Email address","mika@example.test"),("Telephone number","+45 4444 1111")]:
            page.get_by_label(label,exact=True).fill(value)
        page.get_by_role("button",name="Review registration").click()
        expect(page.get_by_role("button",name="Submit registration")).to_be_visible()
        public = base.API + "/api/listings/review-spring"
        category = race.request.get(public).json()["offerings"][0]["id"]
        token = race.request.post(public+"/registration/review",data=[category]).json()["reviewToken"]
        result = race.request.post(public+"/registration", headers={"Idempotency-Key":str(uuid.uuid4())},
            data={"club":"Other IF","country":"DK","contact":{"name":"Sam Test","email":"sam@example.test","phone":"12345678"},
                  "teams":[{"name":"Other IF","offeringId":category}],"reviewToken":token})
        assert result.ok
        page.get_by_role("button",name="Submit registration").click()
        expect(page.get_by_role("alert")).to_contain_text("too few places")
        expect(page.get_by_label("Team name",exact=True)).to_have_value("Fjord IF Hvid")
        capture(page,"capacity","Capacity reached between review and submission · English desktop")
        page.goto(base.WEB+"/review-spring")
        expect(page.locator(".availability").first).to_have_text("Full")
        capture(page,"full","Full and unavailable categories · English desktop")
        admin = open_event(owner,"en")
        admin.evaluate("auth=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))",auth)
        admin.goto(base.WEB+"/admin/tournaments/review-spring")
        admin.get_by_role("link",name="Team registrations",exact=True).click()
        expect(admin.locator("article").filter(has_text="Fjord Prøveklub")).to_have_count(2)
        capture(admin,"organizer","Private organizer registration list · English desktop")
        assert not errors, errors
        gallery()
        print(f"Verified {len(shots)} Edge captures",flush=True)


def owner_session(pw, password, media):
    with pw.chromium.launch(channel="msedge",headless=False) as browser:
        ctx = browser.new_context(viewport={"width":1440,"height":920})
        auth, _ = seed(ctx,password,media)
        page = open_event(ctx,"da")
        page.evaluate("auth=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))",auth)
        page.reload()
        expect(page.get_by_role("link",name="Tilmeld hold").first).to_be_visible()
        print("Owner review ready at " + base.WEB + "/review-spring. Close the review tab to end the session.",flush=True)
        try:
            page.wait_for_event("close",timeout=0)
        except Exception:
            if browser.is_connected() and not page.is_closed():
                raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review",action="store_true")
    args = parser.parse_args()
    base.OUT = out
    out.mkdir(parents=True,exist_ok=True)
    base.WEB = "http://127.0.0.1:" + ("42852" if args.owner_review else "42851")
    base.API = "http://127.0.0.1:" + ("52852" if args.owner_review else "52851")
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST",str(base.ROOT/"artifacts/liga5a-build/browser"))
    base.main(owner_session if args.owner_review else review)
