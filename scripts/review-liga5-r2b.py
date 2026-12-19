"""Run R2B in Microsoft Edge on a temporary local site. No hosted endpoints."""
import importlib.util
import json
import os
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('review', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
base.OUT = base.ROOT / 'artifacts/liga5-r2b'
base.OUT.mkdir(exist_ok=True, parents=True)
screens = Path(os.environ.get('LIGACUP_REVIEW_SCREENS', base.ROOT / 'docs/reviews/LIGA5-R2B-screens'))
screens.mkdir(exist_ok=True)
base.WEB = 'http://127.0.0.1:42894'
base.API = 'http://127.0.0.1:52894'
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT/'web/browser'))
os.environ.setdefault('LIGACUP_REVIEW_API_DLL', str(base.ROOT/'LigaCup.API/bin/Debug/net10.0/LigaCup.API.dll'))
os.environ.update(Registration__Public='false', Registration__Offers='false')


def review(pw, password, media):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        ctx = browser.new_context(viewport={'width':1440,'height':1000}, locale='da-DK', timezone_id='Europe/Copenhagen')
        page = ctx.new_page()
        page.set_default_timeout(8000)
        errors = []
        page.on('pageerror', lambda error: errors.append(str(error)))
        headers = {}
        def request(path, data=None, method=None, status=None):
            h = {**headers, 'Idempotency-Key':str(uuid.uuid4())} if data is not None else headers
            r = ctx.request.fetch(base.API+path, data=data, method=method or ('POST' if data is not None else 'GET'), headers=h)
            assert (r.status == status if status else r.ok), (path, r.status, r.text()[:300])
            return r.json() if r.body() else None
        def goto(path, selector):
            page.goto(base.WEB+path)
            expect(page.locator(selector).first).to_be_visible()
        def choose(host, label):
            host.locator('.trigger').click()
            page.get_by_role('option',name=label,exact=True).click()
        def shot(name, full=False):
            page.evaluate("window.scrollTo({top:0,behavior:'instant'})")
            page.wait_for_timeout(240)
            assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'),name
            page.screenshot(path=screens/(name+'.png'),full_page=full,animations='disabled')
            print(name, flush=True)
        def viewport(mobile):
            page.set_viewport_size(dict(width=390,height=844) if mobile else dict(width=1440,height=1000))
        def button(name):
            return page.get_by_role('button',name=name,exact=True)
        def language():
            page.locator('button[appLanguage]:visible').first.click()

        auth = request('/api/auth/login',dict(username='review-owner',password=password))
        headers['Authorization']='Bearer '+auth['token']
        request('/api/admin/organization/contacts',dict(email='cup@example.test',label='Testklub',purpose='Tournament',
            active=True,verified=True,tournamentEligible=True,tournamentDefault=True))
        page.goto(base.WEB)
        page.evaluate("""a=>{localStorage.setItem('ligacup.auth',JSON.stringify(a));localStorage.setItem('ligacup.language','da');
          localStorage.setItem('ligacup-guide-hint-dismissed','true')}""",auth)
        evidence = {'edge':browser.version, 'events':{}}
        try:
            goto('/admin/org/venues','.venue-directory')
            button('+ Nyt spillested').click()
            editor = page.locator('app-venue-editor')
            editor.get_by_label('Navn (valgfrit)').fill('Fjordby Idrætspark')
            editor.get_by_label('Vejadresse').fill('Sportsvej 9')
            editor.get_by_label('Postnummer').fill('8000')
            editor.get_by_label('By',exact=True).fill('Aarhus')
            choose(editor.locator('app-select').first,'Blandet')
            for code,name,env,surface in [('G','Bane 1','Udendørs','Naturgræs'),('A','Bane 2','Udendørs','Kunstgræs'),
                                          ('H1','Hal 1','Indendørs','Halgulv'),('H2','Hal 2','Indendørs','Kunstgræs')]:
                number=editor.locator('.pitch').count()+1
                button('+ Tilføj bane').click()
                expect(editor.locator('.pitch')).to_have_count(number)
                pitch=editor.locator('.pitch').last
                pitch.get_by_label('Banenavn',exact=True).fill(name)
                pitch.get_by_label('Banenummer eller kode').fill(code)
                choose(pitch.locator('app-select').nth(0),env)
                choose(pitch.locator('app-select').nth(1),surface)
            editor.locator('h3').evaluate("e=>e.closest('dialog').scrollTop=e.offsetTop-130")
            shot('01-venue')
            editor.locator('.pitch').last.evaluate("e=>e.scrollIntoView({block:'end'})")
            shot('02-halls')
            viewport(True)
            editor.locator('.pitch').last.evaluate("e=>e.scrollIntoView({block:'center'})")
            shot('03-mobile')
            viewport(False)
            with page.expect_response(lambda r:r.url.endswith('/venues/0') and r.request.method=='POST') as saved:
                button('Gem spillested').click()
            assert saved.value.ok,saved.value.text()[:300]
            venue=saved.value.json()
            assert venue['details']['environment']=='Mixed'
            assert venue['details']['pitches'][3]['surface']=='ArtificialGrass'

            goto('/admin/org/create','.steps')
            expect(page.locator('.steps button')).to_have_count(5)
            page.get_by_label('Navn',exact=True).fill('Fjordby Cup')
            picker=page.locator('app-date-time-picker').first
            picker.locator('.picker-input').click()
            picker.locator('.calendar-header > button').last.click()
            picker.locator('.days button:not(.other-month)').nth(16).click()
            picker.locator('input[type=time]').fill('10:00')
            picker.locator('.picker-input').click()
            choose(page.locator('fieldset.panel app-select').first,'Fjordby Idrætspark')
            env=page.locator('app-conditions-editor app-select').first
            expect(env).to_contain_text('Blandet')
            for name in ['Bane 1','Bane 2']:
                page.get_by_label(name,exact=False).uncheck()
            expect(env).to_contain_text('Indendørs')
            choose(env,'Blandet')
            page.get_by_label('Bane 1',exact=False).check()
            page.get_by_label('Bane 1',exact=False).uncheck()
            expect(env).to_contain_text('Blandet')
            for name in ['Bane 1','Bane 2']:
                page.get_by_label(name,exact=False).check()
            shot('04-wizard',True)
            page.locator('footer.actions button.primary').click()
            for age,fmt,where in [('U9','4v4','Indendørs'),('U11','7v7','Udendørs'),('U13','5v5',None)]:
                number=page.locator('details.category').count()+1
                button('+ Tilføj kategori').click()
                expect(page.locator('details.category')).to_have_count(number)
                card=page.locator('details.category').last
                choose(card.locator('app-select').nth(0),age)
                choose(card.locator('app-select').nth(1),fmt)
                if where: choose(card.locator('app-conditions-editor app-select'),where)
                if age=='U11':
                    panel=card.locator('app-conditions-editor')
                    panel.locator('summary').click()
                    panel.get_by_label('Brug stævnets underlag').uncheck()
                    panel.get_by_label('Kunstgræs').check()
                    panel.get_by_label('Kræv et af de valgte underlag').check()
            with page.expect_response(lambda r:r.url.endswith('/events/0') and r.request.method=='POST') as save:
                button('Gem kladde').click()
            assert save.value.ok,save.value.text()[:250]
            mixed=save.value.json()
            assert mixed['offerings'][2]['conditions']['environment'] is None
            assert mixed['offerings'][1]['conditions']['requireSurface']
            assert mixed['offerings'][0]['playingFormat']=='4v4'
            mixed['publication']='Published'
            mixed=request('/api/admin/commercial/'+str(mixed['preview']['id']),mixed)
            slug=mixed['preview']['slug']
            goto('/admin/org/plan/'+slug+'/categories','.category')
            page.locator('.category').nth(1).locator('summary').first.click()
            page.locator('.category').nth(1).locator('app-conditions-editor summary').click()
            shot('05-category',True)
            viewport(True)
            expect(page.locator('.edit-label').first).to_have_css('white-space','nowrap')
            shot('06-category-mobile',True)
            viewport(False)
            goto('/admin/org/plan/'+slug+'/venue','app-conditions-editor')
            shot('07-tournament',True)

            events='/api/admin/organizer/events/'
            start=(datetime.now(timezone.utc)+timedelta(days=65)).replace(hour=8,minute=0,second=0,microsecond=0)
            def create(name,environment,pitches,fmt,surface=None,published=True):
                terms=dict(environment=None,surfaces=[surface] if surface else None,requireSurface=bool(surface))
                return request(events+'0',dict(name=name, tournamentDateUtc=start.isoformat(),venueVersionId=venue['versionId'],
                    pitches=pitches,wizardStep=5,defaultCurrency='DKK',listing=dict(version=0,contactIds=[],
                    publication='Published' if published else 'Draft',conditions=dict(environment=environment,surfaces=[]),
                    offerings=[dict(name='U10',age='U10',playingFormat=fmt,conditions=terms,active=True,currency='DKK')])))
            indoor=create('Vinterbold','Indoor',['H1','H2'],'5v5')
            outdoor=create('Engby Cup','Outdoor',['G','A'],'7v7','ArtificialGrass')
            blocked=create('Skovby Cup','Indoor',['G','A'],'3v3',published=False)
            create('Park Cup','Unspecified',['G','A'],'3v3')
            def schedule(state,allowed):
                title=state['preview']['title']
                version=state['version']
                path=events+str(state['preview']['id'])+'/categories/'
                games=[]
                for i,category in enumerate(state['offerings']):
                    slug=request(path+str(category['id'])+'/prepare?version='+str(version+i),{})['slug']
                    read='/api/admin/tournaments/'+slug
                    cup=request(read)
                    write='/api/admin/tournaments/'+str(cup['tournament']['id'])
                    for name in ['Fjord IF','Skovby BK','Engby','Sydbyen']:
                        request(write+'/teams',dict(name=name))
                    cup=request(read)
                    request(write+'/groups/allocate',dict(count=1,teamIds=[t['id'] for t in cup['teams']],revision=cup['tournament']['revision']))
                    if not allowed:
                        goto('/admin/tournaments/'+slug+'/schedule','.fixture-generator')
                        with page.expect_response(lambda r:r.url.endswith('/fixtures') and r.request.method=='POST') as failed:
                            button('Generer kampprogram').click()
                        assert failed.value.status==400 and 'facilities' in failed.value.json()['errors']
                        expect(page.locator('p.feedback')).to_contain_text('Vælg en aktiv')
                        assert not request(read)['matches']
                        evidence['rejection']=dict(status=400,errors=failed.value.json()['errors'],matches=0)
                        shot('11-rejected')
                        continue
                    assert request(write+'/fixtures',dict(includeGroupStage=True))['generated']==6
                    cup=request(read)
                    assert len(cup['groups'])==1 and len(cup['matches'])==6
                    if state==outdoor:
                        m=dict(cup['matches'][-1])
                        path_match=write+'/matches/'+str(m['id'])
                        m.pop('pitchLabel')
                        m.update(pitchNumber=1,kickoffUtc=(start+timedelta(hours=2)).isoformat())
                        assert 'facility' in request(path_match,m,'PUT',400)['errors']
                        m['pitchNumber']=2
                        assert request(path_match,m,'PUT')['pitchLabel']=='A'
                        evidence['outdoorManualEdit']={'G':400,'A':200}
                        cup=request(read)
                    for m in cup['matches']:
                        assert m['pitchLabel'] in allowed[i] and m['kickoffUtc']
                        assert m['pitchLabel']==state['planning']['pitches'][m['pitchNumber']-1]
                        for other in games:
                            if abs((datetime.fromisoformat(m['kickoffUtc'])-datetime.fromisoformat(other['kickoffUtc'])).total_seconds())<900:
                                assert m['pitchLabel']!=other['pitchLabel']
                                assert not {m['homeTeamId'],m['awayTeamId']}.intersection(other['teams'])
                        games.append(dict(category=category['name'],teams=[m['homeTeamId'],m['awayTeamId']],
                            kickoffUtc=m['kickoffUtc'],pitchLabel=m['pitchLabel']))
                    if state!=mixed or i==2:
                        goto('/admin/tournaments/'+slug+'/schedule','.fixture-summary')
                        expect(page.locator('.fixture-summary')).to_have_count(6)
                        expect(page.get_by_text('Egnede baner',exact=False).first).to_be_visible()
                        shot('10-mixed' if state==mixed else '08-indoor' if state==indoor else '09-outdoor',True)
                        if state==outdoor:
                            page.locator('.fixture-summary').first.click()
                            field=page.locator('.schedule-row app-select').last
                            field.locator('.trigger').click()
                            expect(page.get_by_role('option',name='G · Bane 1 · Udendørs · Naturgræs',exact=True)).to_have_attribute('aria-disabled','true')
                            expect(page.get_by_role('option',name='A · Bane 2 · Udendørs · Kunstgræs',exact=True)).to_have_attribute('aria-disabled','false')
                            shot('18-manual',True)
                            page.keyboard.press('Escape')
                            # Configuration changes do not rewrite previous fixtures. The organizer sees which ones to review.
                            url='/api/admin/commercial/'+str(state['preview']['id'])
                            settings=request(url)
                            settings['offerings'][0]['conditions']['surfaces']=['NaturalGrass']
                            changed=request(url,settings)
                            goto('/admin/tournaments/'+slug+'/schedule','.pitch-warning')
                            expect(page.locator('.pitch-warning')).to_have_count(6)
                            assert request(read)['matches']==cup['matches']
                            shot('19-review',True)
                            changed['offerings'][0]['conditions']['surfaces']=['ArtificialGrass']
                            request(url,changed)
                evidence['events'][title]=games
            schedule(indoor,[['H1','H2']])
            schedule(outdoor,[['A']])
            schedule(mixed,[['H1','H2'],['A'],['H1','H2','G','A']])
            schedule(blocked,None)
            page.evaluate("localStorage.removeItem('ligacup.auth')")
            goto('/staevner/oversigt','.filter-toggle')
            cards=page.locator('app-tournament-card')
            expect(cards).to_have_count(4)
            select=page.locator('.filters app-select').filter(has=page.get_by_role('combobox',name='Spillemiljø'))
            for value,name,count in [('Indendørs','12-indoor-filter',2),('Udendørs','13-outdoor-filter',2),('Blandet','14-mixed-filter',1)]:
                page.locator('.filter-toggle').click()
                choose(select,value)
                page.locator('app-drawer footer .primary').click()
                # Indoor and outdoor return the same count. Wait for the new directory response.
                if count==2:expect(page.locator('.cards')).to_contain_text('Vinterbold' if value=='Indendørs' else 'Engby Cup')
                expect(cards).to_have_count(count)
                assert 'Fjordby Cup' in cards.all_text_contents()[0] or 'Fjordby Cup' in cards.all_text_contents()[-1]
                shot(name)
            language()
            page.locator('.filter-toggle').click()
            select=page.locator('.filters app-select').filter(has=page.get_by_role('combobox',name='Playing environment'))
            expect(select).to_contain_text('Mixed')
            choose(select,'Outdoor')
            page.locator('app-drawer footer .primary').click()
            expect(cards).to_have_count(2)
            expect(page.locator('.cards')).to_contain_text('Outdoor · 7v7 · Artificial grass')
            viewport(True)
            shot('15-filter-en',True)
            goto('/'+slug,'app-listing-detail .options')
            expect(page.locator('.options')).to_contain_text('Indoor')
            expect(page.locator('.options')).to_contain_text('Outdoor · Artificial grass')
            shot('16-public-en',True)
            viewport(False)
            language()
            expect(page.locator('.options')).to_contain_text('Udendørs · Kunstgræs')
            shot('17-public')
            assert not errors,errors
            (screens/'schedules.json').write_text(json.dumps(evidence,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
            print('PASS R2B', browser.version,flush=True)
        except Exception:
            print(page.url,errors[:2],page.locator('body').inner_text()[-1250:],flush=True)
            page.screenshot(path=base.OUT/'failure.png')
            raise


if __name__=='__main__':
    base.main(review,with_media=False)
