"""Local-only review. Reuse the synthetic LIGA8 fixture, captured mail and one Angular build."""
import importlib.util
import json
import os
import sys
import time
import uuid
from datetime import datetime, timedelta
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
users, day = 'USER-MANAGEMENT1', 'MATCHDAY-POLISH1'
base.OUT = base.ROOT / 'artifacts/transient' / users / 'checks'
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42783', 'http://127.0.0.1:52783'
os.environ.update(Accounts__Enabled='true', Notifications__ExternalOnly='false', Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=str(base.OUT.parents[1] / day / 'web/browser'))
sizes = {'desktop':(1440,960), 'tablet':(768,1024), 'phone':(390,844), 'landscape':(844,390), 'small':(320,568)}
gallery = {users:[], day:[]}


def shot(p, milestone, label):
    p.mouse.move(0,0)
    p.evaluate('async()=>{await document.fonts.ready;await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))}')
    assert p.evaluate('document.documentElement.scrollWidth <= innerWidth+1'), label
    assert not p.evaluate("""()=>[...document.querySelectorAll('app-day button,app-day summary,app-day input,app-day select')]
        .filter(b=>b.offsetWidth && (b.offsetHeight<44 || b.offsetWidth<44 || b.scrollWidth>b.clientWidth+2))
        .map(b=>b.className)"""), label
    if '--capture' in sys.argv:
        folder = base.ROOT/'docs/reviews'/(milestone+'-gallery')
        folder.mkdir(exist_ok=True)
        p.screenshot(path=folder/(label+'.jpg'), quality=88, animations='disabled')
        gallery[milestone].append(label)
    print(label,flush=True)


def run(pw,password,site):
    with pw.chromium.launch(channel='msedge',args=['--disable-gpu']) as browser:
        print(browser.version,flush=True)
        api = browser.new_context().request
        admin,cup,other,call = fixture.seed(api,password)
        errors = []

        def request(path, actor=None, body=None, expected=None):
            headers = {'Idempotency-Key':str(uuid.uuid4())}
            if actor:
                headers['Authorization'] = 'Bearer '+actor['token']
            r = api.fetch(base.API+path,method='POST' if body is not None else 'GET',headers=headers,data=body)
            assert r.status==expected if expected else r.ok, (path,r.status)
            if not expected and r.body():
                return r.json()

        def login(name):
            return request('/api/auth/login',body=dict(username=name,password=password))

        def proof(email):
            for _ in range(90):
                for path in (site/'App_Data/account-mail').glob('*.json'):
                    msg = json.loads(path.read_text(encoding='utf-8'))
                    if msg['To']==email and '#' in msg['Body']:
                        return msg['Body'].rsplit('#',1)[1][:64]
                time.sleep(.1)
            raise AssertionError('Local proof missing')

        def page(actor,lang='en',size='desktop'):
            w,h = sizes[size]
            p = browser.new_page(viewport=dict(width=w,height=h),is_mobile=size!='desktop',has_touch=size!='desktop',
                locale='en-GB' if lang=='en' else 'da-DK',timezone_id='Europe/Copenhagen',reduced_motion='reduce')
            p.set_default_timeout(10000)
            p.on('pageerror',lambda e: errors.append(str(e)[:100]))
            p.goto(base.WEB)
            p.evaluate("""([lang,auth])=>{localStorage.setItem('ligacup.language',lang);
                localStorage.setItem('ligacup.auth',JSON.stringify(auth))}""",[lang,actor])
            return p

        def manage(uid,action,actor=admin):
            path = f'/api/admin/users/{uid}/management'
            d = request(path,actor)
            request(path,actor,dict(action=action,revision=d['revision'],confirmed=True,reason='Review case 19',
                                    confirmId=uid if action=='close' else None))

        for name,role in [('support','Owner'),('organizer','Administrator')]:
            call('/api/admin/organization/staff',dict(username=name,password=password,role=role))
        support = login('support')
        organizer = login('organizer')
        email = 'liva@example.test'
        for first,last,address in [('Liva','Vestergaard',email),('Simon','Holm','simon@example.test'),('Sofie','Møller','sofie@example.test')]:
            request('/api/account/signup',body=dict(person=dict(firstName=first,lastName=last),email=address,
                password=password,confirmation=password,language='da',team=dict(name='Havblink '+first,
                club='Havblink IF',country='DK',teamType='Youth',ageGroup='U11',playingFormat='5v5')))
            if first!='Sofie':
                request('/api/account/verify',body=dict(token=proof(address)))
        participant = login(email)
        search = '/api/admin/website-users/search'
        uid = request(search,support,dict(query=email))['rows'][0]['id']
        path = f'/api/admin/website-users/{uid}/management'
        for actor in [organizer,participant]:
            request(path,actor,expected=403)
            request(path,actor,{},403)
        p = page(support,'da')
        p.goto(base.WEB+'/admin/org/users')
        p.locator('#person-'+str(uid)).wait_for()
        shot(p,users,'directory-da-desktop')
        row = p.locator('.person').filter(has_text=email)
        assert 44 <= row.locator('summary').bounding_box()['height'] <= 52
        row.locator('summary').click()
        shot(p,users,'directory-menu-da-desktop')
        row.locator('app-action-menu button').nth(1).click()
        area = p.locator('app-account-management')
        expect(area.locator('#manage-heading')).to_be_focused()
        trigger = area.locator('summary')
        dialog = area.locator('dialog')
        submit = dialog.locator('[type=submit]')

        def ask(action):
            trigger.click()
            area.locator('[data-action='+action+']').click()
            expect(dialog).to_be_visible()

        def confirm(action):
            with p.expect_response(lambda r:r.url.endswith(path) and r.request.method=='POST') as result:
                submit.click()
            assert result.value.status==204,(action,result.value.status)
            expect(area.locator('article').first).to_be_visible()
            expect(area.locator('button[data-action]:disabled')).to_have_count(0)
            expect(dialog).not_to_be_visible()

        trigger.click()
        shot(p,users,'actions-da-desktop')
        p.keyboard.press('Escape')
        ask('suspend')
        expect(submit).to_be_disabled()
        dialog.locator('[name=until]').fill((datetime.now()+timedelta(days=7)).strftime('%Y-%m-%dT12:00'))
        dialog.locator('[name=reason]').fill('Sag 14 · afventer arrangørens vurdering')
        shot(p,users,'suspension-da-desktop')
        confirm('suspend')
        request('/api/account',participant,expected=401)
        expect(area.locator('article')).to_have_count(1)
        ask('reactivate')
        confirm('reactivate')
        expect(area.locator('article')).to_have_count(2)
        ask('reset')
        confirm('reset')
        expect(area.locator('article')).to_have_count(3)
        shot(p,users,'history-da-desktop')
        p.close()
        p = page(support,'en','phone')
        p.goto(base.WEB+'/admin/org/users')
        p.locator('#person-'+str(uid)).click()
        area = p.locator('app-account-management')
        trigger = area.locator('summary')
        dialog = area.locator('dialog')
        submit = dialog.locator('[type=submit]')
        expect(area.locator('article')).to_have_count(3)
        shot(p,users,'management-en-phone')
        ask('close')
        dialog.locator('[name=reason]').fill('Verified request 15')
        expect(submit).to_be_disabled()
        dialog.locator('[name=confirmId]').fill(str(uid))
        shot(p,users,'closure-en-phone')
        confirm('close')
        expect(area.locator('article')).to_have_count(4)
        expect(trigger).to_have_count(0)
        shot(p,users,'closed-en-phone')
        p.close()
        p = page(admin,'en')
        p.goto(base.WEB+'/admin/platform/accounts')
        p.locator('.user').filter(has_text='review-owner').locator('button').first.click()
        expect(p.locator('.manage')).to_contain_text('Another administrator')
        shot(p,users,'self-protection-en-desktop')
        p.close()

        tournament = call(fixture.root+fixture.slug,method='GET')['tournament']
        call(fixture.root+str(cup),dict(tournament,status='InProgress'),'PUT')
        source = '/api/match-day/'+str(cup)
        games = request(source,organizer)['matches']
        known = [m for m in games if m['home'] and m['away']]
        def play(m,action,**kw):
            current = next(x for x in request(source,organizer)['matches'] if x['id']==m['id'])
            request(source+'/matches/'+str(m['id']),organizer,dict(revision=current['revision'],action=action,**kw))
        for m in known[:3]:
            play(m,'start')
            play(m,'event',event='Goal',home=True)
        play(known[1],'pause')
        play(known[2],'finish')
        matchday = base.WEB+'/match-day/matches'
        address = 'ida@example.test'
        call('/api/admin/helpers/'+str(cup),dict(action='invite',email=address,language='en',matches=[m['id'] for m in known[:5]],entire=False))
        request('/api/account/helper/accept',body=dict(token=proof(address),person=dict(firstName='Ida',lastName='Lind'),
                password=password,confirmation=password))
        helper = login(address)
        request('/api/match-day/'+str(other),helper,expected=403)
        p = page(helper,'da','phone')
        sockets = []
        p.on('websocket',lambda ws:sockets.append(ws))
        p.goto(matchday)
        expect(p.locator('.sync')).to_have_text('Opdateret')
        expect(p.locator('.game')).to_have_count(5)
        assert set(p.locator('.game').evaluate_all("els=>els.map(e=>Number(e.dataset.match))"))=={m['id'] for m in known[:5]}
        expect(p.locator('.tournament')).to_have_count(0)
        shot(p,day,'assigned-da-phone')
        p.locator('.work-account summary').click()
        expect(p.locator('.work-account a[href="/admin"]')).to_have_count(0)
        shot(p,day,'account-da-phone')
        p.keyboard.press('Escape')
        p.locator('.game').first.click()
        expect(p.locator('.goal').first).to_be_enabled()
        shot(p,day,'scoring-da-phone')
        play(known[0],'event',event='Goal',home=True)
        expect(p.locator('.score b').first).to_contain_text('2',timeout=5000)
        p.context.set_offline(True)
        expect(p.locator('.goal').first).to_be_disabled()
        shot(p,day,'offline-da-phone')
        p.context.set_offline(False)
        expect(p.locator('.goal').first).to_be_enabled(timeout=20000)
        p.set_viewport_size(dict(width=844,height=390))
        shot(p,day,'scoring-da-landscape')
        assert p.locator('.goal').evaluate_all("els=>els.length===2 && els.every(e=>e.getBoundingClientRect().bottom<=innerHeight)")
        p.set_viewport_size(dict(width=1440,height=960))
        shot(p,day,'scoring-da-desktop')
        current = next(m for m in request(source,helper)['matches'] if m['id']==known[0]['id'])
        request(source+'/matches/'+str(current['id']),helper,
                dict(revision=current['revision'],action='event',event='Goal',home=False))
        assert sockets and not sockets[-1].is_closed()
        uid = next(u['id'] for u in call('/api/admin/users',method='GET') if u['email']==address)
        with sockets[-1].expect_event('close',timeout=5000):
            manage(uid,'revoke')
        request(source,helper,expected=401)
        p.close()
        helper_path = '/api/admin/helpers/'+str(cup)
        history = call(helper_path,method='GET')['recent']
        assert history[0]['name']=='Ida Lind'
        manage(uid,'close')
        roster = call(helper_path,method='GET')
        assert roster['duties'][0]['status']=='Revoked' and roster['duties'][0]['email'].endswith('@deleted.invalid')
        assert roster['recent'][0]['name']!='Ida Lind'
        assert [dict(entry,name=None) for entry in roster['recent']]==[dict(entry,name=None) for entry in history]
        request('/api/auth/login',body=dict(username=address,password=password),expected=401)
        print('Scoped helper, live push, offline recovery, WebSocket close and retained sporting audit passed',flush=True)

        for size,(w,h) in sizes.items():
            lang = 'da' if size in ('desktop','small','tablet') else 'en'
            p = page(organizer,lang,size)
            p.goto(matchday+'?cup='+str(cup))
            expect(p.locator('.game')).to_have_count(len(games))
            expect(p.locator('.filters b')).to_have_text([str(len(games)),'2',str(len(games)-3),'1'])
            shot(p,day,'fixtures-'+lang+'-'+size)
            p.locator('.filters button').last.click()
            expect(p.locator('.game')).to_have_count(1)
            if size=='phone':
                shot(p,day,'finished-en-phone')
            p.locator('.tournament [role=combobox]').click()
            expect(p.locator('.tournament [role=option]')).to_have_count(2)
            if size=='desktop':
                shot(p,day,'selector-da-desktop')
            p.locator('.tournament [role=option]').last.click()
            expect(p.locator('.game')).to_have_count(36)
            p.locator('.filters button').nth(1).click()
            expect(p.locator('.blank')).to_be_visible()
            if size in ('tablet','phone'):
                shot(p,day,'filtered-empty-'+lang+'-'+size)
            p.locator('.blank button').click()
            expect(p.locator('.game')).to_have_count(36)
            p.close()

        call(fixture.root,dict(name='Fjordlys U15',slug='fjordlys-u15',tournamentDateUtc='2027-06-14T07:00:00Z',
            season=2027,format='League',location='Fjordlys Idrætspark',status='Draft',groupRounds=1,
            teamsAdvancingPerGroup=2,hasThirdPlacePlayOff=True,periodDurationMinutes=12,periodCount=1,
            matchIntervalMinutes=3,matchesPerTimeSlot=4,trackMatchClock=True,allowTimeouts=True,pointsForWin=3,pointsForDraw=1))
        draft = call(fixture.root+'fjordlys-u15',method='GET')['tournament']['id']
        p = page(organizer,'en','tablet')
        p.goto(matchday+'?cup='+str(draft))
        expect(p.locator('.blank')).to_contain_text('No fixtures yet')
        expect(p.locator('.filters b')).to_have_text(['0']*4)
        shot(p,day,'no-fixtures-en-tablet')
        p.close()
        for size,lang in [('desktop','en'),('phone','da')]:
            p = page(login('simon@example.test'),lang,size)
            p.goto(matchday)
            expect(p.locator('.blank')).to_be_visible()
            expect(p.locator('.game,.tournament')).to_have_count(0)
            shot(p,day,'empty-'+lang+'-'+size)
            p.close()
        assert not errors,errors
        print('PASS',flush=True)


if __name__=='__main__':
    base.main(run,with_media=False,account_review=True)
    for milestone,labels in gallery.items():
        if labels:
            cards = ''.join(f'<figure><a href="{label}.jpg"><img src="{label}.jpg" alt="{label}"></a><figcaption>{label}</figcaption></figure>' for label in labels)
            (base.ROOT/'docs/reviews'/(milestone+'-gallery')/'index.html').write_text(f"""<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{milestone} · LigaCup</title><style>
body{{margin:0;background:#fafaf7;color:#102b20;font:16px system-ui}}header{{padding:1rem 4%;background:#102b20;color:white}}
h1{{font-size:clamp(1rem,4vw,1.8rem)}}main{{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr));gap:1.2rem;padding:2rem 4%}}
figure{{margin:0;padding:1rem;background:white;border:1px solid #d5ded6;border-radius:12px}}img{{display:block;width:100%;height:330px;object-fit:contain;object-position:center top}}
figcaption{{padding-top:.8rem;font-weight:600}}</style><header><h1>{milestone}</h1>Local review · Synthetic accounts · Dansk / English</header><main>{cards}</main></html>""",encoding='utf-8')
