"""Local-only helper rehearsal. Use synthetic SQLite, development testmail and isolated Edge sessions."""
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
base.OUT = base.ROOT/'artifacts/transient/LIGA9'
base.OUT.mkdir(exist_ok=True, parents=True)
interactive = '--owner-review' in sys.argv
verify = '--verify' in sys.argv or interactive
gallery = base.OUT/'checks' if verify else base.ROOT/'docs/reviews/LIGA9-gallery'
gallery.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42909', 'http://127.0.0.1:52909'
os.environ['LIGACUP_REVIEW_WEB_DIST'] = web or str(base.OUT/'final-web/browser')


def page(browser, auth=None, width=390, language='da'):
    p = browser.new_page(viewport=dict(width=width, height=890), locale='da-DK', timezone_id='Europe/Copenhagen')
    p.goto(base.WEB)
    p.evaluate("""([lang,auth])=>{localStorage.setItem('ligacup.language',lang);
                 if(auth) localStorage.setItem('ligacup.auth',JSON.stringify(auth))}""", [language, auth])
    return p


def shot(p, name):
    if verify:return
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
            shot(p, 'baseline-'+str(width))


if '--baseline' in sys.argv:
    os.environ['LIGACUP_REVIEW_WEB_DIST'] = str(base.OUT.parent/'LIGA8-INT/check-web/browser')
    base.main(baseline, with_media=False)
    sys.exit()

import base64
import subprocess
import psutil
import re
import uuid
from concurrent.futures import ThreadPoolExecutor
from urllib.request import Request, urlopen
from urllib.error import HTTPError

os.environ.update(Accounts__Enabled='true', Notifications__ExternalOnly='false')
sizes = (320,360,390,768,1366,1920)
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


def mail(browser,site,address,lang,exclude=()):
    for _ in range(60):
        for path in (site/'App_Data/account-mail').glob('*.json'):
            if path in exclude:continue
            msg=json.loads(path.read_text(encoding='utf-8'))
            if msg['To']!=address:continue
            link=re.search(r'http://127[.]0[.]0[.]1:42909/match-day/invitation#[A-F0-9]{64}[.](da|en)',msg['Body'])
            assert link and link[1]==lang
            if address!='match@example.test':
                source=msg['Html'].replace(link[0],'#').replace('cid:crest@ligacupfodbold.dk',
                    'data:image/png;base64,'+base64.b64encode((base.ROOT/'ligacup-web/src/app/assets/liga-cup-logo.png').read_bytes()).decode())
                assert link[0].split('#')[1] not in source
                p=browser.new_page(viewport=dict(width=620,height=850))
                p.set_content(source)
                shot(p,'mail-'+lang)
                p.close()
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
        shot(owner,'management')
        first=next(m for m in get()['matches'] if m['stage']=='Group' and m['pitchLabel']=='1')
        mid=first['id']
        print('Fixtures',len(get()['matches']),len(call(fixture.root+'fjordlys-u13',method='GET')['matches']),flush=True)
        for k,address in enumerate(['north@example.test','south@example.test','match@example.test']):
            panel.locator('.new').click()
            editor=panel.locator('.editor')
            editor.locator('input[type=email]').fill(address)
            if k==1:editor.locator('select').select_option('en')
            if k==0:shot(owner,'invitation')
            editor.locator('.check input').first.uncheck()
            if k<2:
                editor.locator('.choices input').nth(k).check()
                if k==0:
                    check(owner,'app-helpers',1366)
                    shot(owner,'pitch')
                    fixture.size(owner,320)
                    editor.scroll_into_view_if_needed()
                    shot(owner,'pitch-320')
                    fixture.size(owner,1366)
            else:
                editor.locator('.pool label').filter(has_text='#'+str(mid)+' ·').first.locator('input').check()
                shot(owner,'match')
            editor.locator('.save').click()
            expect(panel.locator('.person')).to_have_count(k+1)
        owner.evaluate('scrollTo(0,0)')
        shot(owner,'pending')
        def join(address,lang,name,width):
            p=page(browser,width=width,language=lang)
            p.set_default_timeout(12000)
            url=mail(browser,site,address,lang)
            p.evaluate('u=>location.assign(u)',url)
            p.locator('.accept').wait_for()
            assert '#' not in p.url
            if name=='Maja':shot(p,'accept')
            p.locator('input[autocomplete=given-name]').fill(name)
            p.locator('input[autocomplete=family-name]').fill('Fjord')
            if name=='Jonas':shot(p,'onboard')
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
            expect(p.locator('.saved')).to_have_text('Gemt')
            return start
        assert api.get(base.API+'/api/admin/payments/configuration',headers=h1).status==403
        assert api.post(base.API+'/api/admin/registrations/fjordlys-cup/entries/search',headers=h1,data={}).status==403
        assert api.post(base.API+fixture.root+str(a)+'/knockout/seed',headers=h1,data={}).status==403
        assert api.get(base.API+'/api/admin/organization/members',headers=h1).status==403
        assert send(h2,dict(action='start',revision=current()['revision'])).status==403
        owner.goto(admin+'/live?match='+str(mid))
        console=owner.locator('app-live-console .scorer')
        expect(console.locator('.value').first).to_have_text('0')
        action('.start')
        expect(extra.locator('.goal')).to_have_count(2)
        expect(parent.locator(target+' .live')).to_be_visible()
        shot(one,'active')
        check(one,'app-day',390)
        one.keyboard.press('Tab')
        assert one.evaluate("document.activeElement.matches(':focus-visible') && getComputedStyle(document.activeElement).outlineStyle!='none'")
        start=action('.goal',double=True)
        expect(parent.locator(target+' .score').first).to_contain_text('1')
        print('Tap to spectator upper bound ms',round(1000*(time.perf_counter()-start)),flush=True)
        expect(extra.locator('.score b').first).to_contain_text('1')
        expect(console.locator('.value').first).to_have_text('1')
        shot(one,'score')
        shot(parent,'spectator')
        if verify:
            assert public_frames,'No public live frame'
            for marker in ('@example.test','dutyid','actorid','command','proofdigest','north@example','maja fjord','match-manager'):
                assert not any(marker in frame for frame in public_frames),'Private field in public frame'
            print('Public frame field check passed',flush=True)
        action('.pause')
        expect(parent.locator(target)).to_contain_text('Tid stoppet')
        shot(one,'paused')
        action('.resume')
        expect(parent.locator(target+' .live')).to_be_visible()
        # A concurrent organizer command reaches the API after the phone builds a command, before it arrives.
        def collide(route):
            call('/api/live/matches/'+str(mid)+'/score/away/1')
            route.continue_()
        one.route(endpoint,collide,times=1)
        one.wait_for_timeout(500)
        one.locator('.goal').first.click()
        expect(one.locator('[role=alert]')).to_contain_text('En anden')
        expect(one.locator('.score b').last).to_contain_text('1')
        shot(one,'conflict')
        one.locator('.correct').click()
        one.locator('.pair input').last.fill('0')
        action('.commit')
        expect(parent.locator(target+' .score').last).to_have_text('0')
        one.context.set_offline(True)
        expect(one.locator('.goal').first).to_be_disabled()
        shot(one,'offline')
        restart()
        start=time.perf_counter()
        one.context.set_offline(False)
        expect(one.locator('.sync')).to_have_text('Opdateret',timeout=45000)
        print('Reconnect ms',round(1000*(time.perf_counter()-start)),flush=True)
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
            assert current()['homeScore']==2
            if committed:
                shot(one,'unconfirmed')
                one.reload()
            action('.retry')
            assert current()['homeScore']==(2 if committed else 3)
        expect(parent.locator(target+' .score').first).to_have_text('3',timeout=40000)
        one.locator('.finish').click()
        shot(one,'confirm')
        action('.commit')
        expect(coach.locator('app-standings-table').first.locator('td.points').first).to_have_text('3',timeout=35000)
        shot(one,'finished')
        shot(coach,'standings')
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
        shot(manager,'oversight')
        def duties():return call(helpers,method='GET')['duties']
        def edit(index,action,**kw):
            d=duties()[index]
            call(helpers,dict(action=action,id=d['id'],version=d['version'],**kw))
        edit(0,'edit',pitches=['L:2'])
        expect(one.locator('.game').first).to_contain_text('Bane 2')
        expect(one.locator('[role=alert]')).to_be_visible()
        edit(0,'revoke')
        expect(one.locator('app-day main')).to_contain_text('ingen kampe')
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
        assert send(h3,dict(action='finish',homePenalties=3,awayPenalties=2,revision=current()['revision'])).ok
        expect(coach.locator('.stage').nth(1)).to_contain_text(quarter['homeTeamName'])
        shot(coach,'bracket')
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
            rows=db.execute('SELECT ActorId, DutyId, DutyVersion, TournamentId, MatchId, Operation, AtUtc, Command, "Before", "After" FROM SportingEntries ORDER BY Id').fetchall()
            assert len({(r[0],r[7]) for r in rows})==len(rows)
            print('Audit rows',len(rows),'helper operations',sum(r[1]!=None for r in rows),flush=True)
            (gallery/'audit.json').write_text(json.dumps([dict(actor=r[0],duty=r[1],version=r[2],cup=r[3],match=r[4],operation=r[5],at=r[6],
                command=r[7],before=json.loads(r[8]),after=json.loads(r[9])) for r in rows],indent=2))
        if verify:
            # Exercise the helper-only login destination, a second invitation with an
            # existing account and the tournament selector without retaining another gallery.
            two.locator('app-day footer button').click()
            two.wait_for_url(base.WEB+'/')
            two.goto(base.WEB+'/login')
            two.locator('input[name=username]').fill('south@example.test')
            two.locator('input[name=password]').fill(password)
            two.locator('app-login button[type=submit]').click()
            two.locator('app-day .game').first.wait_for()
            expect(two.locator('app-day a[href="/admin"]')).to_have_count(0)
            previous=set((site/'App_Data/account-mail').glob('*.json'))
            call('/api/admin/helpers/'+str(b),dict(action='invite',email='south@example.test',language='en',entire=True))
            link=mail(browser,site,'south@example.test','en',previous)
            two.evaluate('u=>location.assign(u)',link)
            two.locator('.accept').wait_for()
            assert '#' not in two.url
            expect(two.locator('input[autocomplete=given-name]')).to_have_count(0)
            two.locator('.accept').click()
            selector=two.locator('app-day select').first
            expect(selector.locator('option')).to_have_count(2)
            selector.select_option(index=1)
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
