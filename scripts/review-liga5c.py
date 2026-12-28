"""Exercise organizer registration and anonymous offer decisions on disposable loopback services."""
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

spec = importlib.util.spec_from_file_location("capacity",Path(__file__).with_name("review-liga5b.py"))
capacity = importlib.util.module_from_spec(spec)
spec.loader.exec_module(capacity)
base, registration = capacity.base, capacity.registration
OUT = base.ROOT/"artifacts/liga5c"
ADMIN, OWNER = capacity.ADMIN, capacity.OWNER


def setup(ctx,password,media):
    auth,headers,ids=capacity.seed(ctx,password,media)
    def post(path,body,extra=None):
        return capacity.post(ctx,ADMIN+path,body,{**headers,**(extra or {})})
    def configure(index,limit,duration=1440):
        board=post("/capacity",{})
        post("/settings",dict(version=board["version"],offeringId=ids[index],capacity=limit,
             waitingList=index==0,inheritWaitingLimit=True,offerMinutes=duration))
    configure(3,240)
    clubs=["Fjord","Sundby","Vestby","Bakke","Strand","Broby","Havblik","Nordby","Lund","Engdal"]
    for club in clubs:
        quote=post("/manual/review",[ids[3]]*20)
        post("/manual",dict(club=club+" IF",country="DK",reviewToken=quote["reviewToken"],
             notes="Synthetic organizer review.",contact=dict(name=club+" Coach",email=club.lower()+"@example.test",phone="44440001"),
             teams=[dict(name=f"{club} {n+1:02d}",offeringId=ids[3]) for n in range(20)]),{"Idempotency-Key":str(uuid.uuid4())})
    capacity.enter(ctx,[ids[0],ids[0],ids[0]],"Havn IF")
    return auth,post,ids,configure


def choose(page,combo,pattern):
    combo.click()
    page.get_by_role("option",name=re.compile(pattern)).first.click()


def review(pw,password,media):
    with pw.chromium.launch(channel="msedge") as browser:
        ctx=browser.new_context(viewport={"width":1500,"height":1000},timezone_id="Europe/Copenhagen")
        auth,post,ids,configure=setup(ctx,password,media)
        page=capacity.owner_page(ctx,auth,"en")
        errors=[]
        page.on("pageerror",lambda e: errors.append(str(e)))
        dlg=page.get_by_role("dialog")
        def shot(name,label,p=None):
            registration.capture(p or page,name,label,viewport=True)
        def search(term):
            box=page.get_by_role("searchbox")
            with page.expect_response(lambda r:r.url.endswith("/entries/search")):
                box.fill(term)
        def open_team(name):
            search(name)
            page.get_by_role("button",name=name,exact=True).click()
            expect(dlg).to_be_visible()
        def close():
            dlg.get_by_role("button",name="Close",exact=True).click()
            expect(dlg).not_to_be_visible()
        def press(name):
            dlg.get_by_role("button",name=name,exact=True).click()
        expect(page.locator("tbody tr")).to_have_count(25)
        shot("workspace","Team registrations · 207 synthetic entries")
        page.locator(".capacity-grid").scroll_into_view_if_needed()
        shot("capacity","Allocated, reserved and remaining places by category")
        page.locator(".filters").evaluate("el => window.scrollBy({top:el.getBoundingClientRect().top-85,behavior:'instant'})")
        expect(page.locator("tbody tr").nth(4)).to_be_in_viewport()
        shot("table","Paged team register with per-entry fees and contextual actions")
        page.get_by_role("button",name=re.compile("Next")).click()
        expect(page.locator(".pager")).to_contain_text("Page 2")
        search("fjord@example.test")
        expect(page.locator("tbody tr")).to_have_count(20)
        choose(page,page.locator(".filters").get_by_role("combobox").first,"U12")
        page.locator("th").first.get_by_role("button").click()
        expect(page.locator(".team-link").first).to_have_text("Fjord 01")
        page.locator(".filters").scroll_into_view_if_needed()
        shot("search","Search by contact, category filter and ascending team order")
        choose(page,page.locator(".filters").get_by_role("combobox").first,"All categories")
        search("")
        page.locator(".metrics button").filter(has_text="Waiting list").click()
        expect(page.locator("tbody tr")).to_have_count(3)
        page.locator("tbody").scroll_into_view_if_needed()
        shot("waiting","FIFO positions in the filtered waiting list")
        page.locator(".metrics button").filter(has_text="Waiting list").click()
        open_team("Park IF 3")
        shot("detail","Team detail, responsible adult, original fee and sibling teams")
        press("Edit information")
        dlg.get_by_label("Team name",exact=True).fill("Park IF Green")
        shot("correct","Correction of a team within a multi-team registration")
        press("Save corrections")
        expect(dlg.get_by_role("heading",name="Park IF Green",exact=True)).to_be_visible()
        dlg.locator("summary").filter(has_text="History").click()
        dlg.locator(".history").scroll_into_view_if_needed()
        shot("history","Lifecycle history with organizer identity and changed fields")
        press("Transfer category")
        choose(page,dlg.get_by_role("combobox"),"U12")
        press("Preview transfer")
        expect(dlg.get_by_text("The original entry fee is retained.")).to_be_visible()
        shot("transfer","Open destination, fee difference and historical pricing policy")
        choose(page,dlg.get_by_role("combobox"),"U10")
        press("Preview transfer")
        expect(dlg.get_by_role("alert")).to_be_visible()
        shot("conflict","Full destination prevents transfer and preserves the original place")
        close()
        open_team("Park IF Green")
        sporting = dlg.locator("summary").filter(has_text="Sporting participation")
        sporting.click()
        press("Transfer to tournament")
        expect(dlg.get_by_text("Will be added",exact=True)).to_be_visible()
        shot("individual","Individual conversion preview with destination competition")
        press("Confirm transfer to tournament")
        expect(sporting).to_be_visible()
        if not sporting.evaluate("s=>s.parentElement.open"):
            sporting.click()
        expect(dlg.get_by_role("button",name="Withdraw team from tournament")).to_be_visible()
        sporting.scroll_into_view_if_needed()
        shot("linked","Durable sporting link and explicit withdrawal action")
        close()
        page.locator(".category").filter(has_text="U11").get_by_role("button",name=re.compile("Transfer to tournament")).click()
        expect(dlg.get_by_text("Already linked",exact=True)).to_be_visible()
        shot("bulk","Bulk preview distinguishes existing links from teams to add")
        press("Confirm transfer to tournament")
        expect(dlg).not_to_be_visible()
        open_team("Park IF 2")
        dlg.locator("summary").filter(has_text="End participation").click()
        press("Cancel team")
        shot("cancel","Confirmation of a single-team cancellation with optional reason")
        close()
        page.get_by_role("link",name=re.compile("Create manual registration")).click()
        expect(page.get_by_role("heading",name="Manual registration")).to_be_visible()
        choose(page,page.get_by_role("combobox").first,"U9")
        page.get_by_label("Team name",exact=True).fill("Bridge IF Coral")
        page.get_by_role("button",name="Add another team").click()
        choose(page,page.get_by_role("combobox").nth(1),"U12")
        page.get_by_label("Team name",exact=True).nth(1).fill("Bridge IF Gold")
        shot("manual","Organizer recording a two-team entry on behalf of a club")
        page.get_by_role("button",name="Continue",exact=True).click()
        for label,value in [("Club name","Bridge IF"),("Full name","Alex Bridge"),("Email address","bridge@example.test"),("Telephone number","44440002")]:
            page.get_by_label(label,exact=True).fill(value)
        page.get_by_role("button",name="Review registration",exact=True).click()
        expect(page.get_by_text("Fee if a place is accepted")).to_be_visible()
        page.locator("app-registration-fees").scroll_into_view_if_needed()
        shot("mixed","Allocated fees, conditional waiting-list fees and amount currently due")
        page.get_by_role("checkbox").check()
        page.get_by_role("button",name="Save registration").click()
        expect(page.locator(".reference")).to_be_visible()
        mobile=browser.new_context(viewport={"width":390,"height":860},timezone_id="Europe/Copenhagen")
        da=capacity.owner_page(mobile,auth,"da")
        expect(da.locator(".team-link").first).to_be_visible()
        shot("danish-mobile","Danish mobile workspace and metrics",da)
        da.get_by_role("searchbox").fill("Bridge IF Gold")
        expect(da.locator("tbody tr")).to_have_count(1)
        da.locator("tbody tr").scroll_into_view_if_needed()
        shot("mobile-team","Mobile per-team card with labeled fields",da)
        configure(0,3,1)
        page.goto(base.WEB+OWNER)
        page.locator(".metrics button").filter(has_text="Active offers").click()
        expect(page.locator("tbody tr")).to_have_count(2)
        page.locator("tbody").scroll_into_view_if_needed()
        shot("offers","Two active reservations with a response deadline")
        offered=post("/entries/search",dict(status="Offered",sort="name",desc=False))["rows"]
        participants=[]
        for row in offered:
            info=post(f"/entries/{row['id']}/detail",{})
            key=post(f"/teams/{row['id']}/offer-access",{})["credential"]
            participants.append((key,datetime.fromisoformat(info["expiresUtc"].replace("Z","+00:00")).astimezone(timezone.utc)))
        anon=browser.new_context(viewport={"width":390,"height":860},timezone_id="Europe/Copenhagen")
        offer=registration.open_event(anon,"da")
        offer.goto(base.WEB+"/registration/place-offer")
        def inspect(code):
            offer.get_by_label("Tilbudskode").fill(code)
            offer.get_by_role("button",name="Vis tilbud").click()
        inspect(participants[0][0])
        expect(offer.get_by_role("button",name="Accepter plads")).to_be_visible()
        shot("participant","Anonymous participant offer with event, venue, reserved place, fee and deadline",offer)
        offer.get_by_role("button",name="Accepter plads").click()
        expect(offer.get_by_text("Bekræftet",exact=True)).to_be_visible()
        shot("accepted","Accepted offer with practical next steps",offer)
        offer.reload()
        delay=(participants[1][1]-datetime.now(timezone.utc)).total_seconds()
        time.sleep(max(0,min(61,delay))+.3)
        inspect(participants[1][0])
        expect(offer.get_by_text("Tilbuddet er udløbet",exact=False)).to_be_visible()
        shot("expired","Expired anonymous place offer on a Danish mobile viewport",offer)
        assert not errors,errors
        gallery()
        print(f"Verified {len(registration.shots)} Edge captures",flush=True)


def gallery():
    cards="".join(f'<figure><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(label)}"></a><figcaption>{html.escape(label)}</figcaption></figure>' for name,label in registration.shots)
    (OUT/"index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>LigaCup · Organizer registration management</title><style>body{font:16px system-ui;color:#183a2b;background:#f6f7f1;max-width:90rem;margin:auto;padding:2rem}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,24rem),1fr));gap:1rem}figure{background:white;margin:0;padding:1rem}img{width:100%;height:19rem;object-fit:contain}figcaption{padding-top:.6rem}</style><h1>Organizer registration management</h1><p>Microsoft Edge · local tournament with synthetic clubs and contacts</p><main>"""+cards+"</main></html>",encoding="utf-8")


def owner_session(pw,password,media):
    with pw.chromium.launch(channel="msedge",headless=False) as browser:
        ctx=browser.new_context(viewport={"width":1440,"height":920})
        auth,_,_,configure=setup(ctx,password,media)
        configure(0,2,1440)
        page=capacity.owner_page(ctx,auth,"da")
        expect(page.locator("tbody tr")).to_have_count(25)
        print("Owner review ready at "+base.WEB+OWNER,flush=True)
        try:
            page.wait_for_event("close",timeout=0)
        except Exception:
            if browser.is_connected() and not page.is_closed(): raise


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review",action="store_true")
    args=parser.parse_args()
    base.OUT=registration.out=OUT
    OUT.mkdir(parents=True,exist_ok=True)
    base.WEB="http://127.0.0.1:"+("42882" if args.owner_review else "42881")
    base.API="http://127.0.0.1:"+("52882" if args.owner_review else "52881")
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST",str(base.ROOT/"artifacts/liga5c-build/browser"))
    os.environ.setdefault("LIGACUP_REVIEW_API_DLL",str(base.ROOT/"artifacts/liga5c-dotnet/bin/LigaCup.API/release/LigaCup.API.dll"))
    base.main(owner_session if args.owner_review else review)
