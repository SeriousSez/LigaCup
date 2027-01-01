"""Local THEME2 acceptance checks. Reuse the LIGA8 seed, a disposable API and installed Edge."""
import importlib.util
import json
import os
import sys
import time
import uuid
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.OUT = Path(os.environ.get('LIGACUP_REVIEW_OUTPUT', base.ROOT / 'artifacts/transient/THEME2/checks'))
base.OUT.mkdir(exist_ok=True, parents=True)
gallery = Path(os.environ.get('LIGACUP_APPROVED_GALLERY', base.ROOT / 'docs/reviews/THEME2-gallery'))
base.WEB, base.API = 'http://127.0.0.1:42786', 'http://127.0.0.1:52786'
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Notifications__ExternalOnly='false', Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=str(base.OUT.parent / 'development/browser'))
themes = ['classic', 'midnight', 'graphite', 'stadium', 'crimson']
sizes = {'desktop': (1440, 960), 'tablet': (768, 1024), 'phone': (390, 844), 'small': (320, 568)}
audit = Path(__file__).with_name('theme2-contrast.js').read_text(encoding='utf8')
results = {}


def size(p, layout):
    w, h = sizes[layout]
    p.set_viewport_size(dict(width=w, height=h))


def check(p, name, capture=False, tokens=False):
    p.mouse.move(0, 0)
    p.evaluate('async()=>{await document.fonts.ready;await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))}')
    report = p.evaluate(audit, tokens)
    results[name] = report
    if report['issues']:
        print(name, report['issues'][:6], flush=True)
    if capture and '--compare' in sys.argv:
        import base64
        sample = p.screenshot(type='jpeg', quality=88, animations='disabled')
        approved = (gallery / (name+'.jpg')).read_bytes()
        # Compare in memory. Simulation references and timestamps can vary between runs.
        report['changedFraction'] = p.evaluate("""async ([a,b])=>{
            const load = async url => {
                const img = new Image();
                img.src = 'data:image/jpeg;base64,'+url;
                await img.decode();
                const c=document.createElement('canvas');
                c.width=img.width; c.height=img.height;
                const g=c.getContext('2d');
                g.drawImage(img,0,0);
                return {width:c.width,height:c.height,px:g.getImageData(0,0,c.width,c.height).data};
            };
            const x=await load(a), y=await load(b);
            if(x.width!==y.width || x.height!==y.height) return 1;
            let changed=0;
            for(let i=0;i<x.px.length;i+=4)
                if(Math.max(...[0,1,2].map(k=>Math.abs(x.px[i+k]-y.px[i+k])))>12) changed++;
            return changed/(x.width*x.height);
        }""", [base64.b64encode(x).decode() for x in (sample, approved)])
        if report['changedFraction'] > .01:
            report['issues'].append(['visual difference', report['changedFraction']])


def view(p, url, selector):
    p.goto(base.WEB+url)
    p.locator(selector).first.wait_for()


def verify(p, mode, theme, dark=None):
    expect(p.locator('html')).to_have_attribute('data-mode', mode)
    expect(p.locator('html')).to_have_attribute('data-theme', theme)
    dark = mode == 'dark' if dark is None else dark
    expect(p.locator('body')).to_have_css('background-color', 'rgb(16, 19, 24)' if dark else 'rgb(244, 245, 247)')


def choose(scope, value):
    button = scope.locator('[data-choice="'+value+'"]')
    button.click()
    expect(button).to_have_attribute('aria-pressed', 'true')


def first_paint(browser):
    """Use the optimized entry and CSS before any JS bundle or API can run."""
    assets = base.ROOT / 'ligacup-web/dist/ligacup-web/browser'
    p = browser.new_page(color_scheme='light')
    def serve(route):
        url = route.request.url
        if url == base.WEB+'/':
            return route.fulfill(path=assets/'index.html')
        if url.startswith(base.WEB+'/styles-') and url.endswith('.css'):
            return route.fulfill(path=assets/url.rsplit('/',1)[1])
        if route.request.resource_type == 'script':
            return route.fulfill(body='', content_type='application/javascript')
        route.abort()

    p.route('**/*', serve)
    p.add_init_script("""document.addEventListener('DOMContentLoaded',()=> {
      window.bootStyle = [document.documentElement.dataset.mode, document.documentElement.dataset.theme,
        getComputedStyle(document.body).backgroundColor, getComputedStyle(document.body).getPropertyValue('--masthead').trim()]
    })""")
    p.goto(base.WEB)
    assert p.evaluate("!!document.querySelector('link[rel=stylesheet]:not([media])')")
    bars = set()
    for theme in themes:
        for mode, bg in [('dark','rgb(16, 19, 24)'), ('light','rgb(244, 245, 247)')]:
            p.emulate_media(color_scheme='light' if mode=='dark' else 'dark')
            p.evaluate("v=>localStorage.setItem('ligacup.appearance',JSON.stringify(v))", dict(mode=mode,theme=theme))
            p.reload()
            boot = p.evaluate('window.bootStyle')
            assert boot[:3] == [mode,theme,bg], boot
            bars.add(boot[-1])
    assert len(bars) == 5
    p.evaluate("""localStorage.setItem('ligacup.auth', JSON.stringify({refreshToken:'local',
        appearance:{mode:'system',theme:'stadium'}}))""")
    p.reload()
    verify(p, 'system', 'stadium', True)
    p.emulate_media(color_scheme='light')
    verify(p, 'system', 'stadium')
    p.close()
    print('Optimized entry, system changes and all ten palettes before Angular passed', flush=True)


def run(pw, password, site):
    with pw.chromium.launch(channel='msedge', args=['--disable-gpu', '--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1']) as browser:
        print('Edge', browser.version, flush=True)
        first_paint(browser)
        api = browser.new_context().request
        owner, cup, other, call = fixture.seed(api, password)
        errors = []

        def request(path, actor=None, body=None, method=None):
            headers = {'Idempotency-Key': str(uuid.uuid4())}
            if actor:
                headers['Authorization'] = 'Bearer '+actor['token']
            response = api.fetch(base.API+path, method=method or ('POST' if body is not None else 'GET'),
                                 headers=headers, data=body)
            assert response.ok, (path, response.status)
            if response.body():
                return response.json()

        def proof(email):
            for _ in range(100):
                for path in (site/'App_Data/account-mail').glob('*.json'):
                    msg = json.loads(path.read_text(encoding='utf-8'))
                    if msg['To'] == email and '#' in msg['Body']:
                        return msg['Body'].rsplit('#', 1)[1][:64]
                time.sleep(.1)
            raise AssertionError('Local proof missing')

        def login(name):
            return request('/api/auth/login', body=dict(username=name, password=password))

        def page(actor=None, lang='en', layout='desktop'):
            w, h = sizes[layout]
            p = browser.new_page(viewport=dict(width=w, height=h), has_touch=layout!='desktop', is_mobile=layout!='desktop',
                locale='en-GB' if lang=='en' else 'da-DK', timezone_id='Europe/Copenhagen', reduced_motion='reduce',
                color_scheme='light')
            p.set_default_timeout(10000)
            p.on('pageerror', lambda e: errors.append(str(e)[:110]))
            p.add_init_script("""requestAnimationFrame(()=>{window.firstMode=[document.documentElement.dataset.mode,
                document.documentElement.dataset.theme]})""")
            p.goto(base.WEB)
            p.evaluate("""([lang,actor])=>{localStorage.setItem('ligacup.language',lang);
                if(actor) localStorage.setItem('ligacup.auth',JSON.stringify(actor))}""", [lang, actor])
            return p

        settings = '/api/admin/commercial/'+str(cup)
        config = call(settings, method='GET')
        offer = config['offerings'][0]
        offer.update(manuallyClosed=False, pricingModel='PerTeam', feeMinor=35000, capacity=15)
        call(settings, dict(config, publication='Published'))
        call('/api/admin/payments/configuration', dict(active=True, currencies=['DKK', 'EUR', 'SEK']))
        call('/api/admin/registrations/'+fixture.slug+'/confirmation', dict(version=0, afterPayment=True))
        email = 'liva@example.test'
        team = dict(name='Havblink Blå', club='Havblink IF', country='DK', teamType='Youth', ageGroup='U11', playingFormat='5v5')
        request('/api/account/signup', body=dict(person=dict(firstName='Liva', lastName='Vestergaard'), email=email,
            password=password, confirmation=password, language='da', team=team))
        request('/api/account/verify', body=dict(token=proof(email)))
        user = login(email)
        team_id = request('/api/account/teams', user)[0]['id']
        register = '/api/listings/'+fixture.slug+'/registration'
        quote = request(register+'/review', user, [offer['id']])
        registration = request(register, user, dict(club=team['club'], country='DK', reviewToken=quote['reviewToken'],
            contact=dict(name='Liva Vestergaard', email=email, phone='+45 11111111'), acknowledgeWaiting=True,
            teams=[dict(name=team['name'], offeringId=offer['id'], managedTeamId=team_id, profileVersion=1)]))
        pay = '/api/payments/'+registration['reference']
        payment = request(pay+'/status', user, {})
        pending = request(pay+'/command', user, dict(action='Checkout', currency='DKK', provider='simulation', revision=payment['revision']))
        assert request(pay+'/command', user, dict(action='Succeed', checkout=pending['checkout'], revision=pending['revision']))['state']=='Paid'
        tournament = call(fixture.root+fixture.slug, method='GET')['tournament']
        call(fixture.root+str(cup), dict(tournament, status='InProgress'), 'PUT')
        source = '/api/match-day/'+str(cup)
        games = [m for m in request(source, owner)['matches'] if m['home'] and m['away']][:5]
        for j, game in enumerate(games[:3]):
            for op in [['start','event'], ['start','pause'], ['start','finish']][j]:
                current = next(m for m in request(source, owner)['matches'] if m['id']==game['id'])
                request(source+'/matches/'+str(game['id']), owner, dict(revision=current['revision'], action=op,
                        **(dict(event='Goal', home=True) if op=='event' else {})))
        helper_email = 'ida@example.test'
        call('/api/admin/helpers/'+str(cup), dict(action='invite', email=helper_email, language='en',
                matches=[m['id'] for m in games], entire=False))
        request('/api/account/helper/accept', body=dict(token=proof(helper_email), person=dict(firstName='Ida', lastName='Lind'),
                password=password, confirmation=password))
        helper = login(helper_email)
        print('Synthetic participant, paid registration, owner and assigned referee ready', flush=True)

        p = page()
        view(p, '/', '.hero')
        verify(p, 'system', 'classic')
        p.emulate_media(color_scheme='dark')
        verify(p, 'system', 'classic', True)
        opener = p.locator('nav .appearance')
        opener.focus()
        p.keyboard.press('Enter')
        drawer = p.locator('app-drawer dialog[open]')
        expect(drawer.locator('.close')).to_be_focused()
        p.keyboard.press('Tab')
        expect(drawer.locator('[data-choice=system]')).to_be_focused()
        p.keyboard.press('Tab')
        p.keyboard.press('Space')
        verify(p, 'light', 'classic')
        choose(drawer, 'midnight')
        verify(p, 'light', 'midnight')
        p.emulate_media(color_scheme='light')
        choose(drawer, 'dark')
        verify(p, 'dark', 'midnight')
        check(p, 'visitor', True)
        p.keyboard.press('Escape')
        expect(opener).to_be_focused()
        held = []
        p.route('**/api/listings', lambda route: held.append(route))
        p.reload()
        p.locator('.hero').wait_for()
        verify(p, 'dark', 'midnight')
        assert p.evaluate('window.firstMode') == ['dark', 'midnight']
        p.locator('app-skeleton').first.wait_for()
        check(p, 'loading', True)
        for route in held:
            route.continue_()
        p.unroute('**/api/listings')
        p.locator('app-tournament-card, .empty').first.wait_for()
        for layout in sizes:
            size(p, layout)
            check(p, 'home-'+layout, layout=='desktop')
            if layout != 'desktop':
                p.locator('.menu').click()
                opener.click()
                expect(drawer).to_be_visible()
                check(p, 'visitor-'+layout, layout=='phone')
                p.keyboard.press('Escape')
                expect(p.locator('.menu')).to_be_focused()
        size(p, 'desktop')
        view(p, '/login', '.login')
        p.locator('[name=username]').fill(email)
        p.locator('[name=password]').fill(password)
        p.locator('.login button[type=submit]').click()
        p.locator('[data-guide-target=account]').wait_for()
        verify(p, 'system', 'classic')
        p.locator('[data-guide-target=settings]').click()
        controls = p.locator('main app-appearance-controls')
        controls.wait_for()
        endpoint = '/api/auth/appearance'
        for theme in themes:
            choose(controls, theme)
            for mode in ['light', 'dark']:
                choose(controls, mode)
                verify(p, mode, theme)
                p.wait_for_function("""([mode,theme])=>{const a=JSON.parse(localStorage.getItem('ligacup.auth')).appearance;
                    return a.mode===mode && a.theme===theme}""", arg=[mode,theme])
                for layout in sizes:
                    size(p, layout)
                    p.evaluate('scrollTo(0,0)')
                    check(p, '-'.join([theme, mode, layout]), layout=='desktop', layout=='desktop')
                size(p, 'desktop')
            print('Modes, contrast and widths', theme, flush=True)
        p.reload()
        controls.wait_for()
        verify(p, 'dark', 'crimson')
        assert p.evaluate('window.firstMode') == ['dark', 'crimson']
        menu = p.locator('.work-account')
        trigger = menu.locator('summary')
        trigger.focus()
        p.keyboard.press('ArrowDown')
        expect(menu.locator('a').first).to_be_focused()
        p.keyboard.press('End')
        expect(menu.locator('.logout')).to_be_focused()
        p.keyboard.press('ArrowUp')
        expect(menu.locator('[data-choice=dark]')).to_be_focused()
        p.keyboard.press('ArrowUp')
        with p.expect_response(lambda r:r.url.endswith(endpoint) and r.request.method=='PATCH'):
            p.keyboard.press('Space')
        verify(p, 'light', 'crimson')
        expect(menu.locator('.items')).to_be_visible()
        check(p, 'quick', True)
        p.keyboard.press('Escape')
        expect(trigger).to_be_focused()
        second = login(email)
        assert second['appearance'] == dict(mode='light', theme='crimson')
        other_page = page(second, 'da', 'phone')
        view(other_page, '/account?view=settings', 'main app-appearance-controls')
        verify(other_page, 'light', 'crimson')
        with other_page.expect_response(lambda r:r.url.endswith(endpoint) and r.request.method=='PATCH'):
            choose(other_page.locator('main app-appearance-controls'), 'stadium')
        check(other_page, 'settings-phone', True)
        p.evaluate("window.dispatchEvent(new Event('focus'))")
        verify(p, 'light', 'stadium')
        p.reload()
        controls.wait_for()
        verify(p, 'light', 'stadium')
        other_page.close()
        # A delayed write must neither roll back the preview nor send stale fields.
        queued = []
        p.route('**/api/auth/appearance', lambda route: queued.append(route) if not queued else route.continue_())
        choose(controls, 'midnight')
        choose(controls, 'dark')
        choose(controls, 'crimson')
        verify(p, 'dark', 'crimson')
        assert [r.request.post_data_json for r in queued] == [{'theme':'midnight'}]
        with p.expect_response(lambda r:r.url.endswith(endpoint) and r.request.method=='PATCH'
                               and r.request.post_data_json=={'mode':'dark','theme':'crimson'}):
            queued[0].continue_()
        p.unroute('**/api/auth/appearance')
        verify(p, 'dark', 'crimson')
        choose(controls, 'stadium')
        choose(controls, 'light')
        p.wait_for_function("""()=>{const a=JSON.parse(localStorage.getItem('ligacup.auth')).appearance;
            return a.mode==='light' && a.theme==='stadium'}""")
        p.route('**/api/auth/appearance', lambda route: route.fulfill(status=503))
        choose(controls, 'dark')
        expect(controls.locator('.error')).to_be_visible()
        p.unroute('**/api/auth/appearance')
        with p.expect_response(lambda r:r.url.endswith(endpoint) and r.request.method=='PATCH'):
            controls.locator('.storage button').click()
        expect(controls.locator('.error')).not_to_be_visible()
        verify(p, 'dark', 'stadium')
        view(p, '/checkout/'+registration['reference'], 'app-payment-panel h3[data-state=Paid]')
        expect(p.locator('app-payment-panel h3[data-state=Paid]')).to_have_css('color','rgb(138, 229, 175)')
        check(p, 'paid', True)
        if p.locator('.receipt-link').count():
            p.locator('.receipt-link').first.click()
            p.locator('.payment-receipt[open]').wait_for()
            check(p, 'receipt', True)
            p.keyboard.press('Escape')
        trigger.click()
        menu.locator('.logout').click()
        p.locator('.hero').wait_for()
        verify(p, 'dark', 'midnight')
        assert request(endpoint, owner) == dict(mode='system', theme='classic')
        # Sign a second user into the very same browser profile and change their preferences.
        view(p, '/login', '.login')
        p.locator('[name=username]').fill(helper_email)
        p.locator('[name=password]').fill(password)
        p.locator('.login button[type=submit]').click()
        p.locator('button.game').first.wait_for()
        verify(p, 'system', 'classic')
        trigger.click()
        with p.expect_response(lambda r:r.url.endswith(endpoint) and r.request.method=='PATCH'):
            choose(menu, 'light')
        verify(p, 'light', 'classic')
        menu.locator('.logout').click()
        p.locator('.hero').wait_for()
        verify(p, 'dark', 'midnight')
        assert request(endpoint, helper) == dict(mode='light', theme='classic')
        assert login(email)['appearance'] == dict(mode='dark', theme='stadium')
        print('System, keyboard, guest, two accounts in one browser, two devices, retry, payment and logout passed', flush=True)
        p.close()

        p = page(lang='da', layout='tablet')
        view(p, '/'+fixture.slug+'?view=tables', 'app-standings-table table')
        for theme in themes:
            for mode in ['light', 'dark']:
                p.locator('.menu').click()
                p.locator('nav .appearance').click()
                dialog = p.locator('app-drawer dialog[open]')
                choose(dialog, theme)
                choose(dialog, mode)
                dialog.locator('footer .primary').click()
                verify(p, mode, theme)
                check(p, 'tables-'+theme+'-'+mode, True)
                size(p, 'phone')
                check(p, 'phone-tables-'+theme+'-'+mode)
                size(p, 'tablet')
        fixture.tab(p, 'fixtures')
        p.locator('app-match-card').first.wait_for()
        expect(p.locator('app-match-card .status.live').first).to_have_css('color', 'rgb(255, 158, 174)')
        expect(p.locator('app-match-card .interval .status').first).to_have_css('color', 'rgb(255, 218, 136)')
        check(p, 'spectator', True)
        for mode in ['dark', 'light']:
            p.locator('.menu').click()
            p.locator('nav .appearance').click()
            choose(dialog, mode)
            dialog.locator('footer .primary').click()
            for game, status in zip(games, ['live', 'paused', 'finished', 'scheduled']):
                view(p, '/'+fixture.slug+'/matches/'+str(game['id']), '.match-header .badge')
                verify(p, mode, 'crimson')
                primary = status=='live' and mode=='dark'
                check(p, 'match' if primary else 'match-'+status+'-'+mode, primary)
        p.locator('.menu').click()
        p.locator('nav .appearance').click()
        choose(dialog, 'dark')
        dialog.locator('footer .primary').click()
        view(p, '/staevner/oversigt', '.filter-toggle')
        p.locator('.filter-toggle').click()
        p.locator('dialog[open] app-select .trigger').first.click()
        expect(p.locator('dialog[open] [role=listbox]').first).to_be_visible()
        check(p, 'filters', True)
        p.keyboard.press('Escape')
        expect(p.locator('dialog[open]')).to_be_visible()
        p.locator('dialog[open] .picker-input').first.click()
        p.locator('dialog[open] .calendar').first.wait_for()
        check(p, 'calendar', True)
        p.keyboard.press('Escape')
        expect(p.locator('dialog[open]')).to_be_visible()
        p.keyboard.press('Escape')
        expect(p.locator('.filter-toggle')).to_be_focused()
        p.locator('.guide-help').click()
        p.locator('.guide-card').first.wait_for()
        check(p, 'guide', True)
        p.locator('.guide-primary:enabled').first.click()
        p.locator('.guide-body').wait_for()
        check(p, 'guide-step', True)
        p.keyboard.press('Escape')
        p.locator('input[type=search]').first.fill('NoSuchTournament')
        p.locator('.empty').first.wait_for()
        check(p, 'empty', True)
        view(p, '/no-such-event', 'main [role=alert]')
        check(p, 'error', True)
        p.close()
        print('Spectator, match, dropdown, drawer, guide and empty/error views passed', flush=True)

        for actor, theme, label, url, target in [
                (owner, 'graphite', 'users', '/admin/org/users', '.person'),
                (helper, 'stadium', 'referee', '/match-day/matches', 'button.game')]:
            request(endpoint, actor, dict(mode='system', theme=theme), 'PATCH')
            p = page(actor, 'da')
            view(p, url, target)
            verify(p, 'system', theme)
            for mode in ['light', 'dark']:
                p.emulate_media(color_scheme=mode)
                verify(p, 'system', theme, mode=='dark')
                for layout in sizes:
                    size(p, layout)
                    check(p, '-'.join([label, mode, layout]), layout==('desktop' if label=='users' else 'phone'))
            size(p, 'phone')
            p.locator('.work-account summary').click()
            check(p, label+'-menu', True)
            p.locator('.work-account .appearance').click()
            expect(p.locator('app-drawer dialog[open]')).to_be_visible()
            p.keyboard.press('Escape')
            expect(p.locator('.work-account summary')).to_be_focused()
            if label == 'users':
                size(p, 'desktop')
                row = p.locator('.person').filter(has_text=email)
                row.locator('summary').click()
                row.locator('app-action-menu button').nth(1).click()
                area = p.locator('app-account-management')
                area.locator('summary').click()
                area.locator('[data-action=suspend]').click()
                expect(area.locator('dialog')).to_be_visible()
                check(p, 'management', True)
                p.keyboard.press('Escape')
            else:
                expect(p.locator('button.game')).to_have_count(5)
                p.locator('button.game').first.click()
                expect(p.locator('.goal').first).to_be_enabled()
                check(p, 'score', True)
                p.context.set_offline(True)
                expect(p.locator('.goal').first).to_be_disabled()
                check(p, 'offline', True)
                p.context.set_offline(False)
            p.close()
        assert not errors, errors[:4]
        assert not any(v['issues'] for v in results.values()), 'Review contrast and viewport findings'
        print('Passed', len(results), 'views, including administration and assigned scoring', flush=True)


if __name__ == '__main__':
    try:
        base.main(run, with_media=False, account_review=True)
    finally:
        (base.OUT/'matrix.json').write_text(json.dumps(results, indent=2), encoding='utf8')
