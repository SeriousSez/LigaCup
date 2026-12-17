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
screens = base.ROOT / 'docs/reviews/LIGA5-ACCOUNTS-screens'
screens.mkdir(exist_ok=True)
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
        def team(name):
            fields=page.locator('app-team-fields input')
            for n,value in enumerate(['Fjordby IF',name,'2017','5v5','B','8']):
                fields.nth(n).fill(value)
        def save(name):
            button('+ Nyt hold').click()
            team(name)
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
            secret=secrets.token_hex(14)
            person=page.locator('app-person-fields input')
            for idx,value in enumerate(['Maja','Lund',account,'+45 1234 5678']):
                person.nth(idx).fill(value)
            page.locator('#new-password').fill(secret)
            page.locator('#confirmation').fill(secret)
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
            picker=page.locator('app-select .trigger')
            picker.focus()
            picker.press('Enter')
            expect(picker).to_have_attribute('aria-expanded','true')
            page.keyboard.press('Escape')
            expect(picker).to_be_focused()
            shot('03-create-team',True)
            button('Gennemse').click()
            shot('04-review')
            button('Opret konto').click()
            expect(button('Send igen')).to_be_visible()
            shot('05-check-email')
            button('Send igen').click()
            expect(page.locator('.access .note')).to_be_visible()
            mail('verify')
            page.locator('#proof').fill(secret)
            page.locator('form .primary').click()
            expect(page.locator('.access [role=status]')).to_be_visible()
            assert credentials() is None
            shot('06-verified')
            login(account,secret)
            expect(page.locator('button.shortcut')).to_have_count(1)
            participant=credentials()
            button('Mine hold').click()
            save('Fjordby Hvid')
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
            goto('/'+slug+'/registration?category='+str(cat),'.registration fieldset')
            fields=page.locator('.registration fieldset')
            expect(fields.first.locator('app-select')).to_have_count(2)
            choose(fields.first.locator('app-select').first,'Fjordby Grøn')
            expect(fields.first.locator('input[type=number]')).to_have_value('8')
            button('Tilføj et hold').click()
            fields.last.get_by_text('+ Nyt hold').click()
            team('Fjordby Gul')
            button('Gem hold').click()
            expect(fields.last.locator('legend')).to_contain_text('Fjordby Gul')
            expect(fields.first.locator('legend')).to_contain_text('Fjordby Grøn')
            choose(fields.last.locator('app-select').last,'U9')
            shot('09-select-teams',True)
            button('Fortsæt').click()
            expect(page.locator('app-adult-fields input[type=email]')).to_have_value(account)
            shot('10-contact')
            button('Gennemse tilmelding').click()
            expect(button('Send tilmelding')).to_be_visible()
            shot('11-fees')
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            shot('12-receipt')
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
            shot('19-waiting-price')
            button('Send tilmelding').click()
            expect(page.locator('.reference')).to_be_visible()
            goto('/account','.numbers')
            button('Mine tilmeldinger').click()
            red=page.locator('article').filter(has_text='Fjordby Rød')
            expect(red).to_contain_text('venteliste')
            shot('20-waiting-list')
            capacity(3)
            goto('/account','.numbers')
            expect(button('Acceptér plads')).to_be_visible()
            shot('21-offer')
            button('Acceptér plads').click()
            page.locator('dialog .confirm-action').click()
            expect(red).to_contain_text('Bekræftet')
            button('Mine tilmeldinger').click()
            red.get_by_text('Annullér tilmelding').click()
            page.locator('dialog .confirm-action').click()
            expect(red).to_contain_text('Annulleret')
            assert request(admin+'/capacity',{})['metrics']['occupied']==2
            evidence['waiting']='two occupied, conditional fee, offer accepted, cancelled, two occupied'
            request('/api/admin/organization/members',dict(username=participant['username'],role='TournamentManager',isActive=True),'PUT')
            goto('/account','.numbers')
            expect(page.locator('#site-nav a[href="/admin"]')).to_be_visible()
            page.locator('#site-nav a[href="/admin"]').click()
            expect(page.locator('.workspace-layout')).to_be_visible()
            assert request('/api/admin/tournaments',account=participant)
            evidence['combined']='same session opens organizer and participant workspaces'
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
            assert not errors,errors
            evidence['screenshots']=len(shots)
            (screens/'evidence.json').write_text(json.dumps(evidence,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
            cards=''.join(f'<figure><a href="{s}"><img loading="lazy" src="{s}" alt="{html.escape(s)}"></a><figcaption>{s[:-4]}</figcaption></figure>' for s in shots)
            (screens/'index.html').write_text("""<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>LIGA CUP participant review</title>
<style>body{background:#f4f6f3;color:#123326;font:16px system-ui;margin:3vw}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,290px),1fr));gap:1rem}figure{background:white;margin:0;padding:1rem}img{object-fit:contain;object-position:top;width:100%;height:19rem}figcaption{margin-top:1rem}</style>
<h1>LIGA CUP · Participant accounts</h1><p>Microsoft Edge on loopback with synthetic data. Select an image for full size.</p><main>"""+cards+"</main></html>",encoding='utf-8')
        except Exception:
            page.screenshot(path=base.OUT/'failure.jpg',full_page=True)
            raise


if __name__=='__main__':
    base.main(review,with_media=False,account_review=True)
