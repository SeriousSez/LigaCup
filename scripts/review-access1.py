"""Local-only ACCESS1 acceptance with the existing isolated API and browser fixture."""
import importlib.util
import json
import os
import sqlite3
import statistics
import sys
import time
import uuid
from contextlib import closing
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.OUT = base.ROOT/'artifacts/transient/ACCESS1/log'
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42791', 'http://127.0.0.1:52791'
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Notifications__ExternalOnly='false', Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=str(base.OUT.parent/'candidate/browser'))
gallery = base.ROOT/'docs/reviews/ACCESS1-gallery'
sizes = [(320,568),(360,640),(390,844),(768,1024),(1366,768),(1920,1080)]
directory = '/api/admin/website-users'
coach = 'liva@example.test'


def populate(site):
    # Only the just-created, disposable review.db. Copy the shape of the first real
    # signup for performance and paging. The acceptance accounts still go through HTTP.
    with closing(sqlite3.connect(site.parent/'review.db')) as db:
        def clone(table, values):
            cols = [row[1] for row in db.execute(f'PRAGMA table_info({table})') if row[1] != 'Id']
            fields = ','.join(cols)
            selection = ','.join('?' if col in values else col for col in cols)
            return db.execute(f'INSERT INTO {table} ({fields}) SELECT {selection} FROM {table} LIMIT 1',
                              [values[col] for col in cols if col in values]).lastrowid

        names = ['Ida Holm','Emil Dahl','Mira Lind','Vera Høj','Viggo Bak','Alba Møller','Noah Frost','Elias Vang']
        for n in range(120):
            first, last = names[n % len(names)].split()
            email = f'{first.lower()}.{n+1}@example.test'
            if n == 0:
                first, last, email = 'A'*56, 'B'*58, 'long.'+'v'*55+'@example.test'
            if n == 1:
                first = last = None
            uid = clone('Users', dict(Username='lc-'+uuid.uuid4().hex, FirstName=first, LastName=last,
                       Email=email, EmailKey=email, Role=0, IsActive=n%9!=0, VerifiedUtc=None if n%4==0 else '2026-09-10 10:30:00',
                       CreatedUtc=f'2026-09-{1+n%28:02} 09:00:00', PasswordHash='disabled-fixture', LastLoginUtc=None))
            tid = clone('ManagedTeams', dict(CreationKey=uuid.uuid4().hex))
            clone('TeamMemberships',dict(UserId=uid,ManagedTeamId=tid))
            clone('ProfileRevisions',dict(ActorId=uid,ManagedTeamId=tid))
        db.commit()


def run(pw, password, site):
    with pw.chromium.launch(channel='msedge',args=['--disable-gpu']) as browser:
        print('Edge',browser.version,flush=True)
        api = browser.new_context().request
        platform, cup, _, call = fixture.seed(api,password)
        errors = []

        def page(actor, path, selector, lang='da'):
            p = browser.new_page(viewport=dict(width=1366,height=768), reduced_motion='reduce', timezone_id='Europe/Copenhagen')
            p.set_default_timeout(16000)
            p.on('pageerror',lambda e: errors.append(type(e).__name__))
            p.goto(base.WEB)
            p.evaluate("""([lang,user])=>{localStorage.setItem('ligacup.language',lang);
                     localStorage.setItem('ligacup.auth',JSON.stringify(user))}""",[lang,actor])
            p.goto(base.WEB+path)
            p.locator(selector).first.wait_for()
            return p

        def shot(p, name):
            if '--capture' in sys.argv:
                gallery.mkdir(exist_ok=True)
                p.mouse.move(0,0)
                p.evaluate('document.fonts.ready')
                p.screenshot(path=gallery/(name+'.jpg'),quality=88,animations='disabled')

        def fit(p, selector, all_sizes=True):
            for w,h in sizes if all_sizes else [(1366,768)]:
                p.set_viewport_size(dict(width=w,height=h))
                p.evaluate('async()=>{await document.fonts.ready;await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))}')
                p.wait_for_function('document.documentElement.scrollWidth <= innerWidth',timeout=2500)
                bad = p.locator(selector).first.evaluate("""r=>[...r.querySelectorAll('input,button,summary,a[href]')]
                  .filter(e=>e.offsetWidth && (!e.closest('details:not([open])')||e.matches('summary')))
                  .filter(e=>e.getBoundingClientRect().width<24||e.getBoundingClientRect().height<24||
                    !e.innerText.trim()&&!e.labels?.length&&!e.getAttribute('aria-label')||
                    e.scrollWidth>e.clientWidth+3 && !e.matches('input'))
                  .map(e=>[e.tagName,e.className,e.offsetWidth,e.offsetHeight,e.scrollWidth])""")
                assert not bad,(w,selector,bad)
            p.set_viewport_size(dict(width=1366,height=768))

        def request(path, actor=None, body=None, method=None, status=None):
            headers = {'Idempotency-Key':str(uuid.uuid4())}
            if actor: headers['Authorization']='Bearer '+actor['token']
            r = api.fetch(base.API+path,method=method or ('GET' if body is None else 'POST'),headers=headers,data=body)
            assert r.status==status if status else r.ok, (path.split('/')[2], r.status)
            return r.json() if not status and r.body() else None

        def login(name):
            return request('/api/auth/login',body=dict(username=name,password=password))

        def proof(address, exclude=None):
            for _ in range(80):
                for f in (site/'App_Data/account-mail').glob('*.json'):
                    msg=json.loads(f.read_text(encoding='utf-8'))
                    if msg['To']==address and '#' in msg['Body']:
                        token=msg['Body'].split('#')[1][:64]
                        if token!=exclude: return token
                time.sleep(.1)
            raise AssertionError('No synthetic message')

        def deny(actor):
            for path in [directory+'/search','/api/admin/tournaments','/api/admin/organizer/events/0',
                         '/api/admin/platform/organizations','/api/admin/organization/staff']:
                request(path,actor,dict(role='Owner',organizationId=1),status=403)
            request(directory+'/1',actor,status=403)
            request('/api/account/staging-organization',actor,{},status=404)

        for name,role in [('fjord-owner','Owner'),('pitch-lead','TournamentManager'),('observer','Viewer'),
                          ('zz-'+'v'*70,'Administrator')]:
            call('/api/admin/organization/staff',dict(username=name,password=password,role=role))
        for name, first, last in [('pitch-lead','Victor','Fjord'),('observer','Nanna','Lind')]:
            account = next(u for u in call('/api/admin/users',method='GET') if u['username']==name)
            call('/api/admin/users/'+str(account['id']),dict(account,email=first.lower()+'@example.test'),'PUT')
            request('/api/account/profile',login(name),dict(firstName=first,lastName=last),method='PUT')
        owner = login('fjord-owner')
        request('/api/account/profile',owner,dict(firstName='Freja',lastName='Søndergaard'),method='PUT')
        request('/api/admin/users',owner,status=403)
        request('/api/admin/tournaments',owner,dict(name='Engparkens Efterårscup',slug='engparken',status='Draft',season=2027))
        p = page(owner,'/admin','a[href="/admin/org/create"]')
        p.locator('.work-account summary').click()
        shot(p,'owner-menu')
        p.close()
        p = page(platform,'/admin/platform/accounts','[data-guide-target=admin-user-list]','en')
        p.goto(base.WEB+'/admin/platform/organizations')
        p.locator('.work-content h1').first.wait_for()
        p.goto(base.WEB+'/admin/tournaments/'+fixture.slug+'/commercial')
        fixture.button(p,'Offentliggør' if p.locator('html').get_attribute('lang')=='da' else 'Publish').click()
        p.locator('.confirm-action:visible').click()
        expect(fixture.button(p,'Unpublish')).to_be_visible()
        p.close()
        settings = '/api/admin/commercial/'+str(cup)
        config = call(settings,method='GET')
        offer = config['offerings'][0]
        offer.update(manuallyClosed=False,pricingModel='PerTeam',feeMinor=35000,capacity=15)
        call(settings,config)
        call('/api/admin/payments/configuration',dict(active=True,currencies=['DKK','EUR','SEK']))
        team = dict(name='Havblink Blå',club='Havblink IF',country='DK',teamType='Youth',ageGroup='U11',playingFormat='5v5')
        signup = dict(person=dict(firstName='Liva',lastName='Vestergaard'),email=coach,password=password,
                      confirmation=password,language='da',team=team,role='Admin',organizationId=1)
        request('/api/account/signup',body=signup)
        verification=proof(coach)
        request('/api/account/verify',body=dict(token=verification))
        player = login(coach)
        assert not request('/api/admin/organization/context',player)
        deny(player)
        teamid = request('/api/account/teams',player,dict(team,name='Havblink Grøn'))['id']
        register = '/api/listings/'+fixture.slug+'/registration'
        quote = request(register+'/review',player,[offer['id']])
        receipt = request(register,player,dict(club=team['club'],country='DK',reviewToken=quote['reviewToken'],
            contact=dict(name='Liva Vestergaard',email=coach,phone='+45 11111111'),acknowledgeWaiting=True,
            teams=[dict(name='Havblink Grøn',offeringId=offer['id'],managedTeamId=teamid,profileVersion=1)]))
        pay = '/api/payments/'+receipt['reference']
        status = request(pay+'/status',player,{})
        pending = request(pay+'/command',player,dict(action='Checkout',currency='DKK',provider='simulation',revision=status['revision']))
        assert request(pay+'/command',player,dict(action='Succeed',checkout=pending['checkout'],revision=pending['revision']))['state']=='Paid'
        assert request('/api/account/entries',player)[0]['payment']['state']=='Paid'
        print('Paid and reviewed',flush=True)
        p = page(player,'/','[data-guide-target=calendar]')
        expect(p.locator('body')).to_contain_text('Fjordlys Cup')
        expect(p.locator('header a[href="/admin"]')).to_have_count(0)
        shot(p,'public')
        p.goto(base.WEB+'/account')
        p.locator('[data-guide-target=account]').wait_for()
        expect(p.locator('body')).to_contain_text('Havblink')
        expect(p.locator('body')).not_to_contain_text('Opret stævne')
        shot(p,'participant')
        p.locator('.work-account summary').click()
        expect(p.locator('.work-account a[href="/admin"], .work-account a[href="/match-day/matches"]')).to_have_count(0)
        shot(p,'participant-menu')
        for path in ['/admin/org/create','/admin/org/users','/admin/platform/accounts']:
            p.goto(base.WEB+path)
            p.locator('[data-guide-target=account]').wait_for()
            assert p.url.startswith(base.WEB+'/account')
        p.close()
        address='helper@example.test'
        request('/api/admin/helpers/'+str(cup),owner,dict(action='invite',email=address,language='en',entire=True))
        invitation = dict(token=proof(address),person=dict(firstName='Oliver',lastName='Dahl'),password=password,confirmation=password)
        request('/api/account/helper/accept',player,invitation,status=403)
        request('/api/account/helper/accept',body=invitation)
        request('/api/account/helper/accept',body=invitation,status=404)
        helper=login(address)
        deny(helper)
        p=page(helper,'/','[data-guide-target=calendar]','en')
        p.locator('.work-account summary').click()
        expect(p.locator('.work-account a[href="/match-day/matches"]')).to_be_visible()
        expect(p.locator('.work-account a[href="/admin"]')).to_have_count(0)
        expect(p.locator('body')).to_contain_text('Fjordlys Cup')
        shot(p,'helper')
        p.close()
        print('Helper invitation and denials passed',flush=True)
        for staff in [login('pitch-lead'),login('observer')]:
            p=page(staff,'/admin/org/create','[data-guide-target=workspace-home]')
            expect(p.locator('a[href="/admin/org/create"],a[href="/admin/org/users"]')).to_have_count(0)
            p.close()
        # A participant can receive a separate duty without becoming an organizer.
        request('/api/admin/helpers/'+str(cup),owner,dict(action='invite',email=coach,language='da',entire=True))
        request('/api/account/helper/accept',player,dict(token=proof(coach,verification)))
        deny(player)
        p=page(player,'/account','[data-guide-target=account]')
        p.locator('.work-account summary').click()
        expect(p.locator('.work-account a[href="/match-day/matches"]')).to_be_visible()
        expect(p.locator('.work-account a[href="/admin"]')).to_have_count(0)
        p.close()
        populate(site)
        search = directory+'/search'
        data=request(search,owner,{})
        assert data['count']==121 and len(data['rows'])==20, data['count']
        target=request(search,owner,dict(query=coach))['rows'][0]
        details = directory+'/'+str(target['id'])
        assert target['teams']==2 and target['registrations']==1
        assert request(details,owner)['registrations'][0]['payment']['state']=='Paid'
        assert len(request(details,owner)['duties'])==1
        print('Population',data['summary'],flush=True)
        for label,url,body in [('page',search,dict(page=3)),('name',search,dict(query='Liva Vestergaard')),
            ('email',search,dict(query=coach)),('verified',search,dict(filter='verified')),('detail',details,None)]:
            times=[]
            for _ in range(11):
                start=time.perf_counter()
                data=request(url,owner,body)
                times.append(1000*(time.perf_counter()-start))
            print(label,'median/max ms',round(statistics.median(times[1:]),2),round(max(times[1:]),2),
                  'compact JSON bytes',len(json.dumps(data,ensure_ascii=False,separators=(',',':')).encode()),flush=True)
        for lang in ['da','en']:
            p=page(owner,'/admin/org/members','.staff',lang)
            fit(p,'app-organization-panel')
            if lang=='da': shot(p,'staff')
            p.locator('.staff').filter(has_text='pitch-lead').locator('button').first.click()
            p.locator('.access-edit').wait_for()
            fit(p,'app-organization-panel')
            if lang=='en': shot(p,'editing')
            p.locator('.work-side a[href="/admin/org/users"]').click()
            results=p.locator('[data-guide-target=website-results]')
            results.wait_for()
            view=p.locator('.work-content')
            fit(p,'.work-content')
            p.evaluate('scrollTo(0,0)')
            if lang=='da': shot(p,'users')
            p.set_viewport_size(dict(width=320,height=568))
            p.locator('.pager button').last.click()
            expect(p.locator('.pager')).to_contain_text('2')
            p.locator('.pager button').first.click()
            expect(p.locator('.pager')).to_contain_text('1')
            field=p.locator('input[type=search]')
            def find(value,count):
                expect(view.locator('form button.primary')).to_be_enabled()
                field.fill(value)
                with p.expect_response('**/api/admin/website-users/search') as response: field.press('Enter')
                assert response.value.ok and response.value.request.post_data_json['query']==value
                expect(p.locator('.person')).to_have_count(count)
                p.evaluate('scrollTo(0,0)')
            find('long.',1)
            fit(p,'.work-content')
            find('unknown.example.test',0)
            if lang=='en': shot(p,'empty')
            find('Liva',1)
            field.focus()
            field.press('Tab')
            expect(view.locator('[role=combobox]')).to_be_focused()
            assert p.evaluate("getComputedStyle(document.activeElement).outlineStyle!='none' || getComputedStyle(document.activeElement).boxShadow!='none'")
            if lang=='da': shot(p,'search')
            p.set_viewport_size(dict(width=390,height=844))
            if lang=='da': shot(p,'mobile')
            p.locator('.person button').click()
            expect(view).to_contain_text('Havblink Grøn')
            expect(view).to_contain_text('350 DKK')
            fit(p,'.work-content')
            p.evaluate('scrollTo(0,0)')
            shot(p,'detail-'+lang)
            view.locator('button.outlined').first.click()
            expect(p.locator('.person button')).to_be_focused()
            field.fill('')
            view.locator('[role=combobox]').click()
            p.get_by_role('option',name='Ubekræftet e-mail' if lang=='da' else 'Unverified email',exact=True).click()
            view.locator('form button.primary').click()
            expect(view.locator('form button.primary')).to_be_enabled()
            expect(results).to_contain_text('30')
            expect(p.locator('.person')).to_have_count(20)
            p.evaluate('scrollTo(0,0)')
            if lang=='en': shot(p,'filter')
            p.close()
            print('Staff, users and details passed',lang,sizes,flush=True)
        assert not errors,errors


if __name__=='__main__':
    base.main(run,with_media=False,account_review=True)
