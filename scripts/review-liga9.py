"""Synthetic SQLite, captured mail and seven local Edge sessions. Only --capture-r1 writes the R1 gallery."""
import importlib.util
import os
from pathlib import Path
import sys
import time
import json
from playwright.sync_api import expect

web = os.environ.get('LIGACUP_REVIEW_WEB_DIST')
spec = importlib.util.spec_from_file_location('fixture8', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.OUT = Path(os.environ.get('LIGACUP_REVIEW_OUTPUT',base.ROOT/'artifacts/transient/LIGA9-R1'))
base.OUT.mkdir(exist_ok=True, parents=True)
interactive = '--owner-review' in sys.argv
verify = '--capture-r1' not in sys.argv or '--verify' in sys.argv or interactive or '--baseline' in sys.argv
gallery = base.OUT/'checks' if verify else base.ROOT/'docs/reviews/LIGA9-R1-gallery'
gallery.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42909', 'http://127.0.0.1:52909'
os.environ['LIGACUP_REVIEW_WEB_DIST'] = web or str(base.OUT/'web/browser')
captures = {'list-da','list-en','upcoming','active','score','paused','correct','confirm','finished',
            'conflict','offline','unconfirmed','reconnected','revoked','short','narrow','long','events',
            'active-en','paused-en','penalties','list-live','tablet','desktop','wide','failed'}


def page(browser, auth=None, width=390, language='da'):
    p = browser.new_page(viewport=dict(width=width, height=890), locale='da-DK', timezone_id='Europe/Copenhagen')
    p.goto(base.WEB)
    p.evaluate("""([lang,auth])=>{localStorage.setItem('ligacup.language',lang);
                 if(auth) localStorage.setItem('ligacup.auth',JSON.stringify(auth))}""", [language, auth])
    return p


def shot(p, name):
    if verify or name not in captures:return
    p.mouse.move(1,1)
    p.wait_for_timeout(180)
    p.screenshot(path=gallery/(name+'.jpg'), quality=85, animations='disabled')
    print(name, flush=True)


def baseline(pw, password, media):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        auth, _, _ = base.seed(browser.new_context(), password, None)
        for width in [390, 1366]:
            p = page(browser, auth, width)
            p.goto(base.WEB+'/admin/tournaments/review-live/live')
            p.locator('app-live-console .scorer').wait_for(timeout=10000)
            p.screenshot(path=gallery/f'baseline-{width}.jpg', quality=85, animations='disabled')


if '--baseline' in sys.argv:
    os.environ['LIGACUP_REVIEW_WEB_DIST'] = str(base.OUT.parent/'LIGA8-INT/check-web/browser')
    base.main(baseline, with_media=False)
    sys.exit()

import subprocess
import psutil
import re
import uuid
from concurrent.futures import ThreadPoolExecutor
from urllib.request import Request, urlopen
from urllib.error import HTTPError

os.environ.update(Accounts__Enabled='true', Notifications__ExternalOnly='false')
sizes = (320,360,390,768,1366,1920)
viewports = [(320,568),(360,640),(375,667),(390,844),(768,1024),(1366,768),(1920,1080)]
expect.set_options(timeout=18000)


def check(p, root, width):
    for w in sizes:
        fixture.size(p,w)
        issues=p.locator(root).evaluate("""e=>Array.from(e.querySelectorAll('input,button,select,a,summary'))
          .filter(c=>c.offsetWidth && (c.matches('summary') || !c.closest('details:not([open])')) &&
          !c.closest('[aria-hidden=true]') && (!c.labels?.length&&!c.innerText.trim()&&!c.getAttribute('aria-label') ||
            !c.matches('[type=checkbox]') && (c.offsetHeight<24||c.offsetWidth<24) ||
            c.matches('button') && c.scrollWidth>c.clientWidth+2)).map(c=>c.className||c.tagName)""")
        assert not issues,(root,w,issues)
    fixture.size(p,width)


def locale(p,lang):
    if p.locator('html').get_attribute('lang')!=lang:
        p.locator('header button[appLanguage]').click()
    expect(p.locator('html')).to_have_attribute('lang',lang)


def mobile(p, long_names=False, stress=False):
    for lang in ['da','en']:
        locale(p,lang)
        for w,h in viewports:
            fixture.size(p,w,h)
            p.evaluate('scrollTo(0,0)')
            data=p.locator('.control').evaluate("""panel=>{
                const clock=panel.querySelector('.clock'),score=panel.querySelector('.score');
                const targets=[...panel.querySelectorAll('button,input,select,summary')].filter(e=>
                  e.matches('summary') || !e.closest('details:not([open])'));
                const goals=[...panel.querySelectorAll('.goal')];
                const box=e=>e.getBoundingClientRect();
                const center=e=>box(e).x+box(e).width/2;
                return {
                  bad:targets.filter(e=>box(e).height<44 || box(e).width<44 || e.scrollWidth>e.clientWidth+1)
                    .map(e=>e.className||e.tagName),
                  bottom:Math.ceil(box(goals[0]).bottom),
                  height:box(goals[0]).height,
                  aligned:goals.every((e,i)=>Math.abs(center(e)-center(score.querySelectorAll('b')[i]))<1 &&
                    Math.abs(center(e)-center(panel.querySelectorAll('.teams strong')[i]))<1 &&
                    e.getAttribute('aria-label').includes(panel.querySelectorAll('.teams strong')[i].innerText)),
                  tabular:[score,clock].every(e=>getComputedStyle(e).fontVariantNumeric.includes('tabular-nums')),
                  wrapped:box(score).height>parseFloat(getComputedStyle(score).lineHeight)+1 ||
                    box(clock).height>parseFloat(getComputedStyle(clock).lineHeight)+1
                }
            }""")
            assert not data['bad'] and not data['wrapped'] and data['aligned'] and data['tabular'],(lang,w,data)
            assert data['height']>=64 and data['bottom']<=h,(lang,w,h,data)
            print('Reach',lang,w,h,'stress' if stress else 'long' if long_names else 'standard',data['bottom'],flush=True)
            if stress:continue
            if long_names and lang=='en' and w==320:shot(p,'long')
            elif not long_names:
                name={('da',320):'narrow',('en',360):'short',('en',390):'active-en',('da',768):'tablet',
                      ('en',1366):'desktop',('da',1920):'wide'}.get((lang,w))
                if name:shot(p,name)
    locale(p,'en' if long_names else 'da')
    fixture.size(p,390,844)


def unavailable(p,selector):
    nodes=p.locator(selector)
    assert nodes.count()
    for node in nodes.all():
        expect(node).to_be_disabled()
        assert node.evaluate("""el=>{
          el.focus();
          const style=getComputedStyle(el);
          return el.matches(':disabled') && document.activeElement!==el &&
            style.color==='rgb(82, 96, 87)' && style.backgroundColor==='rgb(233, 236, 232)' &&
            style.textDecorationLine==='none';
        }"""),node.get_attribute('class')


def stress_clock(p, url, mid):
    # Read-only layout probe. No altered responses are used in evidence or written back.
    def clock_data(route):
        response=route.fetch()
        data=response.json()
        data['periodCount']=2
        game=next(m for m in data['matches'] if m['id']==mid)
        game['clock'].update(elapsedSeconds=12345678*60+17)
        route.fulfill(response=response,json=data)
    p.route(url,clock_data)
    p.reload()
    expect(p.locator('.clock')).to_contain_text('12345678:')
    expect(p.locator('.interval')).to_be_enabled()
    mobile(p,long_names=True,stress=True)
    p.context.set_offline(True)
    unavailable(p,'.interval')
    p.unroute(url,clock_data)
    p.context.set_offline(False)
    expect(p.locator('.interval')).to_have_count(0)
    expect(p.locator('.clock')).not_to_contain_text('12345678:')


def mail(browser,site,address,lang,exclude=()):
    for _ in range(60):
        for path in (site/'App_Data/account-mail').glob('*.json'):
            if path in exclude:continue
            msg=json.loads(path.read_text(encoding='utf-8'))
            if msg['To']!=address:continue
            link=re.search(r'http://127[.]0[.]0[.]1:42909/match-day/invitation#[A-F0-9]{64}[.](da|en)',msg['Body'])
            assert link and link[1]==lang
            assert link[0].split('#')[1] not in msg['Html'].replace(link[0],'#')
            return link[0]
        time.sleep(.25)
    raise AssertionError('No local capture')


def run(pw,password,site,restart):
    with pw.chromium.launch(channel='msedge', headless=not interactive or '--verify' in sys.argv) as browser:
        print(browser.version,flush=True)
        api=browser.new_context().request
        auth,a,b,call=fixture.seed(api,password)
        admin=base.WEB+'/admin/tournaments/'+fixture.slug
        day=base.WEB+'/match-day/matches'
        path='/api/match-day/'+str(a)
        helpers='/api/admin/helpers/'+str(a)
        def get():return call(fixture.root+fixture.slug,method='GET')
        owner=page(browser,auth,1366)
        owner.goto(admin+'/commercial')
        fixture.button(owner,'Offentliggør').click()
        owner.locator('.confirm-action:visible').click()
        expect(fixture.button(owner,'Afpublicer')).to_be_visible()
        call(fixture.root+str(a),dict(get()['tournament'],status='InProgress'),'PUT')
        call('/api/admin/organization/staff',dict(username='match-manager',password=password,role='TournamentManager'))
        def login(user):
            result=api.post(base.API+'/api/auth/login',data=dict(username=user,password=password))
            assert result.ok
            return result.json()
        manager=page(browser,login('match-manager'),1366,'en')
        manager.goto(admin+'/helpers')
        manager.locator('app-helpers .new').wait_for()
        owner.goto(admin+'/helpers')
        panel=owner.locator('app-helpers')
        panel.locator('.new').wait_for()
        first=next(m for m in get()['matches'] if m['stage']=='Group' and m['pitchLabel']=='1')
        mid=first['id']
        print('Fixtures',len(get()['matches']),len(call(fixture.root+'fjordlys-u13',method='GET')['matches']),flush=True)
        for k,address in enumerate(['north@example.test','south@example.test','match@example.test']):
            panel.locator('.new').click()
            editor=panel.locator('.editor')
            editor.locator('input[type=email]').fill(address)
            if k==1:editor.locator('select').select_option('en')
            editor.locator('.check input').first.uncheck()
            if k<2:
                editor.locator('.choices input').nth(k).check()
                if k==0:
                    check(owner,'app-helpers',1366)
                    fixture.size(owner,320)
                    editor.scroll_into_view_if_needed()
                    fixture.size(owner,1366)
            else:
                editor.locator('.pool label').filter(has_text='#'+str(mid)+' ·').first.locator('input').check()
            editor.locator('.save').click()
            expect(panel.locator('.person')).to_have_count(k+1)
        owner.evaluate('scrollTo(0,0)')
        def join(address,lang,name,width):
            p=page(browser,width=width,language=lang)
            p.set_default_timeout(12000)
            url=mail(browser,site,address,lang)
            p.evaluate('u=>location.assign(u)',url)
            p.locator('.accept').wait_for()
            assert '#' not in p.url
            p.locator('input[autocomplete=given-name]').fill(name)
            p.locator('input[autocomplete=family-name]').fill('Fjord')
            p.locator('#new-password').fill(password)
            p.locator('#confirmation').fill(password)
            start=time.perf_counter()
            p.locator('.accept').click()
            p.locator('.game').first.wait_for()
            print('Acceptance to list ms',name,round(1000*(time.perf_counter()-start)),flush=True)
            return p
        one=join('north@example.test','da','Maja',390)
        two=join('south@example.test','en','Jonas',320)
        extra=join('match@example.test','da','Liv',390)
        for p,index in [(one,'1'),(two,'2'),(extra,None)]:
            actual=p.locator('.game').evaluate_all("els=>els.map(e=>Number(e.dataset.match))")
            assert set(actual)==({m['id'] for m in get()['matches'] if m['pitchLabel']==index} if index else {mid})
        start=time.perf_counter()
        one.reload()
        one.locator('.game').first.wait_for()
        print('Workspace ms',round(1000*(time.perf_counter()-start)),flush=True)
        check(one,'app-day',390)
        check(two,'app-day',320)
        fixture.size(one,390,844)
        shot(one,'list-da')
        shot(two,'list-en')
        target=f'[data-match="{mid}"]'
        extra.locator(target).click()
        start=time.perf_counter()
        one.locator(target).click()
        one.locator('.start').wait_for()
        print('Open control ms',round(1000*(time.perf_counter()-start)),flush=True)
        shot(one,'upcoming')
        check(one,'app-day',390)
        fixture.size(one,390,844)
        one.context.set_offline(True)
        unavailable(one,'.start')
        one.context.set_offline(False)
        expect(one.locator('.start')).to_be_enabled()
        parent=page(browser)
        coach=page(browser,width=1366,language='en')
        public_frames=[]
        def record_public(frame):
            if isinstance(frame,str) and 'liveupdate' in frame.lower():
                public_frames.append(frame.lower())
        parent.on('websocket',lambda ws:ws.on('framereceived',record_public))
        parent.goto(base.WEB+'/t/'+str(a))
        coach.goto(base.WEB+'/t/'+str(a)+'?view=fixtures')
        coach.locator('.finder select').select_option(str(a))
        fixture.tab(coach,'tables')
        parent.locator('.cards .match').first.wait_for()
        if interactive:
            # Leave seven independent contexts on the disposable local site. No credential handoff.
            owner.bring_to_front()
            print('Fjordlys Cup · owner, manager, three helpers, parent and coach',flush=True)
            print('Local synthetic mail folder',site/'App_Data/account-mail',flush=True)
            input('Press Enter here when you have finished the review. ')
            return
        def credentials(p):return {'Authorization':'Bearer '+p.evaluate('JSON.parse(localStorage.getItem("ligacup.auth")).token')}
        h1,h2,h3=[credentials(p) for p in (one,two,extra)]
        subprocess.run(['node',Path(__file__).with_name('review-liga9-live.mjs')],
            input=h1['Authorization'].split()[1],text=True,check=True)
        endpoint=base.API+path+'/matches/'+str(mid)
        def send(h,data):
            return api.post(endpoint,headers={**h,'Idempotency-Key':str(uuid.uuid4())},data=data)
        def current():
            return next(m for m in call(path,method='GET')['matches'] if m['id']==mid)
        def action(selector,p=one,double=False):
            p.wait_for_timeout(480)
            start=time.perf_counter()
            with p.expect_response(lambda r:r.url==endpoint and r.request.method=='POST') as result:
                control=p.locator(selector).first
                if double:control.dblclick()
                else:control.click()
            assert result.value.ok,(selector,result.value.status)
            print(selector,'ms',round(1000*(time.perf_counter()-start)),flush=True)
            expect(p.locator('.sync')).to_have_text('Gemt')
            return start
        assert api.get(base.API+'/api/admin/payments/configuration',headers=h1).status==403
        assert api.post(base.API+'/api/admin/registrations/fjordlys-cup/entries/search',headers=h1,data={}).status==403
        assert api.post(base.API+fixture.root+str(a)+'/knockout/seed',headers=h1,data={}).status==403
        assert api.get(base.API+'/api/admin/organization/members',headers=h1).status==403
        for restricted in ('/api/admin/website-users/search','/api/admin/tournaments','/api/admin/organizer/events/0'):
            assert api.post(base.API+restricted,headers=h1,data={}).status==403
        assert api.get(base.API+'/api/admin/website-users/1',headers=h1).status==403
        assert send(h2,dict(action='start',revision=current()['revision'])).status==403
        owner.goto(admin+'/live?match='+str(mid))
        console=owner.locator('app-live-console .scorer')
        expect(console.locator('.value').first).to_have_text('0')
        action('.start')
        expect(extra.locator('.goal')).to_have_count(2)
        expect(parent.locator(target+' .live')).to_be_visible()
        expect(one.locator('.sync')).to_have_text('Opdateret')
        shot(one,'active')
        check(one,'app-day',390)
        mobile(one)
        one.locator('.top button').click()
        expect(one.locator(target+' .status')).to_have_text('Live')
        shot(one,'list-live')
        one.locator(target).click()
        expect(one.get_by_role('timer')).to_have_attribute('aria-live','off')
        expect(one.get_by_role('status')).to_have_count(1)
        expect(one.locator('.score')).to_have_attribute('aria-live','polite')
        expect(one.locator('.score')).to_have_attribute('aria-atomic','true')
        expect(one.get_by_role('button',name='+1 mål til Lindely FK',exact=True)).to_be_enabled()
        expect(one.get_by_role('button',name='+1 mål til Søby IF',exact=True)).to_be_enabled()
        # A ticking timer must not mutate the score or the synchronization announcement.
        one.evaluate("""()=>{
          window.announcements=0;
          window.observer=new MutationObserver(records=>window.announcements+=records.length);
          for(const node of document.querySelectorAll('app-day .score, app-day [role=status]'))
            window.observer.observe(node,{subtree:true,characterData:true,childList:true});
        }""")
        previous_time=one.locator('.clock').inner_text()
        expect(one.locator('.clock')).not_to_have_text(previous_time)
        assert one.evaluate('()=>{window.observer.disconnect();return window.announcements}')==0
        extra.locator('.top button').click()
        expect(extra.locator('.game .status')).to_have_text('Live')
        extra.locator(target).click()
        one.emulate_media(reduced_motion='reduce')
        one.locator('.correct').focus()
        one.keyboard.press('Enter')
        expect(one.locator('.confirm')).to_be_focused()
        one.keyboard.press('Tab')
        expect(one.locator('.pair input').first).to_be_focused()
        one.context.set_offline(True)
        unavailable(one,'.confirm input,.commit')
        one.locator('.cancel').click()
        one.context.set_offline(False)
        expect(one.locator('.goal').first).to_be_enabled()
        one.locator('.top button').focus()
        one.keyboard.press('Tab')
        expect(one.locator('.goal').first).to_be_focused()
        assert one.evaluate("document.activeElement.matches(':focus-visible') && getComputedStyle(document.activeElement).outlineStyle!='none'")
        one.evaluate('scrollTo(0,0)')
        before=one.locator('.goal').first.bounding_box()
        start=action('.goal',double=True)
        expect(one.locator('.score b.scored')).to_have_count(1)
        expect(one.locator('.score b').first).to_have_class('scored')
        assert one.locator('.scored').evaluate("e=>getComputedStyle(e).animationName==='none' && getComputedStyle(e).transitionProperty==='all' && e.getAnimations().length===0")
        assert one.locator('.goal').first.bounding_box()==before
        expect(parent.locator(target+' .score').first).to_contain_text('1')
        print('Tap to spectator upper bound ms',round(1000*(time.perf_counter()-start)),flush=True)
        expect(extra.locator('.score b').first).to_contain_text('1')
        expect(console.locator('.value').first).to_have_text('1')
        shot(one,'score')
        expect(extra.locator('.scored')).to_have_count(0)
        expect(one.locator('.sync')).to_have_text('Opdateret')
        expect(one.locator('.scored')).to_have_count(0)
        one.emulate_media(reduced_motion='no-preference')
        assert public_frames,'No public live frame'
        for marker in ('@example.test','dutyid','actorid','command','proofdigest','north@example','maja fjord','match-manager'):
            assert not any(marker in frame for frame in public_frames),'Private field in public frame'
        print('Public frame field check passed',flush=True)
        action('.pause')
        expect(parent.locator(target)).to_contain_text('Tid stoppet')
        shot(one,'paused')
        locale(one,'en')
        expect(one.locator('.status')).to_have_text('Paused')
        shot(one,'paused-en')
        frozen=one.locator('.clock').inner_text()
        one.context.set_offline(True)
        unavailable(one,'.resume')
        expect(one.locator('.sync')).to_have_text('Waiting for connection')
        one.context.set_offline(False)
        expect(one.locator('.sync')).to_have_text('Up to date')
        locale(one,'da')
        one.wait_for_timeout(1050)
        assert frozen==one.locator('.clock').inner_text()
        action('.resume')
        expect(parent.locator(target+' .live')).to_be_visible()
        fixture.size(one,320,568)
        one.evaluate('scrollTo(0,200)')
        one.route(endpoint,lambda route:route.fulfill(status=422,json={}),times=1)
        one.locator('.goal').last.click()
        expect(one.locator('.sync')).to_have_text('Kunne ikke gemme')
        expect(one.locator('[role=alert]')).to_be_in_viewport()
        expect(one.locator('.scored')).to_have_count(0)
        assert current()['awayScore']==0
        fixture.size(one,390,844)
        shot(one,'failed')
        # A concurrent organizer command reaches the API after the phone builds a command, before it arrives.
        def collide(route):
            call('/api/live/matches/'+str(mid)+'/score/away/1')
            route.continue_()
        one.route(endpoint,collide,times=1)
        one.wait_for_timeout(500)
        one.locator('.goal').first.click()
        expect(one.locator('[role=alert]')).to_contain_text('En anden')
        expect(one.locator('.score b').last).to_contain_text('1')
        expect(one.locator('.scored')).to_have_count(0)
        shot(one,'conflict')
        one.locator('.correct').click()
        one.locator('.pair input').last.fill('0')
        shot(one,'correct')
        action('.commit')
        expect(one.locator('.scored')).to_have_count(0)
        expect(parent.locator(target+' .score').last).to_have_text('0')
        expect(one.locator('.score b').last).to_contain_text('0')
        one.context.set_offline(True)
        expect(one.locator('.sync')).to_have_text('Afventer forbindelse')
        expect(one.locator('.saved,.scored')).to_have_count(0)
        unavailable(one,'.goal,.correct,.finish,.pause')
        one.locator('.top button').focus()
        one.keyboard.press('Tab')
        expect(one.locator('.control summary')).to_be_focused()
        one.evaluate('scrollTo(0,0)')
        box=one.locator('.goal').first.bounding_box()
        one.mouse.click(box['x']+10,box['y']+10)
        expect(one.locator('.retry')).to_have_count(0)
        one.locator('.control summary').blur()
        shot(one,'offline')
        one.locator('.control summary').focus()
        one.keyboard.press('Space')
        expect(one.locator('.event')).to_have_count(1)
        unavailable(one,'.control details button,.control details select')
        one.locator('.event').scroll_into_view_if_needed()
        shot(one,'events')
        one.locator('.control summary').click()
        one.locator('.control summary').blur()
        one.evaluate('scrollTo(0,0)')
        restart()
        start=time.perf_counter()
        one.context.set_offline(False)
        expect(one.locator('.sync')).to_have_text('Opdateret',timeout=45000)
        print('Reconnect ms',round(1000*(time.perf_counter()-start)),flush=True)
        shot(one,'reconnected')
        one.reload()
        expect(one.locator('.score b').first).to_contain_text('1')
        def interrupt(route):
            r=route.fetch()
            assert r.ok
            route.abort('failed')
        for committed in (True,False):
            one.route(endpoint,interrupt if committed else lambda route:route.abort('failed'),times=1)
            one.wait_for_timeout(550)
            one.locator('.goal').first.click()
            expect(one.locator('.retry')).to_be_visible()
            expect(one.locator('.sync')).to_have_text('Ikke bekræftet')
            expect(one.locator('.scored')).to_have_count(0)
            unavailable(one,'.goal,.correct,.finish,.pause')
            assert current()['homeScore']==2
            if committed:
                shot(one,'unconfirmed')
                one.context.set_offline(True)
                unavailable(one,'.retry')
                expect(one.locator('.sync')).to_have_text('Ikke bekræftet')
                expect(one.locator('.notice').first).to_contain_text('Afventer forbindelse')
                one.context.set_offline(False)
                expect(one.locator('.retry')).to_be_enabled()
                one.reload()
            action('.retry')
            expect(one.locator('.scored')).to_have_count(0)
            assert current()['homeScore']==(2 if committed else 3)
        expect(parent.locator(target+' .score').first).to_have_text('3',timeout=40000)
        one.locator('.finish').dblclick()
        expect(one.locator('.commit')).to_be_disabled()
        expect(one.locator('.commit')).to_be_enabled()
        assert current()['status']=='Live'
        one.context.set_offline(True)
        unavailable(one,'.commit')
        one.locator('.cancel').click()
        one.context.set_offline(False)
        expect(one.locator('.finish')).to_be_enabled()
        one.locator('.finish').click()
        expect(one.locator('.confirm')).to_contain_text('Lindely FK 3–0 Søby IF')
        expect(one.locator('.confirm')).to_contain_text('Bane 1')
        expect(one.locator('.commit')).to_be_enabled()
        shot(one,'confirm')
        action('.commit')
        expect(coach.locator('app-standings-table').first.locator('td.points').first).to_have_text('3',timeout=35000)
        shot(one,'finished')
        expect(one.locator('.goal,.correct,.finish,.commit')).to_have_count(0)
        one.locator('.next').click()
        expect(one.locator('.start')).to_be_visible()
        one.go_back()
        expect(one.locator('.next')).to_be_visible()
        assert send(h1,dict(action='correct',homeScore=0,awayScore=0,revision=current()['revision'])).status==403
        expect(console.locator('.value').first).to_have_text('3')
        expect(owner.locator('app-live-console .clock .badge')).to_contain_text('Slut')
        with owner.expect_response(lambda r:r.url.endswith('/matches/'+str(mid)+'/score/home/1') and r.request.method=='POST') as correction:
            console.locator('.primary').first.click()
        assert correction.value.ok
        assert re.fullmatch(r'"[0-9A-F]{64}"',correction.value.request.headers.get('if-match',''))
        expect(one.locator('.score b').first).to_contain_text('4')
        manager.reload()
        expect(manager.locator('.Accepted')).to_have_count(3)
        check(manager,'app-helpers',1366)
        def duties():return call(helpers,method='GET')['duties']
        def edit(index,action,**kw):
            d=duties()[index]
            call(helpers,dict(action=action,id=d['id'],version=d['version'],**kw))
        edit(0,'edit',pitches=['L:2'])
        expect(one.locator('.game').first).to_contain_text('Bane 2')
        expect(one.locator('[role=alert]')).to_be_visible()
        edit(0,'revoke')
        expect(one.locator('app-day')).to_contain_text('ingen kampe')
        expect(one.locator('[role=alert]')).to_contain_text('ikke længere adgang')
        shot(one,'revoked')
        assert api.get(base.API+path,headers=h1).status==403
        edit(2,'edit',entire=True)
        # Race distinct actors with one shared revision. Duplicate receipts are tested separately.
        other=next(m for m in get()['matches'] if m['stage']=='Group' and m['pitchLabel']=='2')
        race=base.API+path+'/matches/'+str(other['id'])
        def duel(data,actors,expected):
            def post(actor):
                req=Request(race,data=json.dumps(data).encode(),headers={**actor,'Content-Type':'application/json',
                    'Idempotency-Key':str(uuid.uuid4())})
                try:
                    with urlopen(req,timeout=15) as result:return result.status
                except HTTPError as e:return e.code
            start=time.perf_counter()
            with ThreadPoolExecutor(max_workers=2) as pool:
                status=sorted(pool.map(post,actors))
            print('Concurrent',data['action'],status,round(1000*(time.perf_counter()-start)),'ms',flush=True)
            assert status==expected
        def other_state():
            return next(m for m in call(path,method='GET')['matches'] if m['id']==other['id'])
        duel(dict(action='start',revision=other_state()['revision']),[h2,h3],[200,409])
        duel(dict(action='event',home=True,event='Goal',revision=other_state()['revision']),[h2,h3],[200,409])
        duel(dict(action='event',home=False,event='Goal',revision=other_state()['revision']),[h2,credentials(owner)],[200,409])
        assert other_state()['homeScore']==other_state()['awayScore']==1
        duel(dict(action='finish',revision=other_state()['revision']),[h2,h3],[200,409])
        assert other_state()['status']=='Finished'
        # Exercise long names, wider scores, multi-day selector, back navigation and refresh.
        extra.goto(day+'?cup='+str(a))
        large=next(m for m in call('/api/match-day/'+str(b),method='GET')['matches']
                   if 'Internationale' in (m['home']+m['away']))
        live='/api/live/matches/'+str(large['id'])
        call(live+'/status',dict(status='Live'),'PUT')
        raw=next(m for m in call(fixture.root+'fjordlys-u13',method='GET')['matches'] if m['id']==large['id'])
        call(live+'/score',dict(homeScore=123,awayScore=102,revision=raw['liveRevision']),'PUT')
        manager.goto(day+'?cup='+str(b))
        manager.locator('.game').first.click()
        expect(manager.locator('.score b').first).to_contain_text('123')
        check(manager,'app-day',390)
        mobile(manager,long_names=True)
        stress_clock(manager,base.API+'/api/match-day/'+str(b),large['id'])
        manager.go_back()
        expect(manager.locator('.game').first).to_contain_text('Internationale')
        print('Long name and three-digit scores passed',flush=True)
        fixture.tab(coach,'bracket')
        def finish(m):
            live='/api/live/matches/'+str(m['id'])
            if m['homeScore']==m['awayScore']:call(live+'/score/home/1')
            call(live+'/status',dict(status='Finished'),'PUT')
        for m in get()['matches']:
            if m['stage']=='Group' and m['status']!='Finished':finish(m)
        assert call(fixture.root+str(a)+'/knockout/seed')['seeded']==4
        quarter=get()['bracket'][0]['match']
        mid=quarter['id']
        endpoint=base.API+path+'/matches/'+str(mid)
        assert send(h3,dict(action='start',revision=current()['revision'])).ok
        extra.goto(day+'?cup='+str(a)+'&match='+str(mid))
        extra.locator('.finish').click()
        expect(extra.locator('.commit')).to_be_disabled()
        extra.locator('.pair input').first.fill('3')
        extra.locator('.pair input').last.fill('3')
        expect(extra.locator('.commit')).to_be_disabled()
        extra.locator('.pair input').last.fill('2')
        expect(extra.locator('.commit')).to_be_enabled()
        shot(extra,'penalties')
        action('.commit',extra)
        expect(coach.locator('.stage').nth(1)).to_contain_text(quarter['homeTeamName'])
        for stage in ['QuarterFinal','SemiFinal','ThirdPlacePlayOff','Final']:
            for m in get()['matches']:
                if m['stage']==stage and m['status']!='Finished':finish(m)
        assert all(m['status']=='Finished' for m in get()['matches'])
        print('Finished bracket including bronze',flush=True)
        assert api.post(base.API+'/api/live/matches/'+str(mid)+'/score/away/1',headers=credentials(owner)).status==409
        assert api.get(base.API+path,headers=h1).status==403
        samples=[]
        for _ in range(10):
            start=time.perf_counter()
            assert api.get(base.API+path,headers=h2).ok
            samples.append(round(1000*(time.perf_counter()-start)))
        print('Assigned retrieval ms',samples,flush=True)
        process=next(p for p in psutil.Process().children() if p.name()=='dotnet.exe')
        print('API RSS bytes',process.memory_info().rss,flush=True)
        # Synthetic audit evidence only. Retain neither accounts nor proofs.
        import sqlite3
        from contextlib import closing
        with closing(sqlite3.connect(site.parent/'review.db')) as db:
            rows=db.execute('SELECT ActorId, DutyId, Command FROM SportingEntries').fetchall()
            assert len({(r[0],r[2]) for r in rows})==len(rows)
            print('Audit rows',len(rows),'helper operations',sum(r[1]!=None for r in rows),flush=True)
        if not interactive:
            # Exercise the helper-only login destination, a second invitation with an
            # existing account and the tournament selector without retaining another gallery.
            two.locator('.work-account summary').click()
            two.locator('.work-account .logout').click()
            two.wait_for_url(base.WEB+'/')
            two.goto(base.WEB+'/login')
            two.locator('input[name=username]').fill('south@example.test')
            two.locator('input[name=password]').fill(password)
            two.locator('app-login button[type=submit]').click()
            two.locator('app-day .game').first.wait_for()
            expect(two.locator('.work-account a[href="/admin"]')).to_have_count(0)
            previous=set((site/'App_Data/account-mail').glob('*.json'))
            call('/api/admin/helpers/'+str(b),dict(action='invite',email='south@example.test',language='en',entire=True))
            link=mail(browser,site,'south@example.test','en',previous)
            two.evaluate('u=>location.assign(u)',link)
            two.locator('.accept').wait_for()
            assert '#' not in two.url
            expect(two.locator('input[autocomplete=given-name]')).to_have_count(0)
            two.locator('.accept').click()
            selector=two.locator('app-day .tournament')
            selector.get_by_role('combobox').click()
            expect(selector.get_by_role('option')).to_have_count(2)
            selector.get_by_role('option').nth(1).click()
            expect(two.locator('app-day .game')).to_have_count(36)
            two.reload()
            expect(two.locator('app-day .game')).to_have_count(36)
            two.evaluate('u=>location.assign(u)',link)
            expect(two.locator('main [role=alert]')).to_be_visible()
            assert '#' not in two.url
            print('Helper login, second assignment, persisted selection and invitation replay passed',flush=True)
        print('PASS',flush=True)


if __name__=='__main__':
    base.main(run,with_media=False,restart_review=True)
