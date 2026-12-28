"""Exercise capacity and place allocation in Edge against a disposable loopback database."""
import argparse
import html
import importlib.util
import os
import re
import time
import uuid
from datetime import datetime, timezone
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("registration_review", Path(__file__).with_name("review-liga5a.py"))
registration = importlib.util.module_from_spec(spec)
spec.loader.exec_module(registration)
base = registration.base
OUT = base.ROOT / "artifacts/liga5b"
ADMIN = "/api/admin/registrations/review-spring"
PUBLIC = "/api/listings/review-spring"
OWNER = "/admin/tournaments/review-spring/registrations"


def post(ctx, path, body, headers=None):
    response = ctx.request.post(base.API + path, data=body, headers=headers or {})
    assert response.ok, (path, response.status)
    return response.json() if response.body() else None


def enter(ctx, ids, name):
    quote = post(ctx, PUBLIC + "/registration/review", ids)
    return post(ctx, PUBLIC + "/registration", dict(club=name, country="DK", reviewToken=quote["reviewToken"],
        acknowledgeWaiting=True, contact=dict(name="Alex Prøve",email="alex@example.test",phone="44440001"),
        teams=[dict(name=f"{name} {i+1}",offeringId=id) for i,id in enumerate(ids)]), {"Idempotency-Key":str(uuid.uuid4())})


def seed(ctx, password, media):
    auth, _, _ = base.seed(ctx, password, media)
    headers = {"Authorization":"Bearer "+auth["token"]}
    listing = ctx.request.get(base.API + PUBLIC).json()
    path = "/api/admin/commercial/" + str(listing["id"])
    config = ctx.request.get(base.API + path, headers=headers).json()
    for o,limit in zip(config["offerings"],[1,1,3,8]):
        o.update(capacity=limit, manuallyClosed=False, opensUtc=None)
    post(ctx, path, config, headers)
    ids = [o["id"] for o in config["offerings"]]
    board = post(ctx, ADMIN+"/capacity",{},headers)
    post(ctx, ADMIN+"/settings",dict(version=board["version"],offeringId=ids[0],capacity=1,waitingList=True,
        inheritWaitingLimit=True,offerMinutes=1),headers)
    enter(ctx,[ids[0],ids[1],ids[2],ids[2]],"Park IF")
    return auth, headers, ids


def owner_page(ctx, auth, language):
    page = registration.open_event(ctx,language)
    page.evaluate("auth=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))", auth)
    page.goto(base.WEB+OWNER)
    expect(page.locator(".metrics").first).to_be_visible()
    return page


def gallery():
    cards = "".join(f'<figure><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(label)}"></a>'
                    f'<figcaption>{html.escape(label)}</figcaption></figure>' for name,label in registration.shots)
    (OUT / "index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>LigaCup · Capacity and waiting lists</title><style>body{font:16px system-ui;color:#183a2b;background:#f6f7f1;max-width:90rem;margin:auto;padding:2rem}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,24rem),1fr));gap:1rem}figure{background:white;margin:0;padding:1rem}
img{width:100%;height:18rem;object-fit:contain}figcaption{padding-top:.6rem}</style><h1>Capacity and waiting lists</h1>
<p>Microsoft Edge · disposable local tournament · synthetic participants</p><main>"""+cards+"</main></html>",encoding="utf-8")


def review(pw,password,media):
    with pw.chromium.launch(channel="msedge") as browser:
        owner = browser.new_context(viewport={"width":1440,"height":920})
        auth,headers,ids = seed(owner,password,media)
        shot = registration.capture
        errors = []
        for lang,width in [("da",390),("en",1440)]:
            en = lang == "en"
            ctx = browser.new_context(viewport={"width":width,"height":900},timezone_id="Europe/Copenhagen")
            page = registration.open_event(ctx,lang)
            page.on("pageerror",lambda e: errors.append(str(e)))
            join = "Join waiting list" if en else "Tilmeld venteliste"
            expect(page.get_by_role("link",name=join)).to_have_count(1)
            expect(page.locator(".availability").nth(2)).to_have_text("Only 1 place left" if en else "Kun 1 ledig plads")
            shot(page,lang+"-categories","Full categories with and without a waiting list, one remaining place and ordinary availability · "+lang)
            page.get_by_role("link",name=join).click()
            team = "Team name" if en else "Holdnavn"
            page.get_by_label(team,exact=True).fill("Fjord IF Blå" if en else "Sundby IF Rød")
            if en:
                page.get_by_role("button",name="Add another team").click()
                page.get_by_role("combobox").nth(1).click()
                page.get_by_role("option",name=re.compile("U12")).click()
                page.get_by_label(team,exact=True).nth(1).fill("Fjord IF Grøn")
            shot(page,lang+"-teams","Mixed multi-team selection · English desktop" if en else "Single waiting-list team · Danish mobile")
            page.get_by_role("button",name="Continue" if en else "Fortsæt",exact=True).click()
            for a,b,v in [("Club name","Klubnavn","Fjord IF" if en else "Sundby IF"),("Full name","Fulde navn","Kim Prøve"),
                          ("Email address","Mailadresse","kim@example.test"),("Telephone number","Telefonnummer","44441111")]:
                page.get_by_label(a if en else b,exact=True).fill(v)
            page.get_by_role("button",name="Review registration" if en else "Gennemse tilmelding",exact=True).click()
            submit = page.get_by_role("button",name="Submit registration" if en else "Send tilmelding")
            expect(submit).to_be_disabled()
            page.get_by_role("checkbox").check()
            shot(page,lang+"-review","Explicit waiting-list consent and itemized outcome · "+lang)
            submit.click()
            expect(page.locator(".reference")).to_be_visible()
            shot(page,lang+"-receipt","Waiting-list confirmation and fees for allocated places · "+lang)
            ctx.close()
        admin = owner_page(owner,auth,"en")
        admin.on("pageerror",lambda e: errors.append(str(e)))
        expect(admin.locator("tbody").get_by_text("#2",exact=True)).to_be_visible()
        shot(admin,"organizer-queue","Organizer capacity and FIFO positions · English desktop")
        admin.get_by_role("button",name=re.compile("Settings · U9")).click()
        shot(admin,"organizer-policy","Category override and tournament inheritance")
        admin.get_by_label("Maximum teams",exact=True).fill("3")
        admin.get_by_role("button",name="Save settings").click()
        offers = admin.locator("tbody .state").filter(has_text="Place offered")
        expect(offers).to_have_count(2)
        shot(admin,"increased","Capacity increase generated two reserved offers and recorded their deadlines")
        rows = owner.request.get(base.API+ADMIN,headers=headers).json()
        expiring = next(t for r in rows if r["club"]=="Fjord IF" for t in r["teams"] if t["allocation"]=="Offered")
        code = post(owner,ADMIN+f"/teams/{expiring['id']}/offer-access",{},headers)["credential"]
        admin.get_by_role("button",name="Sundby IF Rød",exact=True).click()
        admin.get_by_role("dialog").get_by_role("button",name="Open participant offer").click()
        accept = admin.get_by_role("button",name="Accept place")
        expect(accept).to_be_visible()
        shot(admin,"offer","Participant sees the offered team, historical fee and response deadline")
        accept.click()
        expect(admin.locator("app-registration-status").get_by_text("Confirmed",exact=True)).to_be_visible()
        shot(admin,"accepted","Participant accepted the reserved place")
        admin.goto(base.WEB+OWNER)
        admin.get_by_role("button",name="Park IF 2",exact=True).click()
        dialog=admin.get_by_role("dialog")
        dialog.locator("summary").filter(has_text="End participation").click()
        dialog.get_by_role("button",name="Cancel team",exact=True).click()
        shot(admin,"cancel","Confirmation before cancelling one team",viewport=True)
        dialog.get_by_role("button",name="Confirm",exact=True).click()
        expect(dialog.locator(".state")).to_have_text("Cancelled")
        dialog.get_by_role("button",name="Close",exact=True).click()
        admin.get_by_role("button",name=re.compile("Settings · U9")).click()
        admin.get_by_label("Maximum teams",exact=True).fill("1")
        admin.get_by_role("button",name="Save settings").click()
        expect(admin.locator(".danger-text")).to_be_visible()
        shot(admin,"decreased","Capacity reduction preserves the entries and flags over-capacity")
        anonymous = browser.new_context(viewport={"width":390,"height":860})
        expired = registration.open_event(anonymous,"da")
        expired.goto(base.WEB+"/registration/place-offer")
        until = datetime.fromisoformat(expiring["expiresUtc"].replace("Z","+00:00"))
        time.sleep(max(0,(until-datetime.now(timezone.utc)).total_seconds()) + .2)
        expired.get_by_label("Tilbudskode").fill(code)
        expired.get_by_role("button",name="Vis tilbud").click()
        expect(expired.get_by_text("Tilbuddet er udløbet",exact=False)).to_be_visible()
        shot(expired,"expired","Expired offer opened in an anonymous Danish mobile session")
        assert not errors,errors
        gallery()
        print(f"Verified {len(registration.shots)} Edge captures",flush=True)


def owner_session(pw,password,media):
    with pw.chromium.launch(channel="msedge",headless=False) as browser:
        ctx = browser.new_context(viewport={"width":1440,"height":920})
        auth,headers,ids = seed(ctx,password,media)
        enter(ctx,[ids[0],ids[0],ids[3]],"Sundby IF")
        b = post(ctx,ADMIN+"/capacity",{},headers)
        post(ctx,ADMIN+"/settings",dict(version=b["version"],offeringId=ids[0],capacity=2,waitingList=True,
            inheritWaitingLimit=True,offerMinutes=1440),headers)
        page = owner_page(ctx,auth,"da")
        expect(page.locator("tbody .state").filter(has_text="Plads tilbudt")).to_be_visible()
        print("Owner review ready at "+base.WEB+OWNER,flush=True)
        try:
            page.wait_for_event("close",timeout=0)
        except Exception:
            if browser.is_connected() and not page.is_closed(): raise


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review",action="store_true")
    args = parser.parse_args()
    base.OUT = registration.out = OUT
    OUT.mkdir(parents=True,exist_ok=True)
    base.WEB = "http://127.0.0.1:"+("42872" if args.owner_review else "42871")
    base.API = "http://127.0.0.1:"+("52872" if args.owner_review else "52871")
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST",str(base.ROOT/"artifacts/liga5b-build/browser"))
    base.main(owner_session if args.owner_review else review)
