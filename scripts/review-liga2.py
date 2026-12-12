"""Run local Angular browser checks and capture synthetic before/after review images.

Requires a development Angular build, Release API, Playwright for Python and Edge.
Run from the repository root. Supply --baseline for the pre-LIGA2 development build.
"""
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
WEB = "http://127.0.0.1:4200"
API = "http://127.0.0.1:5099"
WIDTHS = (360, 390, 768, 1024, 1440, 1920)
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a0yQAAAAASUVORK5CYII=")


class AppSite(SimpleHTTPRequestHandler):
    def do_GET(self):
        if not Path(self.translate_path(self.path)).is_file():
            self.path = "/index.html"
        super().do_GET()

    def log_message(self, *args):
        pass


def review(browser, args, password):
    baseline = args.baseline
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    layout_checks = 0

    def context():
        ctx = browser.new_context(viewport={"width": 1440, "height": 960}, reduced_motion="reduce")
        ctx.route("**/*", lambda route: route.continue_() if urlparse(route.request.url).hostname == "127.0.0.1" else route.abort())
        return ctx

    def capture(page, name):
        nonlocal layout_checks
        print("Checking", name, flush=True)
        for width in ((390, 1440) if baseline else WIDTHS):
            page.set_viewport_size({"width": width, "height": 844 if width < 768 else 960})
            page.wait_for_function("width => window.innerWidth === width", arg=width)
            page.evaluate("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))")
            page.evaluate("window.scrollTo(0,0)")
            if not baseline:
                for lang in ("en", "da"):
                    page.locator("header.site-header .lang").click()
                    expect(page.locator("html")).to_have_attribute("lang", lang)
                    dims = page.evaluate("({ viewport: document.documentElement.clientWidth, page: document.documentElement.scrollWidth })")
                    assert dims["page"] <= dims["viewport"] + 1, (name, width, lang, dims)
                    layout_checks += 1
            if width in (390, 1440):
                page.locator("app-standings-table .scroll-x").evaluate_all("els => els.forEach(el => el.scrollTo({left:0, behavior:'instant'}))")
                page.evaluate("window.scrollTo({top:0, behavior:'instant'})")
                page.wait_for_function("window.scrollY === 0")
                page.screenshot(path=output / f"{name}-{'mobile' if width == 390 else 'desktop'}.png",
                                full_page=name in ("home", "directory", "standings", "bracket", "organization", "live", "admin"), animations="disabled")
        page.set_viewport_size({"width": 1440, "height": 960})

    staff_ctx, guest_ctx = context(), context()
    staff, guest = staff_ctx.new_page(), guest_ctx.new_page()
    errors = []
    for page in (staff, guest):
        page.on("pageerror", lambda error: errors.append(str(error)))
        page.set_default_timeout(12000)

    def visit(page, path, selector):
        page.goto(WEB + path)
        page.locator(selector).first.wait_for()
        hint = page.locator(".guide-dismiss")
        if hint.is_visible():
            hint.click()

    visit(guest, "/", "app-home h1")
    if baseline:
        guest.locator("app-home .tournaments").wait_for()
        capture(guest, "home-empty")
    else:
        guest.locator("app-home .empty").wait_for()
        guest.keyboard.press("Tab")
        expect(guest.locator(".skip")).to_be_focused()
        guest.keyboard.press("Enter")
        expect(guest.locator("main")).to_be_focused()
        assert guest.locator(".action").evaluate("a => a.getBoundingClientRect().height >= 44")
        assert guest.locator(".action").evaluate("a => getComputedStyle(a).color") == "rgb(18, 51, 38)"
        assert guest.locator(".action").evaluate("a => getComputedStyle(a).backgroundColor") == "rgb(198, 250, 87)"
        assert guest.locator("video, audio").count() == 0
        capture(guest, "home-empty")
        guest.locator("a.action").click()
        guest.locator("app-directory .empty").wait_for()
        assert guest.title() == "Stævneoversigt | LigaCup"
        capture(guest, "directory-empty")
        guest.set_viewport_size({"width": 360, "height": 800})
        main_top = lambda: guest.locator("main").evaluate("el => el.getBoundingClientRect().top + window.scrollY")
        expect(guest.locator("header .menu")).to_be_visible()
        for control in (".menu", ".lang"):
            assert guest.locator("header " + control).evaluate("el => el.getBoundingClientRect().height >= 44")
        guest.locator("header .lang").focus()
        guest.keyboard.press("Tab")
        expect(guest.locator("header .menu")).to_be_focused()
        assert guest.locator("header .menu").evaluate("el => getComputedStyle(el).outlineStyle !== 'none'")
        before = main_top()
        guest.keyboard.press("Enter")
        expect(guest.locator("header .menu")).to_have_attribute("aria-expanded", "true")
        assert abs(main_top() - before) <= 1, (before, main_top())
        guest.keyboard.press("Escape")
        expect(guest.locator("header .menu")).to_be_focused()
        guest.locator("header .menu").click()
        guest.locator("header a[href='/#about']").click()
        expect(guest.locator("#about")).to_be_in_viewport()
        guest.locator("footer a[href='/#contact']").click()
        expect(guest.locator("#contact")).to_be_in_viewport()
    visit(staff, "/login", "[name=username]")
    capture(staff, "login")
    staff.set_viewport_size({"width":390, "height":844})
    staff.locator("[name=username]").fill("review-owner")
    staff.locator("[name=password]").fill(password)
    staff.locator("button[type=submit]").click()
    staff.wait_for_url("**/admin")
    expect(staff.get_by_role("heading", name="LigaCup Fodbold", exact=True)).to_be_visible()
    hint = staff.locator(".guide-dismiss")
    if hint.is_visible():
        hint.click()
    visit(staff, "/admin/users", "app-platform-organizations summary")
    platform = staff.locator("app-platform-organizations")
    platform.locator("summary").click()
    platform.locator("input").nth(0).fill("Træningsklubben")
    platform.locator("input").nth(1).fill("traeningsklubben")
    platform.locator("select").select_option(label="review-owner")
    platform.get_by_role("button", name="Opret", exact=True).click()
    expect(platform.get_by_text("Træningsklubben", exact=True)).to_be_visible()
    capture(staff, "platform")
    if not baseline:
        accounts = staff.locator("[data-guide-target=admin-user-create]")
        accounts.locator("input").first.fill("review-viewer")
        accounts.locator("input[type=password]").fill(secrets.token_hex(18))
        accounts.locator("button.primary").click()
        expect(staff.locator("app-status-toast [role=status]")).to_be_visible()
        staff.locator("app-status-toast button").click()
    visit(staff, "/admin", "app-admin-home h1")
    switch = staff.locator("app-admin-home select").filter(has=staff.locator("option", has_text="Træningsklubben"))
    switch.select_option(label="Træningsklubben")
    expect(staff.get_by_role("heading", name="Træningsklubben", exact=True)).to_be_visible()
    switch.select_option(label="LigaCup Fodbold")
    panel = staff.locator("app-organization-panel")
    panel.locator("summary").first.click()
    panel.get_by_label("Kontaktmail").fill("desk@example.test")
    with staff.expect_response(lambda r: r.url.endswith("/organization/settings") and r.request.method == "PUT") as saved:
        panel.get_by_role("button", name="Gem indstillinger").click()
    assert saved.value.ok
    capture(staff, "organization")
    panel.locator("summary").first.click()

    name = "Sidelinjens Vintercup"
    form = staff.locator("[data-guide-target=admin-create]")
    form.locator("input").first.fill(name)
    form.locator("app-select button").click()
    staff.get_by_role("option", name="Gruppespil og slutspil").click()
    form.locator("[data-guide-target=admin-create-submit]").click()
    card = staff.locator(".tournament-card").filter(has_text=name)
    expect(card).to_be_visible()
    href = card.locator("a").first.get_attribute("href")
    slug = href.split("/")[-1]
    token = staff.evaluate("JSON.parse(localStorage.getItem('ligacup.auth')).token")
    def detail():
        response = guest_ctx.request.get(API + "/api/tournaments/" + slug)
        assert response.ok
        return response.json()

    tournament = detail()["tournament"]
    base = API + "/api/admin/tournaments/" + str(tournament["id"])
    def fixture(method, url, data):
        response = staff_ctx.request.fetch(url, method=method, data=data, headers={
            "Authorization": "Bearer " + token, "X-Organization-Id": "1", "Idempotency-Key": secrets.token_hex(16)})
        assert response.ok, (method, url, response.status, response.text()[:300])
        return response.json() if response.body() else None

    # Synthetic calendar date and roster, isolated from the user's tournament records.
    tournament["tournamentDateUtc"] = (datetime.now(timezone.utc) + timedelta(days=14)).replace(hour=9, minute=0, second=0, microsecond=0).isoformat()
    tournament["location"] = "Prøvebanen"
    fixture("PUT", base, tournament)
    for group_name, teams in [("Pulje A", ["Nordbyen", "Sydkysten", "Vestmarken", "Østerlund"]),
                              ("Pulje B", ["Bakkeholdet", "Engparkens fodboldfællesskab", "Skovholdet", "Harbour Athletic Juniors"])]:
        group = fixture("POST", base + "/groups", {"name": group_name, "sortOrder": 1 if group_name == "Pulje A" else 2})
        for team in teams:
            fixture("POST", base + "/teams", {"name": team, "groupId": group["id"], "pointsAdjustment": 0})

    visit(staff, "/admin", ".tournament-card")
    capture(staff, "admin")
    card.locator("a").first.click()
    staff.locator(".rules-section").wait_for()
    capture(staff, "setup")
    # Use the shared image picker and save, then verify the public rendered file.
    staff.once("dialog", lambda dialog: dialog.accept("Prøvebillede"))
    staff.locator(".rules-section input[type=file]").set_input_files({"name":"review.png", "mimeType":"image/png", "buffer":PNG})
    expect(staff.locator("[contenteditable] img").first).to_be_attached()
    with staff.expect_response(lambda r:r.url == base and r.request.method == "PUT") as update:
        staff.locator(".rules-section button.primary").first.click()
    assert update.value.ok
    staff.locator("button[data-guide-tab=fixtures]").click()
    with staff.expect_response(lambda r:r.url == base + "/fixtures" and r.request.method == "POST") as generated:
        staff.locator("[data-guide-target=admin-fixtures] button.primary").first.click()
    assert generated.value.ok, generated.value.text()
    data = detail()
    assert data["matches"] and data["bracket"]
    match_id = data["matches"][0]["id"]
    visit(guest, "/", "app-home h1")
    if baseline:
        guest.locator("a.tournament-link").first.wait_for()
    else:
        guest.get_by_role("heading", name=name).wait_for()
    capture(guest, "home")
    if not baseline:
        guest.locator("a.action").click()
        guest.locator("app-directory h3 a").first.wait_for()
        capture(guest, "directory")
    guest.get_by_role("link", name=name, exact=False).first.click()
    guest.locator("app-standings-table").first.wait_for()
    hint = guest.locator(".guide-dismiss")
    if hint.is_visible():
        hint.click()
    if not baseline:
        guest.set_viewport_size({"width":360, "height":800})
        region = guest.locator("app-standings-table .scroll-x").first
        region.focus()
        assert region.evaluate("el => el.scrollWidth > el.clientWidth")
        guest.keyboard.press("ArrowRight")
        guest.wait_for_function("document.querySelector('app-standings-table .scroll-x').scrollLeft > 0")
        region.evaluate("el => el.scrollLeft = 0")
        assert guest.locator(".pulse").first.evaluate("el => parseFloat(getComputedStyle(el).animationDuration) <= 0.001")
    capture(guest, "standings")
    guest.locator("[data-guide-tab=fixtures]").click()
    capture(guest, "schedule")
    guest.locator("[data-guide-tab=bracket]").click()
    capture(guest, "bracket")
    guest.locator("[data-guide-tab=rules]").click()
    img = guest.locator(".rules-content img").last
    expect(img).to_be_attached()
    img.scroll_into_view_if_needed()
    expect(img).to_be_visible()
    assert img.evaluate("img => img.complete && img.naturalWidth > 0")
    assert guest_ctx.request.get(img.get_attribute("src")).body() == PNG

    frames = []
    def listen(ws):
        ws.on("framereceived", lambda frame: frames.append(True) if isinstance(frame,str) and '"target":"liveUpdate"' in frame else None)
    guest.on("websocket", listen)
    visit(guest, "/" + slug + "/matches/" + str(match_id), ".scoreboard .result strong")
    visit(staff, href + "/live?match=" + str(match_id), ".scorer")
    staff.set_viewport_size({"width": 390, "height": 844})
    staff.locator(".statuses button").filter(has_text="Live").first.click()
    staff.locator(".scorer .team").first.locator("button.primary").click()
    expect(guest.locator(".scoreboard .result strong")).to_have_text("1–0")
    assert frames, "No liveUpdate WebSocket frame"
    assert detail()["matches"][0]["homeScore"] == 1
    capture(staff, "live")
    visit(guest, "/" + slug, ".live-strip")
    capture(guest, "overview")
    if not baseline:
        # Destructive confirmation defaults to cancel. Escape must preserve the record.
        visit(staff, "/admin", ".tournament-card")
        staff.set_viewport_size({"width":360,"height":800})
        staff.locator(".tournament-card .danger").click()
        expect(staff.get_by_role("alertdialog")).to_be_visible()
        expect(staff.locator("dialog .cancel-action")).to_be_focused()
        staff.keyboard.press("Shift+Tab")
        staff.keyboard.press("Tab")
        staff.keyboard.press("Escape")
        expect(staff.get_by_role("alertdialog")).to_have_count(0)
        expect(staff.locator(".tournament-card")).to_be_visible()
    assert not errors, errors
    print("Passed. Responsive page/language combinations:", layout_checks, flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dist", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--baseline", action="store_true")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--channel", default="msedge")
    args = parser.parse_args()
    assert (args.dist / "index.html").is_file()
    with tempfile.TemporaryDirectory() as work, ExitStack() as cleanup:
        with socket.socket() as check:
            check.bind(("127.0.0.1",5099))
        site = ThreadingHTTPServer(("127.0.0.1",4200), functools.partial(AppSite,directory=str(args.dist.resolve())))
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
            browser = pw.chromium.launch(channel=args.channel, headless=True)
            review(browser, args, password)

if __name__ == "__main__":
    main()
