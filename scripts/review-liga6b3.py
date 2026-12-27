"""Real Edge and Angular, loopback API, synthetic teams, disposable SQLite and local mail only."""
import argparse
import importlib.util
import json
import os
import re
import secrets
import time
import uuid
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('payments', Path(__file__).with_name('review-liga6a.py'))
payments = importlib.util.module_from_spec(spec)
spec.loader.exec_module(payments)
base = payments.base
base.WEB, base.API = 'http://127.0.0.1:42631', 'http://127.0.0.1:52631'
base.OUT = base.ROOT / 'artifacts/liga6b3'
base.OUT.mkdir(exist_ok=True, parents=True)
screens = base.OUT / 'screens'
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Email__ExternalDelivery='false', LIGACUP_REVIEW_WEB_DIST=str(base.OUT/'web/browser'))
admin_path = '/admin/tournaments/review-spring/registrations'
settings_path = '/admin/org/plan/review-spring/registration'
admin_api = '/api/admin/registrations/review-spring'
register = '/api/listings/review-spring/registration'


def review(pw, password, site):
    with pw.chromium.launch(channel='msedge', headless=not args.owner_review) as browser:
        errors, shots = [], []
        owner = browser.new_context()
        auth, editor = payments.registration.seed(owner, password, None)
        api = owner.request

        def request(path, data=None, actor=auth):
            headers = {'Authorization': 'Bearer '+actor['token'], 'Idempotency-Key': str(uuid.uuid4())}
            reply = api.fetch(base.API+path, data=data, method='GET' if data is None else 'POST', headers=headers)
            assert reply.ok, (path, reply.status)
            return reply.json() if reply.body() else None

        def mail(fragment):
            for _ in range(60):
                for path in (site/'App_Data/account-mail').glob('*.json'):
                    body = json.loads(path.read_text(encoding='utf-8'))['Body']
                    if fragment in body:
                        return next(line for line in body.splitlines() if fragment in line)
                time.sleep(.1)
            raise AssertionError('Local mail not captured')

        config = request(editor.removeprefix(base.API))
        config['publicTitle'] = 'Forårscup i Sundby'
        u9, u10, u11, u12 = config['offerings']
        u9.update(capacity=16)
        u11.update(pricingModel='PerPlayer', feeMinor=4525)
        u12.update(pricingModel='Free', feeMinor=0, manuallyClosed=False)
        request(editor.removeprefix(base.API), config)
        board = request(admin_api+'/capacity', {})
        request(admin_api+'/settings', dict(version=board['version'], offeringId=u10['id'], capacity=0,
                                             waitingList=True, offerMinutes=15))

        def new(path, user=None):
            ctx = browser.new_context(viewport={'width':1366,'height':940}, timezone_id='Europe/Copenhagen')
            page = ctx.new_page()
            page.set_default_timeout(10000)
            page.on('pageerror', lambda e: errors.append(type(e).__name__))
            page.on('request', lambda r: errors.append('nonlocal request') if not r.url.startswith(
                (base.API,base.WEB,'data:','blob:')) else None)
            page.goto(base.WEB)
            page.evaluate("""auth=>{
              localStorage.setItem('ligacup.language','en');
              localStorage.setItem('ligacup-guide-hint-dismissed','true');
              if(auth)localStorage.setItem('ligacup.auth',JSON.stringify(auth))
            }""",user)
            page.goto(base.WEB+path)
            return page

        def check_links(page):
            links=page.locator('.registration nav a')
            expect(links).to_have_count(2)
            assert links.evaluate_all('''links=>{
                const [a,b]=links.map(e=>e.getBoundingClientRect());
                return a.height>=44 && b.height>=44 && (b.left-a.right>=16 || b.top-a.bottom>=3)
                    && links.every(e=>e.tabIndex===0 && e.getBoundingClientRect().right<=innerWidth);
            }'''),page.viewport_size
            links.first.focus()
            page.keyboard.press('Tab')
            expect(links.last).to_be_focused()
            assert links.last.evaluate("e=>getComputedStyle(e).outlineStyle!=='none'")
            links.last.blur()

        def wizard_widths(page):
            for _ in range(2):
                for width in (320,360,390,768,1366,1920):
                    page.set_viewport_size(dict(width=width,height=920))
                    check_links(page)
                    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1')
                page.locator('button[appLanguage]:visible').first.click()
            page.set_viewport_size(dict(width=1366,height=920))

        def check_order(page,lang,width,opened):
            order=page.locator('.checkout aside')
            toggle=order.locator('button.order-toggle')
            info=order.locator('.order-info')
            assert order.count()==info.count()==1 and page.locator('.checkout .jump').count()==0
            assert info.get_attribute('id')==toggle.get_attribute('aria-controls')
            if width>760:
                assert info.is_visible() and not toggle.is_visible()
                assert order.bounding_box()['x']>page.locator('.checkout .main').bounding_box()['x']
                return
            assert toggle.is_visible() and toggle.bounding_box()['height']>=44
            assert order.bounding_box()['y']<page.locator('.checkout .main').bounding_box()['y']
            assert toggle.get_attribute('aria-expanded')==str(opened).lower()
            assert info.is_visible()==opened and toggle.locator('.amounts').inner_text().strip()
            label=('Skjul ordreoversigt' if opened else 'Vis ordreoversigt') if lang=='da' else ('Hide order summary' if opened else 'Show order summary')
            assert label in toggle.inner_text() and 'Forårscup i Sundby' in toggle.inner_text()
            if opened:
                for selector in ('.date','.reference','app-registration-status','.line.total','app-conditional-fee'):
                    assert info.locator(selector).first.is_visible(),selector
                assert info.locator('app-registration-status').count()==3
                assert '9 ' in info.inner_text() and '×' in info.inner_text() and 'Sundby IF Hvid' in info.inner_text()

        def shoot(page, name, popup=False, dropdown=False):
            if args.owner_review or args.check_preview:
                return
            print(name, flush=True)
            for lang in ('en','da'):
                widths = (320,360,768,1920,1366,390)
                if name in ('organizer','confirmation-settings'):
                    widths = (900,1024,1200) + widths
                for width in widths:
                    page.set_viewport_size(dict(width=width,height=920 if width>500 else 844))
                    page.wait_for_timeout(65)
                    if page.locator('.registration nav').count():
                        check_links(page)
                        action=page.locator('.registration .actions .primary')
                        if name=='registration-review':
                            expect(action).to_have_text('Fortsæt til betaling' if lang=='da' else 'Continue to payment')
                            expect(page.locator('.registration')).to_contain_text('Din tilmelding oprettes, og du fortsætter derefter til betaling.' if lang=='da' else 'Your registration will be created before you continue to payment.')
                        else:
                            expect(action).to_have_text('Send tilmelding' if lang=='da' else 'Submit registration')
                    if page.locator('.checkout:not(.embedded)').count():
                        check_order(page,lang,width,name=='order-expanded')
                    if name in ('registration-review','checkout','order-expanded','awaiting-organizer','my-registrations','waiting-review'):
                        fee=page.locator('app-conditional-fee').first
                        expect(fee).to_contain_text(re.compile(r'Gebyr ved accepteret plads:\s*400\s*kr' if lang=='da' else r'Fee if a place is accepted:\s*DKK\s*400'))
                        if name!='my-registrations':
                            expect(fee).to_contain_text('Intet at betale nu' if lang=='da' else 'Nothing to pay now')
                    if name in ('checkout','order-expanded','card','mobilepay','failed','cancelled','awaiting-organizer','unresolved'):
                        expect(page.locator('.amounts')).to_contain_text('757,25' if lang=='da' else '757.25')
                    if name in ('card','mobilepay','processing'):
                        expect(page.get_by_role('timer')).to_be_visible()
                    if name=='organizer' and page.locator('thead').is_visible():
                        assert page.locator('th button,.row-action button').evaluate_all(
                            "els=>els.every(e=>e.scrollWidth<=e.clientWidth+1)")
                    if name=='confirmation-settings':
                        assert page.locator('app-registration-settings label,app-registration-settings button').evaluate_all(
                            "els=>els.every(e=>e.offsetHeight>=44 && e.scrollWidth<=e.clientWidth+1)")
                    if name in ('checkout','method-selection','card','mobilepay','failed'):
                        assert page.locator('.checkout .pay').evaluate("e => e.offsetHeight >= 44")
                        assert page.locator('.checkout .method').evaluate_all("els => els.every(e=>e.offsetHeight>=44)")
                    if name=='unresolved':
                        assert page.locator('.checkout h3').get_attribute('data-state')=='ReconciliationRequired'
                    if name=='processing':
                        assert page.locator('.checkout [role=status]').is_visible()
                    if not page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'):
                        page.screenshot(path=base.OUT/'overflow.jpg',full_page=True)
                        print(page.evaluate('''()=>[...document.querySelectorAll('body *')].filter(e=>e.getBoundingClientRect().right>innerWidth+1)
                            .map(e=>[e.tagName,e.className,e.getBoundingClientRect().right]).slice(-25)'''))
                        raise AssertionError((name,lang,width))
                    if popup:
                        assert page.locator('dialog[open]').first.evaluate('el=>el.scrollWidth<=el.clientWidth+1'),(name,width)
                    if width not in (1366,390) and not (width==320 and name in ('registration-review','checkout','order-expanded','confirmation-settings','organizer')):
                        continue
                    if dropdown:
                        trigger=page.locator('.filters app-select').last.locator('.trigger')
                        trigger.evaluate("el=>el.scrollIntoView({block:'center',behavior:'instant'})")
                        trigger.click()
                        expect(page.get_by_role('option').first).to_be_visible()
                    else:
                        page.evaluate("window.scrollTo({top:0,behavior:'instant'})")
                    if not (popup or dropdown) and (name.endswith('-review') or name in ('confirmation-settings','organizer','my-registrations')):
                        # Keep the actual fixed help control in the bottom margin of full-page evidence.
                        page.set_viewport_size(dict(width=width,height=page.evaluate('document.documentElement.scrollHeight')))
                    file=f'{name}-{lang}-{width}.jpg'
                    page.screenshot(path=screens/file, full_page=not (popup or dropdown), animations='disabled', quality=89)
                    shots.append(file)
                    if dropdown:
                        page.keyboard.press('Escape')
                page.set_viewport_size(dict(width=1366,height=920))
                if popup:
                    page.keyboard.press('Escape')
                page.locator('button[appLanguage]:visible').first.click()
                page.wait_for_timeout(90)
                if popup and lang=='en':
                    page.get_by_role('button',name='Sundby IF Sort',exact=True).click()
                    expect(page.locator('dialog[open] .dialog-body > app-conditional-fee')).to_contain_text('Gebyr ved accepteret plads')
            assert not errors, errors

        def form(category, team, multi=False, *, payable=True, capture=None, submit=True, second_currency=False):
            page = new('/review-spring/registration?category='+str(category['id']))
            def click(label):
                page.get_by_role('button',name=label,exact=True).click()
            def fill(label,value):
                page.get_by_label(label,exact=True).fill(value)
            fill('Team name',team)
            if second_currency:
                click('Add another team')
                page.get_by_role('combobox').last.click()
                page.get_by_role('option',name=re.compile('U13')).click()
                page.get_by_label('Team name',exact=True).last.fill('Sundby IF Lilla')
            if multi:
                wizard_widths(page)
                for age, name in [('U11','Sundby IF Grøn'),('U10','Sundby IF Hvid')]:
                    click('Add another team')
                    page.get_by_role('combobox').last.click()
                    page.get_by_role('option',name=re.compile(age)).click()
                    page.get_by_label('Team name',exact=True).last.fill(name)
                    if age=='U11':
                        page.locator('fieldset input[type=number]').last.fill('9')
            click('Continue')
            if multi:
                wizard_widths(page)
            fill('Club name','Sundby IF')
            fill('Full name','Kim Jensen')
            fill('Email address','kim@example.test')
            fill('Telephone number','+45 4444 0001')
            click('Review registration')
            action='Continue to payment' if payable else 'Submit registration'
            expect(page.get_by_role('button',name=action,exact=True)).to_be_visible()
            if multi or category==u10:
                expect(page.get_by_role('button',name=action,exact=True)).to_be_disabled()
                page.locator('.registration .check input').check()
            if multi:
                expect(page.locator('.registration')).to_contain_text('You pay only for teams that have a place and owe a fee.')
                shoot(page,'registration-review')
            if capture:
                shoot(page,capture)
            if submit:
                click(action)
            return page

        def state(page, status):
            expect(page.locator('.checkout h3')).to_have_attribute('data-state',status,timeout=14000)
        def pay(page):
            page.locator('.checkout .pay').click()
        def scenario(page, name):
            page.locator('.testing summary').click()
            page.get_by_role('button',name=name,exact=True).click()

        email,secret='coach@example.test',secrets.token_hex(10)
        profile=dict(name='Fjordby BK Blå',club='Fjordby BK',country='DK',teamType='Youth',ageGroup='U9',squadSize=9)
        signup=dict(person=dict(firstName='Maja',lastName='Nielsen',phone='12345678'),email=email,password=secret,
                    confirmation=secret,language='en',team=profile)
        assert api.post(base.API+'/api/account/signup',data=signup).ok
        token=mail('/account/verify#').split('#')[1][:64]
        assert api.post(base.API+'/api/account/verify',data=dict(token=token)).ok
        manager=api.post(base.API+'/api/auth/login',data=dict(username=email,password=secret)).json()
        team=request('/api/account/teams',actor=manager)[0]
        def enter(cat,players=None):
            line=dict(name=team['name'],offeringId=cat['id'],managedTeamId=team['id'],profileVersion=team['version'],playerCount=players)
            quote=request(register+'/quote',[line],manager)
            return request(register,dict(teams=[line],club=profile['club'],country='DK',acknowledgeWaiting=True,
                contact=dict(name='Maja Nielsen',email=email,phone='12345678'),reviewToken=quote['reviewToken']),manager)

        if args.owner_review or args.check_preview:
            request('/api/admin/payments/configuration', dict(active=True, currencies=['DKK','EUR','SEK']))
            for cat in (u9,u10,u12):
                enter(cat)
            admin=new(admin_path,auth)
            expect(admin.locator('tbody .team-link')).to_have_count(3)
            participant=new('/account?view=registrations',manager)
            expect(participant.locator('.registration-entry')).to_have_count(3)
            guest=form(u9,'Sundby IF Blå',True)
            state(guest,'Outstanding')
            for page in (admin,participant,guest):
                page.locator('button[appLanguage]:visible').first.click()
            expect(guest.locator('.checkout .pay')).to_contain_text('Betal nu')
            assert not errors,errors
            print('Synthetic owner, participant and guest checkout ready on loopback.',flush=True)
            if args.owner_review:
                print('Close the organizer window to end this disposable session.',flush=True)
                try:
                    admin.wait_for_event('close',timeout=0)
                except Exception:
                    if browser.is_connected() and not admin.is_closed():
                        raise
            return

        historical=form(u9,'Sundby IF Orange',payable=False,capture='offline-review')
        expect(historical.locator('.confirmation .reference')).to_be_visible()
        assert '/registration' in historical.url and not historical.locator('.checkout').count()
        historical.context.close()
        request('/api/admin/payments/configuration', dict(active=True, currencies=['DKK','EUR','SEK']))
        prior=request(admin_api+'/entries/search',dict(q='Sundby IF Orange',payment='Unavailable'))
        assert prior['count']==1 and not next(iter(prior['payments'].values()))['enrolled']
        page = form(u9,'Sundby IF Blå',True)
        state(page,'Outstanding')
        expect(page.locator('.checkout aside')).to_contain_text('757.25')
        assert '/checkout/LC-' in page.url
        reference = page.url.split('/')[-1]
        shoot(page,'checkout')
        page.set_viewport_size(dict(width=320,height=844))
        toggle=page.locator('.order-toggle')
        toggle.focus()
        page.keyboard.press('Enter')
        expect(toggle).to_be_focused()
        assert toggle.evaluate("e=>getComputedStyle(e).outlineStyle!=='none'")
        check_order(page,'en',320,True)
        with page.expect_response('**/api/payments/*/status'):
            page.locator('.checkout .top .refresh').click()
        expect(page.locator('.checkout')).to_have_attribute('aria-busy','false')
        check_order(page,'en',320,True)
        shoot(page,'order-expanded')
        page.set_viewport_size(dict(width=360,height=844))
        toggle.focus()
        page.keyboard.press('Space')
        check_order(page,'en',360,False)
        page.set_viewport_size(dict(width=1366,height=920))
        first=page.locator('.method input').first
        first.focus()
        page.keyboard.press('ArrowDown')
        expect(page.locator('.method input').last).to_be_checked()
        assert page.locator('.method').last.evaluate("e => getComputedStyle(e).outlineStyle !== 'none'")
        expect(page.locator('.checkout h3')).to_have_attribute('aria-live','polite')
        shoot(page,'method-selection')
        pay(page)
        state(page,'Pending')
        expect(page.locator('.approval h2')).to_contain_text('Debit')
        assert page.locator('.checkout input').count()==0
        shoot(page,'card')
        page.reload()
        state(page,'Pending')
        assert re.fullmatch(r'14:[0-5][0-9]|15:00',page.get_by_role('timer').inner_text())
        scenario(page,'Fail payment')
        state(page,'Failed')
        shoot(page,'failed')
        first.check()
        pay(page)
        state(page,'Pending')
        shoot(page,'mobilepay')
        page.get_by_role('button',name='Cancel checkout').click()
        state(page,'Cancelled')
        shoot(page,'cancelled')
        pay(page)
        state(page,'Pending')
        page.context.close()

        device = new('/checkout/recover')
        device.get_by_label('Registration reference').fill(reference)
        device.get_by_label('Contact email').fill('kim@example.test')
        shoot(device,'guest-recovery')
        device.locator('form button').click()
        expect(device.get_by_role('status').first).to_be_visible()
        link = mail('/checkout/recover#')
        scanner = new('/checkout/recover')
        for target in (scanner,device):
            try:
                target.goto('about:blank')
                target.goto(link)
                expect(target.get_by_role('button',name='Open registration')).to_be_visible()
                assert '#' not in target.url
            except Exception:
                raise AssertionError('Link must be stripped before explicit exchange') from None
        shoot(device,'guest-exchange')
        device.get_by_role('button',name='Open registration').click()
        state(device,'Pending')
        assert device.url.endswith(reference)
        device.set_viewport_size(dict(width=390,height=844))
        check_order(device,'en',390,False)
        device.set_viewport_size(dict(width=1366,height=920))
        scanner.get_by_role('button',name='Open registration').click()
        expect(scanner.get_by_role('alert')).to_be_visible()
        scanner.context.close()
        scenario(device,'Interrupt response')
        state(device,'ReconciliationRequired')
        expect(device.locator('.main .notice')).to_contain_text('Do not pay again')
        assert not device.locator('.pay').count()
        shoot(device,'unresolved')
        state(device,'Paid')
        shoot(device,'awaiting-organizer')
        assert len(request(admin_api+'/entries/search',dict(q=reference))['rows'])==3
        device.context.close()

        expired=form(u9,'Sundby IF Rød')
        state(expired,'Outstanding')
        pay(expired)
        state(expired,'Pending')
        scenario(expired,'Expire checkout')
        state(expired,'Expired')
        shoot(expired,'expired')
        expired.get_by_role('link',name='View tournament').click()
        expect(expired).to_have_url(base.WEB+'/review-spring')
        expired.go_back()
        state(expired,'Expired')
        free=form(u12,'Sundby IF Gul',payable=False,capture='free-review')
        expect(free.locator('.registration .line .money')).to_have_text('Free')
        expect(free.locator('.registration .total .money')).to_contain_text(re.compile(r'DKK\s*0$'))
        expect(free.locator('.confirmation .reference')).to_be_visible()
        assert '/registration' in free.url and not free.locator('.checkout').count()

        waiting=form(u10,'Sundby IF Sort',payable=False,capture='waiting-review')
        expect(waiting.locator('.confirmation .reference')).to_be_visible()
        expect(waiting.locator('.confirmation app-conditional-fee')).to_contain_text('Nothing to pay now')
        assert not waiting.locator('.checkout,.confirmation .total').count()

        admin=new(admin_path,auth)
        expect(admin.locator('tbody .team-link').first).to_be_visible()
        assert not admin.locator('.payment-settings,.confirmation-settings').count()
        admin.locator('a[href="'+settings_path+'"]:visible').first.click()
        settings=admin.locator('.confirmation-settings')
        config_panel=admin.locator('.payment-settings')
        expect(settings.locator('input').first).to_be_checked()
        expect(settings).to_contain_text('Applies only to this tournament')
        expect(config_panel).to_contain_text('entire organization')
        expect(config_panel).to_contain_text('DKK, EUR, SEK')
        expect(config_panel).to_contain_text('15 minutes')
        for action in ('Disable simulation','Enable simulation'):
            config_panel.get_by_role('button',name=action).click()
            admin.locator('dialog[open] .confirm-action').click()
            expect(config_panel.locator('h3')).to_contain_text('Disabled' if action.startswith('Disable') else 'Enabled')
        settings.locator('input').last.check()
        settings.get_by_role('button').click()
        expect(settings.get_by_role('status')).to_contain_text('Setting saved')
        admin.reload()
        expect(settings.locator('input').last).to_be_checked()
        expect(settings.get_by_role('button')).to_be_disabled()
        expect(config_panel.locator('h3')).to_contain_text('Enabled')
        shoot(admin,'confirmation-settings')
        admin.goto(base.WEB+admin_path)

        enter(u9)
        participant=new('/account?view=registrations',manager)
        participant.locator('.payment .primary').click()
        state(participant,'Outstanding')
        pay(participant)
        state(participant,'Pending')
        # Hold the real response to inspect the loading announcement. Never synthesize a financial result.
        delayed=[]
        def hold(route):
            delayed.append((route,route.fetch()))
        participant.route('**/api/payments/*/command',hold,times=1)
        pay(participant)
        expect(participant.locator('.checkout [role=status]')).to_be_visible()
        shoot(participant,'processing')
        route,response=delayed.pop()
        assert response.ok
        route.fulfill(response=response)
        state(participant,'Paid')
        expect(participant.locator('.checkout aside [data-state=Accepted]')).to_be_visible()
        shoot(participant,'automatic-confirmation')
        participant.reload()
        state(participant,'Paid')
        shoot(participant,'success')
        enter(u11,9)
        enter(u10)
        enter(u12)
        participant.get_by_role('link',name='View my registrations').click()
        expect(participant.locator('.registration-entry')).to_have_count(4)
        shoot(participant,'my-registrations')
        participant.locator('.registration-entry').filter(has_text='Payment details').first.get_by_role('button',name='Cancel registration').click()
        expect(participant.locator('dialog[open]')).to_contain_text('refund')
        participant.keyboard.press('Escape')

        admin.reload()
        expect(admin.locator('tbody .team-link').first).to_be_visible()
        shoot(admin,'organizer')
        admin.get_by_role('button',name='Sundby IF Sort',exact=True).click()
        expect(admin.locator('dialog[open] .dialog-body > app-conditional-fee')).to_contain_text('Fee if a place is accepted')
        shoot(admin,'waiting-details',popup=True)
        shoot(admin,'payment-filter',dropdown=True)
        admin.locator('.filters app-select').last.locator('.trigger').click()
        admin.get_by_role('option',name='Paid',exact=True).click()
        expect(admin.locator('tbody .team-link')).to_have_count(3)
        for lang in ('en','da'):
            admin.get_by_role('button',name='Fjordby BK Blå',exact=True).click()
            dialog=admin.locator('dialog[open]')
            expect(dialog.locator('.finance-section')).to_be_visible()
            for group in ('registration-details','payment-details'):
                if group=='payment-details':
                    dialog.locator('.finance-section > summary').click()
                    expect(dialog.locator('.checkout h3')).to_have_attribute('data-state','Paid')
                for width in (320,360,768,1920,1366,390):
                    admin.set_viewport_size(dict(width=width,height=880))
                    assert dialog.evaluate('el=>el.scrollWidth<=el.clientWidth+1'),(group,width)
                    if width in (1366,390):
                        file=f'{group}-{lang}-{width}.jpg'
                        admin.screenshot(path=screens/file,animations='disabled',quality=89)
                        shots.append(file)
            admin.keyboard.press('Escape')
            admin.set_viewport_size(dict(width=1366,height=920))
            admin.locator('button[appLanguage]:visible').first.click()
        admin.get_by_role('button',name='Fjordby BK Blå',exact=True).click()
        admin.locator('.finance-section > summary').click()
        panel=admin.locator('.finance-section .checkout')
        panel.locator('summary').click()
        panel.locator('input').first.fill('1234')
        panel.get_by_role('button',name='Refund team').first.click()
        admin.locator('dialog[open] .confirm-action').click()
        expect(panel.locator('h3')).to_have_text('Partially refunded')
        participant.reload()
        partial=participant.locator('.registration-entry').filter(has_text='Partially refunded')
        expect(partial).to_have_count(1)
        partial.get_by_role('link',name='Payment details').click()
        state(participant,'PartiallyRefunded')
        shoot(participant,'partial-refund')
        participant.get_by_role('link',name='View my registrations').click()
        panel.get_by_role('button',name='Refund remaining balance').click()
        admin.locator('dialog[open] .confirm-action').click()
        expect(panel.locator('h3')).to_have_text('Refunded')
        participant.reload()
        refunded=participant.locator('.registration-entry').filter(has_text='Refunded')
        expect(refunded).to_have_count(1)
        expect(refunded.locator('[data-state=Accepted]')).to_be_visible()
        refunded.get_by_role('link',name='Payment details').click()
        state(participant,'Refunded')
        shoot(participant,'refunded')

        # A second currency settles separately. Use the actual simulator to exercise both totals.
        config=request(editor.removeprefix(base.API))
        config['offerings'].append(dict(id=0,name='U13 · Ottemands',age='U13',playingFormat='8v8',
            feeMinor=5000,pricingModel='PerTeam',currency='EUR',capacity=8,active=True,sortOrder=13))
        request(editor.removeprefix(base.API),config)
        split=form(u9,'Sundby IF Turkis',second_currency=True)
        state(split,'Outstanding')
        pay(split)
        state(split,'Pending')
        pay(split)
        state(split,'PartiallyPaid')
        expect(split.locator('.amounts')).to_contain_text('Paid')
        expect(split.locator('.amounts')).to_contain_text('Amount due')
        shoot(split,'partial-payment')

        # Fill the last places between quote and submit. The same operation may be reviewed again.
        changed=form(u9,'Sundby IF Violet',submit=False)
        metrics=request(admin_api+'/capacity',{})
        request(admin_api+'/settings',dict(version=metrics['version'],offeringId=u9['id'],capacity=0,
                                             waitingList=True,offerMinutes=15))
        changed.get_by_role('button',name='Continue to payment').click()
        expect(changed.locator('.registration [role=alert]')).to_contain_text('Review the updated summary')
        submit=changed.get_by_role('button',name='Submit registration')
        expect(submit).to_be_disabled()
        assert request(admin_api+'/entries/search',dict(q='Sundby IF Violet'))['count']==0
        changed.locator('.registration .check input').check()
        keys=[]
        def lose_reply(route):
            keys.append(route.request.headers['idempotency-key'])
            assert route.fetch().ok
            route.abort()
        changed.route('**/api/listings/*/registration',lose_reply,times=1)
        submit.click()
        with changed.expect_request('**/api/listings/*/registration') as retry:
            changed.get_by_role('button',name='Retry this submission').click()
        assert keys==[retry.value.headers['idempotency-key']]
        expect(changed.locator('.confirmation .reference')).to_be_visible()
        assert request(admin_api+'/entries/search',dict(q='Sundby IF Violet'))['count']==1
        assert not errors,errors
        print(browser.version, len(shots),'captures. No external requests or page errors.',flush=True)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    mode=parser.add_mutually_exclusive_group()
    mode.add_argument('--owner-review',action='store_true',help='Open three disposable Edge windows for hands-on testing.')
    mode.add_argument('--check-preview',action='store_true',help='Verify the interactive seed without opening windows.')
    mode.add_argument('--record',action='store_true',help='Replace the tracked gallery with new synthetic captures.')
    args=parser.parse_args()
    if args.record:
        screens=base.ROOT / 'docs/reviews/LIGA6B3-screens'
    screens.mkdir(exist_ok=True)
    base.main(review,with_media=False,account_review=True)
