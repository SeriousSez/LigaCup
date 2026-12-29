"""Local browsers only. Set LIGACUP_REVIEW_WEB_DIST to the development browser directory."""
import importlib.util
import os
from pathlib import Path
import secrets
import sys
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
out = Path(os.environ.get('LIGACUP_REVIEW_OUTPUT', base.ROOT/'artifacts/transient/POLISH1'))
base.OUT = out/'log'
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42781', 'http://127.0.0.1:52781'
base.ThreadingHTTPServer.request_queue_size = 64
gallery = base.ROOT/'docs/reviews/POLISH1-gallery'
before = '--before' in sys.argv
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(out/'candidate/browser'))
os.environ.update(Jwt__Key=secrets.token_hex(32), Email__ExternalDelivery='false',
                  Notifications__ExternalOnly='false', Accounts__Enabled='true')
sizes = [(320,568),(360,640),(390,844),(768,1024),(1366,768),(1920,1080)]


def shot(p, name):
    if '--capture' in sys.argv:
        gallery.mkdir(exist_ok=True)
        p.mouse.move(0,0)
        p.evaluate('document.fonts.ready')
        p.screenshot(path=gallery/(name+'.jpg'), quality=90, animations='disabled')


def review(pw, password, site):
    with pw.chromium.launch(channel='msedge', args=['--disable-gpu']) as browser:
        print(browser.version)
        ctx = browser.new_context(viewport=dict(width=1366,height=768), reduced_motion='reduce')
        p = ctx.new_page()
        p.set_default_timeout(10000)
        auth = ctx.request.post(base.API+'/api/auth/login', data=dict(username='review-owner',password=password)).json()
        p.goto(base.WEB)
        p.evaluate("u=>localStorage.setItem('ligacup.auth',JSON.stringify(u))", auth)
        profile = dict(username=auth['username'],firstName='Freja',lastName='Søndergaard',
                       email='freja.soendergaard@example.test',verifiedUtc='2026-01-01',phone='')
        p.route(base.API+'/api/account', lambda r:r.fulfill(json=profile,headers={'Access-Control-Allow-Origin':base.WEB,
                'Access-Control-Allow-Credentials':'true'}))
        p.goto(base.WEB+'/admin')
        p.locator('.work-content h1').first.wait_for()
        trigger = p.locator('.work-account summary')
        expect(p.locator('.account-name')).to_have_text('Freja Søndergaard')
        trigger.click()
        expect(p.locator('.work-account .items')).to_be_visible()
        shot(p, 'before' if before else 'administration')
        if not before:
            exercise(p, profile, auth, password, site)


def exercise(p, profile, auth, password, site):
    import time
    import json
    api = p.context.request
    trigger = p.locator('.work-account summary')
    menu = p.locator('.work-account .items')
    role = menu.locator('.role')
    def size(width, height):
        p.set_viewport_size(dict(width=width,height=height))
        p.evaluate('document.fonts.ready')
        p.evaluate('() => new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))')
        p.wait_for_function('document.documentElement.scrollWidth <= innerWidth',timeout=2000)
        assert menu.evaluate("""e=>{
          const r=e.getBoundingClientRect();
          return r.left>=0 && r.right<=innerWidth && r.top>=0 && r.bottom<=innerHeight &&
            e.scrollWidth<=e.clientWidth && document.documentElement.scrollWidth<=innerWidth &&
            [...e.querySelectorAll('a,button')].every(a=>a.offsetHeight>=44) &&
            e.contains(document.elementFromPoint(r.left+r.width/2,r.top+20))
        }"""), (width,menu.bounding_box(),menu.evaluate("""e=>[e.scrollWidth,e.clientWidth,document.documentElement.scrollWidth,
          [...document.querySelectorAll('body *')].filter(el=>el.getBoundingClientRect().right>innerWidth+1)
            .slice(0,12).map(el=>[el.tagName,el.className.toString(),el.getBoundingClientRect().right])]"""))
    expect(role).to_have_text('Organisationsejer')
    expect(menu.locator('[aria-current=true]')).to_have_attribute('href','/admin')
    expect(trigger.locator('.avatar')).to_have_text('FS')
    expect(menu.locator('svg')).to_have_count(5)
    trigger.click()
    expect(menu).to_be_hidden()
    trigger.press('Enter')
    p.keyboard.press('Tab')
    expect(menu.locator('a').first).to_be_focused()
    p.keyboard.press('Escape')
    expect(trigger).to_be_focused()
    trigger.click()
    p.locator('.work-content h1').first.click()
    expect(menu).to_be_hidden()
    trigger.press('ArrowDown')
    for w,h in sizes:
        size(w,h)
        if w==390: shot(p,'mobile')
    size(1366,768)
    url = p.url
    menu.locator('[aria-haspopup=dialog]').click()
    expect(menu).to_be_hidden()
    dialog = p.locator('.guide-library[open]')
    expect(dialog).to_have_count(1)
    expect(dialog.locator('.guide-card').first).to_have_attribute('data-guide','workspace')
    shot(p,'help')
    p.keyboard.press('Escape')
    expect(trigger).to_be_focused()
    assert p.url == url
    p.goto(base.WEB+'/admin/platform/accounts')
    p.locator('.work-content h1').first.wait_for()
    trigger.click()
    expect(role).to_have_text('Platformadministrator')
    print('Owner, platform, keyboard, focus, guide, sizes passed')
    def login(user, path, language='en'):
        p.evaluate("""([u,l])=>{
            localStorage.setItem('ligacup.auth',JSON.stringify(u));localStorage.setItem('ligacup.language',l)
        }""",[user,language])
        p.goto(base.WEB+path)
        p.wait_for_function("!window.ligaStartup")
        trigger.click()
        expect(menu).to_be_visible()
    def staff(path, body, method='POST'):
        r=api.fetch(base.API+'/api/admin/organization/'+path,data=body,method=method,
                    headers={'Authorization':'Bearer '+auth['token']})
        assert r.ok,r.status
    def session(user):
        r=api.post(base.API+'/api/auth/login', data=dict(username=user,password=password))
        assert r.ok
        return r.json()
    for name,label in [('Viewer','Viewer'),('Administrator','Organization administrator'),('TournamentManager','Tournament manager')]:
        user='local-'+name.lower()
        staff('staff',dict(username=user,password=password,role=name))
        profile.update(username=user, firstName='Sofie',lastName='Holm',email='sofie.holm@example.test')
        login(session(user),'/admin/platform/accounts')
        expect(role).to_have_text(label)
        assert p.url == base.WEB+'/admin'
        expect(menu.locator('.email')).to_have_text(profile['email'])
        expect(p.locator('.platform-nav')).to_have_count(0)
        if name=='TournamentManager':
            shot(p,'organizer-en')
            profile.update(firstName='',lastName='',email='staevnekontor@example.test')
            login(session(user),'/admin','da')
            expect(menu.locator('strong')).to_have_text(profile['email'])
            expect(trigger.locator('.avatar')).to_have_text('S')
            shot(p,'fallback')
            profile.update(email='deltagerkoordinator.for.ungdomsafdelingen@fjordlysfodboldklub.example.test')
            login(session(user),'/admin','da')
            expect(menu.locator('strong')).to_have_text(profile['email'])
            size(360,640)
            shot(p,'long-email')
            profile.update(firstName='Anna Elisabeth',lastName='Søndergaard-Christiansen',email='anna@example.test')
            login(session(user),'/admin')
            expect(menu.locator('strong')).to_have_text(profile['firstName']+' '+profile['lastName'])
            expect(trigger.locator('.avatar')).to_have_text('AS')
            for w,h in sizes: size(w,h)
            shot(p,'long-name')
    print('Staff roles, direct platform denial, identity fallbacks passed')
    p.unroute(base.API+'/api/account')
    email='coach@example.test'
    actor=dict(person=dict(firstName='Maja',lastName='Nielsen',phone='12345678'),email=email,password=password,
               confirmation=password,language='en',team=dict(name='Fjordby BK',club='Fjordby',country='DK',teamType='Youth',ageGroup='U9'))
    assert api.post(base.API+'/api/account/signup',data=actor).ok
    for _ in range(80):
        files=list((site/'App_Data/account-mail').glob('*.json'))
        if files: break
        time.sleep(.15)
    proof=json.loads(files[0].read_text(encoding='utf-8'))['Body'].split('#')[1][:64]
    assert api.post(base.API+'/api/account/verify',data=dict(token=proof)).ok
    coach=session(email)
    p.set_viewport_size(dict(width=1366,height=768))
    login(coach,'/admin','da')
    expect(p.locator('.numbers')).to_be_visible()
    assert p.url==base.WEB+'/account'
    expect(role).to_have_text('Deltager')
    expect(menu.locator('a')).to_have_count(1)
    expect(menu.locator('[aria-current=page]')).to_have_attribute('href','/account')
    shot(p,'participant')
    for w,h in sizes: size(w,h)
    size(1366,768)
    # Isolate match-list presentation from actual duty commands (covered by LIGA9).
    def duties(r):
        r.fulfill(json=dict(cups=[dict(assigned=True)],participant=False),
                  headers={'Access-Control-Allow-Origin':base.WEB,'Access-Control-Allow-Credentials':'true'})
    p.route(base.API+'/api/match-day',duties)
    login(coach,'/','en')
    expect(role).to_have_text('Tournament helper')
    expect(menu.locator('a[href="/admin"]')).to_have_count(0)
    expect(menu.locator('a[href="/match-day/matches"]')).to_be_visible()
    for w,h in sizes: size(w,h)
    staff('members',dict(username=coach['username'],role='TournamentManager',isActive=True),'PUT')
    login(coach,'/admin','da')
    expect(menu.locator('a[href="/match-day/matches"]')).to_be_visible()
    expect(role).to_have_text('Stævneleder')
    expect(menu.locator('.email')).to_have_text(email)
    shot(p,'combined')
    menu.locator('a[href="/account"]').click()
    expect(p.locator('.numbers')).to_be_visible()
    expect(menu).to_be_hidden()
    trigger.click()
    menu.locator('.logout').click()
    p.wait_for_url(base.WEB+'/')
    expect(trigger).to_have_count(0)
    assert not p.evaluate("localStorage.getItem('ligacup.auth')")
    print('Participant, helper navigation, combined role and logout passed')


if __name__ == '__main__':
    base.main(review, with_media=False, account_review=True)
