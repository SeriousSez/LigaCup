"""Loopback ACCOUNT-NAV1 review. Uses the existing development build and a fresh synthetic SQLite database."""
import importlib.util
import json
import os
import sqlite3
import sys
import time
import uuid
from contextlib import closing
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.OUT = base.ROOT / 'artifacts/transient/ACCOUNT-NAV1/log'
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42781', 'http://127.0.0.1:52781'
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Notifications__ExternalOnly='false', Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=str(base.OUT.parent / 'web/browser'))
gallery = base.ROOT / 'docs/reviews/ACCOUNT-NAV1-gallery'
accounts = dict(participant='liva@example.test', manager='simon@example.test', helper='ida@example.test',
                organizer='cup-staff', owner='site-owner')
viewports = {'desktop': (1440, 960), 'mobile': (390, 844)}
admin = '/api/admin/'
account = '/api/account'


def run(pw, password, site):
    with pw.chromium.launch(channel='msedge', args=['--disable-gpu']) as browser:
        print('Edge', browser.version, flush=True)
        api = browser.new_context().request
        bootstrap, cup, other, call = fixture.seed(api, password)

        def request(path, actor=None, body=None, method=None, status=None):
            headers = {'Idempotency-Key': str(uuid.uuid4())}
            if actor:
                headers['Authorization'] = 'Bearer ' + actor['token']
                if path.startswith(admin):
                    headers['X-Organization-Id'] = '1'
            response = api.fetch(base.API + path, method=method or ('POST' if body is not None else 'GET'),
                                 headers=headers, data=body)
            assert response.status == status if status else response.ok, (path, response.status)
            if not status and response.body():
                return response.json()

        def login(name):
            return request('/api/auth/login', body=dict(username=name, password=password))

        def proof(email, exclude=None):
            for _ in range(100):
                for path in (site / 'App_Data/account-mail').glob('*.json'):
                    msg = json.loads(path.read_text(encoding='utf-8'))
                    if msg['To'] == email and '#' in msg['Body']:
                        value = msg['Body'].split('#')[1][:64]
                        if value != exclude:
                            return value
                time.sleep(.1)
            raise AssertionError('Local proof was not delivered')

        for name, role in [(accounts['organizer'], 'Administrator'), (accounts['owner'], 'Owner'),
                           ('cup-viewer', 'Viewer'), ('cup-lead', 'TournamentManager')]:
            call(admin + 'organization/staff', dict(username=name, password=password, role=role))
        owner = login(accounts['owner'])
        organizer = login(accounts['organizer'])
        for user, first, last in [(owner, 'Freja', 'Dahl'), (organizer, 'Emil', 'Lund')]:
            request(account + '/profile', user, dict(firstName=first, lastName=last), method='PUT')

        def owners():
            return sorted(m['username'] for m in call(admin+'organization/members', method='GET')
                          if m['isActive'] and m['role'] == 'Owner')

        assert owners() == ['review-owner', 'site-owner']
        settings = admin+'commercial/'+str(cup)
        config = call(settings, method='GET')
        offer = config['offerings'][0]
        offer.update(manuallyClosed=False, pricingModel='PerTeam', feeMinor=35000, capacity=15)
        call(settings, dict(config, publication='Published'))
        call(admin+'payments/configuration', dict(active=True, currencies=['DKK', 'EUR', 'SEK']))
        capacity = admin+'registrations/'+fixture.slug
        call(capacity+'/confirmation', dict(version=0, afterPayment=True))
        team = dict(name='Havblink Blå', club='Havblink IF', country='DK', teamType='Youth', ageGroup='U11', playingFormat='5v5')

        def signup(email, first, last, name):
            request(account+'/signup', body=dict(person=dict(firstName=first, lastName=last), email=email, password=password,
                    confirmation=password, language='da', team=dict(team, name=name)))
            token = proof(email)
            request(account+'/verify', body=dict(token=token))
            return login(email), token

        player, _ = signup(accounts['participant'], 'Liva', 'Vestergaard', team['name'])
        manager, _ = signup(accounts['manager'], 'Simon', 'Holm', 'Havblink Hvid')
        shared = request(account+'/teams', player)[0]
        # No public manager-grant endpoint. Add only a team role in the runner's brand new database.
        with closing(sqlite3.connect((site.parent/'review.db').as_uri()+'?mode=rw', uri=True)) as db:
            count = db.execute('INSERT INTO TeamMemberships (ManagedTeamId,UserId,Role,JoinedUtc) '
                               "SELECT ?, Id, 1, datetime('now') FROM Users WHERE Username=?",
                               (shared['id'], manager['username'])).rowcount
            assert count == 1
            db.commit()
        assert any(t['role'] == 'Manager' and t['id'] == shared['id'] for t in request(account+'/teams', manager))
        register = '/api/listings/'+fixture.slug+'/registration'

        def enter(team_id, name):
            quote = request(register+'/review', player, [offer['id']])
            return request(register, player, dict(club=team['club'], country='DK', reviewToken=quote['reviewToken'],
                contact=dict(name='Liva Vestergaard', email=accounts['participant'], phone='+45 11111111'),
                acknowledgeWaiting=True, teams=[dict(name=name, offeringId=offer['id'], managedTeamId=team_id, profileVersion=1)]))

        paid = enter(shared['id'], shared['name'])
        pay = '/api/payments/'+paid['reference']
        state = request(pay+'/status', player, {})
        pending = request(pay+'/command', player, dict(action='Checkout', currency='DKK', provider='simulation', revision=state['revision']))
        assert request(pay+'/command', player, dict(action='Succeed', checkout=pending['checkout'], revision=pending['revision']))['state'] == 'Paid'
        metrics = call(capacity+'/capacity', {})
        occupied = next(o['occupied'] for o in metrics['categories'] if o['id'] == offer['id'])
        call(capacity+'/settings', dict(version=metrics['version'], offeringId=offer['id'], capacity=occupied,
             waitingList=True, inheritWaitingLimit=True, offerMinutes=1440))
        second = dict(team, name='Havblink Grøn')
        enter(request(account+'/teams', player, second)['id'], second['name'])
        entries = request(account+'/entries', player)
        assert len(entries) == 2 and any(e['waitingPosition'] == 1 for e in entries)
        assert any(e['status'] == 'Accepted' and e['payment']['state'] == 'Paid' for e in entries)
        managed = request(account+'/entries', manager)
        assert len(managed) == 1 and not managed[0]['paymentEnabled'] and not managed[0]['payment']
        invitation = admin+'helpers/'+str(cup)
        call(invitation, dict(action='invite', email=accounts['helper'], language='en', entire=True))
        request(account+'/helper/accept', body=dict(token=proof(accounts['helper']), person=dict(firstName='Ida', lastName='Lind'),
                password=password, confirmation=password))
        helper = login(accounts['helper'])
        for actor in [player, manager, helper]:
            assert not request(admin+'organization/context', actor)
            for path in ['tournaments', 'organization/members', 'users']:
                request(admin+path, actor, status=403)
            for path in ['tournaments', 'organizer/events/0', 'website-users/search', 'organization/staff']:
                request(admin+path, actor, dict(role='Owner'), status=403)
            request('/api/match-day/'+str(other), actor, status=403)
        game = request('/api/match-day/'+str(cup), helper)['matches'][0]['id']
        request(admin+'website-users/search', organizer, {}, status=403)
        for actor in [owner, bootstrap]:
            assert request(admin+'website-users/search', actor, {})['count'] >= 2
        print('Local API: two owners, scoped staff, manager, helper, paid registration and queue verified', flush=True)
        errors = []

        def page(lang='en', size='desktop'):
            w, h = viewports[size]
            p = browser.new_page(viewport=dict(width=w, height=h), has_touch=size=='mobile', is_mobile=size=='mobile',
                locale='da-DK' if lang=='da' else 'en-GB', timezone_id='Europe/Copenhagen', reduced_motion='reduce')
            p.set_default_timeout(12000)
            p.on('pageerror', lambda e: errors.append(type(e).__name__))
            p.add_init_script(f"localStorage.setItem('ligacup.language','{lang}')")
            return p

        def sign_in(p, name, url='/login'):
            if url:
                p.goto(base.WEB+url)
            p.locator('.login [name=username]').fill(name)
            p.locator('.login [name=password]').fill(password)
            with p.expect_response('**/api/auth/login') as result:
                p.locator('.login button[type=submit]').click()
            assert result.value.ok, ('login', result.value.status)

        def fit(p):
            p.evaluate('async()=>{await document.fonts.ready; await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))}')
            assert p.evaluate('document.documentElement.scrollWidth <= innerWidth+1'), (urlsplit(p.url).path, p.viewport_size)

        def shot(p, label):
            fit(p)
            if '--capture' in sys.argv:
                gallery.mkdir(exist_ok=True)
                p.mouse.move(0, 0)
                p.screenshot(path=gallery/(label+'.jpg'), quality=86, animations='disabled')

        def menu(p, admin_allowed, matches):
            p.locator('.work-account summary').click()
            expect(p.locator('.work-account a[href="/account"]')).to_be_visible()
            expect(p.locator('.work-account a[href="/admin"]')).to_have_count(int(admin_allowed))
            expect(p.locator('.work-account a[href="/match-day/matches"]')).to_have_count(int(matches))
            if not admin_allowed:
                expect(p.locator('a[href^="/admin"]')).to_have_count(0)
            fit(p)

        def tab(p, key):
            control = p.locator('button[data-guide-target="'+key+'"]')
            control.click()
            expect(control).to_have_attribute('aria-current', 'page')
            fit(p)

        for lang in ['da', 'en']:
            for size in viewports:
                suffix = '-'+lang+'-'+size
                for role, name in accounts.items():
                    p = page(lang, size)
                    sign_in(p, name)
                    expect(p.locator('html')).to_have_attribute('lang', lang)
                    staff = role in ('organizer','owner')
                    if staff:
                        expect(p.locator('.metric-strip')).to_be_visible()
                        assert urlsplit(p.url).path == '/admin'
                        expect(p.locator('.work-side a[href="/admin/org/users"]')).to_have_count(int(role=='owner'))
                        expect(p.locator('.work-side a[href="/admin/platform/accounts"]')).to_have_count(0)
                    elif role == 'helper':
                        expect(p.locator('button.game').first).to_be_visible()
                        expect(p.locator('h1')).to_have_text('Mine kampe' if lang=='da' else 'My matches')
                        assert urlsplit(p.url).path == '/match-day/matches'
                    else:
                        expect(p.locator('#participant-title')).to_have_text('Overblik' if lang=='da' else 'Overview')
                        assert urlsplit(p.url).path == '/account'
                        expect(p.locator('.shortcut').first).to_be_visible()
                    shot(p, role+suffix)
                    menu(p, staff, role=='helper' or staff)
                    if role in ('participant','owner') and (lang,size) in [('en','mobile'),('da','desktop')]:
                        shot(p, role+'-menu'+suffix)
                    if staff or role == 'helper':
                        p.locator('.work-account a[href="/account"]').click()
                        expect(p.locator('#participant-title')).to_be_visible()
                        menu(p, staff, True)
                        p.locator('.work-account a[href="/match-day/matches"]').click()
                        expect(p.locator('button.game').first).to_be_visible()
                        if staff:
                            menu(p, True, True)
                            p.locator('.work-account a[href="/admin"]').click()
                            expect(p.locator('.metric-strip')).to_be_visible()
                    else:
                        p.keyboard.press('Escape')
                        tab(p, 'teams')
                        if role=='manager':
                            team_card = p.locator('article').filter(has_text=team['name'])
                            expect(team_card).to_contain_text('Holdleder' if lang=='da' else 'Manager')
                            expect(team_card.locator('button.outlined')).to_have_count(1)
                            shot(p, 'shared-team'+suffix)
                            team_card.locator('button.outlined').click()
                            expect(p.locator('app-team-fields')).to_be_visible()
                            tab(p, 'registrations')
                            expect(p.locator('a[href^="/checkout/"]')).to_have_count(0)
                        else:
                            tab(p, 'overview')
                            p.locator('.numbers button').last.click()
                            expect(p.locator('.registration-entry')).to_have_count(1)
                            expect(p.locator('.deadline')).to_contain_text('1')
                            tab(p, 'registrations')
                            expect(p.locator('.registration-entry')).to_have_count(2)
                            shot(p, 'registrations'+suffix)
                            tab(p, 'tournaments')
                            expect(p.locator('.registration-entry a').first).to_be_visible()
                            tab(p, 'settings')
                            expect(p.locator('app-person-fields')).to_be_visible()
                            tab(p, 'payments')
                            shot(p, 'payments'+suffix)
                            p.locator('.payment a').first.click()
                            p.locator('.receipt-link').first.click()
                            expect(p.locator('#receipt-title')).to_have_text('Betalingskvittering' if lang=='da' else 'Payment receipt')
                            if (lang,size) in [('da','mobile'),('en','desktop')]:
                                shot(p, 'receipt'+suffix)
                        p.goto(base.WEB+'/admin/org/users')
                        expect(p.locator('#participant-title')).to_be_visible()
                    p.close()
                    print(role, lang, size, 'passed', flush=True)

        for name, url, selector in [
                (accounts['organizer'], '/account?view=teams', '#participant-title'),
                (accounts['owner'], '/admin/org/users', '[data-guide-target=website-search]'),
                (accounts['participant'], '/account?view=payments', '.payment a'),
                (accounts['helper'], f'/match-day/matches?cup={cup}&match={game}', '[data-guide-target=match-id]'),
                ('cup-viewer', '/admin', '#participant-title'),
                ('cup-lead', '/admin/org/tournaments', '.work-content h1')]:
            p = page()
            sign_in(p, name, url)
            expect(p.locator(selector).first).to_be_visible()
            if name == 'cup-viewer':
                assert urlsplit(p.url).path == '/account'
                menu(p, False, False)
            else:
                assert p.url.startswith(base.WEB+url)
            p.close()
        p = page('da', 'mobile')
        url = '/'+fixture.slug+'/registration?category='+str(offer['id'])
        p.goto(base.WEB+url)
        p.locator('.registration a[href^="/login"]').first.click()
        sign_in(p, accounts['participant'], None)
        expect(p.locator('.registration fieldset').first).to_be_visible()
        assert p.url == base.WEB+url
        p.close()

        # A participant accepts an emailed assignment through the real inline authentication flow.
        address = 'liv@example.test'
        combined, verification = signup(address, 'Liv', 'Jensen', 'Havblink Gul')
        call(invitation, dict(action='invite', email=address, language='da', entire=True))
        p = page('da', 'mobile')
        p.goto(base.WEB+'/match-day/invitation#'+proof(address, verification)+'.da')
        p.locator('.invite input[type=email]').fill(address)
        assert p.url == base.WEB+'/match-day/invitation'
        p.locator('.invite input[type=password]').fill(password)
        p.locator('.accept').click()
        expect(p.locator('button.game').first).to_be_visible()
        p.close()
        p = page('en', 'mobile')
        sign_in(p, address)
        expect(p.locator('button.game').first).to_be_visible()
        menu(p, False, True)
        shot(p, 'combined-menu-en-mobile')
        p.locator('.work-account a[href="/account"]').click()
        expect(p.locator('.shortcut')).to_contain_text('Havblink Gul')
        assert not request(admin+'organization/context', combined)
        p.close()
        print('Protected returns, category, invitation and combined participant/helper passed', flush=True)

        # A site Viewer later receives two separate scoped grants. Neither can create a tournament.
        viewer = next(u for u in call(admin+'users', method='GET') if u['username']=='cup-viewer')
        for club in ['Nord', 'Syd']:
            call(admin+'platform/organizations', dict(name=club, slug=club.lower(), ownerUserId=viewer['id']))
        p = page()
        sign_in(p, 'cup-viewer')
        expect(p.locator('#participant-title')).to_be_visible()
        menu(p, True, False)
        p.close()
        p = page()
        sign_in(p, 'cup-viewer', '/admin/org/tournaments')
        choice = p.locator('.work-side [role=combobox]')
        choice.click()
        p.get_by_role('option', name='Nord', exact=True).click()
        expect(p).to_have_url(base.WEB+'/admin/org/tournaments')
        expect(choice).to_contain_text('Nord')
        expect(p.locator('a[href="/admin/org/create"]')).to_have_count(0)
        choice.click()
        p.get_by_role('option', name='Syd', exact=True).click()
        expect(choice).to_contain_text('Syd')
        p.close()
        assert owners() == ['review-owner', 'site-owner']
        assert not errors, errors
        print('Viewer, tournament manager, scope selection, protected continuation and two site owners passed', flush=True)


if __name__ == '__main__':
    base.main(run, with_media=False, account_review=True)
