"""Local LIGA6E acceptance. Synthetic data only. Reuse the development web and Release API builds."""
import html
import importlib.util
import json
import os
import re
import secrets
from pathlib import Path
from playwright.sync_api import expect
from notification_tick import tick

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
base.OUT = base.ROOT / 'artifacts/transient/LIGA6E-INT'
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42651', 'http://127.0.0.1:52651'
base.ThreadingHTTPServer.request_queue_size = 64
# Preserve the approved local gallery. New visual evidence comes from staging.
gallery = base.OUT / 'browser-preview'
capture = os.environ.get('LIGACUP_ENQUIRY_PREVIEW') == '1'
if capture:
    gallery.mkdir(exist_ok=True)
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Email__ExternalDelivery='false',
                  Jwt__Key=secrets.token_hex(32), Notifications__ExternalOnly='true',
                  Notifications__TriggerKey=secrets.token_hex(32))
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT/'web/browser'))
widths = (320, 360, 390, 768, 1366, 1920)
images = {}


def size(page, width):
    page.set_viewport_size(dict(width=width, height=920))
    page.evaluate('document.fonts.ready')
    page.wait_for_timeout(160)
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth'), (page.url, width)


def shot(page, name, title, width=1366, full=True):
    size(page, width)
    if full:
        page.evaluate('window.scrollTo({top:0,behavior:"instant"})')
    if not capture:
        return
    page.screenshot(path=gallery/(name+'.jpg'), quality=89, full_page=full, animations='disabled')
    images[name] = title
    print(name, width, flush=True)


def check(page, root):
    for width in widths:
        size(page, width)
        issues = page.locator(root).evaluate("""e => Array.from(e.querySelectorAll('input,textarea,button,a'))
          .filter(c=>c.offsetWidth && !c.closest('[aria-hidden=true]') &&
           (c.getBoundingClientRect().width<24 || c.getBoundingClientRect().height<24 ||
            !c.labels?.length && !c.innerText.trim() && !c.getAttribute('aria-label')))
          .map(c=>c.name || c.className)""")
        assert not issues, (root, width, issues)


def choose(scope, index):
    box = scope.get_by_role('combobox')
    box.click()
    scope.get_by_role('option').nth(index).click()


def render(browser, message):
    assert message['To'].endswith('@example.test')
    source = message['Html'].replace('\r\n', '\n').replace('cid:crest@ligacupfodbold.dk', (base.ROOT/'ligacup-web/src/app/assets/liga-cup-logo.png').as_uri())
    lang = 'da' if 'lang="da"' in source else 'en'
    role = 'organizer' if message['To'] == 'desk@example.test' else 'visitor'
    assert ('/admin/org/enquiries' in source) == (role == 'organizer')
    if role == 'visitor':
        assert 'U11' not in source + message['Body']
    stem = lang + '-' + role
    assert message['Body'].startswith(message['Subject'])
    assert re.search(r'LCQ-[A-Z2-9]{4}-[A-Z2-9]{4}', message['Subject'])
    if not capture:
        return
    for ext, text in [('html', source), ('txt', message['Body'])]:
        (gallery/(stem+'.'+ext)).write_text(text.replace(base.WEB, 'https://review.example.test'), encoding='utf-8')
    p = browser.new_page()
    p.goto((gallery/(stem+'.html')).as_uri())
    assert p.locator('img').evaluate('i=>i.naturalWidth>0')
    size(p, 320)
    shot(p, stem, lang.upper()+' · '+role+' email', 768)
    p.close()


def run(pw, password, site, restart):
    expect.set_options(timeout=18000)
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        print(browser.version, flush=True)
        ctx = browser.new_context()
        auth, _, _ = base.seed(ctx, password, None)
        api = ctx.request
        headers = {'Authorization': 'Bearer '+auth['token']}
        response = api.post(base.API+'/api/admin/organization/contacts', headers=headers,
                            data=dict(email='desk@example.test', purpose='Operational', active=True, verified=True))
        assert response.ok
        errors = []

        def page_at(lang, path, owner=False):
            p = browser.new_page(locale='da-DK' if lang == 'da' else 'en-GB', timezone_id='Europe/Copenhagen',
                                 viewport=dict(width=1366, height=920))
            p.on('pageerror', lambda e: errors.append(type(e).__name__))
            p.set_default_timeout(25000)
            p.goto(base.WEB)
            p.evaluate("""([lang,auth])=>{
              localStorage.setItem('ligacup.language',lang);
              localStorage.setItem('ligacup-guide-hint-dismissed','true');
              if(auth) localStorage.setItem('ligacup.auth',JSON.stringify(auth))
            }""", [lang, auth if owner else None])
            p.goto(base.WEB+path)
            return p

        for lang in ('da', 'en'):
            da = lang == 'da'
            owner = page_at(lang, '/admin/org/contacts', True)
            settings = owner.locator('app-notification-settings')
            option = settings.get_by_label('Henvendelser fra hjemmesiden' if da else 'Website enquiries', exact=True)
            expect(option).to_be_visible()
            if da:
                expect(option).not_to_be_checked()
                option.check()
            else:
                expect(option).to_be_checked()
                settings.locator('select').nth(1).select_option('en')
            settings.locator('button.primary').click()
            expect(settings.locator('[role=status]')).to_be_visible()
            expect(option).to_be_checked()
            for width in widths:
                size(owner, width)
            shot(owner, lang+'-recipients', lang.upper()+' · Website enquiry recipients')
            owner.close()

            p = page_at(lang, '/')
            cta = p.locator('#contact .primary')
            expect(cta).to_have_text('Kontakt os →' if da else 'Get in touch →')
            cta.scroll_into_view_if_needed()
            shot(p, lang+'-home', lang.upper()+' · Homepage invitation', full=False)
            cta.click()
            form = p.locator('app-contact form')
            expect(form.locator('#teams')).to_be_visible()
            expect(p.locator('app-contact a[href="mailto:office@example.test"]')).to_be_visible()
            check(p, 'app-contact')
            shot(p, lang+'-desktop', lang.upper()+' · Contact')
            shot(p, lang+'-mobile', lang.upper()+' · Mobile form', 320 if da else 390)
            size(p, 1366)
            choose(form.locator('app-select[name=type]'), 1)
            expect(form.locator('#teams')).to_have_count(0)
            expect(form.locator('#club')).not_to_have_attribute('required', '')
            assert form.locator('#message').evaluate('e=>e.required')
            form.locator('button.primary').click()
            expect(form.locator('#message')).to_have_attribute('aria-invalid', 'true')
            expect(form.locator('#club')).not_to_have_attribute('aria-invalid', 'true')
            shot(p, lang+'-general', lang.upper()+' · General enquiry')
            choose(form.locator('app-select[name=type]'), 0)
            assert form.locator('#club').evaluate('e=>e.required')
            assert not form.locator('#message').evaluate('e=>e.required')
            expect(form.locator('#message')).not_to_have_attribute('aria-invalid', 'true')
            send = form.locator('button.primary')
            send.click()
            expect(form.locator('[aria-invalid=true]')).to_have_count(3)
            expect(form.locator('#club')).to_be_focused()
            p.keyboard.press('Tab')
            expect(form.locator('#name')).to_be_focused()
            assert form.locator('#name').evaluate("e=>getComputedStyle(e).outlineStyle !== 'none'")
            shot(p, lang+'-validation', lang.upper()+' · Required fields')
            club = 'Engløkken IF' if da else 'Meadow Vale FC'
            for key, value in dict(club=club, name='Lou Holm' if da else 'Robin Marsh',
                                   email=lang+'@example.test', area='Sundby', phone='+45 12 34 56 78',
                                   preferredDate='2027-05-22', teams='24', ages='U11, U12',
                                   message='Vi vil gerne samle lokale klubber til en dag med korte kampe.\nKan vi bruge to baner?' if da
                                   else 'We’d like to invite local clubs for a day of short matches.\nCould we use two pitches?').items():
                form.locator('#'+key).fill(value)
            choose(form.locator('app-select[name=format]'), 2)
            if da:
                ids = []

                def interrupt(route):
                    ids.append(route.request.post_data_json['requestId'])
                    result = route.fetch()
                    assert result.ok
                    ids.append(result.json()['reference'])
                    route.abort('failed')

                p.route('**/api/contact/enquiries', interrupt, times=1)
                send.click()
                expect(form.locator('[role=alert]')).to_be_visible()
                expect(form.locator('#club')).to_have_value(club)
                shot(p, 'da-retry', 'DA · Interrupted response')
            with p.expect_request('**/api/contact/enquiries') as request:
                send.click()
            confirmation = p.locator('app-contact .confirmation')
            expect(confirmation).to_be_focused()
            if da:
                assert request.value.post_data_json['requestId'] == ids[0]
                expect(confirmation.locator('code')).to_have_text(ids[1])
            shot(p, lang+'-received', lang.upper()+' · Stored enquiry', 1366 if da else 390)
            p.context.grant_permissions(['clipboard-read', 'clipboard-write'], origin=base.WEB)
            copy = confirmation.get_by_role('button', name='Kopiér reference' if da else 'Copy reference')
            copy.click()
            expect(confirmation).to_contain_text('Referencen er kopieret.' if da else 'Reference copied.')
            assert p.evaluate('navigator.clipboard.readText()') == confirmation.locator('code').inner_text()
            check(p, 'app-contact')
            p.goto(base.WEB+('/om-liga-cup' if da else '/about'))
            p.locator('app-about .text-link').click()
            expect(p.locator('app-contact form')).to_be_visible()
            p.close()

        restart()
        tick('mail', 52651)
        messages = [json.loads(path.read_text(encoding='utf-8')) for path in (site/'App_Data/account-mail').glob('*.json')]
        assert len(messages) == 4, len(messages)
        for message in messages:
            render(browser, message)
        for lang in ('da','en'):
            p = page_at(lang, '/admin/org/enquiries', True)
            entries = p.locator('app-enquiry-inbox .entry')
            expect(entries).to_have_count(2)
            check(p, 'app-enquiry-inbox')
            shot(p, lang+'-inbox', lang.upper()+' · Owner inbox')
            shot(p, lang+'-inbox-mobile', lang.upper()+' · Mobile inbox', 320)
            size(p, 1366)
            p.locator('input[type=search]').fill('Engl' if lang == 'da' else 'Meadow')
            p.locator('app-enquiry-inbox button.primary').click()
            expect(entries).to_have_count(1)
            entries.locator('button').click()
            expect(p.locator('a[href^="mailto:"]')).to_be_visible()
            expect(p.locator('a[href^="tel:"]')).to_be_visible()
            check(p, 'app-enquiry-inbox')
            shot(p, lang+'-detail-mobile', lang.upper()+' · Mobile details', 360)
            size(p, 1366)
            choose(p.locator('app-enquiry-inbox app-select'), 1 if lang == 'da' else 2)
            p.locator('app-enquiry-inbox button.primary').click()
            expect(p.locator('app-enquiry-inbox span[role=status]')).to_be_visible()
            shot(p, lang+'-detail', lang.upper()+' · Owner details')
            p.locator('app-enquiry-inbox header button').click()
            expect(entries).to_have_count(1)
            p.locator('input[type=search]').fill('')
            choose(p.locator('app-enquiry-inbox app-select'), 2 if lang == 'da' else 3)
            expect(entries).to_have_count(1)
            expect(entries.locator('.badge')).to_have_text('Under behandling' if lang == 'da' else 'Closed')
            shot(p, lang+'-filter', lang.upper()+' · Status filter')
            p.close()
        # A general question must succeed with only the required fields, even after clearing recipients.
        config = base.API + '/api/admin/organization/notifications'
        rule = api.get(config, headers=headers).json()['preferences'][0]
        assert api.post(config + '/preferences/0', headers=headers,
                        data=dict(version=rule['version'], language='da', routes=[])).ok
        p = page_at('da', '/kontakt')
        size(p, 320)
        form = p.locator('app-contact form')
        form.locator('#teams').fill('45')
        choose(form.locator('app-select[name=type]'), 1)
        form.locator('#message').fill('Kan man hjælpe som dommer?')
        form.locator('#name').fill('Kim Strand')
        form.locator('#email').fill('kim@example.test')
        with p.expect_request('**/api/contact/enquiries') as submitted:
            form.locator('button.primary').click()
        assert 'teams' not in submitted.value.post_data_json
        reference = p.locator('.confirmation code').inner_text()
        stored = api.get(base.API+'/api/admin/organization/enquiries/'+reference, headers=headers).json()
        assert stored['type'] == 'General' and stored['teams'] is None
        assert stored.get('club') is None
        p.close()
        p = page_at('da', '/admin/org/enquiries', True)
        row = p.locator('app-enquiry-inbox .entry').filter(has_text=reference)
        expect(row.locator('strong')).to_have_text('Kim Strand')
        row.locator('button').click()
        expect(p.locator('app-enquiry-inbox h1')).to_have_text('Kim Strand')
        p.close()
        assert not errors, errors
        if not capture:
            print('Enquiry checks passed without gallery regeneration', flush=True)
            return
        index()
        p = browser.new_page()
        p.goto((gallery/'index.html').as_uri())
        assert p.locator('img').evaluate_all('a=>a.every(i=>i.naturalWidth>0)')
        for width in widths:
            size(p, width)
        print('All checks passed', len(images), flush=True)


def index():
    rows = []
    for name, title in images.items():
        links = ''
        if name.endswith(('organizer','visitor')):
            links = f'<p><a href="{name}.html">HTML</a> · <a href="{name}.txt">Plain text</a></p>'
        rows.append(f'<section><a href="{name}.jpg"><img src="{name}.jpg" alt="">{html.escape(title)}</a>{links}</section>')
    (gallery/'index.html').write_text("""<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1"><title>LIGA CUP · Club enquiries</title>
<style>body{margin:4vw auto;padding:0 4vw;max-width:1180px;background:#f6f8f5;color:#103e32;font:16px/1.5 system-ui}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,300px),1fr));gap:1.5rem}
section{padding:1rem;background:white;border-top:4px solid #b9ef67}img{width:100%;height:220px;object-fit:contain;display:block;margin-bottom:1rem}
a{color:#075443;font-weight:650}p{max-width:70ch}</style><h1>LIGA CUP · Club enquiries</h1>
<p>Local owner review · Synthetic data in Edge. Open any view at full size. The four messages were captured locally after a restart. No email was sent.</p>
<main>""" + ''.join(rows) + '</main></html>', encoding='utf-8')


if __name__ == '__main__':
    base.main(run, with_media=False, account_review=True, restart_review=True)
