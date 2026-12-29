"""Replay packaged startup under synthetic origins. No browser request leaves the fixture."""
from pathlib import Path
import importlib.util
import mimetypes
import sys
import time
from urllib.parse import urlsplit, quote
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('accounts',Path(__file__).with_name('review-polish1.py'))
review = importlib.util.module_from_spec(spec)
spec.loader.exec_module(review)
base = review.base
base.WEB,base.API = 'http://127.0.0.1:42782','http://127.0.0.1:52782'
base.OUT = review.out/'recovery'
base.OUT.mkdir(exist_ok=True)
sys.path.insert(0,str(base.ROOT/'scripts/release'))
import bundle
import maintenance
from registration_rehearsal import HISTORY
from transport import Target

target = Target('Staging')
web = 'https://'+target.host
api = 'https://'+target.api
release = 'a'*40+'-1-1'
contract = 'b'*64
dist = review.out/'production/browser'
html = bundle.embed_crest((dist/'index.html').read_text(encoding='utf-8'),dist/'assets/liga-cup-logo.png')
entry = html.replace('__LIGACUP_WEB_RELEASE__',release).replace('<head>',f'<head><meta name="ligacup-contract" content="{contract}">')
holding = maintenance.standalone(release)
login = Path('scripts/release/staging-login.aspx').read_text(encoding='utf-8-sig').split('</script>',1)[1]
qr = '/t/1?category=1#fixtures'
proof = 'A'*64
headers = {'Access-Control-Allow-Origin':web,'Access-Control-Allow-Credentials':'true',
           'Access-Control-Allow-Headers':'x-ligacup-contract,content-type','Cache-Control':'no-store'}


def run(pw,password,site):
    with pw.chromium.launch(channel='msedge',args=['--disable-gpu','--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1']) as browser:
        print(browser.version)
        ctx = browser.new_context(viewport=dict(width=1366,height=768),service_workers='block',reduced_motion='reduce')
        base.seed(ctx,password,None)
        mode = 'normal'
        gated = True
        api_gate = True
        checks, documents, writes, leaks = [], [], [], []
        pending = []
        def serve(route):
            nonlocal gated,api_gate
            req = route.request
            url = urlsplit(req.url)
            path = url.path
            if proof in req.url or proof in str(req.headers): leaks.append('request')
            if req.method=='OPTIONS': return route.fulfill(status=204,headers=headers)
            if req.method not in ('GET','HEAD') and path not in ('/staging-login.aspx','/staging-access','/hubs/live/negotiate'):
                writes.append(path)
            if url.netloc==target.api:
                if path=='/staging-access':
                    api_gate=True
                    return route.fulfill(status=204,headers=headers)
                if path=='/api/ready':
                    assert req.headers.get('x-ligacup-contract')==contract
                    if not api_gate: return route.fulfill(status=403,headers=headers)
                    if mode=='incompatible': return route.fulfill(status=412,headers=headers)
                    if mode=='api': return route.fulfill(status=503,headers=headers)
                    if mode=='invalid': return route.fulfill(json={'status':'ok'},headers=headers)
                    # A compatible API-only revision need not equal the web release.
                    return route.fulfill(json=dict(release='c'*40+'-2-1',environment='Staging',migration=HISTORY[-1]),headers=headers)
                if req.method=='GET' and path.startswith('/api/'):
                    local=ctx.request.get(base.API+path+('?' + url.query if url.query else ''),max_redirects=0)
                    return route.fulfill(body=local.body(),status=local.status,content_type='application/json',headers=headers)
                return route.fulfill(status=503,headers=headers)
            if url.netloc!=target.host:
                leaks.append('unexpected origin')
                return route.abort()
            if path=='/staging-login.aspx':
                if req.method=='POST':
                    gated=True
                    return route.fulfill(status=200,body='')
                return route.fulfill(body=login,content_type='text/html; charset=utf-8')
            if not gated:
                # Playwright does not intercept the second hop of a real 302. Keep DNS
                # blocked and model Forms Authentication's fixed redirect locally.
                destination='/staging-login.aspx?ReturnUrl='+quote(path,safe='')
                return route.fulfill(body=f'<script>location.replace("{destination}")</script>',content_type='text/html')
            if path=='/'+maintenance.PAGE:
                checks.append(time.monotonic())
                if mode in ('planned','bridge','checking'):
                    if mode=='checking':
                        pending.append(route)
                        return
                    return route.fulfill(status=503,body=holding if req.method=='GET' else b'',
                        headers={'X-LigaCup-Maintenance':'planned','Retry-After':'30','Cache-Control':'no-store'},
                        content_type='text/html; charset=utf-8')
                return route.fulfill(status=200,content_type='text/html')
            if path=='/runtime-config.json':
                if mode=='configuration': return route.fulfill(status=404)
                return route.fulfill(json=dict(release='bad' if mode=='wrong' else release,apiBaseUrl=api))
            if req.is_navigation_request() or path=='/index.html':
                if req.is_navigation_request(): documents.append(mode)
                return route.fulfill(body=holding if mode=='bridge' else entry,content_type='text/html; charset=utf-8')
            file = dist/path[1:]
            if dist.resolve() not in file.resolve().parents or not file.is_file(): return route.fulfill(status=404)
            if mode=='planned' or (mode=='missing' and path.startswith('/main-')): return route.fulfill(status=404)
            return route.fulfill(body=file.read_bytes(),content_type='text/javascript' if path.endswith('.js') else mimetypes.guess_type(path)[0] or 'application/octet-stream')
        ctx.route('**/*',serve)
        ctx.add_init_script("""if (location.pathname==='/staging-login.aspx') {
          const send=window.fetch;
          window.fetch=async (url,options)=>{
            const response=await send(url,options);
            if(url==='/staging-login.aspx' && options.method==='POST' && response.ok)
              return {ok:true,redirected:true,url:location.origin+'/'};
            return response;
          };
        }""")
        ctx.route_web_socket('**/*',lambda socket:socket.close())
        p = ctx.new_page()
        # Make actual Angular dependency initialization fail twice. The inline
        # recovery language preference and loop breaker still use real storage.
        p.add_init_script("""if (sessionStorage.getItem('failBoot')) {
          const read=Storage.prototype.getItem;
          Storage.prototype.getItem=function(key) {
            if(key==='ligacup.auth') throw Error('Synthetic unavailable session store');
            return read.call(this,key);
          }
        }""")
        p.set_default_timeout(12000)
        p.on('console',lambda msg:leaks.append('console') if proof in msg.text else None)
        screen=p.locator('#recovery')
        retry=screen.locator('#retry')
        def visit(state, path=qr):
            nonlocal mode
            mode=state
            p.goto('about:blank')
            p.goto(web+path,wait_until='domcontentloaded')
        def state(value):
            expect(screen).to_have_attribute('data-state',value,timeout=10000)
            expect(retry).to_be_enabled()
            assert not p.locator('app-root [data-guide-header]').count()
        def returned():
            expect(p.locator('[data-guide-target=public-page]')).to_be_visible(timeout=16000)
            assert p.url==web+qr and not screen.count()
        visit('normal')
        returned()
        print('Normal QR route passed')
        visit('bridge')
        state('planned')
        assert not p.locator('script[src],link').count() and screen.locator('img').evaluate('e=>e.naturalWidth>0')
        for w,h in review.sizes:
            p.set_viewport_size(dict(width=w,height=h))
            assert p.evaluate('document.documentElement.scrollWidth<=innerWidth && document.documentElement.scrollHeight<=innerHeight'),(w,h)
            if w==390: review.shot(p,'maintenance-mobile')
        p.set_viewport_size(dict(width=1366,height=768))
        review.shot(p,'maintenance-da')
        p.keyboard.press('Tab')
        expect(retry).to_be_focused()
        assert retry.evaluate("e=>getComputedStyle(e).outlineStyle!=='none'")
        screen.locator('[lang=en]').click()
        expect(p.locator('html')).to_have_attribute('lang','en')
        expect(retry).to_have_accessible_name('Try again')
        review.shot(p,'maintenance-en')
        mode='checking'
        retry.click()
        expect(retry).to_be_disabled()
        review.shot(p,'checking')
        pending.pop().fulfill(status=503,headers={'X-LigaCup-Maintenance':'planned'},body='')
        state('planned')
        screen.locator('[lang=da]').click()
        visit('planned')
        state('planned')
        assert not writes,writes
        mode='normal'
        p.evaluate("dispatchEvent(new Event('online'))")
        returned()
        review.shot(p,'returned')
        print('Standalone, missing bundles, unavailable API, six sizes, keyboard, language and QR return passed')
        for scenario,cause in [('configuration','configuration'),('wrong','configuration'),('missing','assets'),
                               ('incompatible','incompatible'),('invalid','api'),('api','api'),('startup','startup')]:
            if scenario=='startup': p.evaluate("sessionStorage.setItem('failBoot','1')")
            visit(scenario)
            state(cause)
            if scenario in ('startup','api'): review.shot(p,scenario)
            if scenario!='startup':
                count=len(documents)
                retry.click()
                state(cause)
                assert len(documents)==count
        # A second failure after an automatic reload must require deliberate retry.
        count=len(documents)
        with p.expect_navigation(wait_until='domcontentloaded'):
            p.evaluate("dispatchEvent(new Event('online'))")
        state('startup')
        p.evaluate("dispatchEvent(new Event('online'))")
        p.wait_for_timeout(350)
        assert len(documents)==count+1
        p.evaluate("sessionStorage.removeItem('failBoot')")
        mode='normal'
        retry.click()
        returned()
        print('Configuration, assets, incompatible API, invalid 200, API outage and repeated failure passed')
        visit('api')
        state('api')
        ctx.set_offline(True)
        state('offline')
        mode='normal'
        ctx.set_offline(False)
        returned()
        visit('bridge')
        state('planned')
        p.clock.install()
        count=len(checks)
        p.evaluate("Object.defineProperty(document,'hidden',{value:true,configurable:true});document.dispatchEvent(new Event('visibilitychange'))")
        p.clock.fast_forward(61000)
        assert len(checks)==count
        p.evaluate("delete document.hidden;document.dispatchEvent(new Event('visibilitychange'))")
        p.wait_for_timeout(250)
        assert len(checks)==count+1
        p.clock.fast_forward(29000)
        assert len(checks)==count+1
        p.clock.fast_forward(2000)
        p.wait_for_timeout(250)
        assert len(checks)==count+2
        print('Offline, visible and hidden, and backoff passed')
        for fresh in (True,False):
            gated=not fresh
            api_gate=False
            visit('planned' if fresh else 'normal','/t/1')
            expect(p.locator('form')).to_be_visible()
            assert not screen.count()
            p.locator('input').fill('local-only')
            p.locator('form button').click()
            if fresh:
                state('planned')
                mode='normal'
                retry.click()
            expect(p.locator('[data-guide-target=public-page]')).to_be_visible(timeout=16000)
            assert p.url==web+'/t/1'
        visit('bridge','/match-day/invitation#'+proof+'.en')
        state('planned')
        assert proof not in p.locator('body').inner_text()
        assert not leaks,leaks
        print('Fresh and expired simulated gates, QR reauthentication and proof privacy passed')


if __name__=='__main__':
    base.main(run,with_media=False,account_review=True)
