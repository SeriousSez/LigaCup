"""Review the public website in Edge with a disposable loopback API and no tournament media."""
import argparse
import html
import importlib.util
import os
from pathlib import Path

from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location("public_review", Path(__file__).with_name("review-liga4.py"))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
gallery = base.ROOT / "docs/reviews/liga4-r4-screens"
paths = {"da": ("/om-liga-cup", "/kontakt"), "en": ("/about", "/contact")}


def check_addresses(page, expected):
    links = page.locator('main a[href^="mailto:"]')
    expect(links).to_have_count(len(expected))
    assert links.evaluate_all("links => links.map(a => a.getAttribute('href').slice(7))") == expected


def check_page(page, path, language):
    title = ("Om LIGA CUP" if language == "da" else "About LIGA CUP") if path == paths[language][0] else (
        "Kontakt" if language == "da" else "Contact")
    expect(page).to_have_url(base.WEB + path)
    expect(page.locator("html")).to_have_attribute("lang", language)
    expect(page).to_have_title(title if path == paths[language][0] else title + " | LIGA CUP")
    expect(page.locator('#site-nav a[aria-current="page"]')).to_have_attribute("href", path)
    expect(page.locator('link[rel="canonical"]')).to_have_attribute("href", base.WEB + path)
    expect(page.locator('meta[property="og:title"]')).to_have_attribute("content", page.title())
    expect(page.locator('meta[property="og:locale"]')).to_have_attribute("content", "da_DK" if language == "da" else "en_GB")
    desc = page.locator("main .lead").inner_text()
    expect(page.locator('meta[name="description"]')).to_have_attribute("content", desc)
    expect(page.locator('meta[property="og:description"]')).to_have_attribute("content", desc)
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    expect(page.locator("video, app-admin-guide")).to_have_count(0)
    if path == paths[language][1]:
        check_addresses(page, ["office@example.test"])
        assert "teams@example.test" not in page.content() and "operations@example.test" not in page.content()
    else:
        expect(page.get_by_role("heading", name="Mød Sezer Sahin" if language == "da" else "Meet Sezer Sahin")).to_be_visible()


def check_reserved(context, auth):
    endpoint = base.API + "/api/admin/tournaments"
    headers = {"Authorization": "Bearer " + auth["token"]}
    for path in [p for pair in paths.values() for p in pair]:
        name = path[1:]
        data = dict(name=name, season=2027, format="League", status="Draft", groupRounds=1,
                    periodCount=1, periodDurationMinutes=10, pointsForWin=3, pointsForDraw=1)
        result = context.request.post(endpoint, data=data, headers=headers)
        assert result.ok, result.status
        assert result.json() == name + "-2"
        created = context.request.get(endpoint + path + "-2", headers=headers)
        assert created.ok
        event_id = created.json()["tournament"]["id"]
        edit = context.request.put(f"{endpoint}/{event_id}", data=dict(data, slug=name, revision=created.json()["tournament"]["revision"]), headers=headers)
        assert edit.status == 400 and "slug" in edit.json()["errors"], edit.status
        assert context.request.get(endpoint + path + "-2", headers=headers).ok
        assert context.request.get(endpoint + path, headers=headers).status == 404


def review(pw, password, media):
    gallery.mkdir(parents=True, exist_ok=True)
    captures = []

    def capture(page, name, label, element=None, full=True):
        filename = name + ".png"
        if element is None:
            page.screenshot(path=gallery / filename, full_page=full, animations="disabled")
        else:
            element.screenshot(path=gallery / filename, animations="disabled")
        captures.append((filename, label))

    with pw.chromium.launch(channel="msedge") as browser:
        ctx = browser.new_context(viewport={"width": 1440, "height": 900}, timezone_id="Europe/Copenhagen")
        auth, _, _ = base.seed(ctx, password, media)
        check_reserved(ctx, auth)
        page = ctx.new_page()
        errors, requests = [], []
        page.on("pageerror", lambda e: errors.append(str(e)))
        page.on("request", lambda r: requests.append(r.url))
        page.goto(base.WEB)
        expect(page.locator(".listing").first).to_be_visible()
        check_addresses(page, ["office@example.test"])
        capture(page, "home-da", "Homepage · Danish desktop")
        page.locator('#about a[href="/om-liga-cup"]').click()
        check_page(page, paths["da"][0], "da")
        capture(page, "desktop-nav", "Desktop navigation · About active", page.locator(".site-header"))
        toggle = page.locator("button[appLanguage]")
        toggle.click()
        check_page(page, paths["en"][0], "en")
        page.go_back()
        check_page(page, paths["da"][0], "da")
        page.go_forward()
        check_page(page, paths["en"][0], "en")
        page.locator('main a[href="/contact"]').click()
        check_page(page, paths["en"][1], "en")
        toggle.click()
        check_page(page, paths["da"][1], "da")
        page.locator('main a[href="/staevner/oversigt"]').click()
        expect(page.locator("app-tournament-list")).to_be_visible()

        for width, label in [(1440, "desktop"), (820, "tablet"), (390, "mobile"), (320, "small")]:
            page.set_viewport_size({"width": width, "height": 844 if width < 700 else 900})
            for language, pair in paths.items():
                for kind, path in zip(("about", "contact"), pair):
                    page.goto(base.WEB + path)
                    check_page(page, path, language)
                    page.reload()
                    check_page(page, path, language)
                    if width == 1440 or (width in (390, 820) and language == "da"):
                        capture(page, f"{kind}-{language}-{label}", f"{kind.title()} · {language.upper()} · {label}")
            if width == 390:
                page.goto(base.WEB + "/kontakt")
                page.locator("button.menu").click()
                expect(page.locator("button.menu")).to_have_attribute("aria-expanded", "true")
                capture(page, "mobile-nav", "Mobile navigation · Contact active", full=False)
                page.keyboard.press("Escape")
                expect(page.locator("button.menu")).to_be_focused()
                page.locator("button.menu").click()
                page.locator('#site-nav a[href="/om-liga-cup"]').click()
                check_page(page, "/om-liga-cup", "da")
                expect(page.locator("button.menu")).to_have_attribute("aria-expanded", "false")

        for fragment in ("about", "contact"):
            page.goto(base.WEB + "/#" + fragment)
            target = page.locator("#" + fragment)
            expect(target).to_be_in_viewport()
            expect(target.locator("a.detail-link")).to_be_visible()
        page.locator('#contact .detail-link').click()
        check_page(page, "/contact", "en")
        page.goto(base.WEB + "/review-spring")
        check_addresses(page, ["teams@example.test"])
        page.goto(base.WEB + "/review-live")
        check_addresses(page, ["office@example.test"])
        page.goto(base.WEB + "/login")
        expect(page).to_have_title("Sign in | LIGA CUP")
        # No fallback to a tournament, account or notification address on either path.
        page.route("**/api/contact", lambda r: r.fulfill(json=[]))
        page.goto(base.WEB + "/contact")
        expect(page.get_by_text("Contact details appear here", exact=False)).to_be_visible()
        check_addresses(page, [])
        page.unroute("**/api/contact")
        page.route("**/api/contact", lambda r: r.fulfill(status=503, body=""))
        page.reload()
        retry = page.get_by_role("button", name="Try again")
        expect(retry).to_be_visible()
        check_addresses(page, [])
        page.unroute("**/api/contact")
        retry.click()
        check_addresses(page, ["office@example.test"])
        assert not errors, errors
        assert not any("/api/review-media" in u or u.endswith((".mp4", ".webm", ".mov")) for u in requests)

    cards = "".join(f'<figure><a href="{name}"><img src="{name}" alt="{html.escape(label)}"></a>'
                    f'<figcaption>{html.escape(label)}</figcaption></figure>' for name, label in captures)
    (gallery / "index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>LIGA CUP public website review</title>
<style>body{font:1rem/1.5 system-ui;color:#123326;background:#f5f6f2;margin:2rem auto;padding:0 1rem;max-width:84rem}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,21rem),1fr));gap:1rem}
figure{margin:0;padding:1rem;background:white}img{width:100%;height:17rem;object-fit:contain;object-position:top}
figcaption{padding-top:.6rem}</style><h1>LIGA CUP public website review</h1>
<p>Microsoft Edge on loopback. Tournament and contact records are synthetic. Select a capture for the full image.</p>
<main>""" + cards + "</main></html>\n", encoding="utf-8")
    print(f"Verified bilingual routes at four widths and saved {len(captures)} Edge captures.", flush=True)


def owner(pw, password, media):
    with pw.chromium.launch(channel="msedge", headless=False) as browser:
        ctx = browser.new_context(no_viewport=True, timezone_id="Europe/Copenhagen")
        base.seed(ctx, password, media)
        page = ctx.new_page()
        page.goto(base.WEB)
        expect(page.locator(".listing").first).to_be_visible()
        check_addresses(page, ["office@example.test"])
        print("Owner review ready at " + base.WEB + ". Close the review window to stop.", flush=True)
        try:
            page.wait_for_event("close", timeout=0)
        except Exception:
            if browser.is_connected() and not page.is_closed():
                raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--owner-review", action="store_true")
    args = parser.parse_args()
    base.OUT = base.ROOT / "artifacts/liga4-r4"
    base.OUT.mkdir(parents=True, exist_ok=True)
    base.WEB = "http://127.0.0.1:" + ("42944" if args.owner_review else "42943")
    base.API = "http://127.0.0.1:" + ("52944" if args.owner_review else "52943")
    os.environ.setdefault("LIGACUP_REVIEW_WEB_DIST", str(base.ROOT / "artifacts/liga4-r4-dev/browser"))
    base.main(owner if args.owner_review else review, with_media=False)
