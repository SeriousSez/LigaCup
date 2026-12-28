"""Synthetic local acceptance. Run against a Release build and the development browser build."""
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
from notification_tick import tick

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga6a.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.WEB, base.API = 'http://127.0.0.1:42641', 'http://127.0.0.1:52641'
base.OUT = base.ROOT / 'artifacts/liga6c'
base.OUT.mkdir(exist_ok=True, parents=True)
gallery = base.ROOT / 'docs/reviews/LIGA6C-gallery'
gallery.mkdir(exist_ok=True)
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Notifications__ExternalOnly='true', Notifications__TriggerKey=secrets.token_hex(32),
                  Jwt__Key=secrets.token_hex(32), Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=str(base.ROOT/'artifacts/liga6b3/web/browser'))
admin = '/api/admin/registrations/review-spring'
register = '/api/listings/review-spring/registration'
prefs = '/api/admin/organization/notifications/'
widths = (390, 1024)
names = []
secret = re.compile(r'[a-fA-F0-9]{64}')


def evidence(browser, lang, name, message):
    assert message['Html'] and message['Body'] and message['To'].endswith('@example.test')
    redacted = lambda s: secret.sub('REDACTED', s).replace(base.WEB, 'https://review.example.test')
    source = redacted(message['Html']).replace('\r\n', '\n').replace('cid:crest@ligacupfodbold.dk',
        '../../../ligacup-web/src/app/assets/liga-cup-logo.png')
    content = redacted(message['Subject']+'\n\n'+message['Body'])
    assert not secret.search(source+content)
    assert 'script' not in source.lower() and '<form' not in source.lower()
    stem = lang+'-'+name
    names.append(stem)
    (gallery/(stem+'.html')).write_text(source, encoding='utf-8')
    (gallery/(stem+'.txt')).write_text(content, encoding='utf-8')
    page = browser.new_page()
    page.goto((gallery/(stem+'.html')).as_uri())
    assert page.locator('img').first.evaluate('i=>i.naturalWidth>0')
    for w in widths:
        page.set_viewport_size(dict(width=w, height=680))
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth+1'), stem
        page.screenshot(path=gallery/f'{stem}-{w}.jpg', full_page=True, quality=87)
    page.close()


def run(pw, password, site, restart):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        owner = browser.new_context()
        auth, editor = fixture.registration.seed(owner, password, None)
        api = owner.request
        seen = set()
        last = 0

        def deliver():
            nonlocal last
            while int(time.time()) <= last:
                time.sleep(.05)
            tick('mail', 52641)
            last = int(time.time())
            files = set((site/'App_Data/account-mail').glob('*.json')) - seen
            seen.update(files)
            return [json.loads(p.read_text(encoding='utf-8')) for p in files]

        def request(path, data=None, actor=True, access=None):
            headers = {'Idempotency-Key': str(uuid.uuid4()), 'X-LigaCup-Language':lang}
            if actor:
                headers['Authorization'] = 'Bearer '+auth['token']
            if access:
                headers['X-Checkout-Access'] = access
            r = api.fetch(base.API+path, data=data, method='GET' if data is None else 'POST', headers=headers)
            assert r.ok, (path, r.status)
            return r.json() if r.body() else None

        def page_at(path, identity=None, access=None):
            p = browser.new_page(viewport=dict(width=1024, height=1050), timezone_id='Europe/Copenhagen')
            p.set_default_timeout(25000)
            p.goto(base.WEB)
            p.evaluate("""([lang,auth,access])=>{
               localStorage.setItem('ligacup.language',lang);
               localStorage.setItem('ligacup-guide-hint-dismissed','true');
               if(auth)localStorage.setItem('ligacup.auth',JSON.stringify(auth));
               if(access)sessionStorage.setItem('ligacup.guest.'+access[0],access[1])
            }""", [lang, identity, access])
            p.goto(base.WEB+path)
            return p

        lang = 'da'
        listing = request(editor.removeprefix(base.API))
        listing['publicTitle'] = 'Forårscup i Sundby'
        u9, u10 = listing['offerings'][:2]
        request(editor.removeprefix(base.API), listing)
        desk = 'tilmelding@example.test'
        contact = request('/api/admin/organization/contacts', dict(email=desk, purpose='Operational', active=True, verified=True))
        request('/api/admin/payments/configuration', dict(active=True, currencies=['DKK','EUR']))
        request(admin+'/confirmation', dict(version=0, afterPayment=True))

        def capacity(limit):
            board = request(admin+'/capacity', {})
            request(admin+'/settings', dict(version=board['version'], offeringId=u10['id'], capacity=limit,
                                             waitingList=True, offerMinutes=60, inheritWaitingLimit=True))

        for version, lang in enumerate(('da', 'en')):
            print('Reviewing', lang, flush=True)
            if version:
                restart()
            participant = f'hold-{lang}@example.test'
            coach = f'maja-{lang}@example.test'
            show = lambda name, msg: evidence(browser, lang, name, msg)
            key = secrets.token_hex(18)
            profile = dict(name='Fjordby BK Blå', club='Fjordby BK', country='DK', teamType='Youth', ageGroup='U9', squadSize=9)
            request('/api/account/signup', dict(person=dict(firstName='Maja',lastName='Nielsen',phone='12345678'),
                email=coach, password=key, confirmation=key, language=lang, team=profile), False)
            if version == 0:
                assert not list((site/'App_Data/account-mail').glob('*.json'))
                restart()
                tick('finance', 52641)
            verify, = deliver()
            show('verification', verify)
            request('/api/account/verify', dict(token=verify['Body'].split('#')[1][:64]), False)
            request('/api/account/forgot', dict(email=coach, language=lang), False)
            proof, = deliver()
            show('password-recovery', proof)
            key = secrets.token_hex(18)
            request('/api/account/reset', dict(token=proof['Body'].split('#')[1][:64], password=key, confirmation=key), False)
            changed, = deliver()
            show('password-changed', changed)
            request(prefs+'preferences/0', dict(version=version,language=lang,routes=[
                dict(contactId=contact['id'],registrations=True,payments=True,exceptions=True)]))
            capacity(0)
            access = secrets.token_hex(32)
            quote = request(register+'/review', [u9['id'],u10['id']], False)
            registration = request(register, dict(club='Fjordby BK',country='DK',acknowledgeWaiting=True,
                contact=dict(name='Maja Nielsen',email=participant,phone='12345678'),reviewToken=quote['reviewToken'],
                teams=[dict(name='Fjordby BK Blå',offeringId=u9['id']),dict(name='Fjordby BK Grøn',offeringId=u10['id'])]), False, access)
            ref = registration['reference']
            def addressed(messages, address=participant):
                return [m for m in messages if m['To']==address]
            messages = deliver()
            show('registration', addressed(messages)[0])
            show('organizer', addressed(messages, desk)[0])
            payment = '/api/payments/'+ref
            summary = request(payment+'/status', {}, False, access)
            pending = request(payment+'/command', dict(revision=summary['revision'],action='Checkout',currency='DKK',
                provider='simulation',simulationMethod='card'), False, access)
            assert not deliver()
            paid = request(payment+'/command', dict(revision=pending['revision'], action='Succeed',checkout=pending['checkout']), False, access)
            assert paid['state']=='Paid'
            messages = deliver()
            assert len(messages)==3
            show('organizer-payment', addressed(messages,desk)[0])
            for m in addressed(messages):
                show('payment' if paid['history'][0]['document']['reference'] in m['Body'] else 'participation',m)
            page = page_at('/checkout/'+ref, access=[ref,access])
            page.locator('.receipt-link').first.click()
            paper = page.locator('.payment-receipt[open]')
            expect(paper).to_contain_text('TESTBETALING' if lang=='da' else 'TEST PAYMENT')
            for w in widths:
                page.set_viewport_size(dict(width=w,height=1150))
                assert paper.evaluate('e=>e.scrollWidth<=e.clientWidth+1')
                paper.screenshot(path=gallery/f'{lang}-receipt-{w}.jpg',quality=90)
            page.pdf(path=gallery/f'{lang}-receipt.pdf',format='A4',print_background=True,
                     margin=dict(top='15mm',bottom='15mm',left='15mm',right='15mm'))
            page.close()
            request('/api/payments/recovery/request',dict(reference=ref,email=participant,language=lang),False)
            recovery, = deliver()
            show('guest-recovery',recovery)
            # Replace the process with a committed payment before generating refunds.
            restart()
            ap = '/api/admin/payments/review-spring/'+ref
            state = request(ap+'/status',{})
            for name in ('partial-refund','full-refund'):
                extra = dict(entryId=state['lines'][0]['entryId'],refundMinor=10000) if name=='partial-refund' else {}
                state = request(ap+'/command',dict(action='Refund',revision=state['revision'],
                    checkout=state['receipts'][0]['checkout'],**extra))
                show(name,addressed(deliver())[0])
            assert state['state']=='Refunded'
            capacity(1)
            offer, = deliver()
            show('offer',offer)
            token = offer['Body'].split('/registration/place-offer#')[1].splitlines()[0]
            assert len(token)==64
            for scanner in (True, False):
                try:
                    preview = page_at('/registration/place-offer#'+token)
                    decline = preview.get_by_role('button',name='Afslå plads' if lang=='da' else 'Decline place')
                    expect(decline).to_be_visible()
                    assert '#' not in preview.url
                    info = request('/api/place-offers',dict(credential=token,action='inspect'),False)
                    assert info['allocation']=='Offered'
                    if not scanner:
                        decline.click()
                        expect(preview.locator('app-registration-status')).to_have_text('Afvist' if lang=='da' else 'Declined')
                    preview.close()
                except Exception:
                    raise AssertionError('Offer must remain open until an explicit decision, with its fragment stripped') from None
            show('offer-declined',addressed(deliver())[0])
            request(admin+'/'+ref+'/cancel',{})
            show('cancellation',addressed(deliver())[0])
            p = page_at('/admin/org/contacts',identity=auth)
            expect(p.locator('.event').first).to_be_visible(timeout=25000)
            for w in widths:
                p.set_viewport_size(dict(width=w,height=1000))
                assert p.evaluate('document.documentElement.scrollWidth<=innerWidth+1')
                for i, label in enumerate(('settings','history')):
                    section = p.locator('app-notification-settings section').nth(i)
                    section.evaluate('e=>window.scrollTo(0,e.getBoundingClientRect().top+scrollY-80)')
                    p.wait_for_timeout(300)
                    p.screenshot(path=gallery/f'{lang}-{label}-{w}.jpg',quality=87)
            if lang=='en':
                scope = p.locator('app-notification-settings fieldset')
                scope.locator('select').first.select_option(index=1)
                scope.get_by_label('Use organization defaults').uncheck()
                scope.get_by_label('Registrations and cancellations').check()
                scope.get_by_role('button',name='Save notifications').click()
                expect(p.locator('app-notification-settings [role=status]')).to_be_visible()
                rules = request(prefs)['preferences']
                override = next(r for r in rules if r['tournamentId'] != 0)
                route, = override['routes']
                assert route['registrations'] and not route['payments'] and not route['exceptions']
            p.close()
        assert not deliver()
        assert len(set(names))==28, names
        print(browser.version, len(names), 'messages, no external email or provider calls',flush=True)


def index():
    rows = []
    for stem in names + [l+'-'+s for s in ('settings','history','receipt') for l in ('da','en')]:
        links = (f'<a href="{stem}.html">HTML</a> <a href="{stem}.txt">Plain text</a>' if stem in names else
                 f'<a href="{stem}.pdf">Print PDF</a>' if stem.endswith('receipt') else '')
        rows.append(f'<article><h2>{html.escape(stem.replace("-"," ").capitalize())}</h2><p>{links}</p>'
            + ''.join(f'<a href="{stem}-{w}.jpg"><img loading="lazy" src="{stem}-{w}.jpg" alt="{w} px"></a>' for w in widths)+'</article>')
    (gallery/'index.html').write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>LIGA CUP · Transactional mail</title><style>body{margin:4vw auto;max-width:84rem;padding:0 1rem;background:#f3f6f1;color:#073e32;font:16px/1.5 system-ui}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,32rem),1fr));gap:1rem}
article{background:white;padding:1rem;border-radius:.9rem}img{width:50%;height:28rem;object-fit:contain;object-position:top}h2{font-size:1.15rem}a{color:#075443;margin-right:.6rem}article>a{margin:0}</style>
<h1>LIGA CUP · Transactional mail</h1><p>Local captures in Edge at 390 and 1024 px. Select a screenshot to enlarge it. All data is synthetic. Proofs are removed and links are inert.</p><main>"""
        +''.join(rows)+'</main></html>',encoding='utf-8')


if __name__ == '__main__':
    base.main(run,with_media=False,account_review=True,restart_review=True)
    index()
