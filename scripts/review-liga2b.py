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



def check_login(browser, shots):
    page = browser.new_page(reduced_motion="reduce")
    page.goto(WEB+"/login")
    field = page.locator("input[name=password]")
    button = page.locator("app-password-input button")
    password = "local-review-sample"
    submissions = []
    page.on("request", lambda r: submissions.append(r.method) if r.url.endswith("/api/auth/login") else None)
    for invalid in (False, True):
        if invalid:
            page.locator("input[name=username]").fill("missing-review-account")
            field.fill(password)
            page.locator("button[type=submit]").click()
            expect(page.get_by_role("alert")).to_be_visible()
        for lang in ("da", "en"):
            if page.locator("html").get_attribute("lang") != lang:
                page.locator("button.lang").click()
            for width in WIDTHS:
                page.set_viewport_size({"width":width,"height":844 if width < 800 else 960})
                field.fill(password)
                field.focus()
                button.scroll_into_view_if_needed()
                rect = button.bounding_box()
                bounds = field.bounding_box()
                assert rect["x"]+rect["width"] == bounds["x"]+bounds["width"] and rect["y"] == bounds["y"] and rect["height"] == bounds["height"]
                style = field.evaluate("e => [e.offsetWidth,e.offsetHeight,getComputedStyle(e).padding,getComputedStyle(e).border,getComputedStyle(e).borderRadius]")
                for i in range(4):
                    visible = i % 2 == 0
                    page.mouse.move(rect["x"]+rect["width"]/2,rect["y"]+rect["height"]/2)
                    page.mouse.down()
                    assert button.bounding_box() == rect
                    page.mouse.up()
                    expect(field).to_have_attribute("type","text" if visible else "password")
                    expect(field).to_be_focused()
                    expect(field).to_have_value(password)
                    expect(button).to_have_accessible_name((("Skjul" if visible else "Vis")+" adgangskode") if lang=="da" else (("Hide" if visible else "Show")+" password"))
                    assert button.bounding_box() == rect and field.bounding_box() == bounds
                    assert style == field.evaluate("e => [e.offsetWidth,e.offsetHeight,getComputedStyle(e).padding,getComputedStyle(e).border,getComputedStyle(e).borderRadius]")
                    icon = button.locator("svg").bounding_box()
                    assert abs(icon["y"] + icon["height"]/2 - rect["y"] - rect["height"]/2) <= 1
                assert page.locator(".login-art").evaluate("""art => {
                    const range=document.createRange(); range.selectNodeContents(art.querySelector('strong'));
                    const box=art.getBoundingClientRect();
                    return [...range.getClientRects()].every(r=>r.left>=box.left && r.right<=box.right && r.top>=box.top && r.bottom<=box.bottom);
                }"""),("slogan",lang,width)
                if width in (390,1440) and not invalid:
                    field.fill("")
                    field.blur()
                    page.evaluate("window.scrollTo(0,0)")
                    suffix = "mobile" if width==390 else "desktop"
                    page.screenshot(path=shots/f"login-{lang}-{suffix}.png")
        assert len(submissions) == int(invalid)
    page.close()
    print("Login passed: 96 toggle cycles across two languages, six widths and both error states",flush=True)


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
        def language(lang):
            if page.locator("html").get_attribute("lang") == lang:
                return
            if name=="leave-dialog":
                expect(page.get_by_role("alertdialog")).to_be_visible()
                page.keyboard.press("Escape")
                expect(page.get_by_role("alertdialog")).not_to_be_visible()
            page.locator(".language").click()
            expect(page.locator("html")).to_have_attribute("lang",lang)
            if modal:
                if name=="leave-dialog":
                    page.locator(".back-link").click()
                    expect(page.get_by_role("alertdialog").locator(".cancel-action")).to_be_focused()
                if name=="dropdown": page.locator(".filters [role=combobox]").first.click()
                if name=="date-picker": page.locator(".default-settings .picker-input").click()
                if name=="tournament-actions": page.locator(".cup-list app-action-menu summary").first.click()
        for lang in ("da","en"):
            language(lang)
            for width in WIDTHS:
                page.set_viewport_size({"width":width,"height":844 if width<800 else 960})
                page.evaluate("window.scrollTo(0,0)")
                page.locator("body").evaluate("el => el.offsetWidth")
                page.wait_for_function("(w) => innerWidth === w",arg=width)
                page.evaluate("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))")
                assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1"), (name,lang,width,
                    page.evaluate("[document.documentElement.scrollWidth,innerWidth, ...Array.from(document.querySelectorAll('.workbar > *'),e=>[e.tagName,e.className,Math.round(e.getBoundingClientRect().width)])]"),
                    page.locator("body *").evaluate_all("(els)=>els.filter(e=>e.getBoundingClientRect().right>innerWidth+1).slice(0,8).map(e=>[e.tagName,e.className,e.parentElement.className])"))
                checks+=1
                if width in (390,1440) and lang=="da":
                    path=shots/(name+("-mobile" if width==390 else "-desktop")+".png")
                    if name.startswith("large-"):
                        target = ".fixture-summary" if name == "large-schedule" else ".team-detail"
                        page.locator(target).first.evaluate("e => window.scrollBy(0, e.getBoundingClientRect().top - innerHeight * .3)")
                        page.screenshot(path=path)
                    else:
                        screenshot(path)
        language("da")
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

    check_login(browser, shots)
    def choose(trigger, label):
        trigger.click()
        page.get_by_role("option",name=label,exact=True).click()

    login(page,"review-owner",password)
    capture("empty-overview")
    visit("/admin/org/tournaments",".cup-list")
    capture("empty-tournaments")
    page.locator('a[href="/admin/org/create"]:visible').click()
    form=page.locator("[data-guide-target=admin-create]")
    form.wait_for()
    capture("creation")
    touch=browser.new_context(storage_state=owner.storage_state(),viewport={"width":360,"height":800},
        is_mobile=True,has_touch=True,reduced_motion="reduce")
    phone=touch.new_page()
    phone.goto(WEB+"/admin/org/create")
    touch_select=phone.locator("[data-guide-target=admin-create-format] button")
    touch_select.tap()
    phone.get_by_role("option",name="Puljespil og slutspil").tap()
    expect(touch_select).to_be_focused()
    expect(touch_select).to_contain_text("Puljespil og slutspil")
    touch_picker=phone.locator("app-date-time-picker")
    touch_picker.locator(".picker-input").tap()
    touch_picker.locator(".days button:not(.other-month)").first.tap()
    touch_picker.locator("input[type=time]").fill("11:45")
    expect(touch_picker.locator(".picker-input")).to_contain_text("11:45")
    phone.locator("h1").tap()
    expect(touch_picker.locator(".calendar")).not_to_be_visible()
    touch.close()
    name="Fjordby Vinterstævne"
    form.locator("input").first.fill(name)
    form.locator("app-select button").click()
    page.get_by_role("option",name="Puljespil og slutspil").click()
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
        expect(group_form.locator(".group-card h4").filter(has_text=group)).to_be_visible()
        for team in names:
            request("POST",base+"/teams",{"name":team,"groupId":g["id"],"pointsAdjustment":0})
    visit(workspace+"/teams",".squad .add-player")
    first_team=page.locator(".team-row").first
    page.locator(".team-choice").first.click()
    first_team.locator(".icon-button").first.click()
    capture("team-edit",True)
    first_team.locator(".tiny-input").fill("FJB")
    first_team.locator(".primary").click()
    expect(first_team).to_contain_text("FJB")
    player=page.locator(".squad .add-player").first
    player.locator("input").first.fill("Spiller A")
    player.locator("input").nth(1).fill("7")
    player.locator("button").click()
    expect(page.locator(".squad").first).to_contain_text("Spiller A")
    roster_row=page.locator(".player-row").first
    roster_row.locator("button").first.click()
    roster_row.locator("input").first.fill("Spiller B")
    roster_row.locator("input[type=number]").fill("9")
    with page.expect_response(lambda r:r.request.method=="PUT" and "/players/" in r.url) as edited:
        roster_row.locator("button").first.click()
    assert edited.value.ok
    expect(roster_row).to_contain_text("Spiller B")
    expect(roster_row).to_contain_text("9")
    visit(workspace+"/groups",".group-team")
    def move_fjordby(group):
        row=page.locator(".group-team").filter(has_text="Fjordby")
        with page.expect_response(lambda r:r.request.method=="PUT" and r.url.endswith("/group")) as moved:
            choose(row.get_by_role("combobox"),group)
        assert moved.value.ok
        expect(page.locator(".group-card").filter(has=page.get_by_role("heading",name=group+" ·",exact=False))).to_contain_text("Fjordby")
    move_fjordby("Ingen pulje")
    capture("unassigned")
    move_fjordby("Pulje B")
    move_fjordby("Pulje A")
    visit(workspace+"/schedule","[data-guide-target=admin-fixtures]")
    page.locator(".fixture-tools summary").click()
    with page.expect_response(lambda r:r.url.endswith("/fixtures") and r.request.method=="POST") as generated:
        page.locator("[data-guide-target=admin-fixtures] button.primary").first.click()
    assert generated.value.ok
    summaries=page.locator(".fixture-summary")
    expect(summaries.first).to_be_visible()
    expect(page.locator(".schedule-row")).to_have_count(0)
    summaries.first.click()
    edit_select=page.locator(".schedule-row app-select").first.get_by_role("combobox")
    edit_select.press("Enter")
    blocked=page.locator(".options [role=option][aria-disabled=true]")
    expect(blocked).to_have_count(1)
    original=edit_select.inner_text()
    expect(blocked).to_have_attribute("aria-disabled","true")
    blocked.dispatch_event("click")
    expect(edit_select).to_contain_text(original)
    expect(edit_select).to_have_attribute("aria-expanded","true")
    edit_select.press("ArrowDown")
    active_id=edit_select.get_attribute("aria-activedescendant")
    expect(page.locator("#"+active_id)).to_have_attribute("aria-disabled","false")
    edit_select.press("Escape")
    expect(edit_select).to_be_focused()
    capture("match-editor",True)
    pitches=page.locator(".schedule-row input[type=number]")
    pitches.nth(0).fill("3")
    summaries.first.click()
    search=page.locator(".schedule-filters input[type=search]")
    search.fill("no-review-match")
    expect(summaries).to_have_count(0)
    expect(page.locator(".save-all-schedules")).to_be_enabled()
    search.fill("")
    summaries.first.click()
    expect(pitches.first).to_have_value("3")
    summaries.nth(1).click()
    pitches.first.fill("4")
    with page.expect_response(lambda r:r.url.endswith("/matches/bulk") and r.request.method=="PUT") as bulk:
        page.locator(".save-all-schedules").click()
    assert bulk.value.ok
    assert {3,4}.issubset({m["pitchNumber"] for m in detail()["matches"]})
    summaries.nth(1).click()
    page.locator(".fixture-tools summary").click()
    capture("schedule")
    filter_panel=page.locator(".filter-options")
    filter_panel.locator("summary").click()
    for pos in range(5):
        combo=filter_panel.get_by_role("combobox").nth(pos)
        combo.press("Enter")
        combo.press("ArrowDown")
        combo.press("Enter")
        assert 0 < summaries.count() <= len(detail()["matches"])
        filter_panel.locator("button").last.click()
    filter_panel.locator("summary").click()
    visit(workspace+"/teams",".team-choice")
    page.locator(".team-row .danger").click()
    with page.expect_response(lambda r:r.request.method=="DELETE" and "/teams/" in r.url) as restriction:
        page.get_by_role("alertdialog").locator(".confirm-action").click()
    assert restriction.value.status==409
    expect(page.locator(".feedback")).to_contain_text("kamp",ignore_case=True)
    assert len(detail()["teams"])==8
    visit("/admin","app-admin-home .metric-strip")
    capture("organization-overview")
    visit("/admin/org/tournaments",".cup-list h2")
    capture("tournament-list")
    state=page.locator(".filters [role=combobox]").first
    state.focus()
    state.press("Space")
    expect(state).to_have_attribute("aria-expanded","true")
    state.press("ArrowDown")
    state.press("Enter")
    expect(state).to_be_focused()
    state.press("ArrowDown")
    state.press("Home")
    state.press("Space")
    expect(state).to_contain_text("Alle statusser")
    state.press("Enter")
    capture("dropdown",True)
    state.press("Escape")
    expect(state).to_be_focused()
    state.click()
    page.locator("h1").click()
    expect(state).to_have_attribute("aria-expanded","false")
    page.locator(".cup-list app-action-menu summary").first.click()
    capture("tournament-actions",True)
    page.locator(".cup-list app-action-menu summary").first.press("Escape")
    page.locator('input[type=search]').fill("fjordby")
    expect(page.locator(".cup-list h2")).to_have_count(1)
    choose(page.locator(".filters [role=combobox]").first,"Arkiveret")
    expect(page.locator(".cup-list h2")).to_have_count(0)
    choose(page.locator(".filters [role=combobox]").first,"Alle statusser")
    page.locator('input[type=search]').fill("")
    choose(page.locator(".filters [role=combobox]").last,"Navn, A til Z")
    expect(page.locator(".cup-list h2").first).to_contain_text("Engparkens")
    for section,selector,label in [("",".overview-grid","tournament-overview"),("/settings",".default-settings","tournament-settings"),
                                  ("/teams",".squad","teams"),("/groups","[data-guide-target=admin-structure]","groups"),
                                  ("/parking","[contenteditable]","parking"),("/rules","[contenteditable]","rules")]:
        visit(workspace+section,selector)
        if section == "/settings":
            picker=page.locator(".default-settings app-date-time-picker")
            picker.locator(".picker-input").click()
            capture("date-picker",True)
            picker.locator(".days .selected").click()
            picker.locator(".calendar input[type=time]").press("Escape")
            expect(picker.locator(".picker-input")).to_be_focused()
        if section == "/teams":
            page.locator(".team-choice").first.click()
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
    expect(page.get_by_role("alertdialog").locator(".cancel-action")).to_be_focused()
    page.keyboard.press("Escape")
    expect(page.get_by_role("alertdialog")).not_to_be_visible()
    expect(field).to_have_value(draftname)
    newer=detail()["tournament"]
    newer["location"]="Fjordby Stadion"
    request("PUT",base,newer)
    with page.expect_response(lambda r:r.url==API+base and r.request.method=="PUT") as stale:
        page.locator(".rules-header button.primary").click()
    assert stale.value.status==409
    expect(page.locator(".save-panel pre").first).to_be_attached()
    expect(field).to_have_value(draftname)
    expect(page.locator(".feedback").first).not_to_contain_text("revision",ignore_case=True)
    expect(page.locator(".save-panel")).to_contain_text("kladde")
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
    staff=page.locator("app-organization-panel details").last
    staff.locator("summary").click()
    staff.locator("input").first.fill("review-staff")
    staff.locator("input[type=password]").fill(staff_password)
    staff.locator(".reveal").click()
    staff.locator(".reveal").click()
    expect(staff.locator("input[type=password]")).to_have_value(staff_password)
    staff.locator("button").last.click()
    page.get_by_role("alertdialog").locator(".confirm-action").click()
    expect(page.locator(".work-row").filter(has_text="review-staff")).to_be_visible()
    staff.locator("summary").click()
    capture("members")
    visit("/admin/users","app-admin-users")
    assert page.url.endswith("/admin/platform/accounts")
    capture("platform-accounts")
    create_account=page.locator("[data-guide-target=admin-user-create]")
    create_account.locator("summary").click()
    def verify_mask(container):
        field=container.locator("input[appPassword]")
        button=container.locator("button.reveal")
        expect(field).to_have_attribute("type","password")
        before=button.bounding_box()
        button.click()
        expect(field).to_have_attribute("type","text")
        button.click()
        expect(field).to_be_focused()
        assert button.bounding_box()==before
    verify_mask(create_account)
    create_account.locator("summary").click()
    account=page.locator("section.user").filter(has_text="review-staff")
    account.locator("button").first.click()
    account.locator(".user-actions button").nth(1).click()
    verify_mask(account.locator(".reset"))
    visit("/admin/platform/organizations","app-platform-organizations app-select")
    platform=page.locator("app-platform-organizations")
    platform.locator("input").nth(0).fill("Engparken")
    platform.locator("input").nth(1).fill("engparken")
    choose(platform.get_by_role("combobox"),"review-owner")
    platform.locator("fieldset button").last.click()
    expect(platform.locator(".work-row").filter(has_text="Engparken")).to_be_visible()
    capture("platform-organizations")
    switch=page.locator(".work-side [role=combobox]")
    choose(switch,"LigaCup Fodbold")
    expect(page.locator("app-admin-home .metric-strip dd").first).to_have_text("2")
    visit(workspace+"/settings",".default-settings")
    field.fill("Kladde før skift")
    choose(switch,"Engparken")
    expect(page.locator(".cancel-action")).to_be_focused()
    page.keyboard.press("Escape")
    expect(field).to_have_value("Kladde før skift")
    choose(switch,"Engparken")
    page.locator(".confirm-action").click()
    expect(page.locator("app-admin-home .metric-strip dd").first).to_have_text("0")
    visit(workspace+"/settings","app-admin-home")
    expect(switch).to_contain_text("Engparken")
    choose(switch,"LigaCup Fodbold")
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
    page.set_viewport_size({"width":1440,"height":960})
    large_slug=request("POST","/api/admin/tournaments",dict(model,name="Øresund Sommerstævne",groupRounds=1,
        teamsAdvancingPerGroup=2,slug=None,revision=None))
    large_path="/admin/tournaments/"+large_slug
    large_base="/api/admin/tournaments/"+str(request("GET","/api"+large_path)["tournament"]["id"])
    for group_index in range(8):
        group=request("POST",large_base+"/groups",{"name":"Pulje "+chr(65+group_index),"sortOrder":group_index})
        for i in range(8):
            number=group_index*8+i+1
            name=f"Øresund {number:02}"
            team=request("POST",large_base+"/teams",{"name":name,"shortName":f"Ø{number:02}","groupId":group["id"]})
            for shirt in range(1,5):
                request("POST","/api/admin/tournaments/players",{"teamId":team["id"],"name":f"Spiller {number}-{shirt}",
                    "shirtNumber":shirt,"isActive":True})
    request("POST",large_base+"/fixtures",{"includeGroupStage":True,"includeKnockoutStage":True,"replaceExisting":False})
    large=request("GET","/api"+large_path)
    assert len(large["teams"])==64 and len(large["matches"])>100
    started=time.perf_counter()
    visit(large_path+"/schedule",".fixture-summary")
    expect(summaries).to_have_count(len(large["matches"]))
    ready_ms=round((time.perf_counter()-started)*1000)
    expect(page.locator(".schedule-row")).to_have_count(0)
    capture("large-schedule")
    samples=[]
    for number in (64,48,32,16,1):
        term=f"Øresund {number:02}"
        started=time.perf_counter()
        search.fill(term)
        count=sum(any(m[key]==term for key in ["homeTeamName","awayTeamName"]) for m in large["matches"])
        expect(summaries).to_have_count(count)
        samples.append(round((time.perf_counter()-started)*1000))
    summaries.first.click()
    expect(page.locator(".schedule-row")).to_have_count(1)
    selector=page.locator(".schedule-row [role=combobox]").first
    selector.click()
    option_search=page.locator(".schedule-row input[type=search]")
    option_search.fill("Øresund 64")
    expect(page.get_by_role("option")).to_have_count(1)
    option_search.press("Escape")
    expect(selector).to_be_focused()
    edited_fixture=summaries.first.locator("strong").inner_text()
    pitches.first.fill("99")
    summaries.first.click()
    search.fill("missing-team")
    expect(summaries).to_have_count(0)
    expect(page.locator(".save-all-schedules")).to_be_enabled()
    page.locator('.cup-nav a[href$="/teams"]').click()
    expect(page.locator(".team-choice")).to_have_count(64)
    page.locator('.cup-nav a[href$="/schedule"]').click()
    dirty_summary=summaries.filter(has_text=edited_fixture).filter(has_text="99").first
    dirty_summary.click()
    expect(pitches.first).to_have_value("99")
    # The full live concurrency token also includes schedule fields such as pitch.
    live_fields=("homeScore","awayScore","homePenalties","awayPenalties","status","clock","events")
    def sporting_state(matches):
        return {match["id"]:[match[key] for key in live_fields] for match in matches}
    before=sporting_state(large["matches"])
    with page.expect_response(lambda r:r.url.endswith("/matches/bulk") and r.request.method=="PUT") as large_save:
        page.locator(".save-all-schedules").click()
    assert large_save.value.ok
    changed=large_save.value.json()
    assert len(changed)==1 and changed[0]["pitchNumber"]==99
    after=request("GET","/api"+large_path)["matches"]
    assert before==sporting_state(after)
    prior_tokens={m["id"]:m["liveRevision"] for m in large["matches"]}
    assert [m["id"] for m in after if prior_tokens[m["id"]]!=m["liveRevision"]]==[changed[0]["id"]]
    visit(large_path+"/teams",".team-choice")
    expect(page.locator(".team-choice")).to_have_count(64)
    page.locator(".team-choice").last.click()
    expect(page.locator(".player-row")).to_have_count(4)
    capture("large-teams")
    team_search=page.locator(".team-directory input[type=search]")
    team_search.fill("Øresund 48")
    expect(page.locator(".team-choice")).to_have_count(1)
    page.locator(".team-choice").click()
    expect(page.locator(".squad")).to_contain_text("Spiller 48-1")
    page.set_viewport_size({"width":360,"height":844})
    page.locator(".back-teams").click()
    expect(team_search).to_be_visible()
    page.locator(".team-choice").click()
    expect(page.locator(".squad")).to_be_visible()
    print("Scale:",len(large["matches"]),"matches, 64 teams, 256 players, 8 groups; route to rows",ready_ms,
        "ms; five filter-to-assertion samples (ms)",samples,flush=True)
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
