"""Run against the loopback-only review host. Only synthetic screenshots and redacted outcomes leave the temporary directory."""
import html
import importlib.util
import json
import os
import re
import secrets
import time
import uuid
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('review', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
base.OUT = base.ROOT / 'artifacts/accounts'
base.OUT.mkdir(exist_ok=True, parents=True)
screens = Path(os.environ.get('LIGACUP_REVIEW_SCREENS', base.OUT/'screens'))
screens.mkdir(exist_ok=True,parents=True)
base.WEB = 'http://127.0.0.1:42901'
base.API = 'http://127.0.0.1:52901'
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT/'web/browser'))
os.environ.setdefault('LIGACUP_REVIEW_API_DLL', str(base.ROOT/'LigaCup.API/bin/Debug/net10.0/LigaCup.API.dll'))
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Email__ExternalDelivery='false', Payments__Enabled='false')


def review(pw, password, site):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        ctx = browser.new_context(viewport={'width':1440,'height':940}, locale='da-DK', timezone_id='Europe/Copenhagen')
        page = ctx.new_page()
        page.set_default_timeout(8000)
        errors, shots = [], []
        page.on('pageerror', lambda error: errors.append(type(error).__name__))
        evidence = {'edge':browser.version, 'delivery':'local only', 'messages':[]}
        def goto(path, selector):
            page.goto(base.WEB+path)
            expect(page.locator(selector).first).to_be_visible()
        def button(name):
            return page.get_by_role('button',name=name,exact=True)
        def size(width):
            page.set_viewport_size(dict(width=width,height=940 if width>500 else 844))
        def shot(name, tablet=False):
            for lang in ['da','en']:
                if lang=='en':
                    page.locator('button[appLanguage]:visible').first.click()
                for width in ([1440,768,390] if tablet else [1440,390]):
                    size(width)
                    page.evaluate("window.scrollTo({top:0,behavior:'instant'})")
                    page.wait_for_timeout(140)
                    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'),(name,width)
                    file=f'{name}-{lang}-{width}.jpg'
                    page.screenshot(path=screens/file, full_page=True, animations='disabled', quality=88)
                    shots.append(file)
                size(320)
                assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'),(name,320)
                size(1440)
            page.locator('button[appLanguage]:visible').first.click()
            print(name, flush=True)
        def mail(action):
            for _ in range(50):
                for path in (site/'App_Data/account-mail').glob('*.json'):
                    message=json.loads(path.read_text(encoding='utf-8'))
                    if '/account/'+action+'#' in message['Body']:
                        evidence['messages'].append(message['Subject'])
                        link=message['Body'].splitlines()[2]
                        assert link.startswith(base.WEB+'/account/'+action+'#')
                        try:
                            page.goto(link)
                        except Exception:
                            raise RuntimeError('Local link navigation failed') from None
                        expect(page.locator('.access')).to_be_visible()
                        assert '#' not in page.url
                        return
                time.sleep(.1)
            raise AssertionError('No captured message for '+action)
        def login(user, secret):
            goto('/login','input[name=username]')
            page.locator('input[name=username]').fill(user)
            page.locator('#password').fill(secret)
            page.locator('form .primary').click()
        def team(name,optional=True):
            box=page.locator('app-team-fields')
            fields=box.locator('input')
            fields.first.fill('Fjordby IF')
            fields.nth(1).fill(name)
            profile=box.locator('.fields').first.locator('app-select')
            choose(profile.nth(1),'^Ungdom$')
            age=profile.nth(2).locator('.trigger')
            age.press('Enter')
            age.press('Home')
            for _ in range(4):age.press('ArrowDown')
            age.press('Enter')
            expect(age).to_be_focused()
            expect(age).to_contain_text('U9')
            if optional:
                choose(box.locator('.thirds app-select').first,'^5v5$')
                choose(box.locator('.thirds app-select').last,'^B$')
                fields.last.fill('8')
        def save(name):
            button('+ Nyt hold').click()
            team(name,name!='Fjordby Hvid')
            if name=='Fjordby Hvid':
                shot('07-add-optional')
            button('Gem hold').click()
            expect(page.locator('article').filter(has_text=name)).to_be_visible()
        def credentials():
            return page.evaluate("JSON.parse(localStorage.getItem('ligacup.auth'))")
        def request(path,body=None,method=None,account=None):
            h={'Authorization':'Bearer '+(account or owner)['token'],'Idempotency-Key':str(uuid.uuid4())}
            r=ctx.request.fetch(base.API+path,method=method or ('POST' if body is not None else 'GET'),data=body,headers=h)
            assert r.ok,(path,r.status)
            return r.json() if r.body() else None
        def choose(host,label):
            host.locator('.trigger').click()
            page.get_by_role('option',name=re.compile(label)).first.click()
        try:
            owner,_,_=base.seed(ctx,password,None)
            page.goto(base.WEB)
            page.evaluate("localStorage.setItem('ligacup-guide-hint-dismissed','true')")
            login('review-owner',password)
            expect(page.locator('.workspace-layout')).to_be_visible()
            assert request('/api/admin/tournaments')
            evidence['organizer']='existing account, no team, tournament administration'
            shot('01-organizer')
            page.locator('app-action-menu.work-account summary').first.click()
            button('Log ud').first.click()
            page.wait_for_url(base.WEB+'/')
            goto('/signup','app-person-fields')
            account='maja@example.test'
            secret=secrets.token_hex(48)
            person=page.locator('app-person-fields input')
            for idx,value in enumerate(['Maja','Lund',account,'+45 1234 5678']):
                person.nth(idx).fill(value)
            new=page.locator('#new-password')
            repeat=page.locator('#confirmation')
            for length in (11,257):
                candidate='x'*length
                new.fill(candidate)
                repeat.fill(candidate)
                assert len(new.input_value())==length
                button('Næste →').click()
                expect(page.get_by_role('alert')).to_contain_text('12–256')
            for field in [new,repeat]:
                field.fill('')
                page.keyboard.insert_text(secret)
                assert field.input_value()==secret
                reveal=field.locator('..').locator('.reveal')
                reveal.click()
                expect(field).to_have_attribute('type','text')
                reveal.click()
                expect(field).to_have_attribute('type','password')
                expect(field).to_be_focused()
                r,f=reveal.bounding_box(),field.bounding_box()
                assert abs(r['y']+r['height']/2-f['y']-f['height']/2)<2
            evidence['signupPassword']='11 and 257 rejected, 96 inserted intact, reveal and focus verified'
            page.reload()
            expect(person.first).to_be_visible()
            for idx,value in enumerate(['Maja','Lund',account,'+45 1234 5678']):
                person.nth(idx).fill(value)
            new.fill(secret)
            repeat.fill(secret)
            page.locator('#confirmation').press('Tab')
            assert page.evaluate("document.activeElement.tagName==='BUTTON'")
            shot('02-create-account',True)
            button('Næste →').click()
            button('Gennemse').click()
            expect(page.get_by_role('alert')).to_be_visible()
            team('Fjordby Grøn')
            button('Tilbage').click()
            expect(person.first).to_have_value('Maja')
            button('Næste →').click()
            expect(page.locator('app-team-fields input').nth(1)).to_have_value('Fjordby Grøn')
            picker=page.locator('app-select .trigger').first
            picker.focus()
            picker.press('Enter')
            expect(picker).to_have_attribute('aria-expanded','true')
            page.keyboard.press('Escape')
            expect(picker).to_be_focused()
            shot('03-create-team',True)
            button('Gennemse').click()
            expect(page.locator('[aria-current=step]')).to_have_attribute('aria-label',re.compile('3 · Gennemse'))
            expect(page.locator('#access-title')).to_be_focused()
            shot('04-review')
            page.locator('.steps button').nth(1).click()
            expect(page.locator('app-select .trigger').nth(2)).to_contain_text('U9')
            button('Gennemse').click()
            button('Opret konto').click()
            expect(button('Send igen')).to_be_visible()
            expect(page.locator('[aria-current=step]')).to_have_attribute('aria-label',re.compile('4 · Bekræft'))
            shot('05-check-email')
            button('Send igen').click()
            expect(page.locator('.access .note')).to_be_visible()
            login(account,secret)
            expect(page.locator('#participant-title')).to_have_text('Kontoindstillinger')
            goto('/review-spring/registration','.registration a[href="/account?view=settings"]')
            expect(button('Send igen')).to_be_visible()
            expect(page.locator('.registration fieldset')).to_have_count(0)
            previous=credentials()
            mail('verify')
            expect(page.locator('.access input')).to_have_count(0)
            page.locator('.verification button.primary').click()
            expect(page.locator('.access [role=status]')).to_be_visible()
            assert credentials()['username']==previous['username'] and credentials()['token']!=previous['token']
            shot('06-verified')
            page.locator('.verification a.primary').click()
            expect(page.locator('button.shortcut')).to_have_count(1)
            page.locator('.work-account summary').click()
            page.locator('.work-account .logout').click()
            page.wait_for_url(base.WEB+'/')
            availability=base.API+'/api/account/availability'
            page.route(availability,lambda r:r.fulfill(status=503))
            login(account,secret)
            expect(page.locator('app-root main .problem')).to_be_visible()
            assert page.url==base.WEB+'/account'
            page.locator('.work-account summary').click()
            expect(page.locator('.work-account a[href="/account"]')).to_be_visible()
            page.unroute(availability)
            page.locator('main button.outlined').first.click()
            expect(page.locator('button.shortcut')).to_have_count(1)
            assert page.url==base.WEB+'/account'
            goto('/admin','.numbers')
            assert page.url==base.WEB+'/account'
            page.locator('.work-account summary').click()
            expect(page.locator('.work-account a[href="/admin"]')).to_have_count(0)
            participant=credentials()
            button('Mine hold').click()
            expect(page.locator('#participant-title')).to_be_focused()
            save('Fjordby Hvid')
            white=next(t for t in request('/api/account/teams',account=participant) if t['name']=='Fjordby Hvid')
            assert all(white.get(k) is None for k in ['level','playingFormat','squadSize'])
            save('Fjordby Blå')
            card=page.locator('article').filter(has_text='Fjordby Blå')
            card.get_by_text('Redigér',exact=True).click()
            page.locator('app-team-fields input').nth(1).fill('Fjordby Rød')
            shot('07-edit-team')
            button('Gem hold').click()
            expect(page.get_by_text('Fjordby Rød',exact=True)).to_be_visible()
            page.locator('article').filter(has_text='Fjordby Hvid').get_by_text('Arkivér').click()
            page.locator('dialog .confirm-action').click()
            expect(page.get_by_text('Arkiveret',exact=True)).to_be_visible()
            shot('08-my-teams',True)
            slug='review-spring'
            admin='/api/admin/registrations/'+slug
            listing=request('/api/listings/'+slug)
            cat=listing['offerings'][0]['id']
            destination='/'+slug+'/registration?category='+str(cat)
            for endpoint in ['availability','teams','']:
                url=base.API+'/api/account'+('/'+endpoint if endpoint else '')
                page.route(url,lambda r:r.fulfill(status=503))
                goto(destination,'.registration [role=alert]')
                expect(page.locator('.registration fieldset')).to_have_count(0)
                page.unroute(url)
                page.locator('.registration button.outlined').click()
                expect(page.locator('.registration fieldset app-select')).to_have_count(2)
            delayed=[]
            url=base.API+'/api/account/teams'
            page.route(url,lambda r:delayed.append(r))
            goto(destination,'.registration [role=status]')
            for _ in range(80):
                if delayed:break
                page.wait_for_timeout(50)
            assert len(delayed)==1
            expect(page.locator('.registration fieldset')).to_have_count(0)
            delayed.pop().continue_()
            page.unroute(url)
            expect(page.locator('.registration fieldset app-select')).to_have_count(2)
            page.evaluate("""() => {const a=JSON.parse(localStorage.getItem('ligacup.auth'));
              a.expiresUtc=new Date(0).toISOString();localStorage.setItem('ligacup.auth',JSON.stringify(a));}""")
            with page.expect_response(base.API+'/api/auth/refresh') as refresh:page.reload()
            assert refresh.value.ok
            expect(page.locator('.registration fieldset app-select')).to_have_count(2)
            assert credentials()['refreshToken']!=participant['refreshToken']
            request('/api/auth/logout',{'refreshToken':credentials()['refreshToken']},account=credentials())
            page.reload()
            expect(page.locator('.registration [role=alert]')).to_contain_text('udløbet')
            expect(page.locator('.registration fieldset')).to_have_count(0)
            page.locator('.registration a[href^="/login"]').click()
            page.locator('input[name=username]').fill(account)
            page.locator('#password').fill(secret)
            page.locator('form .primary').click()
            page.wait_for_url(base.WEB+destination)
            participant=credentials()
            evidence['session']='revocation, rotation, delayed teams, profile, availability and team retries, exact return URL'
            fields=page.locator('.registration fieldset')
            expect(fields.first.locator('app-select')).to_have_count(2)
            expect(fields.first.locator('app-select').last).to_contain_text('U9')
            selector=fields.first.locator('app-select').first
            selector.locator('.trigger').press('Enter')
            expect(selector).not_to_contain_text('Fjordby Hvid')
            page.keyboard.press('Escape')
            choose(fields.first.locator('app-select').first,'Fjordby Grøn')
            expect(fields.first.locator('input[type=number]')).to_have_value('8')
            button('Fortsæt').click()
            expect(page.locator('app-adult-fields input[type=email]')).to_have_value(account)
            page.locator('app-adult-fields input[type=tel]').fill('+45 1234 9999')
            button('Tilbage').click()
            button('Tilføj et hold').click()
            expect(fields).to_have_count(2)
            choose(fields.last.locator('app-select').first,'Fjordby Rød')
            expect(fields.last.locator('legend')).to_contain_text('Fjordby Rød')
            fields.last.get_by_text('Fjern hold').click()
            expect(fields).to_have_count(1)
            fields.first.get_by_text('+ Nyt hold').click()
            expect(fields).to_have_count(2)
            expect(fields.last.locator('app-team-fields')).to_be_visible()
            button('Tilbage').click()
            expect(fields).to_have_count(1)
            button('Tilføj et hold').click()
            expect(fields).to_have_count(2)
            fields.last.get_by_text('+ Nyt hold').click()
            expect(fields.last.locator('app-team-fields')).to_be_visible()
            expect(page.locator('app-team-fields input').first).to_be_focused()
            team('Fjordby Gul')
            shot('09-inline-team')
            club=page.locator('app-team-fields input').first
            club.fill('Other Club')
            button('Gem hold').click()
            expect(page.get_by_role('alert')).to_contain_text('samme klub og land')
            club.fill('Fjordby IF')
            button('Gem hold').click()
            expect(fields.last.locator('legend')).to_contain_text('Fjordby Gul')
            expect(fields.first.locator('legend')).to_contain_text('Fjordby Grøn')
            expect(fields.first.locator('app-select').last).to_contain_text('U9')
            choose(fields.last.locator('app-select').last,'U9')
            shot('09-select-teams',True)
            button('Fortsæt').click()
            expect(page.locator('app-adult-fields input[type=email]')).to_have_value(account)
            expect(page.locator('app-adult-fields input[type=tel]')).to_have_value('+45 1234 9999')
            shot('10-contact')
            button('Gennemse tilmelding').click()
            expect(button('Send tilmelding')).to_be_visible()
            expect(page.locator('.total')).to_contain_text(re.compile(r'Samlet deltagergebyr\s*700\s*kr'))
            shot('11-fees')
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            expect(button('Kopiér reference')).to_be_visible()
            shot('12-receipt')
            page.get_by_role('link',name='Se mine tilmeldinger').click()
            expect(page.locator('.workspace article')).to_have_count(2)
            expect(page.locator('[data-state=Submitted]')).to_have_count(2)
            assert page.url.endswith('/account?view=registrations')
            page.get_by_role('link',name='Se stævne').first.click()
            expect(page.locator('app-listing-detail')).to_be_visible()
            assert page.url.endswith('/'+slug)
            entries=request('/api/account/entries',account=participant)
            assert len(entries)==2 and all(e['feeMinor']==35000 for e in entries)
            entry=next(e['id'] for e in entries if e['name']=='Fjordby Grøn')
            def detail():
                return request(admin+f'/entries/{entry}/detail',{})
            request(admin+f'/entries/{entry}/decision',dict(action='confirm',revision=detail()['revision']))
            change=dict(category=cat,entryId=entry)
            preview=request(admin+'/conversion',change)
            request(admin+'/conversion',dict(change,preview=preview['token']))
            before=detail()
            goto('/account','.numbers')
            shot('13-overview',True)
            button('Mine tilmeldinger').click()
            shot('14-registrations')
            button('Mine stævner').click()
            shot('15-tournaments')
            button('Mine hold').click()
            page.locator('article').filter(has_text='Fjordby Grøn').get_by_text('Redigér').click()
            page.locator('app-team-fields input').nth(1).fill('Fjordby Lime')
            button('Gem hold').click()
            expect(page.get_by_text('Fjordby Lime',exact=True)).to_be_visible()
            after=detail()
            assert before==after and after['sporting']['name']=='Fjordby Grøn'
            evidence['history']=dict(current='Fjordby Lime',registration=after['name'],sporting=after['sporting']['name'],
                                     players=after['playerCount'],feeMinor=after['feeMinor'],currency=after['currency'])
            def capacity(n):
                metrics=request(admin+'/capacity',{})
                assert metrics['metrics']['occupied']==2
                request(admin+'/settings',dict(version=metrics['version'],offeringId=cat,capacity=n,
                    waitingList=True,inheritWaitingLimit=True,offerMinutes=1440))
            capacity(2)
            goto('/'+slug+'/registration?category='+str(cat),'.registration fieldset')
            expect(fields.first.locator('app-select')).to_have_count(2)
            choose(fields.first.locator('app-select').first,'Fjordby Rød')
            button('Fortsæt').click()
            button('Gennemse tilmelding').click()
            expect(button('Send tilmelding')).to_be_disabled()
            page.locator('.registration .check input').check()
            expect(page.locator('app-registration-fees')).to_contain_text('intet gebyr nu')
            shot('19-waiting-price')
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            shot('19-waiting-receipt')
            page.get_by_role('link',name='Se mine tilmeldinger').click()
            red=page.locator('article').filter(has_text='Fjordby Rød')
            expect(red).to_contain_text('venteliste')
            shot('20-waiting-list')
            capacity(3)
            goto('/account','.numbers')
            expect(button('Acceptér plads')).to_be_visible()
            expect(page.locator('.deadline')).to_contain_text('Svar inden')
            shot('21-offer',True)
            button('Acceptér plads').click()
            page.locator('dialog .confirm-action').click()
            expect(red).to_contain_text('Bekræftet')
            button('Mine tilmeldinger').click()
            red.get_by_text('Annullér tilmelding').click()
            page.locator('dialog .confirm-action').click()
            expect(red).to_contain_text('Annulleret')
            shot('22-cancelled')
            assert request(admin+'/capacity',{})['metrics']['occupied']==2
            evidence['waiting']='two occupied, conditional fee, offer accepted, cancelled, two occupied'
            # A second disposable event exercises a mixed allocation and actual offer expiry.
            venue=request('/api/admin/organizer/venues/0',dict(version=0,archived=False,details=dict(
                street='Parkvej 8',postalCode='8000',city='Aarhus',pitches=[dict(identifier='A',name='A',active=True)])))
            cup=request('/api/admin/organizer/events/0',dict(name='Park Cup',
                tournamentDateUtc=(base.datetime.now(base.timezone.utc)+base.timedelta(days=90)).isoformat(),
                venueVersionId=venue['versionId'],pitches=['A'],wizardStep=5,defaultFeeMinor=5000,
                defaultCurrency='DKK',defaultPricingModel='PerPlayer',defaultSquadLimit=12,defaultCapacity=1,
                listing=dict(version=0,publication='Published',contactIds=[],offerings=[
                    dict(name='U9',active=True,inheritFee=True,inheritCapacity=True,currency='DKK'),
                    dict(name='U11',active=True,pricingModel='Free',feeMinor=0,currency='DKK',
                         capacity=12,inheritSquadLimit=False,sortOrder=1)])))
            park=cup['preview']['slug']
            reg='/api/admin/registrations/'+park
            paid,free=request('/api/listings/'+park)['offerings']
            def park_limit(limit):
                state=request(reg+'/capacity',{})
                request(reg+'/settings',dict(version=state['version'],capacity=limit,waitingList=True,offerMinutes=1))
            park_limit(1)
            goto('/'+park+'/registration?category='+str(paid['id']),'.registration fieldset')
            for n,name in enumerate(['Fjordby Lime','Fjordby Rød','Fjordby Gul']):
                if n:
                    button('Tilføj et hold').click()
                # The previous row is still last until Angular mounts the new one.
                expect(fields).to_have_count(n+1)
                row=fields.nth(n)
                selectors=row.locator('app-select')
                expect(selectors).to_have_count(2)
                if n:
                    choose(selectors.last,'U9')
                expect(selectors.last.locator('.trigger')).to_contain_text('U9')
                choose(selectors.first,name)
                expect(row.locator('legend')).to_contain_text(name)
                expect(selectors.last.locator('.trigger')).to_contain_text('U9')
            button('Fortsæt').click()
            button('Gennemse tilmelding').click()
            expect(button('Send tilmelding')).to_be_disabled()
            page.locator('.registration .check input').check()
            def check_mixed():
                fees=page.locator('app-registration-fees')
                expect(fees).to_contain_text(re.compile(r'Gebyr for tildelte pladser\s*400\s*kr'))
                expect(fees).to_contain_text(re.compile(r'Gebyr, hvis alle ventelistehold accepterer en plads\s*800\s*kr'))
                expect(page.locator('[data-state=Waiting]')).to_have_count(2)
                expect(page.locator('[data-state=Submitted]')).to_have_count(1)
            check_mixed()
            shot('23-mixed-review',True)
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            check_mixed()
            shot('24-mixed-receipt')
            park_limit(3)
            expiry_timeout=time.monotonic()+70
            goto('/account','.numbers')
            expect(button('Afslå')).to_have_count(2)
            button('Afslå').first.click()
            page.locator('dialog .confirm-action').click()
            expect(button('Afslå')).to_have_count(1)
            button('Mine tilmeldinger').click()
            expect(page.locator('[data-state=Declined]')).to_have_count(1)
            shot('25-declined')

            participant_page=page
            page=browser.new_page(locale='da-DK',timezone_id='Europe/Copenhagen')
            page.on('pageerror', lambda error: errors.append(type(error).__name__))
            page.set_default_timeout(8000)
            page.add_init_script("localStorage.setItem('ligacup-guide-hint-dismissed','true')")
            goto('/'+park+'/registration?category='+str(free['id']),'.registration fieldset')
            expect(page.locator('fieldset app-select')).to_have_count(1)
            page.locator('fieldset input[maxlength="120"]').fill('Park IF')
            button('Fortsæt').click()
            page.locator('input[autocomplete=organization]').fill('Park IF')
            for index,value in enumerate(['Anne Dahl','guest@example.test','+45 4444 0001']):
                page.locator('app-adult-fields input').nth(index).fill(value)
            button('Gennemse tilmelding').click()
            expect(page.locator('.total')).to_contain_text(re.compile(r'0\s*kr'))
            expect(page.locator('.line .money')).to_have_text('Gratis')
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            expect(page.locator('.total')).to_contain_text(re.compile(r'0\s*kr'))
            expect(button('Kopiér reference')).to_be_visible()
            expect(page.get_by_role('link',name='Se mine tilmeldinger')).to_have_count(0)
            shot('26-guest-free')
            page.close()
            page=participant_page
            evidence['fees']='DKK 700 allocated, 350 conditional, mixed 400 allocated plus 800 conditional, guest DKK 0'
            request('/api/admin/organization/members',dict(username=participant['username'],role='TournamentManager',isActive=True),'PUT')
            goto('/account','.numbers')
            page.locator('.work-account summary').click()
            expect(page.locator('.work-account a[href="/admin"]')).to_be_visible()
            page.locator('.work-account a[href="/admin"]').click()
            expect(page.locator('.workspace-layout')).to_be_visible()
            assert request('/api/admin/tournaments',account=participant)
            expect(page.locator('.account-name')).to_have_text('Maja Lund')
            page.locator('.work-account summary').press('ArrowDown')
            link=page.locator('.work-account a[href="/account"]')
            expect(link).to_be_focused()
            link.press('Enter')
            expect(page.locator('.numbers')).to_be_visible()
            assert credentials()['username']==participant['username']
            evidence['combined']='same session opens organizer and participant workspaces'
            goto('/admin/org/plan/'+park+'/registration','.terms')
            assert not page.locator('app-registration-settings,.confirmation-settings,.payment-settings').count()
            goto('/admin/tournaments/'+park+'/registrations','.metrics')
            expect(page.locator('.filters app-select')).to_have_count(2)
            assert not page.locator('.confirmation-settings,.payment-settings').count()
            goto('/account','.numbers')
            button('Kontoindstillinger').click()
            shot('16-settings')
            goto('/account/forgot','form input')
            page.locator('form input').fill(account)
            button('Send link').click()
            expect(page.locator('.access [role=status]')).to_be_visible()
            mail('reset')
            changed=secrets.token_hex(14)
            page.locator('#new-password').fill(changed)
            page.locator('#confirmation').fill(changed)
            shot('17-reset')
            page.locator('form button.primary').click()
            expect(page.locator('.access [role=status]')).to_be_visible()
            shot('18-reset-complete')
            assert ctx.request.get(base.API+'/api/account',headers={'Authorization':'Bearer '+participant['token']}).status==401
            login(account,changed)
            expect(page.locator('.workspace-layout')).to_be_visible()
            goto('/account','.numbers')
            button('Kontoindstillinger').click()
            page.locator('#current').fill(changed)
            page.locator('#new-password').fill(secret)
            page.locator('#confirmation').fill(secret)
            button('Skift adgangskode').click()
            expect(page.locator('#password')).to_be_visible()
            evidence['password']='reset, prior session rejected, fresh login, authenticated change signed out'
            login(account,secret)
            expect(page.locator('.workspace-layout')).to_be_visible()
            goto('/account','.numbers')
            button('Kontoindstillinger').click()
            page.locator('.workspace input[name=email]').fill('changed@example.test')
            page.locator('#email-proof').fill(secret)
            page.locator('button[appLanguage]:visible').first.click()
            button('Send verification').click()
            expect(page.locator('.note')).to_be_visible()
            mail('confirm-email')
            page.locator('#proof').fill(secret)
            page.locator('form .primary').click()
            expect(page.locator('.access [role=status]')).to_be_visible()
            login('changed@example.test',secret)
            expect(page.locator('.workspace-layout')).to_be_visible()
            goto('/account','.numbers')
            button('My teams').click()
            expect(page.locator('article').filter(has_text='Fjordby Lime')).to_be_visible()
            evidence['email']='English confirmation, new login address, same teams and organization'
            page.locator('button[appLanguage]:visible').first.click()
            while time.monotonic()<expiry_timeout:
                entries=request('/api/account/entries',account=credentials())
                if any(e['status']=='Expired' for e in entries):
                    break
                time.sleep(2)
            goto('/account?view=registrations','.workspace article')
            for state in ['Submitted','Accepted','Expired','Declined','Cancelled']:
                expect(page.locator(f'[data-state={state}]').first).to_be_visible()
            expect(button('Afslå')).to_have_count(0)
            expect(page.locator('.workspace article').filter(has_text='Tidligere oplyst gebyr')).to_have_count(3)
            shot('27-expired')
            evidence['decisions']='one real offer declined, another expired after the one-minute response window'
            page.locator('.work-account summary').click()
            page.locator('.work-account .logout').click()
            page.wait_for_url(base.WEB+'/')
            other='second@example.test'
            initial=secrets.token_hex(6)
            signup=dict(person=dict(firstName='Other',lastName='Coach',phone='12345678'),
                email=other,password=initial,confirmation=initial,language='en',
                team=dict(name='Other team',club='Other club',country='DK',teamType='Senior',squadSize=6))
            assert ctx.request.post(base.API+'/api/account/signup',data=signup).status==202
            for _ in range(50):
                matches=[m for m in (json.loads(p.read_text()) for p in (site/'App_Data/account-mail').glob('*.json')) if m['To']==other]
                if matches:break
                time.sleep(.1)
            assert len(matches)==1
            proof=matches[0]['Body'].split('#')[1][:64]
            assert ctx.request.post(base.API+'/api/account/verify',data=dict(token=proof)).ok
            goto(destination,'.registration fieldset')
            page.locator('#site-nav .login-link').click()
            page.locator('input[name=username]').fill(other)
            page.locator('#password').fill(initial)
            page.locator('form .primary').click()
            page.wait_for_url(base.WEB+destination)
            choose(fields.first.locator('app-select').first,'Other team')
            button('Fortsæt').click()
            expect(page.locator('app-adult-fields input[type=email]')).to_have_value(other)
            expect(page.locator('app-adult-fields input[type=tel]')).to_have_value('12345678')
            page.locator('.work-account summary').click()
            expect(page.locator('.work-account a[href="/admin"]')).to_have_count(0)
            goto('/account?view=teams','.workspace article')
            expect(page.locator('.workspace article')).to_have_count(1)
            button('Arkivér').click()
            page.locator('dialog .confirm-action').click()
            expect(page.get_by_text('Arkiveret',exact=True)).to_be_visible()
            goto(destination,'.registration .create-team')
            expect(page.locator('fieldset input[maxlength="120"]')).to_have_count(0)
            expect(page.locator('fieldset app-select')).to_have_count(1)
            button('+ Nyt hold').click()
            expect(page.locator('app-team-fields input').first).to_be_focused()
            button('Tilbage').click()
            expect(button('+ Nyt hold')).to_be_focused()
            button('Fortsæt som gæst').click()
            expect(page.locator('fieldset input[maxlength="120"]')).to_be_visible()
            evidence['switch']='second account, 12 characters, no stale contact or team, archived-only and explicit guest'
            assert not errors,errors
            evidence['screenshots']=len(shots)
            (screens/'evidence.json').write_text(json.dumps(evidence,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
            cards=''.join(f'<figure><a href="{s}"><img loading="lazy" src="{s}" alt="{html.escape(s)}"></a><figcaption>{s[:-4]}</figcaption></figure>' for s in shots)
            (screens/'index.html').write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>LIGA CUP participant review</title>
<style>body{background:#f4f6f3;color:#123326;font:16px system-ui;margin:3vw}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr));gap:1rem}figure{background:white;margin:0;padding:1rem}img{object-fit:contain;object-position:top;width:100%;height:19rem}figcaption{margin-top:1rem}</style>
<h1>LIGA CUP · Participant accounts R1</h1><p>Microsoft Edge on loopback with synthetic data. Select an image for full size.</p><main>"""+cards+"</main></html>",encoding='utf-8')
        except Exception:
            page.screenshot(path=base.OUT/'failure.jpg',full_page=True)
            raise


if __name__=='__main__':
    base.main(review,with_media=False,account_review=True)
