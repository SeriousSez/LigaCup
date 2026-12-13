"""Edge interaction regressions and owner gallery. Run against disposable local services only."""
import argparse
import html
import json
import math
import tempfile
import importlib.util
import os
import shutil
from pathlib import Path

from playwright.sync_api import expect


def load_review(filename):
    spec = importlib.util.spec_from_file_location("review", Path(__file__).with_name(filename))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


base = load_review("review-liga4.py")
OUT = base.ROOT / "artifacts/liga2c"
SCREENS = OUT / "screens"
WIDTHS = (360, 390, 768, 1024, 1440, 1920)
PLAN = "/admin/org/plan/review-spring"


def shot(page, name):
    page.screenshot(path=SCREENS / (name + ".png"), full_page=True, animations="disabled")


def visit(page, route, selector):
    page.goto(base.WEB + route)
    page.locator(selector).first.wait_for()
    page.evaluate("document.fonts.ready")


def fits(page):
    page.wait_for_function("document.documentElement.scrollWidth <= innerWidth", timeout=2500)


def in_view(locator):
    locator.page.wait_for_function("""el => {
        const r = el.getBoundingClientRect();
        return r.width > 0 && r.left >= -1 && r.right <= innerWidth + 1
            && r.top >= -1 && r.bottom <= innerHeight + 1;
    }""", arg=locator.element_handle(), timeout=2500)


def colors(el):
    return el.evaluate("e => [getComputedStyle(e).backgroundColor, getComputedStyle(e).color, getComputedStyle(e).borderTopColor]")


def controls(page):
    visit(page, "/dev/interactions", ".matrix")
    rows = page.locator(".matrix button:not(.compact)")
    palette = [
        ("rgb(198, 250, 87)", "rgb(18, 51, 38)", "rgb(198, 250, 87)"),
        ("rgb(18, 51, 38)", "rgb(255, 255, 255)", "rgb(18, 51, 38)"),
        ("rgb(255, 255, 255)", "rgb(18, 51, 38)", "rgb(82, 117, 100)"),
        ("rgb(255, 255, 255)", "rgb(53, 66, 58)", "rgb(211, 217, 212)"),
        ("rgb(255, 255, 255)", "rgb(180, 35, 24)", "rgb(229, 181, 176)"),
        ("rgb(233, 236, 232)", "rgb(156, 165, 158)", "rgb(224, 228, 223)"),
    ]
    assert rows.count() == len(palette)
    for i, expected in enumerate(palette):
        el = rows.nth(i)
        assert tuple(colors(el)) == expected, (i, colors(el))
        original = el.bounding_box()
        assert original["height"] >= 44
        if el.is_disabled():
            continue
        el.hover()
        hover = colors(el)
        page.mouse.down()
        assert colors(el) != hover and hover != list(expected)
        assert el.bounding_box() == original
        page.mouse.up()
        page.mouse.move(0, 0)
    save = page.locator("[data-save]")
    original = save.bounding_box()
    save.click()
    expect(save).to_be_disabled()
    expect(save).to_have_attribute("aria-busy", "true")
    assert original == save.bounding_box()
    expect(save).to_be_enabled()
    page.mouse.move(0, 0)
    shot(page, "showcase")
    rows.first.focus()
    page.keyboard.press("Tab")
    focus = page.locator(":focus-visible")
    assert focus.count() == 1 and focus.evaluate("e=>parseFloat(getComputedStyle(e).outlineWidth)") >= 2
    shot(page, "keyboard")
    for language in ("da", "en"):
        page.evaluate("l=>localStorage.setItem('ligacup.language',l)", language)
        page.reload()
        expect(page.locator("html")).to_have_attribute("lang", language)
        expect(page.locator(".form-grid :is(input, button)")).to_have_count(3)
        for width in WIDTHS:
            page.set_viewport_size({"width": width, "height": 920})
            page.evaluate("()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))")
            print("Control matrix", language, width, flush=True)
            fits(page)
            sizes = page.locator(".form-grid :is(input, button)").evaluate_all(
                "els=>els.map(e=>e.getBoundingClientRect().height)")
            assert len(sizes) == 3 and min(sizes) >= 44 and max(sizes) - min(sizes) <= 1, sizes
            select = page.locator("app-select .trigger")
            select.focus()
            page.keyboard.press("ArrowDown")
            expect(select).to_have_attribute("aria-expanded", "true")
            in_view(page.locator("app-select .options"))
            page.keyboard.press("Enter")
            expect(select).to_have_attribute("aria-expanded", "false")
            menu = page.locator("app-action-menu summary")
            menu.scroll_into_view_if_needed()
            menu.focus()
            page.keyboard.press("ArrowDown")
            expect(page.locator("app-action-menu .items button")).to_be_focused()
            in_view(page.locator("app-action-menu .items"))
            page.keyboard.press("Escape")
            expect(menu).to_be_focused()
            if language == "da" and width == 390:
                page.evaluate("scrollTo(0,0)")
                shot(page, "mobile-showcase")


def browser_zoom(pw):
    # Edge reads native zoom levels from the profile before opening any page.
    for scale in (1, 1.25, 2):
        with tempfile.TemporaryDirectory() as profile:
            default = Path(profile) / "Default"
            default.mkdir()
            prefs = {"partition": {"default_zoom_level": {"x": math.log(scale, 1.2)}}}
            (default / "Preferences").write_text(json.dumps(prefs), encoding="utf-8")
            context = pw.chromium.launch_persistent_context(profile, channel="msedge", headless=True,
                no_viewport=True, args=["--window-size=1280,920"])
            page = context.pages[0]
            visit(page, "/dev/interactions", ".matrix")
            width, ratio = page.evaluate("[innerWidth, devicePixelRatio]")
            if scale == 1:
                base_width, base_ratio = width, ratio
            assert abs(width - base_width / scale) < 3 and abs(ratio - base_ratio * scale) < .02
            fits(page)
            context.close()



def login(page, password):
    visit(page, "/login", "#password")
    field = page.locator("#password")
    reveal = page.locator("button.reveal")
    field.fill("review-example")
    reveal.hover()
    original = reveal.bounding_box()
    page.mouse.down()
    assert original == reveal.bounding_box()
    page.mouse.up()
    expect(field).to_be_focused()
    expect(field).to_have_attribute("type", "text")
    shot(page, "login")
    reveal.click()
    field.fill(password)
    page.locator("[name=username]").fill("review-owner")
    submit = page.locator("button[type=submit]")
    pending = []
    page.route("**/api/auth/login", lambda route: pending.append(route))
    original = submit.bounding_box()
    submit.click()
    expect(submit).to_be_disabled()
    assert original == submit.bounding_box()
    page.locator("form").evaluate("form=>form.requestSubmit()")
    page.wait_for_timeout(120)
    assert len(pending) == 1
    pending[0].continue_()
    page.wait_for_url("**/admin")
    page.unroute("**/api/auth/login")


def workflows(page, match_id):
    visit(page, "/admin/org/tournaments", ".cup-list li")
    shot(page, "after")
    menu = page.locator(".cup-list app-action-menu").first
    menu.locator("summary").click()
    menu.locator("button.danger").click()
    dialog = page.locator("dialog[open]")
    expect(dialog.locator(".cancel-action")).to_be_focused()
    shot(page, "confirm")
    page.keyboard.press("Escape")
    expect(dialog).to_have_count(0)
    visit(page, "/admin", ".metric-strip")
    shot(page, "organization")
    visit(page, "/admin/tournaments/review-live/live?match=" + str(match_id), ".counter")
    score = page.locator(".counter .value").first
    before = int(score.inner_text())
    page.locator(".counter button.primary").first.click()
    expect(score).to_have_text(str(before + 1))
    shot(page, "live")
    visit(page, PLAN + "?step=2", ".category")
    count = page.locator(".category").count()
    category = page.locator(".category").first
    if not category.evaluate("e=>e.open"):
        category.locator("summary").first.click()
    category.get_by_role("button", name="Duplicate", exact=True).click()
    expect(page.locator(".category")).to_have_count(count + 1)
    # A fresh visit discards the synthetic duplication. Independently test withdrawal.
    visit(page, PLAN + "?step=5", ".steps")
    page.get_by_role("button", name="Unpublish", exact=True).click()
    with page.expect_response(lambda r: "/organizer/events/" in r.url and r.request.method == "POST") as response:
        page.locator("dialog[open] .confirm-action").click()
    assert response.value.ok
    assert page.request.get(base.API + "/api/listings/review-spring").status == 404


def unsaved_dialog(page):
    settings = "/admin/tournaments/review-live/settings"
    for language, title, description, labels in [
        ("da", "Gem ændringer?", "Du har ikke-gemte ændringer. Vil du gemme dem, inden du forlader siden?",
         ["Fortsæt redigering", "Kassér", "Gem"]),
        ("en", "Save changes?", "You have unsaved changes. Would you like to save them before leaving this page?",
         ["Continue editing", "Discard", "Save"]),
    ]:
        page.evaluate("l => localStorage.setItem('ligacup.language', l)", language)
        visit(page, settings, ".default-settings input")
        field = page.locator(".default-settings input").first
        old = field.input_value()
        draft = "Dialog review " + language
        field.fill(draft)
        leave = page.locator(".back-link:visible").first
        leave.click()
        dialog = page.get_by_role("alertdialog", name=title)
        expect(dialog).to_have_accessible_description(description)
        buttons = dialog.get_by_role("button")
        expect(buttons).to_have_text(labels)
        expect(buttons.first).to_be_focused()
        for index, variant in enumerate(("neutral", "danger", "primary")):
            assert variant in buttons.nth(index).get_attribute("class").split()
        for width in (1440, 390, 320):
            page.set_viewport_size({"width":width, "height":840})
            rects = buttons.evaluate_all("els => els.map(el => el.getBoundingClientRect().toJSON())")
            assert all(0 <= r["x"] < r["right"] <= width and r["height"] >= 44 for r in rects), rects
            for first, second in zip(rects, rects[1:]):
                gap = second["x"] - first["right"] if first["y"] == second["y"] else second["y"] - first["bottom"]
                assert abs(gap - 8) < 1, (width, rects)
            if width == 1440:
                assert rects[0]["y"] == rects[-1]["y"]
            if width == 320:
                assert rects[0]["y"] < rects[-1]["y"]
            if (language, width) in (("en", 1440), ("da", 320)):
                page.screenshot(path=SCREENS / f"unsaved-{language}.png", animations="disabled")
        buttons.first.click()
        expect(field).to_have_value(draft)
        page.set_viewport_size({"width":1440, "height":920})
        leave.click()
        dialog.get_by_role("button", name=labels[1], exact=True).click()
        page.wait_for_url("**/admin/org/tournaments")
        visit(page, settings, ".default-settings input")
        expect(field).to_have_value(old)
        field.fill(draft)
        leave.click()
        if language == "en":
            route = "**/api/admin/tournaments/*"
            page.route(route, lambda r: r.fulfill(status=503, body="") if r.request.method == "PUT" else r.continue_())
            with page.expect_response(lambda r:r.request.method == "PUT" and r.status == 503):
                dialog.get_by_role("button", name=labels[2], exact=True).click()
            expect(dialog).to_be_visible()
            expect(field).to_have_value(draft)
            page.unroute(route)
        dialog.get_by_role("button", name=labels[2], exact=True).click()
        page.wait_for_url("**/admin/org/tournaments")
        visit(page, settings, ".default-settings input")
        expect(field).to_have_value(draft)
    print("Unsaved dialog copy, responsive layout, continue, discard, save and failed-save recovery passed.", flush=True)


def browser_review(pw, password, media, mode):
    browser = pw.chromium.launch(channel="msedge", headless=mode != "owner")
    context = browser.new_context(viewport={"width": 1440, "height": 920}, reduced_motion="reduce")
    auth, _, match_id = base.seed(context, password, media)
    context.add_init_script("localStorage.setItem('ligacup-guide-hint-dismissed','true')")
    page = context.new_page()
    page.goto(base.WEB)
    page.evaluate("localStorage.setItem('ligacup.language','en')")
    if mode in ("baseline", "owner"):
        page.evaluate("a=>localStorage.setItem('ligacup.auth',JSON.stringify(a))", auth)
        visit(page, "/admin/org/tournaments", ".cup-list li")
        if mode == "baseline":
            shot(page, "before")
        else:
            venue = context.request.post(base.API + "/api/admin/organizer/venues/0",
                headers={"Authorization": "Bearer " + auth["token"]},
                data={"version": 0, "archived": False, "details": {"name": "Fjord Park",
                      "street": "Club Road 7", "city": "Aarhus", "country": "Danmark",
                      "pitches": [{"name": "Pitch A", "identifier": "A", "active": True}]}})
            assert venue.ok
            showcase = context.new_page()
            visit(showcase, "/dev/interactions", ".matrix")
            gallery = context.new_page()
            gallery.goto((OUT / "index.html").as_uri())
            gallery.bring_to_front()
            print("Owner review ready in Edge", flush=True)
            # Keep the disposable API and SQLite database alive for the owner's tabs.
            while context.pages:
                context.pages[0].wait_for_event("close", timeout=0)
        return
    visit(page, "/", "app-tournament-card")
    shot(page, "home")
    visit(page, "/staevner/oversigt", ".filters")
    shot(page, "directory")
    visit(page, "/review-spring", ".entries")
    shot(page, "detail")
    controls(page)
    page.set_viewport_size({"width": 1440, "height": 920})
    login(page, password)
    workflows(page, match_id)
    dialog_page = context.new_page()
    dialog_page.goto(base.WEB)
    unsaved_dialog(dialog_page)
    dialog_page.close()
    login_suite = load_review("review-liga2b.py")
    login_suite.WEB = base.WEB
    login_suite.check_login(browser, base.OUT)
    touch = browser.new_context(has_touch=True, is_mobile=True, viewport={"width": 390, "height": 844}, reduced_motion="reduce")
    phone = touch.new_page()
    visit(phone, "/dev/interactions", ".matrix")
    for item in phone.locator(".compact.icon-button").all():
        bounds = item.bounding_box()
        assert min(bounds["width"], bounds["height"]) >= 44
        assert item.evaluate("e=>Boolean(e.getAttribute('aria-label'))")
    assert phone.locator("[data-save]").evaluate("e=>parseFloat(getComputedStyle(e).transitionDuration)") < .001
    browser.close()
    browser_zoom(pw)
    print("Interaction, authentication, score, duplication, withdrawal, touch targets, reduced motion and zoom checks passed.", flush=True)


JOURNEY = {
    "01-venues": "Venue directory", "02-new-venue": "Venue creation dialog",
    "07-basics": "Tournament creation wizard", "08-categories": "Participation categories",
    "09-defaults": "Registration settings", "18-contacts": "Contact selection",
    "40-mobile-contact-actions": "Mobile contact actions in Practical information",
    "12-review": "Review and publication", "13-preview": "Private preview",
    "20-colour": "Team editing", "22-conflicts": "Match schedule",
    "23-mobile-create": "Mobile tournament creation", "28-mobile-review-da": "Danish mobile publication",
}


def gallery():
    for key in JOURNEY:
        shutil.copyfile(OUT / "organizer" / (key + ".png"), SCREENS / (key + ".png"))
    sections = {
        "Shared controls": {"showcase": "Complete component showcase", "keyboard": "Keyboard focus and disabled actions", "mobile-showcase": "Danish mobile showcase"},
        "Tournament administration directory": {"before": "Before · accepted staging checkpoint", "after": "After · LIGA2C"},
        "Public pages": {"home": "Homepage", "directory": "Tournament directory and filters", "detail": "Tournament detail", "login": "Sign-in and password reveal"},
        "Organizer workspace": {"organization": "Organization overview", **JOURNEY, "live": "Live console after a goal", "confirm": "Destructive confirmation with Cancel focused"},
    }
    parts = ['<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>LIGA2C interaction review</title>',
             '<style>body{font:16px/1.5 system-ui;color:#17221d;background:#f5f6f2;max-width:80rem;margin:auto;padding:clamp(1rem,3vw,3rem)}h1,h2{color:#123326}section{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,24rem),1fr));gap:1rem}figure{background:white;margin:0;border:1px solid #d3d9d4;border-radius:6px;overflow:hidden}img{width:100%;height:17rem;object-fit:contain;display:block}figcaption{padding:.75rem 1rem}a:focus-visible{outline:3px solid #1660a5;outline-offset:-3px;display:block}</style><main><h1>LIGA2C interaction review</h1><p>Edge captures with disposable tournament data. Select an image to inspect the full screen.</p>']
    for title, items in sections.items():
        parts.append(f"<h2>{title}</h2><section>")
        for key, label in items.items():
            src = "screens/" + key + ".png"
            assert (OUT / src).is_file()
            parts.append(f'<figure><a href="{src}"><img loading="lazy" src="{src}" alt="{html.escape(label)}"></a><figcaption>{html.escape(label)}</figcaption></figure>')
        parts.append("</section>")
    (OUT / "index.html").write_text("".join(parts) + "</main></html>", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["baseline", "interactions", "organizer", "gallery", "owner"])
    mode = parser.parse_args().mode
    SCREENS.mkdir(parents=True, exist_ok=True)
    if mode == "gallery":
        gallery()
    else:
        if mode == "organizer":
            journey = load_review("review-liga4-r2b.py")
            base = journey.base
            journey.OUT = base.OUT = OUT / "organizer"
            journey.OUT.mkdir(exist_ok=True)
            os.environ.pop("LIGACUP_REVIEW_API_DLL", None)
        else:
            base.OUT = OUT / (mode + "-run")
            base.OUT.mkdir(exist_ok=True)
        port = {"baseline": 42775, "organizer": 42776, "interactions": 42777, "owner": 42778}[mode]
        base.WEB = f"http://127.0.0.1:{port}"
        base.API = f"http://127.0.0.1:{port + 10000}"
        build = "baseline" if mode == "baseline" else "browser-build"
        os.environ["LIGACUP_REVIEW_WEB_DIST"] = str(OUT / build / "browser")
        base.main(journey.controlled_review if mode == "organizer" else lambda pw, pwd, media: browser_review(pw, pwd, media, mode))
