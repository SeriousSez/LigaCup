"""Exercise the local LIGA2B workspace with a fresh SQLite database, loopback ports and headless Chromium."""
import argparse
import base64
import functools
import json
import os
import secrets
import socket
import subprocess
import tempfile
import threading
import time
from contextlib import ExitStack
from datetime import datetime, timedelta, timezone
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import urlparse
from urllib.request import urlopen

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[1]
WEB = "http://127.0.0.1:42187"
API = "http://127.0.0.1:51987"
WIDTHS = (360, 390, 768, 1024, 1440, 1920)
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0yQAAAAASUVORK5CYII=")


class AppSite(SimpleHTTPRequestHandler):
    def do_GET(self):
        path = Path(self.translate_path(self.path.split("?", 1)[0]))
        if path.is_file() and path.suffix == ".js":
            # Use the review API port in the served development bundle only.
            s = path.read_bytes().replace(b"window.location.hostname}:5099", b"window.location.hostname}:51987")
            self.send_response(200)
            self.send_header("Content-Type","text/javascript")
            self.send_header("Content-Length",str(len(s)))
            self.end_headers()
            self.wfile.write(s)
            return
        if not path.is_file():
            self.path = "/index.html"
        super().do_GET()

    def log_message(self, *args):
        pass



def review(browser, args, password):
    shots = args.output.resolve()
    shots.mkdir(parents=True, exist_ok=True)
    owner = browser.new_context(viewport={"width":1440,"height":960}, reduced_motion="reduce")
    page = owner.new_page()
    page.set_default_timeout(15000)
    errors=[]
    print("Starting browser acceptance",flush=True)
    def page_error(error):
        errors.append(str(error))
        print("Browser exception",str(error)[:200],flush=True)
    page.on("pageerror",page_error)
    checks=0
    cdp = owner.new_cdp_session(page)

    def screenshot(path):
        layout = cdp.send("Page.getLayoutMetrics")["cssContentSize"]
        result = cdp.send("Page.captureScreenshot", {"format":"png","captureBeyondViewport":True,"clip":{**layout,"scale":1}})
        path.write_bytes(base64.b64decode(result["data"]))

    def capture(name, modal=False):
        nonlocal checks
        print("Reviewing",name,flush=True)
        for lang in (("da",) if modal else ("da","en")):
            if page.locator("html").get_attribute("lang") != lang:
                page.locator(".language").click()
                expect(page.locator("html")).to_have_attribute("lang",lang)
            for width in WIDTHS:
                page.set_viewport_size({"width":width,"height":844 if width<800 else 960})
                page.evaluate("window.scrollTo(0,0)")
                page.locator("body").evaluate("el => el.offsetWidth")
                page.wait_for_function("(w) => innerWidth === w",arg=width)
                assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1"), (name,lang,width,
                    page.evaluate("[document.documentElement.scrollWidth,innerWidth, ...Array.from(document.querySelectorAll('.workbar > *'),e=>[e.tagName,e.className,Math.round(e.getBoundingClientRect().width)])]"),
                    page.locator("body *").evaluate_all("(els)=>els.filter(e=>e.getBoundingClientRect().right>innerWidth+1).slice(0,8).map(e=>[e.tagName,e.className,e.parentElement.className])"))
                checks+=1
                if width in (390,1440) and lang=="da":
                    screenshot(shots/(name+("-mobile" if width==390 else "-desktop")+".png"))
        if page.locator("html").get_attribute("lang") != "da": page.locator(".language").click()
        page.set_viewport_size({"width":1440,"height":960})

    def visit(path, selector):
        print("Opening",path,flush=True)
        page.goto(WEB+path)
        page.locator(selector).first.wait_for()

    def login(tab, username, pw):
        tab.goto(WEB+"/login")
        tab.locator("[name=username]").fill(username)
        tab.locator("[name=password]").fill(pw)
        tab.locator("[name=password]").press("Enter")
        tab.wait_for_url("**/admin")
        tab.locator("app-admin-home h1").wait_for()

    login(page,"review-owner",password)
    capture("empty-overview")
    visit("/admin/org/tournaments",".cup-list")
    capture("empty-tournaments")
    page.locator('a[href="/admin/org/create"]:visible').click()
    form=page.locator("[data-guide-target=admin-create]")
    form.wait_for()
    capture("creation")
    name="Fjordby Vinterstævne"
    form.locator("input").first.fill(name)
    form.locator("app-select button").click()
    page.get_by_role("option",name="Gruppespil og slutspil").click()
    form.locator("input[type=checkbox]").check()
    with page.expect_response(lambda r:r.url==API+"/api/admin/tournaments" and r.request.method=="POST") as result:
        form.locator("[data-guide-target=admin-create-submit]").evaluate("b=>{b.click(); b.click()}")
    assert result.value.ok
    page.wait_for_url("**/admin/tournaments/*")
    slug=page.url.split("/")[-1]
    workspace="/admin/tournaments/"+slug
    page.locator(".cup-nav").wait_for()
    token=page.evaluate("JSON.parse(localStorage.getItem('ligacup.auth')).token")

    def request(method,path,data=None):
        response=owner.request.fetch(API+path,method=method,data=data,headers={"Authorization":"Bearer "+token,
            "X-Organization-Id":"1","Idempotency-Key":secrets.token_hex(16)})
        assert response.ok,(method,path,response.status)
        return response.json() if response.body() else None
    def detail():
        return request("GET","/api/admin/tournaments/"+slug)

    model=detail()["tournament"]
    base="/api/admin/tournaments/"+str(model["id"])
    assert len(request("GET","/api/admin/tournaments"))==1
    model.update(location="Fjordby Idrætspark",tournamentDateUtc=(datetime.now(timezone.utc)+timedelta(days=12)).replace(hour=9,minute=0,second=0,microsecond=0).isoformat())
    request("PUT",base,model)
    other_slug=request("POST","/api/admin/tournaments",dict(model,name="Engparkens Nytårscup",status="InProgress",slug=None,revision=None))
    for index,(group,names) in enumerate([("Pulje A",["Fjordby","Skovlunde","Havnevig","Nordmark"]),("Pulje B",["Bakkeengen","Vestervang","Ådalen","Søndermarken"])]):
        visit(workspace+"/groups","[data-guide-target=admin-structure] input")
        group_form=page.locator("[data-guide-target=admin-structure]")
        group_form.locator("input").fill(group)
        with page.expect_response(lambda r:r.url.endswith("/groups") and r.request.method=="POST") as added_group:
            group_form.locator(".add-player button").click()
        assert added_group.value.ok
        g=added_group.value.json()
        expect(group_form.locator(".badge").filter(has_text=group)).to_be_visible()
        for team in names:
            request("POST",base+"/teams",{"name":team,"groupId":g["id"],"pointsAdjustment":0})
    visit(workspace+"/teams",".squad .add-player")
    first_team=page.locator(".team-row").first
    first_team.locator(".icon-button").first.click()
    first_team.locator(".tiny-input").fill("FJB")
    first_team.locator(".primary").click()
    expect(first_team).to_contain_text("FJB")
    player=page.locator(".squad .add-player").first
    player.locator("input").first.fill("Spiller A")
    player.locator("input").nth(1).fill("7")
    player.locator("button").click()
    expect(page.locator(".squad").first).to_contain_text("Spiller A")
    visit(workspace+"/schedule","[data-guide-target=admin-fixtures]")
    with page.expect_response(lambda r:r.url.endswith("/fixtures") and r.request.method=="POST") as generated:
        page.locator("[data-guide-target=admin-fixtures] button.primary").first.click()
    assert generated.value.ok
    page.locator(".schedule-row").first.wait_for()
    pitches=page.locator(".schedule-row input[type=number]")
    pitches.nth(0).fill("3")
    pitches.nth(1).fill("4")
    with page.expect_response(lambda r:r.url.endswith("/matches/bulk") and r.request.method=="PUT") as bulk:
        page.locator(".save-all-schedules").click()
    assert bulk.value.ok
    assert {3,4}.issubset({m["pitchNumber"] for m in detail()["matches"]})
    capture("schedule")
    visit("/admin","app-admin-home .metric-strip")
    capture("organization-overview")
    visit("/admin/org/tournaments",".cup-list h2")
    capture("tournament-list")
    page.locator('input[type=search]').fill("fjordby")
    expect(page.locator(".cup-list h2")).to_have_count(1)
    page.locator(".filters select").first.select_option("Archived")
    expect(page.locator(".cup-list h2")).to_have_count(0)
    page.locator(".filters select").first.select_option("")
    page.locator('input[type=search]').fill("")
    page.locator(".filters select").last.select_option("nameAsc")
    expect(page.locator(".cup-list h2").first).to_contain_text("Engparkens")
    for section,selector,label in [("",".overview-grid","tournament-overview"),("/settings",".default-settings","tournament-settings"),
                                  ("/teams",".squad","teams"),("/groups","[data-guide-target=admin-structure]","groups"),
                                  ("/parking","[contenteditable]","parking"),("/rules","[contenteditable]","rules")]:
        visit(workspace+section,selector)
        capture(label)
    page.once("dialog",lambda d:d.accept("Klubmærke"))
    page.locator(".rules-section input[type=file]").set_input_files({"name":"crest.png","mimeType":"image/png","buffer":PNG})
    expect(page.locator("[contenteditable] img").last).to_be_attached()
    with page.expect_response(lambda r:r.url==API+base and r.request.method=="PUT") as saved:
        page.locator(".rules-section button.primary").click()
    assert saved.value.ok
    guest=browser.new_context()
    public=guest.new_page()
    public.goto(WEB+"/"+slug)
    public.locator("[data-guide-tab=rules]").click()
    image=public.locator(".rules-content img").last
    expect(image).to_be_visible()
    assert guest.request.get(image.get_attribute("src")).body()==PNG

    page.locator('.cup-nav a[href$="/settings"]').click()
    field=page.locator(".default-settings input").first
    draftname="Fjordby · lokal kladde"
    field.fill(draftname)
    native_prompts=[]
    def stay_on_page(dialog):
        native_prompts.append(dialog.type)
        dialog.dismiss()
    page.once("dialog",stay_on_page)
    with page.expect_event("dialog"):
        page.evaluate("setTimeout(() => location.reload(), 0)")
    assert native_prompts==["beforeunload"]
    expect(field).to_have_value(draftname)
    page.locator('.cup-nav a[href$="/teams"]').click()
    expect(page.locator('.squad').first).to_be_visible()
    page.go_back()
    expect(field).to_have_value(draftname)
    page.wait_for_url("**/settings")
    page.go_forward()
    expect(page.locator(".squad").first).to_be_visible()
    page.locator('.cup-nav a[href$="/settings"]').click()
    capture("unsaved")
    page.locator(".back-link").click()
    expect(page.locator(".cancel-action")).to_be_focused()
    capture("leave-dialog",True)
    page.keyboard.press("Escape")
    expect(field).to_have_value(draftname)
    newer=detail()["tournament"]
    newer["location"]="Fjordby Stadion"
    request("PUT",base,newer)
    with page.expect_response(lambda r:r.url==API+base and r.request.method=="PUT") as stale:
        page.locator(".rules-header button.primary").click()
    assert stale.value.status==409
    expect(page.locator(".save-panel pre").first).to_be_attached()
    expect(field).to_have_value(draftname)
    capture("conflict")
    page.locator(".save-panel button").last.click()
    expect(field).to_have_value(name)
    visit(workspace+"/parking","[contenteditable]")
    page.locator("[contenteditable]").fill("Parkering ved klubhuset.")
    with page.expect_response(lambda r:r.url==API+base and r.request.method=="PUT") as saved_parking:
        page.locator(".rules-header button.primary").click()
    assert saved_parking.value.ok
    expect(page.locator(".rules-header button.primary")).to_be_disabled()
    assert "klubhuset" in detail()["tournament"]["parking"]

    match=detail()["matches"][0]
    frames=[]
    public.on("websocket",lambda ws:ws.on("framereceived",lambda frame:frames.append(True) if isinstance(frame,str) and '"target":"liveUpdate"' in frame else None))
    public.goto(WEB+"/"+slug+"/matches/"+str(match["id"]))
    public.locator(".scoreboard .result strong").wait_for()
    visit("/admin/"+slug+"/live?match="+str(match["id"]),".scorer")
    assert page.url.endswith("/live?match="+str(match["id"]))
    page.set_viewport_size({"width":390,"height":844})
    page.locator(".statuses button").filter(has_text="Live").first.click()
    page.locator(".scorer .team").first.locator("button.primary").click()
    expect(public.locator(".scoreboard .result strong")).to_have_text("1–0")
    assert frames
    expect(page.locator(".clock .badge.live")).to_be_visible()
    for control in page.locator(".scorer button").all():
        bounds=control.bounding_box()
        assert bounds["width"]>=44 and bounds["height"]>=44
    capture("live-console")
    visit("/admin/"+slug,".overview-grid")
    assert page.url.endswith(workspace)
    visit("/admin/org/settings","form.panel")
    page.locator("input[type=email]").fill("desk@example.test")
    with page.expect_response(lambda r:r.url.endswith("/organization/settings") and r.request.method=="PUT") as changed:
        page.locator("form.panel button.primary").click()
    assert changed.value.ok
    capture("organization-settings")
    visit("/admin/org/members","app-organization-panel .work-row")
    staff_password=secrets.token_hex(20)
    staff=page.locator("app-organization-panel details")
    staff.locator("summary").click()
    staff.locator("input").first.fill("review-staff")
    staff.locator("input[type=password]").fill(staff_password)
    page.once("dialog",lambda d:d.accept())
    staff.locator("button").click()
    expect(page.locator(".work-row").filter(has_text="review-staff")).to_be_visible()
    staff.locator("summary").click()
    capture("members")
    visit("/admin/users","app-admin-users")
    assert page.url.endswith("/admin/platform/accounts")
    capture("platform-accounts")
    visit("/admin/platform/organizations","app-platform-organizations select")
    platform=page.locator("app-platform-organizations")
    platform.locator("input").nth(0).fill("Engparken")
    platform.locator("input").nth(1).fill("engparken")
    platform.locator("select").select_option(label="review-owner")
    platform.locator("fieldset button").last.click()
    expect(platform.locator(".work-row").filter(has_text="Engparken")).to_be_visible()
    capture("platform-organizations")
    switch=page.locator(".work-side select")
    switch.select_option(label="LigaCup Fodbold")
    expect(page.locator("app-admin-home .metric-strip dd").first).to_have_text("2")
    visit(workspace+"/settings",".default-settings")
    field.fill("Kladde før skift")
    switch.select_option(label="Engparken")
    expect(page.locator(".cancel-action")).to_be_focused()
    page.keyboard.press("Escape")
    expect(field).to_have_value("Kladde før skift")
    switch.select_option(label="Engparken")
    page.locator(".confirm-action").click()
    expect(page.locator("app-admin-home .metric-strip dd").first).to_have_text("0")
    visit(workspace+"/settings","app-admin-home")
    expect(switch).to_have_value("2")
    switch.select_option(label="LigaCup Fodbold")
    expect(page.locator("app-admin-home .metric-strip dd").first).to_have_text("2")
    visit("/admin/tournaments/"+other_slug+"/settings",".default-settings")
    expect(field).to_have_value("Engparkens Nytårscup")
    page.reload()
    expect(field).to_have_value("Engparkens Nytårscup")
    field.fill("Andet stævne · kladde")
    page.locator(".back-link").click()
    expect(page.locator(".cancel-action")).to_be_focused()
    page.keyboard.press("Escape")
    expect(field).to_have_value("Andet stævne · kladde")
    page.locator(".back-link").click()
    page.locator(".confirm-action").click()
    page.locator(".cup-list h2 a").filter(has_text=name).click()
    page.locator('.cup-nav a[href$="/settings"]').click()
    expect(field).to_have_value(name)
    page.set_viewport_size({"width":390,"height":844})
    toggle=page.locator(".menu-toggle")
    before=page.locator(".work-content").bounding_box()["y"]
    toggle.focus()
    page.keyboard.press("Enter")
    expect(page.locator("#work-menu")).to_be_visible()
    assert abs(page.locator(".work-content").bounding_box()["y"]-before)<1
    focus=page.locator("#work-menu .drawer-close")
    expect(focus).to_be_focused()
    assert focus.evaluate("e=>parseFloat(getComputedStyle(e).outlineWidth)") >= 2
    assert page.evaluate("matchMedia('(prefers-reduced-motion: reduce)').matches")
    for link in page.locator("#work-menu nav a").all():
        assert link.inner_text().strip() and link.bounding_box()["height"]>=44
    page.screenshot(path=shots/"mobile-navigation.png",timeout=6000)
    page.keyboard.press("Escape")
    expect(toggle).to_be_focused()
    toggle.click()
    page.locator('#work-menu a[href="/admin/org/tournaments"]').click()
    expect(page.locator("#work-menu")).not_to_be_visible()
    expect(page.locator(".cup-list")).to_be_visible()
    viewer=browser.new_context()
    v=viewer.new_page()
    login(v,"review-staff",staff_password)
    expect(v.locator('.work-side a[href="/admin/org/tournaments"]')).to_be_visible()
    assert v.locator('.work-side a[href*=platform],.work-side a[href$=members],a[href$="/create"]').count()==0
    for path in (workspace+"/settings","/admin/platform/accounts","/admin/org/members"):
        v.goto(WEB+path)
        expect(v.locator("app-admin-home h1")).to_be_visible()
    member=next(m for m in request("GET","/api/admin/organization/members") if m["username"]=="review-staff")
    member["isActive"]=False
    request("PUT","/api/admin/organization/members",member)
    v.goto(WEB+"/admin/org/tournaments")
    expect(v.locator("app-admin-home h1")).to_be_visible()
    assert v.locator('.work-side a[href$=tournaments]').count()==0
    platform_password=secrets.token_hex(18)
    request("POST","/api/admin/users",{"username":"review-platform","password":platform_password,"role":"Admin","email":None})
    administrator=browser.new_context().new_page()
    login(administrator,"review-platform",platform_password)
    expect(administrator.locator('.work-side a[href="/admin/platform/accounts"]')).to_be_visible()
    assert administrator.locator('.work-side a[href$=tournaments],.work-side a[href$=members]').count()==0
    administrator.goto(WEB+"/admin/platform/accounts")
    expect(administrator.locator("app-admin-users")).to_be_visible()
    administrator.goto(WEB+workspace+"/schedule")
    expect(administrator.locator("app-admin-home h1")).to_be_visible()
    assert not errors,errors
    print("Passed;",checks,"responsive combinations; scoped editing, conflicts, redirects, authorization and live WebSocket delivery.",flush=True)
def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dist", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--channel", default="msedge")
    parser.add_argument("--executable", type=Path)
    args = parser.parse_args()
    assert (args.dist / "index.html").is_file()
    with tempfile.TemporaryDirectory() as work, ExitStack() as cleanup:
        with socket.socket() as check:
            check.bind(("127.0.0.1",51987))
        site = ThreadingHTTPServer(("127.0.0.1",42187), functools.partial(AppSite,directory=str(args.dist.resolve())))
        cleanup.callback(site.server_close)
        threading.Thread(target=site.serve_forever,daemon=True).start()
        cleanup.callback(site.shutdown)
        password = secrets.token_hex(18)
        env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Testing", DOTNET_ENVIRONMENT="Testing",
                   ASPNETCORE_URLS=API, Database__Provider="Sqlite",
                   ConnectionStrings__LigaCupSqlite="Data Source="+str(Path(work)/"review.db"),
                   Cors__AllowedOrigins__0=WEB, Admin__Username="review-owner", Admin__Password=password,
                   Bootstrap__OwnerUserId="1", Bootstrap__PlatformAdminUserId="1", Jwt__Key=secrets.token_hex(32))
        process = subprocess.Popen([args.dotnet,ROOT/"LigaCup.API/bin/Release/net10.0/LigaCup.API.dll"],
                                   cwd=work,env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        def stop():
            if process.poll() is None:
                process.terminate()
            process.wait(timeout=10)
        cleanup.callback(stop)
        for _ in range(100):
            if process.poll() is not None:
                raise RuntimeError("Local API stopped")
            try:
                if urlopen(API+"/api/health",timeout=1).status==200:
                    break
            except OSError:
                time.sleep(.15)
        with sync_playwright() as pw:
            browser = pw.chromium.launch(channel=None if args.executable else args.channel, executable_path=args.executable, headless=True, args=['--disable-gpu','--disable-features=CalculateNativeWinOcclusion','--disable-background-timer-throttling','--disable-renderer-backgrounding','--disable-backgrounding-occluded-windows'])
            review(browser, args, password)

if __name__ == "__main__":
    main()
