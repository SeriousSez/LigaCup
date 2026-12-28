"""Capture the implemented Angular UI against disposable loopback SQLite and synthetic media."""
import functools
import hashlib
import html
import json
import runpy
import os
import secrets
import shutil
import socket
import ssl
import subprocess
import tempfile
import threading
import time
from contextlib import ExitStack
from datetime import datetime, timedelta, timezone
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.request import urlopen

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "artifacts/liga4"
WEB = "http://127.0.0.1:42104"
API = "http://127.0.0.1:52104"


class Spa(SimpleHTTPRequestHandler):
    def do_GET(self):
        file = Path(self.translate_path(self.path.split("?")[0]))
        if file.is_file() and file.suffix == ".js":
            # Use the dedicated API port in the served development bundle only.
            body = file.read_bytes().replace(b"window.location.hostname}:5099", ("window.location.hostname}:"+API.rsplit(":",1)[1]).encode())
            self.send_response(200)
            self.send_header("Content-Type","text/javascript")
            self.send_header("Content-Length",str(len(body)))
            self.end_headers()
            try: self.wfile.write(body)
            except (ConnectionAbortedError, ConnectionResetError, BrokenPipeError, ssl.SSLEOFError): pass
            return
        if not file.is_file():
            self.path = "/index.html"
        try:
            super().do_GET()
        except (ConnectionAbortedError, ConnectionResetError, BrokenPipeError, ssl.SSLEOFError):
            pass

    def log_message(self, *_):
        pass


def media_fixtures(root):
    originals = root.parent/"synthetic-sources"
    originals.mkdir()
    for name, colour in [("june", "0x628867"), ("august", "0x547495")]:
        # A clearly synthetic overhead pitch, with a moving marker. No participant images or sound.
        scene = (f"color={colour}:s=640x360:r=24:d=6,drawbox=x=36:y=32:w=568:h=296:c=white:t=2,"
                 "drawbox=x=319:y=32:w=2:h=296:c=white:t=fill,drawbox=x=36:y=112:w=65:h=136:c=white:t=2,"
                 "drawbox=x=539:y=112:w=65:h=136:c=white:t=2[base];color=0xc6fa57:s=16x16:r=24:d=6[ball];"
                 "[base][ball]overlay=x='120+50*t':y='160+35*sin(t)'")
        subprocess.run(["ffmpeg","-v","error","-f","lavfi","-i",scene,"-an","-c:v","libx264","-pix_fmt","yuv420p",
                        "-movflags","+faststart",str(originals/(name+".mp4"))],check=True)
    encode = runpy.run_path(str(ROOT/"scripts/prepare-review-media.py"))["encode"]
    encode(originals/"june.mp4", originals/"august.mp4", 0, 0, root)


def seed(browser, password, media, archive_team="Nord"):
    api = browser.request
    def call(method, path, body=None, headers=None):
        response = api.fetch(API+path, method=method, data=body, headers=headers or {})
        assert response.ok,(method,path,response.status,response.text()[:300])
        return response.json() if response.body() else None
    auth = call("POST","/api/auth/login",{"username":"review-owner","password":password})
    headers={"Authorization":"Bearer "+auth["token"]}
    def post(path, body):
        return call("POST",path,body,headers)
    def get(path):
        return call("GET",path,headers=headers)
    general = post("/api/admin/organization/contacts",dict(email="office@example.test",label="Review office",purpose="General",active=True,isPublic=True,primaryPublic=True,verified=True,tournamentEligible=True,tournamentDefault=True))
    specific = post("/api/admin/organization/contacts",dict(email="teams@example.test",label="Tournament desk",purpose="Tournament",active=True,isPublic=False,verified=True,tournamentEligible=True,tournamentDefault=False))
    post("/api/admin/organization/contacts",dict(email="operations@example.test",purpose="Operational",active=True))
    now=datetime.now(timezone.utc)
    def cup(slug,name,days):
        post("/api/admin/tournaments",dict(slug=slug,name=name,tournamentDateUtc=(now+timedelta(days=days)).isoformat(),season=now.year,
             format="League",status="Completed" if days<0 else "InProgress" if days==0 else "Draft",periodCount=1,periodDurationMinutes=10,groupRounds=1,
             pointsForWin=3,pointsForDraw=1,rules="<p>Review rules · 10-minute matches.</p>"))
        return get("/api/admin/tournaments/"+slug)["tournament"]["id"]
    event=cup("review-spring","Forårscup",65)
    past=cup("review-archive","Efterårscup", -45)
    draft=cup("review-draft","Sommercup",128)
    def entry(name,age,fmt,fee,capacity,competition,**kwargs):
        return dict(id=0,name=name,age=age,level="Åben række",playingFormat=fmt,feeMinor=fee,currency="DKK",capacity=capacity,
                    active=True,competitionId=competition,sortOrder=int(age[1:]),**kwargs)
    offerings=[entry("U9 · Femmands","U9","5v5",35000,12,event),entry("U10 · Femmands","U10","5v5",40000,0,None),
               entry("U11 · Ottemands","U11","8v8",47500,16,None,opensUtc=(now+timedelta(days=7)).isoformat()),
               entry("U12 · Ottemands","U12","8v8",50000,16,None,manuallyClosed=True)]
    cover_url = None
    if media is not None:
        from urllib.parse import urlparse
        cover = api.post(f"{API}/api/admin/tournaments/{event}/rules/images", headers=headers,
                         multipart={"file":{"name":"pitch.jpg","mimeType":"image/jpeg","buffer":(media/"june.jpg").read_bytes()}})
        assert cover.ok
        cover_url = urlparse(cover.json()["url"]).path
    body=dict(version=0,publication="Published",resultsOnly=False,summary="En stævnedag med fire rækker for ungdomshold.",
              details="Find jeres række, sammenlign deltagergebyret, og se de praktiske oplysninger før kampdagen.",
              venue="Parkbanerne",address="Prøvevej 12",coverUrl=cover_url,
              offerings=offerings,contactIds=[specific["id"]],closesUtc=(now+timedelta(days=50)).isoformat())
    post(f"/api/admin/commercial/{event}",body)
    post(f"/api/admin/commercial/{past}",dict(version=0,publication="Published",resultsOnly=True,offerings=[],contactIds=[]))
    for name in [archive_team,"Syd","Vest"]:
        post(f"/api/admin/tournaments/{past}/teams",dict(name=name,sortOrder=0))
    post(f"/api/admin/tournaments/{past}/fixtures",dict(includeGroupStage=True,includeKnockoutStage=False,replaceExisting=False))
    match=get("/api/tournaments/review-archive")["matches"][0]
    post(f"/api/live/matches/{match['id']}/score/home/1",None)
    r=api.put(f"{API}/api/live/matches/{match['id']}/status",headers=headers,data={"status":"Finished"})
    assert r.ok
    post(f"/api/admin/commercial/{draft}",dict(body,publication="Draft",coverUrl=None,venue=None,contactIds=[general["id"]],offerings=[]))
    live=cup("review-live","Kampdag",0)
    post(f"/api/admin/commercial/{live}",dict(version=0,publication="Published",resultsOnly=True,offerings=[],contactIds=[]))
    for name in ["Øst","Vest"]:
        post(f"/api/admin/tournaments/{live}/teams",dict(name=name,sortOrder=0))
    post(f"/api/admin/tournaments/{live}/fixtures",dict(includeGroupStage=True,includeKnockoutStage=False,replaceExisting=False))
    live_match=get("/api/tournaments/review-live")["matches"][0]["id"]
    call("PUT",f"/api/live/matches/{live_match}/status",{"status":"Live"},headers)
    return auth,match["id"],live_match


def gallery(shots):
    cards="".join(f'<figure data-size="{size}"><a href="{name}"><img loading="lazy" src="{name}" alt="{html.escape(title)} at {size} width"></a><figcaption>{html.escape(title)} · {size}</figcaption></figure>' for title,size,name in shots)
    (OUT/"index.html").write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>LIGA4 local review</title>
<style>body{font:16px system-ui;color:#17221d;background:#f5f6f2;margin:3vw}h1{font-size:clamp(2rem,4vw,4rem)}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr));gap:1rem}figure{margin:0;background:white;padding:12px}img{width:100%;height:230px;object-fit:cover;object-position:top}button{padding:.7rem 1rem;margin:0 .4rem 1rem 0}figcaption{padding:.7rem 0}button[aria-pressed=true]{background:#123326;color:white}</style>
<h1>LIGA4 owner review</h1><p>Local Angular captures with synthetic tournament, contact and video fixtures. Open a capture to inspect the full page.</p>
<nav aria-label="Viewport"><button aria-pressed="true">All</button><button>Desktop</button><button>Mobile</button></nav><main>"""+cards+"""</main><script>for(const b of document.querySelectorAll('button'))b.onclick=()=>{for(const t of document.querySelectorAll('button'))t.setAttribute('aria-pressed',String(t===b));for(const f of document.querySelectorAll('figure'))f.hidden=b.textContent!=='All'&&f.dataset.size!==b.textContent}</script></html>""",encoding="utf-8")


def review(pw, password, media):
    browser=pw.chromium.launch(channel="msedge",headless=True,args=["--disable-gpu"])
    shots=[]
    errors=[]
    public=browser.new_context()
    for width,size in [(1440,"Desktop"),(390,"Mobile")]:
        empty=public.new_page()
        empty.set_viewport_size({"width":width,"height":920})
        empty.goto(WEB+"/staevner/oversigt")
        expect(empty.locator(".empty")).to_be_visible()
        name="empty-directory-"+size.lower()+".png"
        empty.screenshot(path=OUT/name,full_page=True)
        shots.append(("Empty directory",size,name))
        empty.close()
    auth,match,live_match=seed(public,password,media)
    for width,size in [(1440,"Desktop"),(390,"Mobile")]:
        ctx=browser.new_context(viewport={"width":width,"height":920},has_touch=width<500)
        page=ctx.new_page()
        page.on("pageerror",lambda e: errors.append(str(e)))
        page.set_default_timeout(10000)
        page.goto(WEB)
        page.evaluate("localStorage.setItem('ligacup.language','en');localStorage.setItem('ligacup-guide-hint-dismissed','true')")
        def visit(path,selector):
            page.goto(WEB+path)
            expect(page.locator(selector).first).to_be_visible()
        def section(label):
            page.locator(".section-choice .trigger").click()
            page.get_by_role("option",name=label,exact=True).click()
        def shot(title, target=None):
            name=title.lower().replace(" ","-")+"-"+size.lower()+".png"
            if target:
                target.scroll_into_view_if_needed()
            page.screenshot(path=OUT/name,full_page=target is None,animations="disabled")
            shots.append((title,size,name))
        visit("/",".listing")
        shot("Homepage with pitch fallback")
        visit("/staevner/oversigt",".listing")
        shot("Tournament directory")
        search=page.get_by_role("searchbox")
        search.fill("Parkbanerne")
        expect(page.locator(".listing")).to_have_count(1)
        shot("Filtered tournament directory")
        search.fill("absent")
        expect(page.locator(".empty")).to_be_visible()
        shot("No matching tournaments")
        visit("/review-spring","app-listing-detail")
        shot("Commercial tournament")
        shot("Categories and availability",page.locator(".options"))
        expect(page.locator(".options .availability")).to_have_text(["12 places available","Unavailable","Opens later","Closed"])
        assert "operations@example.test" not in page.content()
        expect(page.locator('link[rel=canonical]')).to_have_attribute("href",WEB+"/review-spring")
        visit("/review-archive","app-standings-table")
        shot("Historical results")
        visit(f"/review-archive/matches/{match}","app-match-detail h1")
        shot("Match detail")
        visit("/review-live","app-standings-table")
        shot("Live tournament")
        visit(f"/review-live/matches/{live_match}","app-match-detail h1")
        shot("Live match")
        assert ctx.request.get(API+"/api/review-media/hero.mp4",headers={"Range":"bytes=0-31"}).status==403
        visit("/",".listing")
        status=page.evaluate("""async ([url,password])=>(await fetch(url,{method:'POST',credentials:'include',headers:{'Content-Type':'application/x-www-form-urlencoded'},body:new URLSearchParams({password}).toString()})).status""",[API+"/staging-access",password])
        assert status==204,status
        r=ctx.request.get(API+"/api/review-media/hero.mp4",headers={"Range":"bytes=0-31"})
        assert r.status==206 and len(r.body())==32 and r.headers["cache-control"]=="private, no-store"
        requested=[]
        page.on("request",lambda r: requested.append(r.url))
        visit("/",".recordings")
        assert not any(u.endswith(("june.mp4","august.mp4")) for u in requested)
        if width>700:
            page.locator(".hero-video").evaluate("v=>v.play()")
            page.get_by_role("button",name="Pause video").click()
            page.wait_for_function("document.querySelector('.hero-video')?.paused && document.querySelector('.hero-video').muted && document.querySelector('.hero-video').loop")
            shot("Synthetic hero video")
        else:
            assert not page.locator(".hero-video").count()
        shot("Experience recordings",page.locator(".recordings"))
        page.locator(".recordings button").first.click()
        page.locator(".recordings video").first.evaluate("v=>v.play()")
        page.wait_for_function("document.querySelector('.recordings video')?.readyState>=2")
        page.emulate_media(reduced_motion="reduce")
        expect(page.locator(".hero-video")).to_have_count(0)
        page.evaluate("(auth)=>localStorage.setItem('ligacup.auth',JSON.stringify(auth))",auth)
        visit("/admin/tournaments/review-draft/commercial",".section-choice .trigger")
        expect(page.get_by_text("Publication checklist",exact=True)).to_be_visible()
        shot("Draft publication checklist")
        section("Private preview")
        shot("Private draft preview")
        visit("/admin/tournaments/review-spring/commercial",".section-choice .trigger")
        shot("Publication management")
        for key,title in [("Public presentation","Commercial settings"),("Participation categories","Participation offering management"),
                          ("Registration window","Registration configuration"),("Enquiry contacts","Tournament contact assignment")]:
            section(key)
            if key=="Participation categories": page.locator("details.offer summary").first.click()
            shot(title)
        visit("/admin/org/contacts",".contact")
        page.locator(".contact button").first.click()
        shot("Organization contact emails")
        if size == "Desktop":
            # Exercise commercial editing, server-side checklist, publication and withdrawal through the workspace.
            visit("/admin/tournaments/review-draft/commercial",".section-choice .trigger")
            section("Public presentation")
            page.get_by_label("Public title",exact=True).fill("Sommercup review")
            page.get_by_role("button",name="Save changes",exact=True).click()
            expect(page.locator("app-status-toast [role=status]")).to_be_visible()
            section("Publication")
            page.get_by_label("Results only",exact=True).check()
            page.get_by_role("button",name="Publish",exact=True).click()
            dialog=page.get_by_role("alertdialog")
            expect(dialog).to_be_visible()
            dialog.locator(".confirm-action").click()
            expect(page.get_by_role("button",name="Unpublish",exact=True)).to_be_visible()
            assert ctx.request.get(API+"/api/listings/review-draft").json()["title"]=="Sommercup review"
            page.get_by_role("button",name="Unpublish",exact=True).click()
            dialog.locator(".confirm-action").click()
            expect(page.get_by_role("button",name="Publish",exact=True)).to_be_visible()
            assert ctx.request.get(API+"/api/listings/review-draft").status==404
            # Restore the synthetic draft for the independent mobile captures.
            admin_headers={"Authorization":"Bearer "+auth["token"]}
            tournament=ctx.request.get(API+"/api/admin/tournaments/review-draft",headers=admin_headers).json()["tournament"]
            edit_url=API+"/api/admin/commercial/"+str(tournament["id"])
            state=ctx.request.get(edit_url,headers=admin_headers).json()
            state.update(publication="Draft",resultsOnly=False,publicTitle=None)
            assert ctx.request.post(edit_url,data=state,headers=admin_headers).ok
        ctx.close()
    # Touch widths, intermediate desktop sizes, keyboard navigation and page overflow.
    page=public.new_page()
    for width in [360,390,768,1024,1440,1920]:
        page.set_viewport_size({"width":width,"height":900})
        for path,selector in [("/",".listing"),("/staevner/oversigt",".listing"),("/review-spring",".options")]:
            page.goto(WEB+path)
            expect(page.locator(selector).first).to_be_visible()
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth+1"),(path,width)
            if path == "/staevner/oversigt":
                field=page.get_by_role("combobox").first
                field.focus()
                field.press("Enter")
                expect(field).to_have_attribute("aria-expanded","true")
                field.press("Escape")
                expect(field).to_be_focused()
            page.keyboard.press("Tab")
            assert page.evaluate("document.activeElement !== document.body")
    assert not errors,errors
    gallery(shots)
    print(f"{len(shots)} browser captures. Six responsive widths. Anonymous denial, authenticated byte ranges, playback, pause, reduced motion and private preview passed.")
    browser.close()


def main(review_session=review, private_root=None, *, with_media=True, account_review=False, stripe_test=None,
         vipps_test=None, web_tls=None, restart_review=False):
    dist=Path(os.environ.get("LIGACUP_REVIEW_WEB_DIST",OUT/"browser-build/browser"))
    assert (dist/"index.html").exists()
    with tempfile.TemporaryDirectory() as work, ExitStack() as cleanup:
        work=Path(work)
        media = work/"private-media" if with_media else None
        if media is not None:
            media_fixtures(media)
        site=work/"site"
        site.mkdir()
        with socket.socket() as check: check.bind(("127.0.0.1",int(API.rsplit(":",1)[1])))
        web=ThreadingHTTPServer(("127.0.0.1",int(WEB.rsplit(":",1)[1])),functools.partial(Spa,directory=str(dist)))
        cleanup.callback(web.server_close)
        if web_tls is not None:
            web.socket = web_tls.wrap_socket(web.socket, server_side=True)
        threading.Thread(target=web.serve_forever,daemon=True).start()
        cleanup.callback(web.shutdown)
        password=secrets.token_hex(20)
        env=dict(os.environ,ASPNETCORE_ENVIRONMENT="Development",DOTNET_ENVIRONMENT="Development",ASPNETCORE_URLS=API,Cors__AllowedOrigins__0=WEB,
                 Logging__LogLevel__Default="Warning",Database__Provider="Sqlite",ConnectionStrings__LigaCupSqlite="Data Source="+str(work/"review.db"),
                 Bootstrap__OwnerUserId="1",Bootstrap__PlatformAdminUserId="1",Admin__Username="review-owner",Admin__Password=password,
                 ReviewMedia__Root=str(private_root or media or ""),ReviewMedia__SyntheticLocalReview="false" if private_root else "true",
                 ReviewMedia__PrivateLocalReview="true" if private_root else "false",StagingAccess__PasswordHash=hashlib.sha256(password.encode()).hexdigest())
        log_path = (work if private_root else OUT)/"browser-api.log"
        if stripe_test is not None or vipps_test is not None:
            # Only the disposable API receives these values. The browser never inherits them.
            env.update(Logging__LogLevel__Default="None", Jwt__Key=secrets.token_hex(32))
            if stripe_test is not None:
                env["Payments__StripeTest"] = stripe_test
            elif vipps_test:
                env["Payments__VippsTest"] = vipps_test
            log_path = Path(os.devnull)
        with log_path.open("w") as log:
            api_dll=Path(os.environ.get("LIGACUP_REVIEW_API_DLL",ROOT/"LigaCup.API/bin/Release/net10.0/LigaCup.API.dll"))
            if private_root:
                # The owner can leave the window open while the developer rebuilds the checkout.
                shutil.copytree(api_dll.parent,work/"runtime")
                api_dll=work/"runtime"/api_dll.name
            process = None

            def stop_api():
                if process is not None and process.poll() is None:
                    process.terminate()
                    process.wait(timeout=10)

            def start_api():
                nonlocal process
                stop_api()
                process=subprocess.Popen(["dotnet",api_dll],cwd=site,env=env,stdout=log,stderr=log)
                for _ in range(120):
                    if process.poll() is not None: raise RuntimeError("Review API stopped")
                    try:
                        if urlopen(API+"/api/health",timeout=1).status==200: break
                    except OSError: time.sleep(.15)
                else: raise RuntimeError("Review API did not become ready")
            try:
                start_api()
                with sync_playwright() as pw:
                    if stripe_test is not None or vipps_test is not None or restart_review:
                        review_session(pw, password, site, start_api)
                    else:
                        review_session(pw,password,site if account_review else media)
            finally:
                stop_api()


if __name__=="__main__":
    main()
