"""R2B browser checks, genuine Google check and disposable owner review."""
import argparse
import html
from playwright.sync_api import TimeoutError as PlaywrightTimeout
import importlib.util
import json
import os
from pathlib import Path
from urllib.parse import urlsplit
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("r2a", Path(__file__).with_name("review-liga4-r2a.py"))
r2a = importlib.util.module_from_spec(spec)
spec.loader.exec_module(r2a)
base = r2a.base
OUT = base.ROOT / "artifacts/liga4-r2b"
base.OUT = OUT
base.WEB = "http://127.0.0.1:42162"
base.API = "http://127.0.0.1:52162"
os.environ["LIGACUP_REVIEW_WEB_DIST"] = str(OUT / "refinement/browser-build/browser")
os.environ["LIGACUP_REVIEW_API_DLL"] = str(OUT / "refinement/dotnet/bin/LigaCup.API/release/LigaCup.API.dll")

class LocalRuntimeSite(base.Spa):
    def do_GET(self):
        if self.path.split("?")[0] != "/maps.local.json":
            return super().do_GET()
        if self.headers.get("Host") != urlsplit(base.WEB).netloc:
            return self.send_error(403)
        path = base.ROOT / "ligacup-web/public/maps.local.json"
        value = json.loads(path.read_text(encoding="utf-8-sig")).get("mapsBrowserKey","") if path.exists() else ""
        body = json.dumps({"mapsBrowserKey":value}).encode()
        self.send_response(200)
        self.send_header("Content-Type","application/json")
        self.send_header("Cache-Control","no-store")
        self.send_header("Cross-Origin-Resource-Policy","same-origin")
        self.send_header("Content-Length",str(len(body)))
        self.end_headers()
        self.wfile.write(body)

base.Spa = LocalRuntimeSite

def seed_map_events(api,auth,venue):
    headers={"Authorization":"Bearer "+auth["token"]}
    def write(path,data,extra=None):
        response=api.post(base.API+path,data=data,headers={**headers,**(extra or {})})
        assert response.ok,(path,response.status)
        return response.json()
    write("/api/admin/organization/contacts",{"email":"review@example.test","purpose":"General","active":True,"isPublic":True,"verified":True,"tournamentEligible":True,"tournamentDefault":True})
    def create(name,show,publication):
        listing={"version":0,"publication":publication,"showVenueMap":show,"contactIds":[],
                 "summary":"Youth football at Parken.","details":"A day of matches for local teams.",
                 "offerings":[{"name":"U"+str(age),"age":"U"+str(age),"playingFormat":"5v5","currency":"DKK","feeMinor":12500,
                               "capacity":8,"active":True,"sortOrder":age} for age in range(7,15)]}
        event={"name":name,"venueVersionId":venue["versionId"],"tournamentDateUtc":"2027-06-01T10:00:00Z",
               "rules":"<p>Bring both team kits.</p>","parking":"<p>Use the north entrance for parking.</p>",
               "pitches":[],"wizardStep":5,"defaultCurrency":"DKK","listing":listing}
        return write("/api/admin/organizer/events/0",event,{"Idempotency-Key":name.replace(" ","-")})["preview"]["slug"]
    return (create("Parken Juniors",True,"Published"),create("Parken Summer Cup",True,"Published"),
            create("Parken Autumn Cup",False,"Published"),create("Parken Preview",True,"Draft"))

def verify_public_maps(browser,owner,owner_page,auth,venue):
    first,second,disabled,draft=seed_map_events(owner.request,auth,venue)
    assert owner.request.get(base.API+"/api/listings/"+draft).status==404
    expected=venue["details"]
    def requests(tab):
        google=[]
        suffixes=("google.com","google.dk","googleapis.com","gstatic.com","googleusercontent.com","ggpht.com")
        def observe(request):
            host=urlsplit(request.url).hostname or ""
            if any(host==s or host.endswith("."+s) for s in suffixes):google.append(host)
        tab.on("request",observe)
        return google
    def visit(tab,path):
        tab.goto(base.WEB+path)
        tab.locator("app-listing-detail").wait_for()
        tab.evaluate("window.scrollTo(0,0)")
    def capture(tab,name):
        tab.screenshot(path=OUT/name,animations="disabled")
    def check_layout(tab,enabled):
        sections=tab.locator("app-listing-detail > section").evaluate_all("els=>els.map(e=>e.className)")
        assert sections==["event","entries","practical"]+(["location"] if enabled else [])+["contact"],sections
        assert tab.locator(".venue-address a").count()==1
        assert "destination=" in tab.locator(".venue-address a").get_attribute("href")
        assert tab.locator(".practical .rules-content").count()==2
        assert tab.evaluate("document.documentElement.scrollWidth <= innerWidth")
    def capture_map(tab,name):
        tab.locator(".location").evaluate("e=>window.scrollBy(0,e.getBoundingClientRect().top-85)")
        # Keep the native attribution and finished tiles visible in the gallery.
        tab.frame_locator("app-location-map iframe").locator('a[href*="terms"]').first.wait_for(timeout=15000)
        tab.wait_for_timeout(650)
        capture(tab,name)
    def check_marker(tab):
        frame=tab.frame_locator("app-location-map iframe")
        marker=frame.locator("gmp-advanced-marker")
        marker.wait_for(timeout=20000)
        point=marker.evaluate("e=>{const p=e.position;return [typeof p.lat==='function'?p.lat():p.lat,typeof p.lng==='function'?p.lng():p.lng]}")
        assert abs(point[0]-expected["latitude"])<1e-6 and abs(point[1]-expected["longitude"])<1e-6
        expect(tab.locator("app-location-map .map")).to_have_attribute("aria-busy","false")
        return frame

    print("Checking draft preview with its own visitor preference",flush=True)
    visit(owner_page,"/preview/"+draft)
    check_layout(owner_page,True)
    owner_page.locator("app-location-map .placeholder button").click()
    check_marker(owner_page)
    capture_map(owner_page,"38-private-preview-map.png")

    guest=browser.new_context(viewport={"width":1280,"height":680},locale="en-GB",reduced_motion="reduce")
    visitor=guest.new_page()
    visitor.goto(base.WEB)
    visitor.evaluate("()=>{localStorage.setItem('ligacup.language','en');localStorage.setItem('ligacup-guide-hint-dismissed','true')}")
    traffic=requests(visitor)
    print("Checking first visit and actual provider request counts",flush=True)
    visit(visitor,"/"+first)
    check_layout(visitor,True)
    capture(visitor,"34-public-hero-categories.png")
    placeholder=visitor.locator("app-location-map .placeholder")
    placeholder.scroll_into_view_if_needed()
    visitor.wait_for_timeout(650)
    assert not traffic and visitor.locator("app-location-map iframe").count()==0
    capture(visitor,"35-public-consent-en.png")
    placeholder.get_by_role("button").click()
    check_marker(visitor)
    assert traffic
    print("Checking automatic display on another tournament only near the viewport",flush=True)
    # A new tab keeps consent, starts at the top and has its own network recorder.
    mobile=guest.new_page()
    mobile.set_viewport_size({"width":390,"height":780})
    mobile_traffic=requests(mobile)
    visit(mobile,"/"+second)
    mobile.evaluate("localStorage.setItem('ligacup.language','da')")
    mobile.reload()
    mobile.locator("app-location-map .map").wait_for(state="attached")
    check_layout(mobile,True)
    assert mobile.locator("app-location-map").bounding_box()["y"]>980
    mobile.wait_for_timeout(650)
    assert not mobile_traffic and mobile.locator("app-location-map iframe").count()==0
    mobile.locator("app-location-map .map").evaluate("e=>window.scrollBy(0,e.getBoundingClientRect().top-innerHeight-100)")
    mobile.locator("app-location-map iframe").wait_for(state="attached")
    assert mobile.locator("app-location-map .map").bounding_box()["y"]>780
    mobile.locator("app-location-map").scroll_into_view_if_needed()
    check_marker(mobile)
    assert mobile_traffic
    capture_map(mobile,"36-mobile-automatic-map-da.png")

    print("Checking withdrawal, cross-tab unload and later visits",flush=True)
    mobile.locator("app-location-map .withdraw").click()
    expect(mobile.locator("app-location-map iframe")).to_have_count(0)
    expect(visitor.locator("app-location-map iframe")).to_have_count(0)
    expect(mobile.locator("app-location-map .placeholder button")).to_have_text("Tillad Google Maps")
    capture(mobile,"37-mobile-withdrawn-da.png")
    traffic.clear();mobile_traffic.clear()
    visit(visitor,"/"+second)
    visitor.locator("app-location-map .placeholder").scroll_into_view_if_needed()
    visitor.wait_for_timeout(750)
    assert not traffic and not mobile_traffic

    print("Checking failure fallback and organizer-disabled map with remembered consent",flush=True)
    route="https://maps.googleapis.com/maps/api/js?**"
    visitor.route(route,lambda r:r.abort("failed"))
    visitor.locator("app-location-map .placeholder button").click()
    expect(visitor.locator("app-location-map [role=status]").filter(has_text="Kortet er utilgængeligt")).to_be_visible(timeout=16000)
    assert visitor.locator(".venue-address a").get_attribute("href")
    capture(visitor,"39-public-unavailable.png")
    visitor.unroute(route)
    visitor.locator("app-location-map .panel button").click()
    check_marker(visitor)
    fresh=guest.new_page()
    disabled_traffic=requests(fresh)
    visit(fresh,"/"+disabled)
    check_layout(fresh,False)
    fresh.evaluate("window.scrollTo(0,document.documentElement.scrollHeight)")
    fresh.wait_for_timeout(650)
    assert fresh.locator("app-location-map").count()==0 and not disabled_traffic
    fresh.locator("footer .footer-consent").click()
    expect(visitor.locator("app-location-map .placeholder")).to_be_visible()
    print("Checking withdrawal during runtime configuration",flush=True)
    # Delay only the first-party configuration response, before any provider script can start.
    pending=[]
    visitor.route("**/maps.local.json",lambda route:pending.append(route))
    traffic.clear()
    visitor.locator("app-location-map .placeholder button").click()
    visitor.locator("app-location-map iframe").wait_for()
    for _ in range(40):
        if pending:break
        visitor.wait_for_timeout(50)
    assert len(pending)==1
    visitor.locator("app-location-map .withdraw").click()
    expect(visitor.locator("app-location-map iframe")).to_have_count(0)
    pending[0].fulfill(json={"mapsBrowserKey":"unused-after-withdrawal"})
    visitor.wait_for_timeout(400)
    assert not traffic
    print("Zero Google requests before consent, offscreen and on disabled event. Genuine entrance coordinates verified in private preview and two anonymous tournaments. Withdrawal, persistence, retry and both languages passed.",flush=True)
    guest.close()

def live_google(pw, password, _):
    browser = pw.chromium.launch(channel="msedge",headless=True)
    ctx = browser.new_context(viewport={"width":1440,"height":920},locale="en-GB")
    page = ctx.new_page()
    page.set_default_timeout(18000)
    codes = set()
    allowed = ["ApiNotActivatedMapError","RefererNotAllowedMapError","ApiTargetBlockedMapError",
               "InvalidKeyMapError","BillingNotEnabledMapError","REQUEST_DENIED","PERMISSION_DENIED",
               "ApiProjectMapError","ExpiredKeyMapError","InvalidKey","API_KEY_SERVICE_BLOCKED","API_KEY_HTTP_REFERRER_BLOCKED"]
    def console(msg):
        codes.update(code for code in allowed if code in msg.text)
    def failed(req):
        host = urlsplit(req.url).hostname or ""
        if host.endswith(("googleapis.com","gstatic.com")):
            codes.add(host+" request failed")
    def response(r):
        host = urlsplit(r.url).hostname or ""
        if r.status >= 400 and host.endswith(("googleapis.com","gstatic.com")):
            codes.add(host+" HTTP "+str(r.status))
    page.on("console",console)
    page.on("requestfailed",failed)
    page.on("response",response)
    stage = "local sign-in"
    try:
        auth = ctx.request.post(base.API+"/api/auth/login",data={"username":"review-owner","password":password}).json()
        page.goto(base.WEB)
        page.evaluate("auth=>{localStorage.setItem('ligacup.auth',JSON.stringify(auth));localStorage.setItem('ligacup.language','en');localStorage.setItem('ligacup-guide-hint-dismissed','true')}",auth)
        page.goto(base.WEB+"/admin/org/create")
        page.get_by_role("button",name="+ New venue",exact=True).click()
        editor = page.locator("app-venue-editor")
        for term in ["Parken Stadion København","Per Henrik Lings Allé 2, 2100 København"]:
            stage = "autocomplete widget startup"
            editor.get_by_role("button",name="Search with Google Maps").click()
            widget = editor.locator("gmp-place-autocomplete")
            widget.wait_for()
            stage = "genuine suggestions for "+("venue name" if term.startswith("Parken") else "street address")
            widget.click()
            with page.expect_response(lambda r:"Autocomplete" in urlsplit(r.url).path and r.ok,timeout=20000):
                page.keyboard.type(term,delay=55)
            page.wait_for_timeout(1200)
            if term.startswith("Parken"):
                page.screenshot(path=OUT/"32-live-search.png",animations="disabled")
            stage = "selection and address autofill for "+("venue name" if term.startswith("Parken") else "street address")
            page.keyboard.press("ArrowDown")
            page.keyboard.press("Enter")
            expect(editor.get_by_role("button",name="Confirmed against club records")).to_be_visible(timeout=16000)
            assert editor.get_by_label("Street address").input_value().strip()
            assert editor.get_by_label("Postal code").input_value().strip()
            print("Genuine Google "+stage+" passed",flush=True)
        # Parken's own published contact information independently supplies these reusable fields.
        for label,value in [("Name","Parken"),("Street address","Per Henrik Lings Allé 2"),("Postal code","2100"),("City","København Ø"),("Country","Danmark")]:
            editor.get_by_label(label,exact=True).fill(value)
        stage = "Google map and draggable advanced marker"
        editor.get_by_role("button",name="Confirmed against club records").click()
        marker = editor.locator("gmp-advanced-marker")
        marker.wait_for()
        marker.scroll_into_view_if_needed()
        box = marker.bounding_box()
        assert box
        x,y = box["x"]+box["width"]/2,box["y"]+box["height"]/2
        page.mouse.move(x,y);page.mouse.down();page.wait_for_timeout(350)
        page.mouse.move(x+55,y+22,steps=15);page.mouse.up()
        page.screenshot(path=OUT/"33-live-marker.png",animations="disabled")
        stage = "saving venue with repositioned marker"
        with page.expect_response(lambda r:r.request.method=="POST" and "/organizer/venues/" in r.url) as saved:
            stage = "clicking Save venue"
            editor.get_by_role("button",name="Save venue").click()
            stage = "receiving saved venue response"
        assert saved.value.ok
        venue = saved.value.json()["details"]
        assert venue["placeId"] and venue["street"]=="Per Henrik Lings Allé 2"
        assert venue["latitude"] is not None and venue["longitude"] is not None
        print("Genuine Google map, drag and disposable venue save passed.",flush=True)
        stage = "address-only manually entered venue map"
        page.get_by_role("button",name="+ New venue",exact=True).click()
        editor.get_by_label("Street address").fill("Per Henrik Lings Allé 2")
        editor.get_by_label("City",exact=True).fill("København")
        editor.get_by_role("button",name="Position marker").click()
        editor.locator("gmp-advanced-marker").wait_for()
        print("Genuine map resolved an independently typed address.",flush=True)
        stage = "visitor consent, lazy loading and publication"
        verify_public_maps(browser, ctx, page, auth, saved.value.json())
    except Exception as error:
        # SDK and Playwright errors can include the browser key in a URL.
        print("Live Google check stopped at "+stage+". "+type(error).__name__+". "+", ".join(sorted(codes)),flush=True)
        raise RuntimeError("Live Google check incomplete") from None
    finally:
        browser.close()

def check_contact_action_spacing(page, language, width):
    group = page.locator(".contact-choice")
    labels = ("Konfigurer eksisterende adresser", "Tilføj mailadresse") if language == "da" else (
        "Configure existing addresses", "Add email address")
    buttons = group.locator(".actions > button")
    expect(buttons).to_have_text(list(labels))
    # Read both rectangles in the same frame while the workspace responds to resizing.
    configure, add = buttons.evaluate_all("els => els.map(el => el.getBoundingClientRect().toJSON())")
    for box in (configure, add):
        assert box["height"] >= 44 and box["x"] >= 0 and box["x"] + box["width"] <= width
    if width in (360, 390):
        gap = add["y"] - (configure["y"] + configure["height"])
        assert abs(add["x"] - configure["x"]) <= 1, (language, width, configure, add)
    else:
        gap = add["x"] - (configure["x"] + configure["width"])
        assert abs(add["y"] - configure["y"]) <= 1, (language, width, configure, add)
    assert gap >= 8, (language, width, gap)
    print(f"Contact actions {language} {width}px: {gap:g}px gap", flush=True)


def review(pw,password,unused_media,checkpoint):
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
    ctx.route("https://maps.googleapis.com/maps/api/js?**",lambda r:r.fulfill(content_type="text/javascript",body=r2a.MAPS))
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
    checkpoint("selection",locals())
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
    checkpoint("pitches",locals())
    shot("06-pitches","Two saved venue pitch identifiers")
    button("Save venue").click()
    expect(editor).to_have_count(0)
    expect(page.get_by_label("Name",exact=True)).to_have_value("Fjord Youth Cup")
    button("Edit venue").click()
    expect(editor.get_by_label("Street address")).to_have_value("Club Road 7")
    button("Cancel").click()
    expect(editor).to_have_count(0)
    page.get_by_label("Short description").fill("Youth football at Fjord Park.")
    checkpoint("map-setting",locals())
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
    checkpoint("configure",locals())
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
    checkpoint("contacts",locals())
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
    checkpoint("preview",locals())
    shot("13-preview","Full-page private tournament preview")
    visit("/admin/org/plan/"+slug+"?step=5",".steps")
    button("Publish").click();confirm()
    expect(page.locator(".actions a").first).to_be_visible()
    visit("/"+slug,"app-listing-detail")
    checkpoint("public",locals())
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
    checkpoint("second-event",locals())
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
    checkpoint("manual",locals())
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
                if path.endswith("?step=4"):
                    check_contact_action_spacing(page, language, width)
                    if language == "da" and width == 360:
                        shot("40-mobile-contact-actions", "Practical information contact actions at 360 px")
                if language=="da" and path.endswith("?step=5") and width==390:
                    shot("28-mobile-review-da","Danish mobile review and publication")
                checks+=1
    print("Bilingual viewport checks:",checks,flush=True)
    assert not errors,errors
    live=[(name,title) for name,title in [
        ("34-public-hero-categories.png","Tournament hero, venue address and participation categories"),
        ("35-public-consent-en.png","First visit before Google Maps consent"),
        ("36-mobile-automatic-map-da.png","Remembered consent on a second tournament · Danish mobile"),
        ("37-mobile-withdrawn-da.png","Consent withdrawn · Danish mobile"),
        ("38-private-preview-map.png","Private preview with the tournament entrance marker"),
        ("39-public-unavailable.png","Unavailable Google service with directions preserved"),
        ("32-live-search.png","Genuine Google dropdown for a venue-name search"),
        ("33-live-marker.png","Genuine Google map with the repositioned venue entrance marker")
    ] if (OUT/name).is_file()]
    def figures(items):
        return "<div class=grid>"+"".join(
            f'<figure><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(title)}"></a><figcaption>{html.escape(title)}</figcaption></figure>'
            for name,title in items)+"</div>"
    gallery="""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
    <title>LIGA4-R2B organizer review</title><style>body{font:16px/1.5 system-ui;color:#172c24;background:#f6f7f3;max-width:84rem;margin:auto;padding:clamp(1rem,3vw,2.5rem)}
    h1,h2{line-height:1.15}h1{margin-bottom:.5rem}h2{margin-top:2rem}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,25rem),1fr));gap:1rem}
    figure{margin:0;background:white;border:1px solid #d5ded6;border-radius:.45rem;overflow:hidden}figure a{display:block}figure a:focus-visible{outline:3px solid #14633e;outline-offset:-3px}
    img{display:block;width:100%;height:18rem;object-fit:contain;background:#edf2ed}figcaption{padding:.75rem 1rem}</style>
    <main><h1>LIGA4-R2B organizer review</h1><p>Open a capture to inspect it at full size.</p>"""
    if live:
        gallery+="<h2>Live Google Maps</h2>"+figures(live)
    gallery+="<h2>Organizer and public journeys</h2><p>These captures use a disposable organization and synthetic event data. Google search and map views in this section use a controlled adapter.</p>"
    (OUT/"index.html").write_text(gallery+figures(sorted(shots))+"</main></html>",encoding="utf-8")
    print("Organizer journeys passed;",len(shots)+len(live),"captures")
    browser.close()

def controlled_review(pw,password,media):
    # Only the deterministic browser context installs this fixture. The genuine check uses an unmodified SDK.
    r2a.MAPS = r2a.r2.MAPS.replace("id:'test-fjord-park',", """id:'test-fjord-park',displayName:'Fjord Park',types:['establishment'],
      addressComponents:[['route','Club Road'],['street_number','7'],['postal_code','8000'],['locality','Aarhus'],['country','Danmark']].map(([type,longText])=>({types:[type],longText})),
      """).replace(":{Map:FixtureMap}", """:name==='marker'?{AdvancedMarkerElement:class{
        constructor(opts){Object.assign(this,opts);window.fixtureMarker=this;}
        addListener(type,fn){this.move=fn;return {remove(){}};}
      }}:{Map:FixtureMap}""").replace("PlaceAutocompleteElement:FixtureSearch}","PlaceAutocompleteElement:FixtureSearch,Place:class{location={lat:56.15,lng:10.20};async fetchFields(){}}}")
    def checkpoint(name,state):
        page,button,shot = (state[k] for k in ("page","button","shot"))
        editor=page.locator("app-venue-editor")
        if name=="selection":
            expect(editor.get_by_label("Street address")).to_have_value("Club Road 7")
            expect(editor.get_by_label("City",exact=True)).to_have_value("Aarhus")
            expect(button("Save venue")).to_be_disabled()
            button("Confirmed against club records").click()
            page.wait_for_function("window.fixtureMarker?.gmpDraggable===true")
            page.evaluate("()=>{fixtureMarker.position={lat:56.151,lng:10.201};fixtureMarker.move()}")
        elif name=="pitches":
            first,second=editor.locator(".pitch").nth(0),editor.locator(".pitch").nth(1)
            first.locator("summary").click()
            state["select"](first.locator("app-select"),"8v8")
            first.get_by_label("Description").fill("North grass pitch")
            for width in [1440,390,360]:
                page.set_viewport_size({"width":width,"height":920})
                for row in [first,second]:
                    box=row.get_by_label("Pitch name",exact=True).bounding_box()
                    assert 24<box["height"]<62
                if width==390:shot("29-mobile-pitches","Two pitches with one settings panel expanded")
            page.set_viewport_size({"width":1440,"height":920})
        elif name=="map-setting":
            page.get_by_label("Show map on tournament page").check()
        elif name=="configure":
            state["write"]("/api/admin/organization/contacts",{"email":"private@example.test","purpose":"Operational","active":True,"isPublic":False,"verified":True})
            state["write"]("/api/admin/organization/contacts",{"email":"second@example.test","purpose":"Tournament","active":True,"isPublic":False,"verified":False,"tournamentEligible":True,"tournamentDefault":True})
            expect(page.get_by_text("private@example.test")).to_have_count(0)
            button("Configure existing addresses").click()
            row=page.locator("app-contact-emails .contact").filter(has_text="second@example.test")
            row.get_by_role("button",name="Edit",exact=True).click()
            page.locator("app-contact-emails input[type=checkbox]").nth(1).check()
            page.locator("app-contact-emails button.primary").click()
            expect(page.locator("app-contact-emails")).to_have_count(0)
            expect(page.get_by_label("Full description")).to_have_value("Bring boots and a water bottle.")
            expect(page.get_by_label("second@example.test",exact=False)).to_be_checked()
        elif name=="contacts":
            second=page.get_by_label("second@example.test",exact=False)
            desk=page.get_by_label("desk@example.test",exact=False)
            expect(second).to_be_checked();expect(desk).to_be_checked()
            second.uncheck();expect(desk).to_be_checked();expect(second).not_to_be_checked()
            second.check();expect(second).to_be_checked()
            shot("30-contact-selection","Two eligible existing addresses selected for this tournament")
            second.uncheck()
            expect(page.get_by_text("private@example.test")).to_have_count(0)
        elif name in ["preview","public"]:
            assert page.locator("app-location-map").count()==1
            assert not page.locator('script[src*="maps.googleapis.com"]').count()
            link=page.get_by_role("link",name="Club Road 7",exact=False)
            assert "destination=56.151%2C10.201" in link.get_attribute("href")
            expect(page.get_by_text("second@example.test")).to_have_count(0)
            if name=="preview":
                state["local_key"]["mapsBrowserKey"]=""
                page.locator("app-location-map .placeholder button").click()
                expect(page.get_by_text("Map unavailable.",exact=False)).to_be_visible()
                expect(link).to_be_visible()
                state["local_key"]["mapsBrowserKey"]="controlled-test-adapter"
                button("Try again").click()
            page.locator("app-location-map").scroll_into_view_if_needed()
            frame=page.frame_locator("app-location-map iframe")
            expect(frame.get_by_text("Controlled map adapter",exact=False)).to_be_visible()
            assert frame.locator("body").evaluate("()=>window.fixtureMarker.gmpDraggable===false")
            assert "venue" in page.locator(".location h2").inner_text().lower()
        elif name=="second-event":
            state["visit"]("/fjord-return-cup","app-listing-detail")
            assert page.locator("app-location-map").count()==0
            expect(page.get_by_role("link",name="Club Road 7",exact=False)).to_be_visible()
            card=page.locator(".options article")
            assert card.count()==1 and card.bounding_box()["width"]<=352
            shot("31-single-category","Single participation category and directions with map disabled")
            state["visit"]("/admin/org/plan/"+state["slug"]+"?step=1",".steps")
            page.get_by_label("Show map on tournament page").uncheck()
            with page.expect_response(lambda r:r.request.method=="POST" and "/organizer/events/" in r.url) as saved:
                button("Save changes").click()
            assert saved.value.ok
            state["visit"]("/preview/"+state["slug"],"app-listing-detail")
            assert page.locator("app-location-map").count()==0
            state["visit"]("/"+state["slug"],"app-listing-detail")
            assert page.locator("app-location-map").count()==0
        elif name=="manual":
            state["visit"]("/admin/org/create",".steps")
            button("+ New venue").click()
            editor.get_by_label("Name",exact=True).fill("Manual ground")
            editor.get_by_label("Street address").fill("Club Road 18")
            editor.get_by_text("Advanced",exact=True).click()
            editor.get_by_label("Custom directions link").fill("https://example.test/club-directions")
            with page.expect_response(lambda r:r.request.method=="POST" and "/organizer/venues/" in r.url) as saved:
                button("Save venue").click()
            manual=saved.value.json()["details"]
            assert manual["directions"]=="https://example.test/club-directions" and not manual["placeId"]
    review(pw,password,media,checkpoint)

def owner_public_review(pw,password,_):
    browser=pw.chromium.launch(channel="msedge",headless=False)
    owner=browser.new_context(viewport={"width":1440,"height":920},timezone_id="Europe/Copenhagen")
    response=owner.request.post(base.API+"/api/auth/login",data={"username":"review-owner","password":password})
    assert response.ok
    auth=response.json()
    # Independent example address. A venue editor can choose its own entrance for these review records.
    venue=owner.request.post(base.API+"/api/admin/organizer/venues/0",headers={"Authorization":"Bearer "+auth["token"]},
        data={"version":0,"archived":False,"details":{"name":"Parken","street":"Per Henrik Lings Allé 2","postalCode":"2100",
              "city":"København Ø","country":"Danmark","parking":"Use the north entrance for parking.","pitches":[]}})
    assert venue.ok,venue.status
    first,_,_,draft=seed_map_events(owner.request,auth,venue.json())
    preview=owner.new_page()
    preview.goto(base.WEB)
    preview.evaluate("auth=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))",auth)
    preview.goto(base.WEB+"/preview/"+draft)
    expect(preview.locator("app-listing-detail")).to_be_visible()
    visitor=browser.new_context(viewport={"width":1280,"height":860},timezone_id="Europe/Copenhagen").new_page()
    visitor.goto(base.WEB+"/"+first)
    expect(visitor.locator("app-location-map .placeholder")).to_be_visible()
    visitor.bring_to_front()
    print("Local owner review ready. Signed-in draft preview and anonymous tournament are open.",flush=True)
    try:
        for page in [visitor,preview]:
            if not page.is_closed():page.wait_for_event("close",timeout=0)
    finally:
        browser.close()

if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    mode=parser.add_mutually_exclusive_group()
    mode.add_argument("--owner-review",action="store_true")
    mode.add_argument("--live-google",action="store_true")
    args=parser.parse_args()
    if args.owner_review:
        base.main(owner_public_review)
    elif args.live_google:
        base.main(live_google)
    else:
        base.WEB="http://127.0.0.1:42166"
        base.API="http://127.0.0.1:52166"
        base.main(controlled_review)
