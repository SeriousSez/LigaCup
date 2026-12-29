"""Exercise the real directory in Edge with a disposable loopback database only."""
import importlib.util
import json
import os
import re
import secrets
import time
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('review', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
base.OUT = base.ROOT / 'artifacts/discovery'
base.OUT.mkdir(exist_ok=True, parents=True)
screens = Path(os.environ.get('LIGACUP_REVIEW_SCREENS', base.OUT/'screens'))
screens.mkdir(exist_ok=True, parents=True)
base.WEB = 'http://127.0.0.1:42903'
base.API = 'http://127.0.0.1:52903'
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT/'web/browser'))
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Email__ExternalDelivery='false', Payments__Enabled='false')
directory = '/staevner/oversigt'
discover = base.API+'/api/listings/discover'


def seed(ctx, password, site):
    def post(path, body, auth=None):
        headers = {'Idempotency-Key': str(uuid.uuid4())}
        if auth:
            headers['Authorization'] = 'Bearer '+auth['token']
        response = ctx.request.post(base.API+'/api/'+path,data=body,headers=headers)
        assert response.ok,(path,response.status,response.text()[:250])
        return response.json() if response.body() else None

    admin = post('auth/login',dict(username='review-owner',password=password))
    post('admin/organization/contacts',dict(email='review@example.test',label='Testklub',purpose='Tournament',
        active=True,verified=True,tournamentEligible=True,tournamentDefault=True),admin)
    start=datetime.now(timezone.utc)+timedelta(days=65)
    for n, (name,longitude) in enumerate([('Forårscup',11.1),('Fjordby Forårsstævne for de yngste årgange',12.1),
          ('Sommerbold',17),('Fodboldfestival',None)]+[('Klubcup '+str(i),11.5+i/20) for i in range(1,11)]):
        details=dict(name='Arena '+str(n+1),pitches=[],country='Danmark',latitude=55.4 if longitude else None,longitude=longitude)
        venue=post('admin/organizer/venues/0',dict(version=0,archived=False,details=details),admin)
        categories=[dict(name='U9 · Gruppe A',age='U9',level='A',playingFormat='5v5',active=True,
                         currency='DKK',feeMinor=25000 if n%2 else 0)]
        if n==1:
            categories.append(dict(name='U11 · Gruppe B',age='U11',level='B',playingFormat='7v7',
                                   active=True,currency='DKK',feeMinor=40000))
        post('admin/organizer/events/0',dict(name=name, tournamentDateUtc=(start+timedelta(days=n)).isoformat(),
            venueVersionId=venue['versionId'],pitches=[],wizardStep=5,defaultCurrency='DKK',listing=dict(version=0,
            contactIds=[],publication='Published',conditions=dict(environment='Outdoor',surfaces=[]),offerings=categories)),admin)
    location=dict(displayName='Odense',locality='Odense',latitude=55.39594,longitude=10.38831,country='DK')
    address='review@example.test'
    secret=secrets.token_hex(16)
    team=dict(name='Fjordby Blå',club='Fjordby IF',country='DK',teamType='Youth',ageGroup='U9',
              playingFormat='5v5',level='A',location=location)
    post('account/signup',dict(person=dict(firstName='Maja',lastName='Lund',phone='12345678'),
         email=address,password=secret,confirmation=secret,language='da',team=team))
    for _ in range(60):
        mails=[json.loads(path.read_text(encoding='utf8')) for path in (site/'App_Data/account-mail').glob('*.json')]
        if mails:break
        time.sleep(.1)
    post('account/verify',dict(token=mails[0]['Body'].split('#')[1][:64]))
    participant=post('auth/login',dict(username=address,password=secret))
    post('account/teams',dict(name='Fjordby Rød',club='Fjordby IF',country='SE',teamType='Senior'),participant)
    return participant,admin


def review(pw,password,site):
    with pw.chromium.launch(channel='msedge',headless=True) as browser:
        ctx=browser.new_context(viewport=dict(width=1440,height=1000),locale='da-DK',timezone_id='Europe/Copenhagen')
        page=ctx.new_page()
        page.set_default_timeout(10000)
        expect.set_options(timeout=10000)
        errors,google=[],[]
        page.on('pageerror',lambda e: errors.append(str(e)))
        page.on('request',lambda r: google.append(True) if re.search(r'https://[^/]*(?:googleapis|gstatic|google)\.',r.url) else None)
        participant,admin=seed(ctx,password,site)
        print('Seeded loopback, Edge',browser.version,flush=True)
        page.goto(base.WEB+directory)
        page.evaluate("localStorage.setItem('ligacup-guide-hint-dismissed','true')")
        button=page.locator('.filter-toggle')
        dialog=page.locator('app-drawer dialog')
        primary=dialog.locator('footer .primary')
        reset=dialog.locator('footer .neutral')
        near=dialog.locator('app-club-location input')
        radius=dialog.locator('.places app-select').last
        cards=page.locator('app-tournament-card')
        count=page.locator('.summary [role=status]')
        search=page.locator('.search input')
        env=dialog.locator('.details app-select').last
        chips=page.locator('.chips')
        def choose(host,label):
            host.locator('.trigger').click()
            host.get_by_role('option',name=label,exact=isinstance(label,str)).first.click()
        def lang(code):
            if page.locator('html').get_attribute('lang')!=code:page.locator('button.lang').click()
            expect(page.locator('html')).to_have_attribute('lang',code)
        def size(w):
            page.set_viewport_size(dict(width=w,height={320:640,390:844,820:1180,1024:768}.get(w,1050)))
        def shot(name):
            page.wait_for_timeout(225)
            assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'),name
            if dialog.is_visible():
                assert dialog.evaluate("""d=>{let body=d.querySelector('[data-scroll-panel]'),f=d.querySelector('footer');
                    return body.scrollWidth<=body.clientWidth+1 && f.getBoundingClientRect().bottom<=innerHeight+1
                    && f.getBoundingClientRect().top>=body.getBoundingClientRect().bottom-1}"""),name
            page.screenshot(path=screens/(name+'.png'),animations='disabled')
        def open_drawer():
            button.click()
            expect(dialog).to_be_visible()
            page.wait_for_timeout(220)
        def close():
            page.keyboard.press('Escape')
            expect(button).to_be_focused()
        def city():
            near.fill('ODEN')
            near.press('ArrowDown')
            expect(near).to_have_attribute('aria-activedescendant',re.compile('-0$'))
            near.press('Enter')
            expect(near).to_have_value('Odense')
        def settled(n):
            expect(count).to_have_text(re.compile(r'^\s*'+str(n)+' '))
        try:
            settled(14)
            expect(cards).to_have_count(12)
            expect(dialog).to_be_hidden()
            for code in ('da','en'):
                lang(code)
                for w in [1920,1440,1024,820,390,320]:
                    size(w)
                    page.evaluate('scrollTo(0,0)')
                    shot(f'directory-{code}-{w}')
                    first=cards.first.bounding_box()
                    assert first['width']<=433
                    row=[i for i in range(4) if abs(cards.nth(i).bounding_box()['y']-first['y'])<2]
                    assert len(row)==(4 if w==1920 else 3 if w==1440 else 2 if w>=820 else 1),(w,row)
                    for selector in ('.date','h3','.venue','.information','.terms','.detail'):
                        tops=[cards.nth(i).locator(selector).bounding_box()['y'] for i in row]
                        assert max(tops)-min(tops)<2,(w,selector,tops)
                    open_drawer()
                    expect(dialog.locator('.team')).to_have_count(0)
                    expect(radius.locator('button')).to_be_disabled()
                    expect(primary).to_contain_text('14')
                    shot(f'drawer-{code}-{w}')
                    expect(dialog.locator('.close')).to_be_focused()
                    page.keyboard.press('Shift+Tab')
                    expect(primary).to_be_focused()
                    page.keyboard.press('Tab')
                    expect(dialog.locator('.close')).to_be_focused()
                    assert page.evaluate("getComputedStyle(document.documentElement).overflow==='hidden'")
                    button.evaluate('e=>e.focus()')
                    expect(button).not_to_be_focused()
                    scroll=page.evaluate('scrollY')
                    trigger=env.locator('button')
                    trigger.click()
                    expect(trigger).to_have_attribute('aria-expanded','true')
                    expect(trigger).to_be_focused()
                    expect(env.locator('.options')).to_be_visible()
                    page.wait_for_function("""() => {
                        const menu=document.querySelector('app-drawer dialog .options');
                        return menu && menu.style.maxHeight && menu.getBoundingClientRect().height>=44;
                    }""")
                    assert dialog.evaluate("""d=>{let r=d.querySelector('[data-scroll-panel]').getBoundingClientRect(),
                        m=d.querySelector('.options').getBoundingClientRect();
                        return m.height>=44 && m.top>=r.top-1 && m.bottom<=r.bottom+1 && m.left>=r.left && m.right<=r.right+1}"""),w
                    assert page.evaluate('scrollY')==scroll
                    page.keyboard.press('Escape')
                    expect(trigger).to_have_attribute('aria-expanded','false')
                    expect(env.locator('.options')).to_be_hidden()
                    expect(trigger).to_be_focused()
                    expect(dialog).to_be_visible()
                    close()
                    assert page.evaluate('scrollY')==scroll
                    page.wait_for_timeout(210)
            print('Drawer, layout, overlays and keyboard passed',flush=True)
            size(1440)
            lang('da')
            page.emulate_media(reduced_motion='reduce')
            open_drawer()
            assert dialog.evaluate("d=>parseFloat(getComputedStyle(d).transitionDuration)<=0.00001")
            near.fill('Odens')
            expect(dialog.get_by_role('option',name='Odense')).to_be_visible()
            shot('city-da')
            dialog.locator('.more').click()
            dialog.locator('.decline').click()
            assert not google
            near.focus()
            city()
            choose(radius,'250 km')
            expect(primary).to_contain_text('Vis 12 stævner')
            shot('radius-da')
            settled(14)
            close()
            expect(chips).to_have_count(0)
            open_drawer()
            expect(near).to_have_value('')
            near.fill('unknown-city')
            expect(primary).to_be_disabled()
            expect(dialog.get_by_role('status')).to_contain_text('Ingen steder')
            dialog.locator('.more').click()
            dialog.locator('.allow').click()
            expect(dialog.get_by_role('alert')).to_be_visible()
            assert not google
            dialog.locator('.withdraw').click()
            city()
            choose(radius,'10 km')
            expect(primary).to_contain_text('Vis 0 stævner')
            primary.click()
            settled(0)
            shot('empty-da')
            lang('en')
            settled(0)
            shot('empty-en')
            open_drawer()
            reset.click()
            expect(near).to_have_value('')
            expect(primary).to_contain_text('Show 14 tournaments')
            close()
            settled(0)
            open_drawer()
            choose(radius,'250 km')
            choose(dialog.locator('.categories app-select').first,'U9')
            expect(primary).to_contain_text('Show 12 tournaments')
            shot('radius-en')
            primary.click()
            settled(12)
            expect(page.locator('.distance')).to_have_count(12)
            expect(cards.first).to_contain_text('Forårscup')
            expect(chips).to_contain_text('250 km')
            shot('chips-en')
            choose(page.locator('.summary app-select'),'Date')
            settled(12)
            cards.first.locator('a.detail').click()
            expect(page.locator('app-listing-detail')).to_be_visible()
            page.go_back()
            settled(12)
            expect(chips).to_contain_text('U9')
            shot('returned-en')
            page.go_forward()
            expect(page.locator('app-listing-detail')).to_be_visible()
            page.go_back()
            settled(12)
            page.locator('[data-filter=location]').click()
            settled(14)
            expect(page.locator('.distance,[data-filter=radius]')).to_have_count(0)
            page.locator('.pages button').last.click()
            expect(cards).to_have_count(2)
            expect(chips).to_contain_text('U9')
            lang('da')
            expect(cards).to_have_count(2)
            cards.last.locator('a.detail').click()
            expect(page.locator('app-listing-detail')).to_be_visible()
            page.go_back()
            expect(cards).to_have_count(2)
            expect(chips).to_contain_text('U9')
            page.reload()
            settled(14)
            expect(cards).to_have_count(12)
            expect(chips).to_have_count(0)
            search.fill('Sommerbold')
            settled(1)
            shot('single-da')
            page.locator('.chips .clear').click()
            settled(14)
            print('Preview, reset, cancellation, fallback, radius and navigation passed',flush=True)

            # Hold an old real response until the newer query has returned.
            held=[]
            def delay(route):
                if route.request.post_data_json.get('query')=='Sommerbold':
                    held.append((route,route.fetch()))
                else:route.continue_()
            page.route(discover,delay)
            search.fill('Sommerbold')
            for _ in range(60):
                if held:break
                page.wait_for_timeout(50)
            assert held
            search.fill('Forårscup')
            expect(cards.first).to_contain_text('Forårscup')
            settled(1)
            held[0][0].fulfill(response=held[0][1])
            page.wait_for_timeout(350)
            expect(cards.first).to_contain_text('Forårscup')
            page.unroute(discover,delay)
            page.route(discover,lambda route:route.fulfill(status=503),times=1)
            search.fill('')
            expect(page.locator('.empty[role=alert]')).to_be_visible()
            page.locator('.empty button').click()
            settled(14)
            page.evaluate("a=>localStorage.setItem('ligacup.auth',JSON.stringify(a))",participant)
            page.goto(base.WEB+'/account?view=teams')
            article=page.locator('.workspace article').filter(has_text='Fjordby Blå')
            article.locator('a[href*="oversigt"]').click()
            expect(page.locator('[data-filter=team]')).to_contain_text('Fjordby Blå')
            settled(14)
            assert page.url==base.WEB+directory
            for code in ('da','en'):
                lang(code)
                open_drawer()
                expect(near).to_have_value('Odense')
                expect(primary).to_contain_text('14')
                shot('team-'+code)
                choose(dialog.locator('.categories app-select').last,'B')
                expect(primary).to_contain_text('0')
                shot('custom-'+code)
                dialog.locator('.restore').click()
                expect(primary).to_contain_text('14')
                choose(radius,'100 km')
                choose(dialog.locator('.team app-select'),re.compile('Fjordby Rød'))
                expect(near).to_have_value('')
                expect(radius.locator('button')).to_be_disabled()
                expect(dialog.locator('.categories')).to_contain_text('Senior')
                expect(primary).to_contain_text('0')
                close()
                settled(14)
            page.goto(base.WEB+'/account?view=teams')
            article.get_by_text('Edit',exact=True).click()
            club=page.locator('app-club-location input')
            club.fill('koege')
            expect(page.get_by_role('option',name='Køge')).to_be_visible()
            shot('club-en')
            club.press('Enter')
            expect(club).to_have_value('Køge')
            lang('da')
            shot('club-da')
            page.goto(base.WEB+directory)
            open_drawer()
            choose(dialog.locator('.team app-select'),re.compile('Fjordby Blå'))
            primary.click()
            expect(chips).to_contain_text('Odense')
            page.evaluate("""a=>{localStorage.setItem('ligacup.auth',JSON.stringify(a));
                dispatchEvent(new StorageEvent('storage',{key:'ligacup.auth'}))}""",admin)
            page.wait_for_url(base.WEB+'/')
            page.locator('#site-nav a[href*="oversigt"]').click()
            settled(14)
            expect(chips).to_have_count(0)
            open_drawer()
            expect(dialog.locator('.team')).to_have_count(0)
            expect(near).to_have_value('')
            close()
            print('Account isolation, club, saved team, edit and restore passed',flush=True)
            # Deliberately reverse provider replies. No external API or credentials are used.
            page.add_init_script("""if (location.pathname==='/assets/venue-map.html') {
              const mock={AutocompleteSessionToken:class{},AutocompleteSuggestion:{
                async fetchAutocompleteSuggestions({input,includedRegionCodes}) {
                  if (includedRegionCodes[0]!=='dk'||input==='fail') throw Error('unavailable');
                  await new Promise(r=>setTimeout(r,input==='old'?1200:10));
                  return {suggestions:[{placePrediction:{text:'Test '+input,toPlace:()=>({
                    id:'test',fetchFields:async()=>{},addressComponents:[{types:['country'],shortText:'DK'}],
                    location:{lat:55.4,lng:11.1}})}}]};
                }}};
              window.google={maps:{importLibrary:async()=>mock}};
            }""")
            page.reload()
            settled(14)
            open_drawer()
            dialog.locator('.more').click()
            dialog.locator('.allow').click()
            expect(dialog.locator('iframe')).to_have_count(0)
            near.fill('old')
            page.wait_for_timeout(500)
            near.fill('new')
            expect(dialog.get_by_role('option',name=re.compile('Test new'))).to_be_visible()
            page.wait_for_timeout(1100)
            expect(dialog.get_by_role('option',name=re.compile('Test old'))).to_have_count(0)
            dialog.get_by_role('option',name=re.compile('Test new')).click()
            expect(near).to_have_value('Test new')
            choose(radius,'25 km')
            expect(primary).to_contain_text('1 stævne')
            primary.click()
            settled(1)
            expect(chips).to_contain_text('Test new')
            open_drawer()
            dialog.locator('.withdraw').click()
            expect(near).to_have_value('')
            expect(radius.locator('button')).to_be_disabled()
            close()
            settled(14)
            expect(chips).to_have_count(0)
            open_drawer()
            dialog.locator('.more').click()
            dialog.locator('.allow').click()
            near.fill('fail')
            expect(dialog.get_by_role('alert')).to_be_visible()
            city()
            expect(radius.locator('button')).to_be_enabled()
            close()
            assert not google
            print('Simulated Places race, selection, withdrawal and failure passed',flush=True)
        except Exception:
            page.screenshot(path=screens/'failure.png')
            print('Edge errors',errors)
            raise
        assert not errors,errors


if __name__=='__main__':
    # Edge requests the development chunks in parallel after switching identities.
    # The default five pending loopback connections can refuse a module on Windows.
    base.ThreadingHTTPServer.request_queue_size = 64
    base.main(review,with_media=False,account_review=True)
