"""Local owner review. The gallery accepts synthetic media only."""
import argparse
import html
import importlib
import json
import re
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path
from urllib.parse import urlparse

from playwright.sync_api import expect

base = importlib.import_module("review-liga4")
base.OUT = base.ROOT / "artifacts/liga4-r1"
WEB, API, OUT = base.WEB, base.API, base.OUT
WIDTHS = (360, 390, 768, 1024, 1440, 1920, 2560)


def visit(page, route, selector):
    page.goto(WEB + route)
    expect(page.locator(selector).first).to_be_visible()


def language(page, lang):
    page.evaluate("lang=>{localStorage.setItem('ligacup.language',lang);localStorage.setItem('ligacup-guide-hint-dismissed','true')}", lang)
    page.reload()
    expect(page.locator("html")).to_have_attribute("lang", lang)


def grant_tester(page, password):
    status = page.evaluate("""async ([api,pw]) => (await fetch(api+'/staging-access',{method:'POST',
        credentials:'include',headers:{'Content-Type':'application/x-www-form-urlencoded'},body:new URLSearchParams({password:pw}).toString()})).status""",[API,password])
    assert status == 204
    page.reload()


def more_events(ctx, auth):
    headers = {"Authorization":"Bearer "+auth["token"]}
    def post(path, body):
        response = ctx.request.post(API+path, headers=headers, data=body)
        assert response.ok,(path,response.status)
    for n,title in enumerate(["Sommerstævne ved søen","Fodboldweekend for piger og drenge ved de gamle træningsbaner"],1):
        slug = f"review-weekend-{n}"
        start = (datetime.now(timezone.utc)+timedelta(days=70+n)).isoformat()
        post("/api/admin/tournaments",dict(slug=slug,name=title,tournamentDateUtc=start,season=2027,format="League",status="Draft",
             periodCount=1,periodDurationMinutes=10,groupRounds=1,pointsForWin=3,pointsForDraw=1))
        cup = ctx.request.get(API+"/api/admin/tournaments/"+slug,headers=headers).json()["tournament"]["id"]
        post(f"/api/admin/commercial/{cup}",dict(version=0,publication="Published",resultsOnly=False,venue="Søbanen",contactIds=[],
             offerings=[dict(id=0,name="U13",age="U13",level="B",playingFormat="8v8",feeMinor=38500,currency="DKK",active=True,sortOrder=0)]))


def typography(page):
    return page.locator(".hero h1").evaluate("""h => {
      const area = h.getBoundingClientRect(), box = h.closest('.copy').getBoundingClientRect();
      const lines=[...h.querySelectorAll('span')].map(s=>{
        const r=document.createRange(); r.selectNodeContents(s); const rects=[...r.getClientRects()];
        return {word:s.textContent.trim(), count:rects.length,
          left:rects[0]?.left, right:rects[0]?.right, top:rects[0]?.top};
      });
      return {lines, width:area.width, inside:lines.every(l=>l.count===1 && l.left>=area.left-1 && l.right+2<=area.right+1),
        overflow:document.documentElement.scrollWidth>innerWidth+1, viewport:innerWidth, zoom:devicePixelRatio};
    }""")


def zoom_matrix(pw, password):
    # A disposable unpacked extension calls Chromium's browser zoom API. No page injection or CSS zoom.
    with tempfile.TemporaryDirectory() as work:
        ext=Path(work)/"extension"; ext.mkdir()
        (ext/"manifest.json").write_text(json.dumps({"name":"Local layout tests","version":"1","manifest_version":3,
            "background":{"service_worker":"worker.js"},"permissions":["tabs"]}))
        (ext/"worker.js").write_text("chrome.runtime.onInstalled.addListener(()=>{});")
        ctx=pw.chromium.launch_persistent_context(str(Path(work)/"profile"),channel="msedge",headless=True,no_viewport=True,
            ignore_default_args=["--disable-extensions"],args=["--disable-extensions-except="+str(ext),"--load-extension="+str(ext)])
        try:
            worker=ctx.service_workers[0] if ctx.service_workers else ctx.wait_for_event("serviceworker")
            page=ctx.pages[0]
            visit(page,"/",".hero h1")
            grant_tester(page,password)
            expect(page.locator(".recordings")).to_be_visible()
            metrics=[]
            for width in WIDTHS:
                page.set_viewport_size({"width":width,"height":920})
                for scale in [1,1.25,1.5]:
                    worker.evaluate("async z=>{const [tab]=await chrome.tabs.query({active:true}); await chrome.tabs.setZoom(tab.id,z)}",scale)
                    page.wait_for_function("z=>Math.abs(devicePixelRatio-z)<.02",arg=scale)
                    for lang in ["da","en"]:
                        language(page,lang)
                        expect(page.locator(".hero h1")).to_be_visible()
                        page.evaluate("document.fonts.ready")
                        result=typography(page)
                        assert result["inside"] and not result["overflow"],(width,scale,lang,result)
                        if lang=="da":
                            assert [l["word"] for l in result["lines"]]==["Hvor","fodboldglæden","vinder"]
                            assert len({l["top"] for l in result["lines"]})==3
                        metrics.append(dict(width=width,language=lang,zoom=scale,cssViewport=result["viewport"],textWidth=result["width"]))
            (OUT/"typography.json").write_text(json.dumps(metrics,indent=2))
        finally: ctx.close()


def gallery(shots):
    comparisons={"one-upcoming":"homepage-with-pitch-fallback","all-events":"tournament-directory","event-detail":"commercial-tournament",
        "category-detail":"categories-and-availability","missing-checklist":"draft-publication-checklist","archive":"historical-results"}
    cards=[]
    for title,key,size,name in shots:
        old="../liga4/"+comparisons.get(key,"")+"-"+size.lower()+".png"
        before=f'<a href="{old}">Before</a> · ' if key in comparisons and (OUT/old).exists() else ""
        cards.append(f'<figure data-size="{size}"><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(title)}"></a>'
                     f'<figcaption>{html.escape(title)} · {size}</figcaption>{before}<a href="{name}">Open refinement</a></figure>')
    (OUT/"index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>LigaCup commercial refinement</title><style>body{font:16px system-ui;color:#17221d;background:#f5f6f2;margin:3vw}
h1{font-size:clamp(2rem,4vw,4rem);margin-bottom:0}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr));gap:1rem}
figure{margin:0;background:white;padding:12px;border:1px solid #cbd4cb}img{width:100%;height:230px;object-fit:cover;object-position:top}
button{padding:.7rem 1rem;margin:0 .4rem 1rem 0}figcaption{padding:.7rem 0;font-weight:650}button[aria-pressed=true]{background:#123326;color:white}a{color:#123326}</style>
<h1>LigaCup commercial refinement</h1><p>Local browser review with synthetic events, people and film. Linked before views come from the original LIGA4 review.</p>
<nav aria-label="Viewport"><button aria-pressed="true">All</button><button>Desktop</button><button>Mobile</button></nav><main>"""+
        "".join(cards)+"""</main><script>for(const b of document.querySelectorAll('button'))b.onclick=()=>{for(const t of document.querySelectorAll('button'))t.setAttribute('aria-pressed',String(t===b));for(const f of document.querySelectorAll('figure'))f.hidden=b.textContent!=='All'&&f.dataset.size!==b.textContent}</script></html>""",encoding="utf-8")


def check_video_controls(page, size, capture):
    hero = page.locator(".pitch-poster app-video-player")
    if size == "Desktop":
        toggle = hero.get_by_role("button")
        expect(toggle).to_have_accessible_name("Pause video")
        expect(toggle.locator("svg")).to_have_attribute("data-icon", "pause")
        page.mouse.move(0, 0)
        expect(toggle).to_have_css("opacity", "0")
        before = toggle.bounding_box()
        hero.hover(position={"x": 4, "y": 4})
        expect(toggle).to_have_css("opacity", "1")
        assert toggle.bounding_box() == before
        frame = hero.bounding_box()
        for axis, length in [("x", "width"), ("y", "height")]:
            gap = frame[axis] + frame[length] - before[axis] - before[length]
            assert 12 <= gap <= 20, (axis, gap)
        page.mouse.move(0, 0)
        page.locator(".hero a").focus()
        page.keyboard.press("Tab")
        expect(toggle).to_be_focused()
        expect(toggle).to_have_css("opacity", "1")
        page.keyboard.press("Space")
        expect(toggle).to_have_accessible_name("Play video")
        expect(toggle.locator("svg")).to_have_attribute("data-icon", "play")
        assert hero.locator("video").evaluate("v => v.paused && v.muted && v.loop")
        capture(page, "video", "Paused synthetic video hero", size)
        page.keyboard.press("Enter")
        expect(toggle).to_have_accessible_name("Pause video")
    else:
        expect(hero).to_have_count(0)
        # A touch tablet can display the autoplaying hero at its wider breakpoint.
        page.set_viewport_size({"width": 900, "height": 920})
        toggle = hero.get_by_role("button")
        expect(toggle).to_have_accessible_name("Pause video")
        expect(toggle).to_have_css("opacity", "1")
        tap_target = toggle.bounding_box()
        assert min(tap_target["width"], tap_target["height"]) >= 44
        toggle.tap()
        expect(toggle).to_have_accessible_name("Play video")
        page.set_viewport_size({"width": 390, "height": 920})
        expect(hero).to_have_count(0)

    recordings = page.locator(".recordings")
    for index, date in enumerate(["13 June 2026", "30 August 2026"]):
        figure = recordings.locator("figure").nth(index)
        player = figure.locator("app-video-player")
        toggle = player.get_by_role("button")
        video = player.locator("video")
        assert video.get_attribute("src") is None
        expect(toggle).to_have_accessible_name("Play video · " + date)
        player.scroll_into_view_if_needed()
        frame, button = player.bounding_box(), toggle.bounding_box()
        assert min(button["width"], button["height"]) >= 44
        for axis, length in [("x", "width"), ("y", "height")]:
            assert abs(frame[axis] + frame[length]/2 - button[axis] - button[length]/2) <= 1
        caption = figure.locator("figcaption").bounding_box()
        assert caption["y"] + caption["height"] <= frame["y"] + 1
        if size == "Desktop":
            page.mouse.move(0, 0)
            expect(toggle).to_have_css("opacity", "0")
            player.hover(position={"x": 4, "y": 4})
        expect(toggle).to_have_css("opacity", "1")
        if index == 0:
            capture(page, "experience", "On-demand experience films", size, recordings)
        if size == "Mobile":
            toggle.tap()
        else:
            toggle.click()
        expect(toggle).to_have_accessible_name("Pause video · " + date)
        expect(toggle.locator("svg")).to_have_attribute("data-icon", "pause")
        expect(video).to_have_js_property("controls", True)
        video.evaluate("v => v.pause()")
        expect(toggle).to_have_accessible_name("Play video · " + date)
        video.evaluate("async v => { await v.play(); v.currentTime = v.duration - 0.1; }")
        expect(video).to_have_js_property("ended", True)
        expect(toggle.locator("svg")).to_have_attribute("data-icon", "play")
        toggle.press("Enter")
        expect(toggle).to_have_accessible_name("Pause video · " + date)
        video.evaluate("v => v.pause()")

    page.emulate_media(reduced_motion="reduce")
    expect(hero).to_have_count(0)
    expect(recordings.locator("button").first).to_have_css("transition-property", "none")
    expect(recordings.locator("video").first).to_have_js_property("paused", True)


def review(pw,password,media):
    browser=pw.chromium.launch(channel="msedge",headless=True,args=["--disable-gpu"])
    public=browser.new_context()
    auth,_,_=base.seed(public,password,media,archive_team="Nordre Fodboldforenings Ungdomshold")
    shots=[]; errors=[]
    def capture(page,key,title,size,section=None):
        name=key+"-"+size.lower()+".png"
        if section: section.scroll_into_view_if_needed()
        page.screenshot(path=OUT/name,full_page=section is None,animations="disabled")
        shots.append((title,key,size,name))
    for width,size in [(1440,"Desktop"),(390,"Mobile")]:
        p=public.new_page(); p.set_viewport_size({"width":width,"height":900})
        visit(p,"/",".listing")
        language(p,"da")
        expect(p.locator(".listing")).to_have_count(1)
        assert p.locator(".listing").bounding_box()["width"] <= 433
        capture(p,"one-upcoming","One upcoming tournament · Danish homepage",size)
        language(p,"en")
        capture(p,"english-home","English homepage",size)
        p.close()
    more_events(public,auth)
    for width,size in [(1440,"Desktop"),(390,"Mobile")]:
        ctx=browser.new_context(viewport={"width":width,"height":920},has_touch=size=="Mobile",timezone_id="Europe/Copenhagen")
        p=ctx.new_page(); p.set_default_timeout(9000)
        p.on("pageerror",lambda e: errors.append(str(e)))
        visit(p,"/",".listing")
        language(p,"en")
        expect(p.locator(".listing")).to_have_count(3)
        expect(p.locator(".cover .pitch-art")).to_have_count(2)
        capture(p,"multiple-upcoming","Three upcoming tournaments",size)
        visit(p,"/staevner/oversigt",".listing")
        capture(p,"upcoming","Upcoming directory",size)
        p.locator(".periods button").get_by_text("All",exact=True).click()
        expect(p.locator(".listing")).to_have_count(5)
        assert p.locator(".results-only").first.bounding_box()["height"]<p.locator(".listing:not(.results-only)").first.bounding_box()["height"]
        capture(p,"all-events","Commercial and results-only events",size)
        p.locator(".periods button").get_by_text("Past tournaments").click()
        expect(p.locator(".listing")).to_have_count(1)
        capture(p,"past","Historical directory",size)
        p.locator(".periods button").get_by_text("In progress").click()
        expect(p.locator(".listing")).to_have_count(1)
        p.locator(".periods button").get_by_text("Upcoming").click()
        date=p.locator(".picker-input")
        date.click()
        expect(p.locator(".calendar")).to_be_visible()
        expect(p.locator(".calendar input[type=time]")).to_have_count(0)
        capture(p,"date-only","Date-only filter",size,date)
        p.locator(".calendar .today-button").click()
        expect(p.locator(".calendar")).to_have_count(0)
        def select(index,label):
            trigger=p.locator(".filters app-select .trigger").nth(index)
            trigger.click(); p.get_by_role("option",name=label,exact=True).click()
        select(0,"U9"); select(2,"8v8")
        expect(p.locator(".listing")).to_have_count(0)
        select(2,"5v5"); select(1,"Åben række"); select(3,"Open")
        p.get_by_role("searchbox").fill("Parkbanerne")
        expect(p.locator(".listing")).to_have_count(1)
        capture(p,"matching","Name, date and four matching category filters",size)
        p.locator(".filters").get_by_role("button",name="Clear filters").click()
        expect(p.locator(".listing")).to_have_count(3)
        visit(p,"/review-spring",".options")
        expect(p.locator(".options .availability")).to_have_text(["Open","Unavailable","Opens later","Closed"])
        capture(p,"event-detail","Commercial tournament",size)
        capture(p,"category-detail","Participation categories",size,p.locator(".options"))
        visit(p,"/review-archive","app-standings-table")
        expect(p.locator("[data-guide-target=tournament-status]")).to_have_text("Completed")
        capture(p,"archive","Historical tournament",size)
        scroller=p.locator("app-standings-table .scroll-x").first
        if size=="Mobile":
            scroller.scroll_into_view_if_needed()
            coords=scroller.bounding_box()
            finger=ctx.new_cdp_session(p)
            x=coords["x"]+coords["width"]-20; y=coords["y"]+min(80,coords["height"]/2)
            finger.send("Input.dispatchTouchEvent",{"type":"touchStart","touchPoints":[{"x":x,"y":y}]})
            for step in range(1,7):
                finger.send("Input.dispatchTouchEvent",{"type":"touchMove","touchPoints":[{"x":x-step*20,"y":y}]})
                p.wait_for_timeout(20)
            finger.send("Input.dispatchTouchEvent",{"type":"touchEnd","touchPoints":[]})
            assert scroller.evaluate("e=>e.scrollLeft>0 && document.documentElement.scrollWidth<=innerWidth+1")
            finger.detach()
            capture(p,"standings","Mobile standings scrolled to extra statistics",size,scroller)
        visit(p,"/review-live",".live-strip .match")
        expect(p.locator(".live-strip .status").first).to_have_text(re.compile(r"^\s*live\s*$",re.I))
        capture(p,"live","Live tournament",size)
        assert ctx.request.get(API+"/api/review-media/hero.mp4",headers={"Range":"bytes=0-31"}).status==403
        visit(p,"/",".listing"); grant_tester(p,password)
        expect(p.locator(".recordings")).to_be_visible()
        assert ctx.request.get(API+"/api/review-media/hero.mp4",headers={"Range":"bytes=0-31"}).status==206
        check_video_controls(p, size, capture)
        p.evaluate("a=>localStorage.setItem('ligacup.auth',JSON.stringify(a))",auth)
        visit(p,"/admin/org/members",".work-row")
        for lang in ["da","en"]:
            language(p,lang)
            row=p.locator(".work-row").filter(has_text="review-owner").first
            row.locator("button").first.click()
            role=row.get_by_role("combobox").first
            box=role.bounding_box()
            role.focus();role.press("Enter")
            panel=row.locator(".options");expect(panel).to_be_visible()
            p.wait_for_timeout(120)
            bounds=panel.bounding_box()
            assert bounds["width"]>=box["width"]+10 and bounds["x"]>=0 and bounds["x"]+bounds["width"]<=width+1,(lang,width,box,bounds)
            assert role.bounding_box()["width"]==box["width"]
            assert max(row.get_by_role("option").evaluate_all("els=>els.map(e=>e.getBoundingClientRect().height)"))<75
            capture(p,"role-"+lang,"Open member role selector · "+lang.upper(),size,role)
            role.press("ArrowDown");role.press("Escape");expect(role).to_be_focused()
        visit(p,"/admin/org/tournaments",".cup-list li")
        menu=p.locator(".cup-list app-action-menu").first
        menu.locator("summary").focus();menu.locator("summary").press("ArrowDown")
        expect(menu.locator(".items")).to_be_visible()
        assert not menu.locator(".items a[href]").all_text_contents().count("Administration")
        assert menu.locator(".danger").evaluate("e=>getComputedStyle(e).textAlign") in ("start","left")
        capture(p,"actions","Tournament actions",size,menu)
        p.keyboard.press("Escape"); expect(menu.locator("summary")).to_be_focused()
        visit(p,"/admin/tournaments/review-spring/settings","details.default-settings")
        content=p.locator(".work-content")
        content.focus(); expect(content).to_be_focused()
        assert content.evaluate("e=>getComputedStyle(e).outlineStyle")=="none"
        summary=p.locator("details.default-settings summary").first
        summary.focus();summary.press("Enter");summary.press("Enter")
        expect(summary).to_be_focused()
        assert summary.evaluate("e=>getComputedStyle(e).outlineStyle")!="none"
        capture(p,"settings","Tournament settings and keyboard focus",size)
        visit(p,"/admin/tournaments/review-draft/commercial",".checklist")
        publish=p.get_by_role("button",name="Publish",exact=True)
        expect(publish).to_be_disabled()
        capture(p,"missing-checklist","Publication requirements missing",size)
        p.get_by_label("Results only",exact=True).check()
        expect(publish).to_be_enabled()
        p.get_by_label("Results only",exact=True).uncheck()
        p.locator(".section-choice .trigger").click()
        p.get_by_role("option",name="Private preview",exact=True).click()
        capture(p,"preview","Private draft preview",size)
        visit(p,"/admin/tournaments/review-spring/commercial",".checklist")
        expect(p.locator(".checklist").get_by_role("button",name="Missing")).to_have_count(0)
        capture(p,"ready-checklist","All commercial requirements complete",size)
        # Navigate using the workspace section control/link, then return to settings.
        if size=="Desktop":
            settings=p.locator('a[href$="/review-spring/settings"]').first
            settings.focus(); settings.press("Enter")
            expect(p.locator("details.default-settings")).to_be_visible()
            assert p.locator(".work-content").evaluate("e=>getComputedStyle(e).outlineStyle")=="none"
        ctx.close()
    # Exercise the shared searchable variant without adding artificial entries to the gallery.
    page=public.new_page()
    values=public.request.get(API+"/api/listings").json()
    event=next(e for e in values if e["slug"]=="review-spring")
    event["offerings"]=[dict(event["offerings"][0],id=n+1,age="Category "+str(n)) for n in range(25)]
    page.route("**/api/listings",lambda route:route.fulfill(json=[event]))
    visit(page,"/staevner/oversigt",".filters")
    trigger=page.locator(".filters app-select .trigger").first
    trigger.click()
    search=page.locator("app-select .options input[type=search]"); expect(search).to_be_focused()
    assert search.locator("..").evaluate("e=>e.scrollHeight>e.clientHeight")
    search.fill("Category 23"); search.press("Enter"); expect(trigger).to_contain_text("Category 23")
    trigger.click();page.locator("h1").click();expect(trigger).to_have_attribute("aria-expanded","false")
    page.close()
    assert not errors,errors
    zoom_matrix(pw,password)
    gallery(shots)
    browser.close()
    print(f"{len(shots)} synthetic browser captures. All interaction checks and 42 real browser zoom/language/width combinations passed.",flush=True)


def private_review(pw,password,synthetic):
    browser=pw.chromium.launch(channel="msedge",headless=False,args=["--no-first-run","--disable-background-networking","--disable-gpu"])
    ctx=browser.new_context(viewport={"width":1280,"height":850},service_workers="block")
    ctx.route("**/*",lambda route: route.continue_() if urlparse(route.request.url).hostname=="127.0.0.1" else route.abort())
    base.seed(ctx,password,synthetic)
    p=ctx.new_page()
    visit(p,"/",".listing")
    assert ctx.request.get(API+"/api/review-media/hero.mp4",headers={"Range":"bytes=0-15"}).status==403
    grant_tester(p,password)
    expect(p.locator(".recordings button")).to_have_count(2)
    for film in ["june","august","hero"]:
        r=ctx.request.get(API+f"/api/review-media/{film}.mp4",headers={"Range":"bytes=0-15"})
        assert r.status==206 and len(r.body())==16 and "no-store" in r.headers["cache-control"]
    for clip in ["june","august"]:
        control = p.locator(f'.recordings button[aria-controls="{clip}-video"]')
        control.click()
        expect(control).to_have_accessible_name(re.compile("^Sæt video på pause"))
        p.wait_for_function("clip=>[...document.querySelectorAll('.recordings video')].some(v=>v.src.endsWith(clip+'.mp4') && v.readyState>=2)",arg=clip)
        control.click()
        expect(control).to_have_accessible_name(re.compile("^Afspil video"))
    p.reload(); expect(p.locator(".hero-video")).to_be_visible()
    p.locator(".hero-video").evaluate("v=>v.play()")
    p.get_by_role("button",name="Sæt video på pause").click()
    assert p.locator(".hero-video").evaluate("v=>v.paused && v.muted && v.loop")
    p.emulate_media(reduced_motion="reduce");expect(p.locator(".hero-video")).to_have_count(0)
    p.emulate_media(reduced_motion="no-preference")
    p.locator(".hero-video").evaluate("v=>v.play()")
    print("PRIVATE LOCAL PREVIEW READY. Authorized footage verified. Close the Edge window to stop the session.",flush=True)
    try: p.wait_for_event("close",timeout=0)
    except Exception:
        if browser.is_connected(): raise
    finally: browser.close()


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--private-media",type=Path,help="Owner-authorized private-media folder. Opens an interactive local preview without captures.")
    args=parser.parse_args()
    if args.private_media:
        base.WEB = WEB = "http://127.0.0.1:42105"
        base.API = API = "http://127.0.0.1:52105"
    base.main(private_review if args.private_media else review, args.private_media)
