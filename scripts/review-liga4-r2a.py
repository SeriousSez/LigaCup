"""Exercise the local organizer journey using a disposable API and synthetic venues."""
import argparse
import html
import importlib.util
import json
import os
from pathlib import Path
from playwright.sync_api import TimeoutError as PlaywrightTimeout, expect

spec=importlib.util.spec_from_file_location("r2",Path(__file__).with_name("review-liga4-r2.py"))
r2=importlib.util.module_from_spec(spec)
spec.loader.exec_module(r2)
base=r2.base
base.OUT=base.ROOT/"artifacts/liga4-r2a"
base.API="http://127.0.0.1:52152"
base.WEB="http://127.0.0.1:42152"
OUT=base.OUT
OUT.mkdir(parents=True,exist_ok=True)
os.environ["LIGACUP_REVIEW_WEB_DIST"]=str(OUT/"browser-build/browser")
local_dll=OUT/"dotnet/bin/LigaCup.API/release/LigaCup.API.dll"
if local_dll.exists():
    os.environ["LIGACUP_REVIEW_API_DLL"]=str(local_dll)
MAPS=r2.MAPS

def review(pw,password,unused_media):
    browser=pw.chromium.launch(channel="msedge",headless=True,args=["--disable-gpu"])
    ctx=browser.new_context(viewport={"width":1440,"height":920},timezone_id="Europe/Copenhagen",reduced_motion="reduce")
    api=ctx.request
    auth=api.post(base.API+"/api/auth/login",data={"username":"review-owner","password":password}).json()
    headers={"Authorization":"Bearer "+auth["token"]}
    ctx.add_init_script("localStorage.setItem('ligacup-guide-hint-dismissed','true')")
    page=ctx.new_page()
    page.clock.set_fixed_time("2026-12-12T12:00:00+01:00")
    page.goto(base.WEB)
    page.evaluate("(auth)=>{localStorage.setItem('ligacup.auth',JSON.stringify(auth));localStorage.setItem('ligacup.language','en')}",auth)
    local_key={"mapsBrowserKey":""}
    ctx.route("**/maps.local.json",lambda r:r.fulfill(json=local_key))
    ctx.route("https://maps.googleapis.com/maps/api/js?**",lambda r:r.fulfill(content_type="text/javascript",body=MAPS))
    def record_failure(response):
        if response.status >= 400 and "/api/admin/organizer/" in response.url:
            print("Organizer HTTP",response.status,response.url,response.text()[:400],flush=True)
    def api_status(response):
        if response.status>=400 and response.url.startswith(base.API+"/api/"):
            print("Local API response",response.status,response.url.split("?")[0],flush=True)
    page.on("response",api_status)
    page.on("response",record_failure)
    page.on("pageerror",lambda e: print("Browser exception",str(e)[:400],flush=True))
    page.set_default_timeout(15000)
    expect.set_options(timeout=15000)
    shots=[];errors=[]
    page.on("pageerror",lambda e:errors.append(str(e)))
    def visit(path,selector):
        page.goto(base.WEB+path)
        try:
            expect(page.locator(selector).first).to_be_visible()
        except AssertionError:
            print("Route readiness failure",path,"landed on",page.url,"expected",selector,flush=True)
            raise
    def button(name):return page.get_by_role("button",name=name,exact=True)
    def shot(key,title):
        name=key+".png"
        page.evaluate("window.scrollTo(0,0)")
        page.screenshot(path=OUT/name,full_page=True,animations="disabled")
        shots.append((name,title))
        print("Captured",key,flush=True)
    def step(n):page.locator(".steps button").nth(n-1).click()
    def select(host,label):
        host.locator("button.trigger").click()
        page.get_by_role("option",name=label,exact=True).click()
    def date(index,day):
        picker=page.locator("app-date-time-picker").nth(index)
        picker.locator(".picker-input").click()
        picker.locator(".days button:not(.other-month)").nth(day-1).click()
        picker.locator(".picker-input").click()
    def write(path,data):
        r=api.post(base.API+path,headers=headers,data=data)
        assert r.ok,(path,r.status,r.text()[:220])
        return r.json() if r.body() else None
    def confirm():
        page.locator("app-confirm-dialog dialog[open] button").last.click()
    visit("/admin/org/venues","h1")
    expect(page.get_by_text("No venues",exact=True)).to_be_visible()
    visit("/admin/org/create",".steps")
    page.get_by_label("Name",exact=True).fill("Fjord Youth Cup")
    date(0,27)
    expect(page.locator("footer").get_by_role("button",name="Next",exact=False)).to_be_disabled()
    button("+ New venue").focus()
    page.keyboard.press("Enter")
    dialog=page.get_by_role("dialog",name="New venue")
    expect(dialog).to_be_visible()
    page.keyboard.press("Escape")
    expect(dialog).to_have_count(0)
    expect(button("+ New venue")).to_be_focused()
    button("+ New venue").click()
    editor=page.locator("app-venue-editor")
    shot("02-new-venue","New venue within tournament creation")
    button("Search with Google Maps").click()
    expect(page.get_by_text("Map unavailable.",exact=False)).to_be_visible()
    editor.get_by_label("Name",exact=True).fill("Fjord Park")
    editor.get_by_label("Street address").fill("Club Road 7")
    editor.get_by_label("City",exact=True).fill("Aarhus")
    editor.get_by_label("Postal code").fill("8000")
    editor.get_by_text("Parking and practical information",exact=True).click()
    editor.get_by_label("Parking",exact=True).fill("Use the north gate.")
    shot("05-manual","Manual entry with a missing Maps key")
    local_key["mapsBrowserKey"]="controlled-test-adapter"
    button("Search with Google Maps").click()
    page.get_by_placeholder("Search synthetic places").fill("Fjord")
    shot("03-autocomplete","Google Places autocomplete · controlled adapter")
    button("Fjord Park · Aarhus").click()
    expect(page.get_by_text("Controlled map adapter",exact=False)).to_be_visible()
    shot("04-map-preview","Selected venue map · controlled adapter")
    cover=page.evaluate("""()=>{const c=document.createElement('canvas');c.width=640;c.height=280;
      const g=c.getContext('2d');g.fillStyle='#175d42';g.fillRect(0,0,640,280);g.strokeStyle='white';g.lineWidth=4;
      g.strokeRect(16,16,608,248);g.beginPath();g.moveTo(320,16);g.lineTo(320,264);g.stroke();
      g.beginPath();g.arc(320,140,43,0,2*Math.PI);g.stroke();return c.toDataURL('image/png').split(',')[1]}""")
    import base64
    upload={"name":"synthetic-pitch.png","mimeType":"image/png","buffer":base64.b64decode(cover)}
    editor.locator("app-image-upload input").set_input_files(upload)
    expect(editor.locator("app-image-upload img")).to_be_visible()
    for index,code in enumerate(["6A","6B"]):
        button("+ Add pitch").click()
        expect(editor.get_by_label("Pitch name",exact=True)).to_have_count(index+1)
        editor.get_by_label("Pitch name",exact=True).last.fill("Pitch "+code)
        editor.get_by_label("Pitch number or code").last.fill(code)
    shot("06-pitches","Two saved venue pitch identifiers")
    button("Save venue").click()
    expect(editor).to_have_count(0)
    expect(page.get_by_label("Name",exact=True)).to_have_value("Fjord Youth Cup")
    button("Edit venue").click()
    expect(editor.get_by_label("Street address")).to_have_value("Club Road 7")
    button("Cancel").click()
    expect(editor).to_have_count(0)
    page.get_by_label("Short description").fill("Youth football at Fjord Park.")
    shot("07-basics","Tournament basics with inherited venue and pitches")
    step(2)
    for index,age in enumerate(["U9","U10","U12"]):
        button("+ Add category").click()
        expect(page.locator(".category")).to_have_count(index+1)
        card=page.locator(".category").last
        if age!="U9":select(card.locator("app-select").first,age)
    choices=page.locator("details").filter(has=page.get_by_text("My standard choices",exact=True))
    choices.locator("summary").click()
    choices.locator("input").first.fill("U9, U10, U12, Masters")
    choices.locator("input").first.press("Tab")
    choices.locator("summary").click()
    page.locator(".category").last.locator("summary").first.click()
    expect(page.locator(".category[open]")).to_have_count(0)
    shot("08-categories","Three independently configurable categories")
    step(3)
    page.get_by_label("Entry fee per team",exact=True).first.fill("150")
    page.get_by_label("Default maximum teams per category").fill("12")
    date(0,13);date(1,24)
    shot("09-defaults","Shared entry fee, capacity and registration period")
    second=page.locator("fieldset.panel details").nth(1)
    second.locator("summary").click()
    second.get_by_label("Use tournament fee").uncheck()
    second.get_by_label("Entry fee per team").fill("225,50")
    second.get_by_role("button",name="Restore all tournament defaults").click()
    expect(second.get_by_label("Use tournament fee")).to_be_checked()
    second.get_by_label("Use tournament fee").uncheck()
    second.get_by_label("Entry fee per team").fill("225,50")
    shot("10-override","Single category fee override")
    step(4)
    button("Save draft").click()
    page.wait_for_url("**/admin/org/plan/*")
    expect(page.locator(".actions [role=status]")).to_have_text("Saved.")
    slug=page.url.rsplit("/",1)[1]
    page.reload()
    expect(page.locator(".cover-extra summary")).to_be_visible()
    step(2)
    page.locator(".category summary").first.click()
    page.locator(".category").first.locator("app-select").first.locator("button.trigger").click()
    expect(page.get_by_role("option",name="Masters",exact=True)).to_be_visible()
    page.keyboard.press("Escape")
    step(4)
    page.locator(".practical-extra summary").click()
    expect(page.locator(".work-side .event-nav")).to_have_count(0)
    page.get_by_label("Full description").fill("Bring boots and a water bottle.")
    # Configure the empty organization's first eligible contact in the planner.
    button("Add email address").click()
    contacts=page.locator("app-contact-emails")
    contacts.locator("input[type=email]").fill("desk@example.test")
    contacts.get_by_label("I have verified this address").check()
    contacts.get_by_label("Available for tournament contact selection").check()
    contacts.get_by_label("Use as an organization default for tournaments").check()
    contacts.locator("button.primary").click()
    expect(page.get_by_text("desk@example.test",exact=False).first).to_be_visible()
    expect(page.get_by_label("Full description")).to_have_value("Bring boots and a water bottle.")
    expect(page.get_by_text("Organization default addresses",exact=True)).to_be_visible()
    button("Override parking for this tournament").click()
    page.get_by_label("Parking for this tournament").fill("Use east gate for this event.")
    button("Restore venue parking").click()
    expect(page.get_by_text("Use the north gate.",exact=True)).to_be_visible()
    shot("18-contacts","Eligible public contact configured inside the tournament")
    page.get_by_label("Full description").fill("Bring boots and a water bottle.")
    page.get_by_label("Rules",exact=True).fill("Each game lasts ten minutes.")
    shot("11-practical","Optional practical information")
    page.locator(".cover-extra summary").click()
    page.locator("app-image-upload input").set_input_files(upload)
    expect(page.locator("app-image-upload img")).to_be_visible()
    shot("19-image","Shared image upload and replacement")
    step(5)
    page.locator(".review section").first.get_by_role("button",name="Edit").click()
    expect(page.get_by_label("Name",exact=True)).to_have_value("Fjord Youth Cup")
    step(5)
    shot("12-review","Fees, registration dates and publication readiness")
    button("Private preview").click()
    expect(page.locator("app-listing-detail")).to_be_visible()
    assert "/preview/" in page.url
    assert api.get(base.API+"/api/listings/"+slug).status==404
    private=api.get(base.API+"/api/admin/commercial/preview/"+slug,headers=headers).json()
    guest=pw.request.new_context()
    for path in [private["coverUrl"],private["parkingMap"]]:
        assert guest.get(base.API+path).status==404
    shot("13-preview","Full-page private tournament preview")
    visit("/admin/org/plan/"+slug+"?step=5",".steps")
    button("Publish").click();confirm()
    expect(page.locator(".actions a").first).to_be_visible()
    visit("/"+slug,"app-listing-detail")
    shot("14-published","Published event before teams or fixtures")
    for path in [private["coverUrl"],private["parkingMap"]]:
        image=guest.get(base.API+path)
        assert image.ok and image.headers["content-type"]=="image/png"
    guest.dispose()
    visit("/admin/tournaments/"+slug,".event-progress")
    expect(page.locator(".work-side").get_by_role("link",name="Staff and access",exact=True)).to_have_count(0)
    expect(page.locator(".work-side").get_by_role("link",name="Overview",exact=True)).to_have_count(1)
    shot("16-navigation","Contextual tournament navigation")
    visit("/admin/org/create",".steps")
    page.get_by_label("Name",exact=True).fill("Fjord Return Cup")
    date(0,28)
    select(page.locator("fieldset.panel app-select").first,"Fjord Park")
    shot("15-repeat","Repeat tournament reusing the venue")
    for width in [360,390,768,1024,1440,1920]:
        page.set_viewport_size({"width":width,"height":900})
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth"),width
        if width==360:
            shot("23-mobile-create","Mobile creation at 360 px")
            page.locator("fieldset.panel app-select button.trigger").first.click()
            shot("24-mobile-venue","Saved venue selector at 360 px")
            page.keyboard.press("Escape")
    step(2);button("+ Add category").click();step(5);button("Publish").click();confirm()
    expect(page.locator(".actions a").first).to_be_visible()
    visit("/admin/org/plan/"+slug+"?step=2",".category")
    page.locator(".category summary").first.click()
    page.get_by_role("button",name="Prepare competition").first.click()
    expect(page.locator(".create-team")).to_be_visible()
    page.wait_for_url("**/admin/tournaments/*/teams")
    sports=page.url.split("/")[-2]
    page.locator(".create-team summary").click()
    for name in ["North","East","South","West"]:
        page.locator(".add-team input").first.fill(name)
        page.locator(".add-team button").last.click()
        expect(page.locator(".team-choice").filter(has_text=name)).to_have_count(1)
    page.locator(".team-detail").get_by_role("button",name="Edit",exact=True).click()
    expect(page.locator("app-colour-picker")).to_be_visible()
    assert page.locator(".team-detail").get_by_label("Team abbreviation").bounding_box()["height"]<65
    shot("20-colour","Team colour presets and custom selection")
    page.locator(".team-detail").get_by_role("button",name="Cancel",exact=True).click()
    page.locator(".work-side").get_by_role("link",name="Groups",exact=True).click()
    expect(page.locator(".group-grid")).to_be_visible()
    page.locator(".add-player input").fill("Pool A")
    page.locator(".add-player button").click()
    expect(page.locator(".group-card h4").filter(has_text="Pool A")).to_be_visible()
    for name in ["North","East","South","West"]:
        select(page.locator(".group-team").filter(has=page.get_by_text(name,exact=True)).locator("app-select"),"Pool A")
        expect(page.locator(".group-card").filter(has=page.locator("h4").filter(has_text="Pool A")).locator(".group-team").filter(has_text=name)).to_have_count(1)
    page.locator(".work-side").get_by_role("link",name="Match schedule",exact=True).or_(
        page.locator(".work-side a[href$='/schedule']")).first.click()
    expect(page.locator(".fixture-tools")).to_be_visible()
    page.locator(".fixture-tools summary").click()
    shot("21-generation","Focused fixture generation")
    with page.expect_response(lambda r: r.request.method=="POST" and r.url.endswith("/fixtures")) as generated:
        page.locator(".fixture-tools button.primary").click()
    assert generated.value.ok
    # Directly verify the persisted fixtures; inject one explicit manual conflict for the warning.
    detail=api.get(base.API+"/api/admin/tournaments/"+sports,headers=headers).json()
    fixtures=[m for m in detail["matches"] if m["kickoffUtc"]]
    assert len(fixtures)>=2
    assert all(m["pitchLabel"] in ["6A","6B"] for m in fixtures)
    first,second=fixtures[:2]
    second.update(kickoffUtc=first["kickoffUtc"],pitchNumber=first["pitchNumber"])
    r=api.put(base.API+f"/api/admin/tournaments/{detail['tournament']['id']}/matches/{second['id']}",headers=headers,data=second)
    assert r.ok,(r.status,r.text()[:200])
    visit("/admin/tournaments/"+sports+"/schedule","p[role=alert]")
    shot("22-conflicts","Conflict feedback for an explicitly edited match")
    visit("/admin/tournaments/"+sports+"/live","h1")
    visit("/admin/org/plan/"+slug+"?step=2",".category")
    other=page.locator(".category").nth(1)
    other.locator("summary").first.click()
    other.get_by_role("button",name="Prepare competition").click()
    expect(page.locator(".create-team")).to_be_visible()
    page.wait_for_url("**/admin/tournaments/*/teams")
    second_sport=page.url.split("/")[-2]
    assert second_sport!=sports
    other_detail=api.get(base.API+"/api/admin/tournaments/"+second_sport,headers=headers).json()
    assert not other_detail["teams"] and not other_detail["matches"] and not other_detail["groups"]
    assert len(detail["teams"])==4 and detail["groups"] and detail["matches"]
    page.locator(".create-team summary").click()
    for name in ["Harbour","Forest"]:
        page.locator(".add-team input").first.fill(name)
        page.locator(".add-team button").last.click()
        expect(page.locator(".team-choice").filter(has_text=name)).to_have_count(1)
    other_detail=api.get(base.API+"/api/admin/tournaments/"+second_sport,headers=headers).json()
    sid=other_detail["tournament"]["id"]
    booking={"stage":"Group","round":1,"sortOrder":1,"homeTeamId":other_detail["teams"][0]["id"],
      "awayTeamId":other_detail["teams"][1]["id"],"kickoffUtc":first["kickoffUtc"],"pitchNumber":first["pitchNumber"]}
    write(f"/api/admin/tournaments/{sid}/matches",booking)
    category=page.locator(".work-side .event-nav app-select")
    category.locator("button.trigger").click()
    shot("25-switch","Category selector with two prepared competitions")
    page.get_by_role("option",name="U9 · 5v5 · A",exact=True).click()
    button("Leave anyway").click()
    page.wait_for_url("**/admin/tournaments/"+sports+"/teams")
    expect(page.locator(".team-choice").filter(has_text="North")).to_have_count(1)
    page.locator(".work-side a[href$='/schedule']").click()
    warning=page.locator("p[role=alert]").filter(has_text="Harbour")
    expect(warning.first).to_contain_text("U10")
    expect(warning.first).to_contain_text("U9")
    expect(warning.first).to_contain_text(first["pitchLabel"])
    expect(warning.first).to_contain_text("Forest")
    expect(warning.first).to_contain_text("08:00")
    shot("26-sibling-conflict","Manual pitch overlap across two sporting categories")
    page.set_viewport_size({"width":390,"height":864})
    page.locator(".menu-toggle").focus()
    page.keyboard.press("Enter")
    expect(page.locator("#work-menu")).to_be_visible()
    shot("27-mobile-menu","Mobile tournament navigation")
    page.keyboard.press("Escape")
    expect(page.locator("#work-menu")).not_to_be_visible()
    page.set_viewport_size({"width":1440,"height":920})
    visit("/admin/tournaments/"+slug,".event-progress")
    expect(page.locator(".event-progress").get_by_role("link",name="U9 · 5v5 · A")).to_have_attribute("href","/admin/tournaments/"+sports)
    expect(page.locator(".event-progress").get_by_text("4 teams",exact=False)).to_be_visible()
    shot("17-overview","Published event overview with category preparation progress")
    page.evaluate("localStorage.setItem('ligacup.language','da')")
    visit("/admin/org/plan/"+slug,".steps")
    for width in [360,390,768,1024,1440,1920]:
        page.set_viewport_size({"width":width,"height":900})
        assert page.evaluate("document.documentElement.scrollWidth<=innerWidth"),width
    page.evaluate("localStorage.setItem('ligacup.language','en')")
    visit("/admin/org/venues","h1")
    expect(page.locator("article h2")).to_have_text("Fjord Park")
    page.get_by_label("Search venues or addresses").fill("Club Road")
    button("View").click()
    expect(page.get_by_role("link",name="Fjord Return Cup",exact=False)).to_be_visible()
    shot("01-venues","Searchable venue directory and associated tournaments")
    page.get_by_role("button",name="Edit",exact=True).click()
    editor=page.locator("app-venue-editor")
    editor.get_by_label("Street address").fill("Club Road 9")
    button("Save venue").click()
    expect(editor).to_have_count(0)
    def listing(which):return api.get(base.API+"/api/listings/"+which).json()
    assert "Club Road 7" in listing(slug)["address"]
    visit("/admin/org/plan/"+slug+"?step=1",".steps")
    # The current directory version and the event's pinned version are separate selections.
    select(page.locator("fieldset.panel app-select").first,"Fjord Park")
    date(0,29)
    step(3);page.get_by_label("Entry fee per team",exact=True).first.fill("180")
    with page.expect_response(lambda r:r.request.method=="POST" and "/organizer/events/" in r.url) as edited:
        button("Save changes").click()
    assert edited.value.ok,edited.value.text()
    changed=listing(slug)
    assert changed["tournamentDateUtc"].startswith("2026-12-29")
    assert all(o["startsUtc"]==changed["tournamentDateUtc"] for o in changed["offerings"])
    assert "Club Road 9" in changed["address"]
    assert [o["feeMinor"] for o in changed["offerings"]]==[18000,22550,18000]
    assert "Club Road 7" in listing("fjord-return-cup")["address"]
    visit("/admin/org/venues","h1")
    button("Archive").click();confirm();expect(page.get_by_text("No venues",exact=True)).to_be_visible()
    expect(editor).to_have_count(0)
    assert "Club Road 7" in listing("fjord-return-cup")["address"]
    visit("/admin/org/create",".steps")
    page.locator("fieldset.panel app-select button.trigger").first.click()
    assert page.get_by_role("option",name="Fjord Park").count()==0
    checks=0
    for language in ["da","en"]:
        page.evaluate("lang=>localStorage.setItem('ligacup.language',lang)",language)
        for path,selector in [("/admin/org/venues","h1"),("/preview/"+slug,"app-listing-detail"),("/admin/tournaments/"+slug,".event-progress"),
            ("/admin/tournaments/"+sports+"/schedule",".fixture-tools")]+[("/admin/org/plan/"+slug+"?step="+str(n),".steps") for n in range(1,6)]:
            visit(path,selector)
            page.evaluate("()=>document.fonts.ready")
            page.evaluate("()=>Promise.all(Array.from(document.images,img=>img.decode().catch(()=>{})))")
            for width in [360,390,768,1024,1440,1920]:
                page.set_viewport_size({"width":width,"height":920})
                page.evaluate("()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))")
                try:
                    page.wait_for_function("document.documentElement.scrollWidth <= innerWidth",timeout=3000)
                except PlaywrightTimeout:
                    page.screenshot(path=OUT/"layout-failure.png",animations="disabled")
                    overflow=page.evaluate("Array.from(document.querySelectorAll('body *')).filter(e=>e.getBoundingClientRect().right>innerWidth+1).slice(0,15).map(e=>[e.tagName,e.className,e.getBoundingClientRect().width])")
                    raise AssertionError((language,path,width,overflow))
                if language=="da" and path.endswith("?step=5") and width==390:
                    shot("28-mobile-review-da","Danish mobile review and publication")
                checks+=1
    print("Bilingual viewport checks:",checks,flush=True)
    assert not errors,errors
    gallery="<!doctype html><meta charset=utf-8><title>LIGA4-R2A organizer review</title><style>body{font:16px system-ui;max-width:85rem;margin:auto;padding:2rem}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,26rem),1fr));gap:1rem}figure{margin:0}img{width:100%;height:18rem;object-fit:contain;background:#eef2ef}figcaption{padding:.5rem}</style><h1>LIGA4-R2A organizer review</h1><p>Local Angular and API, synthetic organization. The two Maps captures use a controlled browser adapter.</p><main>"
    for name,title in sorted(shots):gallery+=f'<figure><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(title)}"></a><figcaption>{html.escape(title)}</figcaption></figure>'
    (OUT/"index.html").write_text(gallery+"</main>",encoding="utf-8")
    print("Organizer journeys passed;",len(shots),"captures")
    browser.close()

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review",action="store_true",help="Open a local signed-in owner session with an empty organization.")
    args=parser.parse_args()
    if not args.owner_review:
        base.WEB="http://127.0.0.1:42156"
        base.API="http://127.0.0.1:52156"
    base.main(r2.owner_review if args.owner_review else review)
