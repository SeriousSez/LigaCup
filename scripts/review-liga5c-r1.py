"""Verify the LIGA5C refinements with real Edge, isolated local services and synthetic data."""
import argparse
import importlib.util
import os
import re
import uuid
from pathlib import Path
from playwright.sync_api import expect

spec=importlib.util.spec_from_file_location("workspace",Path(__file__).with_name("review-liga5c.py"))
workspace=importlib.util.module_from_spec(spec)
spec.loader.exec_module(workspace)
base,registration,capacity=workspace.base,workspace.registration,workspace.capacity
OUT=base.ROOT/"artifacts/liga5c-r1-local"


def seed(ctx,password,media):
    auth,post,ids,configure=workspace.setup(ctx,password,media)
    headers={"Authorization":"Bearer "+auth["token"]}
    listing=ctx.request.get(base.API+capacity.PUBLIC).json()
    path="/api/admin/commercial/"+str(listing["id"])
    config=ctx.request.get(base.API+path,headers=headers).json()
    for age in range(13,21):
        for level in ("A","B"):
            config["offerings"].append(dict(id=0,name=f"U{age} · {level}",age=f"U{age}",playingFormat="11v11",level=level,
                active=True,capacity=12,currency="DKK",feeMinor=50000,sortOrder=len(config["offerings"])+20))
    capacity.post(ctx,path,config,headers)
    assert len(post("/capacity",{})["categories"])==20
    adult=dict(name="Alex Example",email="elm@example.test",phone="44440015")
    quote=post("/manual/review",[ids[3]]*20)
    post("/manual",dict(club="Elm IF",country="DK",reviewToken=quote["reviewToken"],contact=adult,
        notes=" ".join(["The synthetic club will arrive together at the main entrance."]*15),
        teams=[dict(name=f"Elm {n:02d}",offeringId=ids[3],contact=adult if n==1 else None) for n in range(1,21)]),
        {"Idempotency-Key":str(uuid.uuid4())})
    return auth,post,configure


def center(locator,offset=90):
    locator.evaluate("(el,offset)=>window.scrollBy({top:el.getBoundingClientRect().top-offset,behavior:'instant'})",offset)


def reachable(button):
    assert button.evaluate("""el=>{
      el.scrollIntoView({block:'center',behavior:'instant'});
      const r=el.getBoundingClientRect();
      return el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
    }"""),button.inner_text()


def exercise(page,mobile):
    en=not mobile
    def t(da,english):return english if en else da
    def shot(name,label):registration.capture(page,("mobile-" if mobile else "desktop-")+name,label,viewport=True)
    toggle=page.locator(".capacity-toggle")
    dlg=page.get_by_role("dialog")
    expect(toggle).to_have_attribute("aria-expanded","false")
    expect(page.locator(".capacity-grid")).to_have_count(0)
    if mobile:
        metric=page.locator(".metrics")
        center(metric)
        assert abs(metric.locator(":scope > :last-child").bounding_box()["width"]-metric.bounding_box()["width"])<4
        shot("metrics","Danish summary with a full-width final metric and collapsed overview")
    toggle.click()
    expect(page.locator(".category")).to_have_count(20)
    expect(page.locator(".category").filter(has_text="U11").locator("p")).to_contain_text(t("1 ledig plads","1 place available"))
    center(toggle)
    if not mobile:shot("overview","Twenty categories with capacity, queue and preparation actions")
    page.locator(".category").last.get_by_role("button",name=re.compile(t("Indstillinger","Settings"))).click()
    expect(dlg.get_by_role("heading",name="U20 · B")).to_be_visible()
    dlg.get_by_role("button",name=t("Luk","Close"),exact=True).click()
    page.goto(base.WEB+capacity.OWNER)
    expect(toggle).to_have_attribute("aria-expanded","true")
    toggle.click()
    page.get_by_role("link",name=re.compile(t("Opret manuel tilmelding","Create manual registration"))).click()
    expect(page.get_by_role("heading",name=t("Manuel tilmelding","Manual registration"))).to_be_visible()
    page.go_back()
    expect(toggle).to_have_attribute("aria-expanded","false")
    search=page.get_by_role("searchbox")
    search.fill("Elm")
    expect(page.locator("tbody tr")).to_have_count(20)
    if mobile:
        expect(page.locator("thead")).not_to_be_visible()
        sort=page.locator(".mobile-sort")
        workspace.choose(page,sort.get_by_role("combobox"),"^Hold$")
        expect(page.locator(".team-link").first).to_have_text("Elm 01")
        sort.get_by_role("button",name="Skift sorteringsretning").click()
        expect(page.locator(".team-link").first).to_have_text("Elm 20")
        center(page.locator(".filters"))
        shot("sort","Danish mobile sorting and card fields without desktop headings")
    else:
        expect(page.locator(".mobile-sort")).not_to_be_visible()
        page.locator("th").first.get_by_role("button").click()
        expect(page.locator(".team-link").first).to_have_text("Elm 01")
        center(page.locator(".filters"))
        shot("table","English desktop table, category filter and sortable columns")
    expect(toggle).to_have_attribute("aria-expanded","false")
    page.get_by_role("button",name="Elm 01",exact=True).click()
    body=dlg.locator(".dialog-body")
    expect(dlg.get_by_role("heading",name="Elm 01",exact=True)).to_be_visible()
    for section in ("Sportslig deltagelse" if mobile else "Sporting participation",
                    "Afslut deltagelse" if mobile else "End participation"):
        dlg.locator("summary").filter(has_text=section).click()
    assert body.evaluate("el=>el.scrollHeight>el.clientHeight")
    for action in dlg.locator("button:enabled:visible").all():reachable(action)
    end=dlg.locator(".end-actions")
    expect(end.locator("button.danger")).to_have_count(4)
    end.locator("h4").first.evaluate("el=>el.scrollIntoView({block:'center',behavior:'instant'})")
    shot("actions","Team management, sporting participation and destructive actions by scope")
    end.get_by_role("button",name=t("Afvis hele tilmeldingen","Reject entire registration")).click()
    expect(dlg.get_by_role("heading",name=t("Afvis hele tilmeldingen","Reject entire registration"))).to_be_visible()
    expect(dlg.locator(".danger")).to_be_visible()
    dlg.get_by_role("button",name=t("Tilbage","Back"),exact=True).click()
    dlg.get_by_role("button",name=t("Ret oplysninger","Edit information")).click()
    expect(dlg.locator(".fields")).to_be_visible()
    assert body.evaluate("el=>el.scrollHeight>el.clientHeight")
    save=dlg.get_by_role("button",name=t("Gem rettelser","Save corrections"))
    country=dlg.locator(".fields app-select").get_by_role("combobox")
    country.click()
    dlg.locator("app-select input[type=search]").fill(t("Danmark","Denmark"))
    dlg.get_by_role("option",name=t("Danmark","Denmark"),exact=True).click()
    reachable(save)
    shot("edit","End of the scrollable edit form with notes and Save reachable")
    dlg.get_by_label(t("Holdnavn","Team name"),exact=True).fill("Elm 01")
    save.click()
    expect(dlg.get_by_role("heading",name="Elm 01",exact=True)).to_be_visible()
    dlg.get_by_role("button",name=t("Flyt til anden række","Transfer category")).click()
    workspace.choose(page,dlg.get_by_role("combobox"),"U10")
    dlg.get_by_role("button",name=t("Forhåndsvis flytning","Preview transfer")).click()
    expect(dlg.get_by_role("alert")).to_have_count(1)
    expect(dlg.get_by_role("alert")).to_contain_text("U10")
    expect(dlg.get_by_role("alert")).not_to_contain_text(t("fjern et hold","remove a team"))
    shot("transfer","Single-team transfer into a full category with one contextual message")
    dlg.get_by_role("button",name=t("Luk","Close"),exact=True).click()


def review(pw,password,media):
    with pw.chromium.launch(channel="msedge") as browser:
        owner=browser.new_context(viewport={"width":1500,"height":920},timezone_id="Europe/Copenhagen")
        auth,post,configure=seed(owner,password,media)
        errors=[]
        for mobile in (False,True):
            ctx=browser.new_context(viewport={"width":390 if mobile else 1500,"height":780 if mobile else 920},timezone_id="Europe/Copenhagen")
            page=capacity.owner_page(ctx,auth,"da" if mobile else "en")
            page.on("pageerror",lambda e:errors.append(str(e)))
            exercise(page,mobile)
            if mobile:
                page.get_by_role("button",name="Elm 01",exact=True).click()
                dialog=page.get_by_role("dialog")
                dialog.locator("summary").filter(has_text="Sportslig deltagelse").click()
                dialog.get_by_role("button",name="Overfør til turnering",exact=True).click()
                expect(dialog.locator(".conversion")).to_contain_text("Tilføjes")
                dialog.get_by_role("button",name="Bekræft overførsel").click()
                dialog.locator("summary").filter(has_text="Sportslig deltagelse").click()
                expect(dialog.get_by_role("button",name="Træk hold fra turneringen")).to_be_visible()
                dialog.locator("summary").filter(has_text="Historik").click()
                expect(dialog.locator(".history")).to_contain_text("Hold overført til turneringen")
            ctx.close()
        configure(0,3,1440)
        offered=post("/entries/search",dict(status="Offered"))["rows"]
        assert len(offered)==2
        for row,decision in zip(offered,("accept","decline")):
            key=post(f"/teams/{row['id']}/offer-access",{})["credential"]
            # Each participant starts with a distinct empty browser profile and no inherited authorization.
            anon=browser.new_context(viewport={"width":390,"height":840},timezone_id="Europe/Copenhagen")
            assert anon.storage_state()=={"cookies":[],"origins":[]}
            assert anon.request.post(base.API+capacity.ADMIN+"/entries/search",data={}).status==401
            offer=registration.open_event(anon,"da")
            offer.on("pageerror",lambda e:errors.append(str(e)))
            requests=[]
            offer.on("request",lambda req:requests.append(req) if req.url.endswith("/api/place-offers") else None)
            offer.goto(base.WEB+"/registration/place-offer")
            assert offer.evaluate("localStorage.getItem('ligacup.auth')===null && sessionStorage.length===0")
            offer.get_by_label("Tilbudskode").fill(key)
            offer.get_by_role("button",name="Vis tilbud").click()
            expect(offer.get_by_role("button",name="Accepter plads")).to_be_visible()
            if decision=="accept":registration.capture(offer,"anonymous-offer","Unauthenticated participant viewing a reserved place",viewport=True)
            offer.get_by_role("button",name="Accepter plads" if decision=="accept" else "Afslå plads").click()
            expect(offer.locator("app-registration-status")).to_have_text("Bekræftet" if decision=="accept" else "Afvist")
            assert len(requests)==2 and all(r.method=="POST" and not r.header_value("authorization") and not r.header_value("cookie") for r in requests)
            assert offer.url==base.WEB+"/registration/place-offer" and not anon.cookies()
            registration.capture(offer,"anonymous-"+decision,"Anonymous participant outcome · "+decision,viewport=True)
            anon.close()
        assert not errors,errors
        workspace.gallery()
        print(f"Verified 20 categories, 227 entries, desktop/mobile controls, independent anonymous decisions and {len(registration.shots)} captures.",flush=True)


def owner_session(pw,password,media):
    with pw.chromium.launch(channel="msedge",headless=False) as browser:
        ctx=browser.new_context(viewport={"width":1440,"height":920})
        auth,_,configure=seed(ctx,password,media)
        configure(0,2,1440)
        page=capacity.owner_page(ctx,auth,"da")
        expect(page.locator("tbody tr")).to_have_count(25)
        print("Owner review ready at "+base.WEB+capacity.OWNER,flush=True)
        try:page.wait_for_event("close",timeout=0)
        except Exception:
            if browser.is_connected() and not page.is_closed():raise


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review",action="store_true")
    args=parser.parse_args()
    base.OUT=workspace.OUT=registration.out=OUT
    OUT.mkdir(parents=True,exist_ok=True)
    base.WEB="http://127.0.0.1:"+("42912" if args.owner_review else "42911")
    base.API="http://127.0.0.1:"+("52912" if args.owner_review else "52911")
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST",str(base.ROOT/"artifacts/liga5c-r1-build/browser"))
    os.environ.setdefault("LIGACUP_REVIEW_API_DLL",str(base.ROOT/"artifacts/liga5c-r1-dotnet/bin/LigaCup.API/release/LigaCup.API.dll"))
    base.main(owner_session if args.owner_review else review)
