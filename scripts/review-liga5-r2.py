"""Exercise LIGA5-R2A in real Microsoft Edge against the disposable local review API."""
import argparse
import importlib.util
import os
import re
import uuid
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('review', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
out = base.ROOT / 'artifacts/liga5-r2a'
screens = Path(os.environ.get('LIGACUP_REVIEW_SCREENS', base.ROOT / 'docs/reviews/LIGA5-R2A-screens'))
screens.mkdir(exist_ok=True)
parser = argparse.ArgumentParser()
mode = parser.add_mutually_exclusive_group()
mode.add_argument('--owner',action='store_true')
mode.add_argument('--mixed',action='store_true')
args = parser.parse_args()
base.OUT = out / ('owner-run' if args.owner else 'mixed-run' if args.mixed else 'sport-run')
base.OUT.mkdir(parents=True,exist_ok=True)
port = 42892 if args.owner else 42893 if args.mixed else 42891
base.WEB = f'http://127.0.0.1:{port}'
base.API = f'http://127.0.0.1:{port+10000}'
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST',str(out/'web/browser'))
os.environ.setdefault('LIGACUP_REVIEW_API_DLL',str(base.ROOT/'LigaCup.API/bin/Debug/net10.0/LigaCup.API.dll'))
os.environ['Registration__Public']='true' if args.mixed else 'false'
os.environ['Registration__Offers']='false'


def review(pw,password,media):
    with pw.chromium.launch(channel='msedge',headless=True) as browser:
        ctx=browser.new_context(viewport={'width':1440,'height':1000},locale='da-DK',timezone_id='Europe/Copenhagen')
        page=ctx.new_page()
        page.set_default_timeout(6500)
        errors=[]
        page.on('pageerror',lambda e: errors.append(str(e)))
        page.on('response',lambda r:print('HTTP',r.status,r.url.split('?')[0],flush=True) if r.status>=400 and '/api/' in r.url else None)
        def request(path,body=None,method=None,public=False):
            headers={} if public else auth_headers
            if body is not None: headers={**headers,'Idempotency-Key':str(uuid.uuid4())}
            r=ctx.request.fetch(base.API+path,method=method or ('POST' if body is not None else 'GET'),data=body,headers=headers)
            assert r.ok,(path,r.status,r.text()[:240])
            return r.json() if r.body() else None
        auth=request('/api/auth/login',dict(username='review-owner',password=password),public=True)
        auth_headers={'Authorization':'Bearer '+auth['token']}
        request('/api/admin/organization/contacts',dict(email='cup@example.test',label='Testklub',purpose='Tournament',active=True,verified=True,tournamentEligible=True,tournamentDefault=True))
        page.goto(base.WEB)
        page.evaluate("""a=>{localStorage.setItem('ligacup.auth',JSON.stringify(a));localStorage.setItem('ligacup.language','da');
          localStorage.setItem('ligacup-guide-hint-dismissed','true')}""",auth)
        def goto(path,selector):
            page.goto(base.WEB+path)
            expect(page.locator(selector).first).to_be_visible()
        def button(text):return page.get_by_role('button',name=text,exact=True)
        def shot(name,full=False):
            page.evaluate("window.scrollTo({top:0,behavior:'instant'})")
            page.wait_for_timeout(240)
            assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'),name
            if not args.owner and name in {
                '03-single','03-mobile','04-teams','05-allocation','05-groups','06-generator','06-schedule',
                '11-quote','12-conversion','19-mixed'
            }:
                page.screenshot(path=screens/(name+'.png'),full_page=full,animations='disabled')
            print(name,flush=True)
        def switch_language():
            page.locator('button[appLanguage]:visible').first.click()
        def nav(key):
            page.locator('.work-side .event-nav a[href$="/'+key+'"]').click()
        def choose(host,label):
            host.locator('.trigger').click()
            page.get_by_role('option',name=label,exact=True).click()
        def load_cup(slug):return request('/api/admin/tournaments/'+slug)
        def create(name,paid=False):
            goto('/admin/org/create','.steps')
            expect(page.locator('.steps button')).to_have_count(5)
            page.get_by_label('Navn',exact=True).fill(name)
            picker=page.locator('app-date-time-picker').first
            picker.locator('.picker-input').click()
            picker.locator('.calendar-header > button').last.click()
            picker.locator('.days button:not(.other-month)').nth(16).click()
            picker.locator('input[type=time]').fill('10:00')
            picker.locator('.picker-input').click()
            if not paid:
                button('+ Nyt spillested').click()
                editor=page.locator('app-venue-editor')
                editor.get_by_label('Vejadresse').fill('Sportsvej 9')
                editor.get_by_label('Postnummer').fill('8000')
                editor.get_by_label('By',exact=True).fill('Aarhus')
                for i in [1,2,3]:
                    button('+ Tilføj bane').click()
                    expect(editor.locator('.pitch')).to_have_count(i)
                    editor.get_by_label('Banenavn',exact=True).last.fill('Bane '+str(i))
                    editor.get_by_label('Banenummer eller kode').last.fill(str(i))
                editor.locator('xpath=..').evaluate('el=>el.scrollTop=0')
                shot('01-venue')
                button('Gem spillested').click()
                expect(editor).to_have_count(0)
            else:
                choose(page.locator('fieldset.panel app-select').first,'Sportsvej 9, 8000 Aarhus, Danmark')
            expect(page.locator('.venue-summary')).to_contain_text('Sportsvej')
            def next_step():page.locator('footer.actions button.primary').click()
            next_step()
            button('+ Tilføj kategori').click()
            choose(page.locator('.category app-select').nth(1),'7v7')
            next_step()
            if paid:
                choose(page.locator('fieldset.panel app-select').first,'Gebyr pr. spiller')
                page.locator('input[inputmode=decimal]').first.fill('50')
            page.locator('input[min="1"]').first.fill('12')
            page.locator('input[min="0"]').first.fill('9' if not paid else '2')
            if paid:shot('09-price')
            next_step()
            next_step()
            expect(page.locator('.review')).to_be_visible()
            with page.expect_response(lambda r:'/api/admin/organizer/events/0' in r.url and r.request.method=='POST') as saved:
                button('Gem kladde').click()
            assert saved.value.ok,saved.value.text()[:250]
            data=saved.value.json()
            slug=data['preview']['slug']
            assert data['preparation']['teams']==0 and data['defaultSquadLimit']==12
            assert data['offerings'][0]['playingFormat']=='7v7'
            assert data['preparation']['online'] is False
            goto('/admin/tournaments/'+slug,'.metric-strip')
            return slug
        def generate(expected):
            if expected==9:
                page.get_by_role('link',name='Generer kampprogram').click()
            else:
                nav('schedule')
            page.locator('.fixture-generator').wait_for()
            expect(page.locator('.fixture-tools')).not_to_contain_text('Erstat eksisterende')
            if expected==9:
                page.set_viewport_size(dict(width=390,height=844))
                shot('06-generator-mobile')
                page.set_viewport_size(dict(width=1440,height=1000))
                shot('06-generator',True)
            with page.expect_response(lambda r:r.url.endswith('/fixtures') and r.request.method=='POST') as saved:
                button('Generer kampprogram').click()
            assert saved.value.ok,saved.value.text()[:180]
            expect(page.locator('.fixture-summary')).to_have_count(expected)
            cup=load_cup(page.url.split('/')[-2])
            assert len(cup['matches'])==expected
            for m in cup['matches']:
                assert m['kickoffUtc'] and m['pitchLabel'] in ['1','2','3']
                for other in cup['matches']:
                    if m['id']!=other['id'] and m['kickoffUtc']==other['kickoffUtc']:
                        assert m['pitchLabel']!=other['pitchLabel']
                        assert not ({m['homeTeamId'],m['awayTeamId']} & {other['homeTeamId'],other['awayTeamId']})
            return cup
        try:
            if args.mixed:
                mixed(page,request,goto,shot)
                assert not errors,errors[:2]
                return
            slug=create('Fjord Cup')
            expect(page.locator('.metric-strip')).to_contain_text('Deltagende hold')
            shot('02-overview')
            nav('teams')
            expect(button('Tilføj hold')).to_have_class(re.compile('primary'))
            expect(button('Tilføj flere hold')).to_have_class(re.compile('secondary'))
            imported=page.get_by_role('link',name='Hent fra tilmeldinger')
            expect(imported).to_have_class(re.compile('outlined'))
            capacity=page.locator('.capacity strong')
            expect(capacity).to_have_text(['0 / 9','9'])
            button('Tilføj hold').click()
            name_input=page.locator('.create-team input').first
            expect(name_input).to_be_focused()
            name_input.fill('  ')
            expect(button('Gem hold')).to_be_disabled()
            name_input.fill('Nord IF')
            page.locator('.create-team input').last.fill('NIF')
            name_input.press('Enter')
            expect(page.locator('.team-choice')).to_have_count(1)
            expect(capacity).to_have_text(['1 / 9','8'])
            button('Tilføj hold').click()
            expect(name_input).to_have_value('')
            name_input.fill('Fjord 1')
            shot('03-single')
            page.set_viewport_size(dict(width=390,height=844))
            shot('03-mobile',True)
            page.set_viewport_size(dict(width=1440,height=1000))
            page.locator('.create-team button.neutral').click()
            expect(button('Tilføj hold')).to_be_focused()
            button('Tilføj flere hold').click()
            page.locator('textarea').first.fill('Nord IF\n\n Fjord 1\nFjord 1 ')
            button('Gennemse listen').click()
            expect(page.locator('ol .danger-text')).to_have_count(2)
            page.locator('textarea').first.fill('Fjord 1\nFjord 2\nEngby\n\nSyd BK\nVester IF\nSkovby\nHavnen\n Øster IK ')
            button('Gennemse listen').click()
            shot('03-bulk',True)
            button('Gem alle hold').click()
            expect(page.locator('.team-choice')).to_have_count(9)
            expect(capacity).to_have_text(['9 / 9','0'])
            expect(page.get_by_text('8 hold tilføjet',exact=True)).to_be_visible()
            switch_language()
            expect(page.get_by_text('8 teams added',exact=True)).to_be_visible()
            switch_language()
            shot('04-teams',True)
            nav('groups')
            choose(page.locator('[data-guide-target=admin-structure] app-select').first,'Kun puljespil')
            page.get_by_label('Antal puljer').fill('3')
            page.set_viewport_size(dict(width=390,height=844))
            shot('05-allocation-mobile')
            page.set_viewport_size(dict(width=1440,height=1000))
            shot('05-allocation',True)
            button('Opret puljer og fordel hold automatisk').click()
            cards=page.locator('.group-card')
            expect(cards).to_have_count(3)
            expect(cards.filter(has_text='Ingen pulje')).to_have_count(0)
            first_group=cards.first.locator('h4').inner_text().split(' · ')[0]
            choose(cards.first.locator('.group-team app-select').first,'Ingen pulje')
            expect(cards).to_have_count(4)
            unassigned=cards.filter(has_text='Ingen pulje')
            expect(unassigned.locator('.group-team')).to_have_count(1)
            choose(unassigned.locator('app-select'),first_group)
            expect(cards).to_have_count(3)
            for i in range(3):expect(cards.nth(i).locator('.group-team')).to_have_count(3)
            shot('05-groups',True)
            page.set_viewport_size(dict(width=390,height=844))
            shot('05-groups-mobile')
            page.set_viewport_size(dict(width=1440,height=1000))
            cup=generate(9)
            assert len(cup['teams'])==9 and len(cup['groups'])==3
            shot('06-schedule',True)
            expect(page.locator('.fixture-tools')).not_to_have_attribute('open','')
            page.locator('.fixture-tools summary').click()
            expect(page.get_by_label('Erstat eksisterende kampe')).not_to_be_checked()
            page.locator('.fixture-tools summary').click()
            nav('groups')
            expect(page.locator('.group-card')).to_have_count(3)
            expect(page.locator('.allocation')).to_have_count(0)
            expect(page.get_by_role('link',name='Generer kampprogram')).to_have_count(0)
            nav('schedule')
            page.locator('.fixture-summary').last.click()
            page.locator('.schedule-row input[type=time]').fill('11:00')
            with page.expect_response(lambda r:'/matches/' in r.url and r.request.method=='PUT') as edited:
                page.locator('.schedule-actions button.primary').click()
            assert edited.value.ok
            expect(page.locator('.fixture-summary').filter(has_text='11:00')).to_have_count(1)
            nav('publication')
            button('Offentliggør').click()
            page.locator('app-confirm-dialog dialog[open] button').last.click()
            expect(button('Afpublicer')).to_be_visible()
            published=request('/api/listings/'+slug,public=True)
            assert not published['registrationEnabled'] and published['offerings'][0]['availability']!='Open'
            assert published['offerings'][0]['availableToNewTeams']==0
            cup_slug=cup['tournament']['slug']
            match=cup['matches'][0]
            goto('/admin/tournaments/'+cup_slug+'/live?match='+str(match['id']),'.scorer')
            with page.expect_response(lambda r:'/score/home/1' in r.url and r.request.method=='POST') as score:
                page.locator('.scorer button.primary').first.click()
            assert score.value.ok
            expect(page.locator('.scorer .value').first).to_have_text('1')
            with page.expect_response(lambda r:r.url.endswith('/status') and r.request.method=='PUT') as status:
                button('Slut').click()
            assert status.value.ok
            expect(page.locator('td.points').filter(has_text='3')).to_have_count(1)
            finished=load_cup(cup_slug)
            assert any(row['points']==3 for table in finished['tables'] for row in table['rows'])
            shot('07-live',True)
            goto('/admin/tournaments/'+slug,'.metric-strip')
            shot('08-navigation')
            for width in [820,390]:
                page.set_viewport_size(dict(width=width,height=864))
                shot('08-'+str(width)+'-spacing',True)
            page.locator('button.menu-toggle').click()
            shot('08-mobile-menu')
            page.keyboard.press('Escape')
            page.set_viewport_size(dict(width=1440,height=1000))
            second=create('Eng Cup',True)
            nav('registrations')
            page.locator('.heading a.primary').click()
            reg=page.locator('.registration')
            reg.locator('input[maxlength="120"]').first.fill('Engby A')
            reg.locator('input[type=number]').first.fill('13')
            reg.locator('button.primary').click()
            expect(reg.locator('[role=alert]')).to_contain_text('1–12')
            reg.locator('input[type=number]').first.fill('8')
            reg.locator('button.secondary').click()
            reg.locator('input[maxlength="120"]').last.fill('Engby B')
            reg.locator('input[type=number]').last.fill('10')
            shot('10-manual',True)
            reg.locator('button.primary').click()
            for field,value in zip(['organization','name','email','tel'],['Engby IF','Test Coach','coach@example.test','44440012']):
                reg.locator('input[autocomplete='+field+']').fill(value)
            reg.locator('button.primary').click()
            expect(reg.locator('.total')).to_contain_text('900')
            expect(reg.locator('.total')).to_contain_text('Samlet deltagergebyr')
            switch_language()
            expect(reg.locator('.total')).to_contain_text('Total participation fee')
            switch_language()
            shot('11-quote',True)
            with page.expect_response(lambda r:r.url.endswith('/manual') and r.request.method=='POST') as result:
                reg.locator('button.primary').click()
            receipt=result.value.json()
            assert [r['feeMinor'] for r in receipt['teams']]==[40000,50000]
            assert receipt['totals']==[{'currency':'DKK','feeMinor':90000}]
            expect(reg.locator('.confirmation')).to_contain_text('Tilmelding gemt')
            expect(reg.locator('.total')).to_contain_text('Samlet deltagergebyr')
            shot('11-receipt',True)
            nav('registrations')
            for name in ['Engby A','Engby B']:
                page.locator('tbody').get_by_role('button',name=name,exact=True).click()
                button('Bekræft plads').click()
                page.locator('dialog[open] button.primary').click()
                expect(page.locator('dialog[open] .state')).to_have_attribute('data-state','Accepted')
                page.locator('dialog[open] .dialog-head button').click()
                expect(page.locator('dialog[open]')).to_have_count(0)
            nav('teams')
            expect(capacity).to_have_text(['2 / 2','0'])
            expect(page.locator('.team-choice')).to_have_count(0)
            imported.click()
            expect(page.locator('.conversion li')).to_have_count(2)
            expect(page.locator('dialog[open] h2')).to_contain_text('Overfør til turnering')
            shot('12-conversion')
            button('Bekræft overførsel').click()
            expect(page.locator('tbody .linked')).to_have_count(2)
            if page.locator('.capacity-toggle').get_attribute('aria-expanded')=='false': page.locator('.capacity-toggle').click()
            switch_language()
            page.locator('.category .text-btn').last.click()
            expect(page.locator('dialog[open] h2')).to_contain_text('Transfer to tournament')
            expect(button('Confirm transfer to tournament')).to_be_disabled()
            page.keyboard.press('Escape')
            switch_language()
            shot('13-registered')
            nav('teams')
            expect(page.locator('.team-choice')).to_have_count(2)
            expect(capacity).to_have_text(['2 / 2','0'])
            cup2=generate(2)
            assert sorted(t['squadSize'] for t in cup2['teams'])==[8,10]
            goto('/admin/org/plan/'+second+'/registration','fieldset.panel')
            shot('14-settings')
            page.locator('.terms summary').first.click()
            page.get_by_label('Brug stævnets gebyr').uncheck()
            page.get_by_label('Brug stævnets trupgrænse').uncheck()
            expect(page.locator('.terms summary')).to_contain_text('Gratis')
            shot('14-overrides',True)
            page.get_by_label('Brug stævnets gebyr').check()
            page.get_by_label('Brug stævnets trupgrænse').check()
            nav('venue')
            expect(page.locator('.venue-summary')).to_be_visible()
            shot('15-pitches')
            nav('categories')
            page.locator('.category summary').first.click()
            shot('16-categories')
            nav('info')
            title=page.get_by_label('Navn',exact=True).first
            expect(title).to_have_value('Eng Cup')
            title.fill('Unsaved Cup')
            nav('practical')
            page.locator('app-confirm-dialog dialog[open] button').first.click()
            expect(title).to_have_value('Unsaved Cup')
            title.fill('Eng Cup')
            nav('practical')
            expect(page.locator('.work-side a.current')).to_have_attribute('href',re.compile('/practical$'))
            page.go_back()
            expect(title).to_have_value('Eng Cup')
            page.go_forward()
            expect(page.locator('.work-side a.current')).to_have_attribute('href',re.compile('/practical$'))
            page.evaluate("localStorage.setItem('ligacup.language','en')")
            goto('/admin/tournaments/'+slug,'.metric-strip')
            expect(page.locator('.work-side .event-nav')).to_contain_text('Team registrations')
            expect(page.locator('.metric-strip')).to_contain_text('Participating teams')
            shot('17-english')
            nav('teams')
            expect(button('Add team')).to_be_visible()
            expect(button('Add multiple teams')).to_be_visible()
            expect(page.get_by_role('link',name='Import from registrations')).to_be_visible()
            expect(page.locator('.capacity')).to_contain_text('Available places')
            assert not errors,errors[:2]
            print('PASS A + B',flush=True)
            if args.owner:
                # A blank, editable event lets the owner try the same workflow from the start.
                venue=request('/api/admin/organizer/venues')[0]
                request('/api/admin/organizer/events/0',dict(name='Dal Cup',tournamentDateUtc='2027-05-30T08:00:00Z',
                    venueVersionId=venue['versionId'],pitches=['1','2','3'],wizardStep=5,defaultFeeMinor=0,
                    defaultCurrency='DKK',defaultPricingModel='Free',defaultSquadLimit=12,defaultCapacity=9,
                    listing=dict(version=0,publication='Draft',contactIds=[],offerings=[dict(name='U9 · 7v7',
                        playingFormat='7v7',age='U9',active=True,inheritFee=True,inheritCapacity=True,currency='DKK')])))
                page.evaluate("localStorage.setItem('ligacup.language','da')")
                with pw.chromium.launch(channel='msedge',headless=False,args=['--start-maximized']) as visible:
                    owner=visible.new_context(no_viewport=True,locale='da-DK',timezone_id='Europe/Copenhagen',
                                              storage_state=ctx.storage_state())
                    tab=owner.new_page()
                    tab.goto(base.WEB+'/admin/tournaments/'+slug)
                    expect(tab.locator('.metric-strip').first).to_be_visible(timeout=15000)
                    print('Owner ready',tab.url,flush=True)
                    tab.wait_for_event('close',timeout=0)
        except Exception:
            if not page.is_closed():
                print(page.url,errors[:2],page.locator('body').inner_text()[-1050:],flush=True)
                page.screenshot(path=out/'failure.png')
            raise


def mixed(page,request,goto,shot):
    venue=request('/api/admin/organizer/venues/0',dict(version=0,archived=False,details=dict(street='Parkvej 8',postalCode='8000',city='Aarhus',
        pitches=[dict(identifier='A',name='A',active=True)])))
    events='/api/admin/organizer/events/'
    state=request(events+'0',dict(name='Park Cup',tournamentDateUtc='2027-05-30T08:00:00Z',venueVersionId=venue['versionId'],pitches=['A'],
        wizardStep=5,defaultFeeMinor=5000,defaultCurrency='DKK',defaultPricingModel='PerPlayer',defaultSquadLimit=12,defaultCapacity=3,
        listing=dict(version=0,publication='Published',contactIds=[],offerings=[
          dict(name='U9',active=True,inheritFee=True,inheritCapacity=True,currency='DKK'),
          dict(name='U11',active=True,pricingModel='Free',feeMinor=0,currency='DKK',capacity=0,inheritSquadLimit=False,sortOrder=1)])))
    slug=state['preview']['slug']
    assert all(state['preparation'][k]==0 for k in ['teams','matches','groups','registered'])
    public='/api/listings/'+slug
    reg='/api/admin/registrations/'+slug
    work='/admin/tournaments/'+slug
    first,second=request(public,public=True)['offerings']
    assert first['pricingModel']=='PerPlayer' and first['squadLimit']==12 and second['pricingModel']=='Free' and not second['squadLimit']
    goto('/'+slug,'app-listing-detail .options')
    shot('18-published-empty',True)
    request(reg+'/settings',dict(version=state['version'],capacity=3,waitingList=True,offerMinutes=60))
    category=first['id']
    cup=request(events+str(state['preview']['id'])+'/categories/'+str(category)+'/prepare?version='+str(state['version']+1),{})['slug']
    tournament='/api/admin/tournaments/'+cup
    teams='/api/admin/tournaments/'+str(request(tournament)['tournament']['id'])+'/teams'
    request(teams,dict(name='Park IF'))
    for i,name in enumerate(['Fjord U9','Engby','Syd BK']):
        online=i>0
        path=public+'/registration' if online else reg+'/manual'
        line=dict(offeringId=category,playerCount=8+i)
        quote=request(path+'/quote',[line],public=online)
        submitted=request(path,dict(club=name,country='DK',contact=dict(name='Test Coach',email='test@example.test',phone='44440001'),
            teams=[dict(name=name,**line)],reviewToken=quote['reviewToken'],acknowledgeWaiting=i==2),public=online)
        assert submitted['totals']==([] if i==2 else [dict(currency='DKK',feeMinor=5000*(8+i))])
    token=request(reg+'/conversion',dict(category=category))['token']
    for expected in [2,0]:
        assert request(reg+'/conversion',dict(category=category,preview=token))['added']==expected
    metrics=request(reg+'/capacity',{})['metrics']
    print('Mixed',metrics,flush=True)
    assert metrics['occupied']==3 and metrics['registered']==2 and metrics['waiting']==1 and metrics['available']==0
    assert len(request(tournament)['teams'])==3
    public_view=request(public,public=True)
    assert public_view['offerings'][0]['occupied']==3 and '@example.test' not in str(public_view['offerings'])
    goto(work+'/registrations','.metrics')
    expect(page.locator('tbody .linked')).to_have_count(2)
    if page.locator('.capacity-toggle').get_attribute('aria-expanded')=='false': page.locator('.capacity-toggle').click()
    expect(page.locator('tbody')).to_contain_text(re.compile(r'Gebyr ved accepteret plads:\s+500\s+kr'))
    shot('19-mixed',True)
    page.locator('button[appLanguage]:visible').first.click()
    expect(page.locator('tbody')).to_contain_text('Fee if the place is accepted: ')
    page.locator('button[appLanguage]:visible').first.click()
    goto(work+'/teams','.category-selection')
    page.locator('.category-selection .trigger').click()
    page.get_by_role('option',name='U9',exact=True).click()
    expect(page.locator('.team-choice')).to_have_count(3)
    expect(page.locator('.capacity strong')).to_have_text(['3 / 3','0'])
    shot('20-mixed-teams')
    side=page.locator('.work-side')
    side.locator('a[href$="/groups"]').click()
    expect(page).to_have_url(re.compile('/'+cup+'/groups$'))
    toggle=side.locator('.section-toggle').first
    if toggle.get_attribute('aria-expanded')=='true':toggle.click()
    page.reload()
    expect(toggle).to_have_attribute('aria-expanded','false')
    expect(side.locator('a[href$="/groups"]')).to_be_visible()
    page.locator('.category-selection .trigger').click()
    page.get_by_role('option',name='U11',exact=True).click()
    expect(page).to_have_url(re.compile('park-cup-u11/groups$'))
    expect(page.locator('.category-selection')).to_contain_text('U11')
    print('PASS C + D',flush=True)


if __name__=='__main__':
    base.main(review,with_media=False)
