"""Exercise initial verification in real browsers. The entry point uses disposable loopback capture only."""
import importlib.util
import json
import os
import re
import secrets
import sqlite3
import time
import traceback
from contextlib import closing
from pathlib import Path
from playwright.sync_api import expect


class Review:
    def __init__(self, web, api, screens):
        self.web, self.api, self.screens = web, api, screens
        self.screens.mkdir(parents=True, exist_ok=True)
        self.results = {}
        self.posts = 0
        self.leak = False

    def passed(self, label):
        assert not self.leak
        self.results[label] = True
        (self.screens / 'results.json').write_text(json.dumps(self.results, indent=2))
        print(label, flush=True)

    def watch(self, context):
        def observe(request):
            if request.url == self.api + '/api/account/verify' and request.method == 'POST':
                self.posts += 1
                keys = set(request.post_data_json)
                if keys not in ({'token'}, {'token', 'refreshToken'}):
                    self.leak = True
            if re.search(r'[A-F0-9]{64}', request.url) or re.search(r'[A-F0-9]{64}', request.headers.get('referer', '')):
                self.leak = True
            if not request.url.startswith((self.web+'/', self.api+'/')) and request.post_data_buffer:
                if re.search(rb'[A-F0-9]{64}', request.post_data_buffer):
                    self.leak = True
        context.on('request', observe)

    def shot(self, p, name):
        assert '#' not in p.url and not p.locator('.access input').count()
        assert p.evaluate('document.documentElement.scrollWidth <= innerWidth+1')
        p.screenshot(path=self.screens/(name+'.png'), animations='disabled')

    def signup(self, p, address, password):
        assert address.endswith('@example.test')
        p.goto(self.web+'/signup')
        expect(p.locator('button.lang')).to_be_visible()
        if p.locator('html').get_attribute('lang') != 'da':
            p.locator('button.lang').click()
        for i, value in enumerate(['Ida','Lund',address]):
            p.locator('app-person-fields input').nth(i).fill(value)
        p.locator('#new-password').fill(password)
        p.locator('#confirmation').fill(password)
        p.get_by_role('button', name='Næste →', exact=True).click()
        team=p.locator('app-team-fields')
        team.locator('input').first.fill('Test Nord')
        team.locator('input').nth(1).fill('Nord Senior')
        team.locator('app-select').nth(1).locator('.trigger').press('Enter')
        team.get_by_role('option',name='Senior', exact=True).first.click()
        team.locator('input[type=number]').last.fill('8')
        p.get_by_role('button',name='Gennemse', exact=True).click()
        p.get_by_role('button',name='Opret konto',exact=True).click()
        expect(p.get_by_role('button',name='Send igen',exact=True)).to_be_visible()

    def login(self, p, address, password, success=True):
        if not p.url.startswith(self.web+'/login'):
            p.goto(self.web+'/login')
        p.locator('input[name=username]').fill(address)
        p.locator('#password').fill(password)
        with p.expect_response(lambda r:r.url==self.api+'/api/auth/login' and r.request.method=='POST') as res:
            p.locator('form .primary').click()
        assert res.value.status == (200 if success else 401)
        if success:
            expect(p.locator('#participant-title')).to_be_visible()
        else:
            expect(p.locator('form [role=alert]')).to_be_visible()

    def open(self, p, link, lang='da'):
        assert re.fullmatch(re.escape(self.web)+r'/account/verify#[A-F0-9]{64}\.(da|en)',link)
        before=self.posts
        p.goto(link)
        expect(p.locator('.verification button.primary')).to_be_visible()
        assert p.url==self.web+'/account/verify' and not p.locator('.access input').count()
        expect(p.locator('.verification p')).to_have_text('Klik på knappen nedenfor for at bekræfte din e-mailadresse.'
            if lang=='da' else 'Click the button below to verify your email address.')
        expect(p.locator('#access-title')).to_have_text('Bekræft din e-mail' if lang=='da' else 'Verify your email')
        expect(p.locator('.verification button.primary')).to_have_text('Bekræft e-mail' if lang=='da' else 'Verify email')
        p.wait_for_timeout(250)
        assert before==self.posts

    def confirm(self, p, status=204):
        with p.expect_response(lambda r:r.url==self.api+'/api/account/verify' and r.request.method=='POST') as res:
            p.locator('.verification button.primary').click()
        assert res.value.status==status
        if status==400:
            expect(p.locator('.verification [role=alert]')).to_be_visible()
        else:
            expect(p.locator('.verification [role=status]')).to_be_visible()

    def race(self, p, other):
        # Hold both browser requests until the second explicit click, then let the API arbitrate.
        routes=[]
        def hold(route):
            routes.append(route)
            if len(routes)==2:
                for item in routes:
                    item.continue_()
        path=self.api+'/api/account/verify'
        p.context.route(path, hold)
        try:
            with p.expect_response(lambda r:r.url==path and r.request.method=='POST') as a, \
                    other.expect_response(lambda r:r.url==path and r.request.method=='POST') as b:
                p.locator('.verification button.primary').click()
                other.locator('.verification button.primary').click()
            assert sorted([a.value.status,b.value.status])==[204,400]
            winner,loser=(p,other) if a.value.status==204 else (other,p)
            expect(winner.locator('.verification [role=status]')).to_be_visible()
            expect(loser.locator('.verification [role=alert]')).to_be_visible()
            return winner
        finally:
            p.context.unroute(path,hold)

    def run(self, edge, chrome, capture):
        for context in (edge,chrome):
            self.watch(context)
            context.set_default_timeout(20000)
        account=lambda: 'verify-'+secrets.token_hex(7)+'@example.test'
        a,b,c=account(),account(),account()
        password=secrets.token_hex(14)
        p=edge.new_page()
        self.signup(p,a,password)
        link=capture(p,a)
        preview=chrome.new_page()
        self.open(preview,link)
        preview.close()
        self.passed('Link preview and page load sent no confirmation')
        self.login(p,a,password)
        expect(p.locator('.workspace nav button').first).to_be_disabled()
        before=p.evaluate("JSON.parse(localStorage.getItem('ligacup.auth')).token")
        confirm=edge.new_page()
        self.open(confirm,link)
        self.shot(confirm,'01-confirm-da')
        self.confirm(confirm,200)
        expect(confirm.locator('.verification a.primary')).to_have_text('Min konto')
        expect(confirm.locator('.verification [role=status]')).to_have_text('Din e-mail er nu bekræftet. Du har nu adgang til dine hold og tilmeldinger.')
        expect(p.locator('.workspace nav button').first).to_be_enabled()
        assert p.evaluate("JSON.parse(localStorage.getItem('ligacup.auth')).token")!=before
        self.shot(confirm,'02-success-da')
        confirm.locator('.verification a.primary').click()
        expect(confirm.locator('button.shortcut')).to_have_count(1)
        self.shot(confirm,'03-account')
        self.passed('Matching session rotated, original tab refreshed and Min konto opened')
        self.open(confirm,link)
        self.confirm(confirm,400)
        self.shot(confirm,'04-replay')
        self.passed('Used link rejected')
        self.signup(p,b,password)
        link=capture(p,b)
        self.login(p,b,password)
        victim=chrome.new_page()
        peer=chrome.new_page()
        self.open(victim,link)
        self.open(peer,link)
        for tab in (victim,peer):
            tab.locator('button.lang').click()
            expect(tab.locator('#access-title')).to_have_text('Verify your email')
        expect(victim.locator('.verification p')).to_have_text('Click the button below to verify your email address.')
        expect(victim.locator('.verification button.primary')).to_have_text('Verify email')
        self.shot(victim,'05-confirm-en')
        winner=self.race(victim,peer)
        expect(winner.locator('.verification a.primary')).to_have_text('Sign in')
        expect(winner.locator('.verification [role=status]')).to_have_text('Your email address has been verified. You can now access your teams and registrations.')
        assert winner.evaluate("localStorage.getItem('ligacup.auth')===null")
        self.shot(winner,'06-success-en')
        self.passed('Signed-out confirmation in another browser, concurrent requests returned 204 and 400, no session created')
        p.goto(self.web+'/account')
        expect(p.locator('input[name=username]')).to_be_visible()
        self.login(p,b,password,False)
        self.passed('Earlier session revoked and signup password rejected in originating browser')
        winner.locator('.verification a.primary').click()
        expect(winner.locator('input[name=username]')).to_be_visible()
        def first_sign_in_cookie():
            return any('LigaCupFirstSignIn-' in c['name'] and c['httpOnly'] and c['sameSite']=='Strict' and
                       (not self.api.startswith('https:') or c['secure']) for c in chrome.cookies(self.api))
        assert first_sign_in_cookie()
        self.login(winner,b,password)
        assert not first_sign_in_cookie()
        expect(winner.locator('button.shortcut')).to_have_count(1)
        self.passed('Verified browser completed first sign-in with the original password')
        previous=winner.evaluate("localStorage.getItem('ligacup.auth')")
        self.signup(p,c,password)
        link=capture(p,c)
        self.open(winner,link)
        self.confirm(winner)
        assert winner.evaluate("localStorage.getItem('ligacup.auth')")==previous
        expect(winner.locator('.verification a.primary')).to_have_attribute('href',re.compile('^/login'))
        winner.goto(self.web+'/account?view=settings')
        expect(winner.get_by_role('heading',name=b,exact=True)).to_be_visible()
        self.passed('Unrelated signed-in identity preserved without transfer of access')
        winner.goto(self.web+'/account/verify#bad')
        expect(winner.locator('.verification [role=alert]')).to_be_visible()
        assert '#' not in winner.url and not winner.locator('.verification button').count()
        self.passed('Malformed link offered guidance without a submission')
        return p, winner, b, password

def main():
    spec=importlib.util.spec_from_file_location('review',Path(__file__).with_name('review-liga4.py'))
    base=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(base)
    base.OUT=base.ROOT/'artifacts/verification'
    base.OUT.mkdir(parents=True,exist_ok=True)
    base.WEB='http://127.0.0.1:42905'
    base.API='http://127.0.0.1:52905'
    # Match the discovery harness. Parallel Angular chunks can exhaust the default Windows backlog.
    base.ThreadingHTTPServer.request_queue_size = 64
    os.environ.update(Accounts__Enabled='true',Email__ExternalDelivery='false',Payments__Enabled='false')
    def exercise(pw, _, site):
        def capture(p,address):
            for _ in range(50):
                for f in (site/'App_Data/account-mail').glob('*.json'):
                    message=json.loads(f.read_text(encoding='utf8'))
                    if message['To']==address:
                        return message['Body'].splitlines()[2]
                time.sleep(.1)
            raise AssertionError('No captured verification')
        with pw.chromium.launch(channel='msedge') as edge,pw.chromium.launch(channel='chrome') as chrome:
            test=Review(base.WEB,base.API,Path(os.environ.get('LIGACUP_REVIEW_SCREENS',base.OUT/'screens')))
            p,_,_,_=test.run(edge.new_context(locale='da-DK'),chrome.new_context(locale='en-US',viewport={'width':390,'height':844}),capture)
            address='expiry@example.test'
            test.signup(p,address,secrets.token_hex(14))
            link=capture(p,address)
            with closing(sqlite3.connect((site.parent/'review.db').as_uri()+'?mode=rw',uri=True)) as db, db:
                assert db.execute("UPDATE AccountTokens SET ExpiresUtc = datetime('now','-1 day') WHERE Address=? AND Purpose=0",(address,)).rowcount==1
            test.open(p,link)
            test.confirm(p,400)
            test.shot(p,'07-expired-local')
            test.passed('Expired link rejected by the disposable local database')
    base.main(exercise,with_media=False,account_review=True)


if __name__=='__main__':
    try:
        main()
    except Exception as error:
        # Keep browser actions, fragments, credentials and response bodies out of test logs.
        print(type(error).__name__,[(x.name,x.lineno) for x in traceback.extract_tb(error.__traceback__) if Path(x.filename).name==Path(__file__).name])
        raise SystemExit(1) from None
