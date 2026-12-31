"""Run local guide tours against disposable SQLite. Pass --capture only for the canonical review."""
import importlib.util
import json
import os
from pathlib import Path
import sys
import time
from urllib.parse import urlparse
from playwright.sync_api import expect

web_dist = os.environ.get('LIGACUP_REVIEW_WEB_DIST')
spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga8.py'))
fixture = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fixture)
base = fixture.base
base.OUT = Path(os.environ.get('LIGACUP_REVIEW_OUTPUT',base.ROOT/'artifacts/transient/LIGA5-GUIDES-INT'))
base.WEB, base.API = 'http://127.0.0.1:42755','http://127.0.0.1:52755'
os.environ.update(Accounts__Enabled='true', Registration__Public='true', Registration__Offers='true',
                  Notifications__ExternalOnly='false', Email__ExternalDelivery='false',
                  LIGACUP_REVIEW_WEB_DIST=web_dist or str(base.OUT/'development/browser'))
sizes = [(320,568),(360,640),(375,667),(390,844),(768,1024),(1366,768),(1920,1080)]
cases = []
capture = '--capture' in sys.argv
entry_only = '--entry-points' in sys.argv
if entry_only:
    base.OUT = base.OUT/'entry-points'
    base.OUT.mkdir(parents=True,exist_ok=True)
    catalogue = json.loads((base.ROOT/'docs/reviews/LIGA5-GUIDES-INT-catalogue.json').read_text(encoding='utf-8'))
    guides = {g['id']:g for g in catalogue['guides']}
    guides['create']['access']='create'
    guides['website-users']=dict(access='website',da='Find registrerede brugere',en='Find registered users')
gallery = base.OUT/'local-checks'
expect.set_options(timeout=8000)


def shot(p, name):
    if capture:
        p.mouse.move(0,0)
        gallery.mkdir(parents=True,exist_ok=True)
        p.screenshot(path=gallery/(name+'.jpg'), quality=86, animations='disabled')


def library(p):
    expect(p.locator('.guide-help')).to_have_count(1)
    p.locator('.guide-help').click()
    expect(p.locator('.guide-library[open]')).to_be_visible()


def entry(p, name, first, role='public'):
    """Exercise the rendered launcher before Playwright has a chance to scroll it into view."""
    allowed = {
        'public': {'public'},
        'participant': {'public', 'participant'},
        'helper': {'public', 'helper'},
        'owner': {'public', 'member', 'create', 'website', 'edit', 'owner', 'platform', 'helper'},
    }
    button = p.locator('.guide-help')
    url = p.url
    for lang, title, heading in [('da','Hjælp og vejledninger','På denne side'), ('en','Help and guides','On this page')]:
        if p.locator('html').get_attribute('lang') != lang:
            p.locator('button[appLanguage]').click()
        expect(p.locator('html')).to_have_attribute('lang',lang)
        for w in [1366,390,320]:
            print('Entry',name,lang,w,flush=True)
            p.set_viewport_size(dict(width=w,height=dict(sizes)[w]))
            expect(button).to_have_count(1)
            expect(p.get_by_role('button',name=title,exact=True)).to_have_count(1)
            expect(button).to_have_accessible_name(title)
            expect(button).to_have_attribute('aria-haspopup','dialog')
            expect(button).to_be_enabled()
            expect(p.locator('.guide-dialog')).to_have_count(0)
            floating = w == 1366 and name not in ('checkout','duties','controller','live')
            position = button.evaluate("""async b => {
                await document.fonts.ready;
                await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
                const r=b.getBoundingClientRect(), h=b.closest('header').getBoundingClientRect();
                const controls=document.querySelectorAll('button,a[href],input,select,textarea,summary,[role=button]');
                const overlap=Array.from(controls).filter(c=>{
                    if(c===b || !c.checkVisibility({visibilityProperty:true}))return false;
                    const q=c.getBoundingClientRect();
                    return q.right>r.left && q.left<r.right && q.bottom>r.top && q.top<r.bottom;
                }).map(c=>c.tagName+' '+c.className);
                return {visible:r.width>=44 && r.height>=44 && r.left>=0 && r.top>=0 &&
                    r.right<=innerWidth && r.bottom<=innerHeight && b.tabIndex===0 &&
                    b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)),
                    floating:getComputedStyle(b).position==='fixed' && innerWidth-r.right<=24 && innerHeight-r.bottom<=24,
                    header:r.top>=h.top && r.bottom<=h.bottom,overlap};
            }""")
            assert position['visible'] and not position['overlap'] and position['floating' if floating else 'header'],position
            image = f'{name}-{lang}-{w}'
            if image in ('home-da-1366','tournament-en-1366','match-en-320','registration-da-390','checkout-da-320',
                         'overview-da-1366','registrations-en-320','duties-en-390','controller-da-320','admin-en-1366'):
                shot(p,image)
            for reopen in (False, True):
                if reopen: p.keyboard.press('Enter')
                elif w == 1366: button.click()
                else: button.tap()
                dialog = p.get_by_role('dialog',name=title,exact=True)
                expect(dialog).to_be_visible()
                expect(p.locator('.guide-library[open]')).to_have_count(1)
                card = dialog.locator('.guide-card').first
                expect(card).to_have_attribute('data-guide',first)
                expect(card.locator('button')).to_be_enabled()
                expect(card.locator('h4')).to_have_text(guides[first][lang])
                expect(dialog.locator('section h3').first).to_have_text(heading)
                expect(dialog.locator('.guide-sequence')).to_have_count(int(role=='owner'))
                if role=='participant': expect(dialog.locator('[data-guide=account]')).to_have_count(1)
                ids = dialog.locator('.guide-card').evaluate_all('cards=>cards.map(c=>c.dataset.guide)')
                assert len(set(ids))==len(ids) and all(guides[key]['access'] in allowed[role] for key in ids),ids
                if name=='duties': assert 'score' not in ids and 'finish' not in ids
                if name=='controller': assert 'duties' not in ids and 'finish' in ids
                layout(p)
                if not reopen and image in ('tournament-en-1366','registrations-en-320','controller-da-320','admin-en-1366'):
                    shot(p,image+'-library')
                if reopen: dialog.locator('.guide-close').click()
                else: p.keyboard.press('Escape')
                expect(p.locator('.guide-dialog')).to_have_count(0)
                expect(button).to_be_focused()
                assert p.url==url
            cases.append(dict(workspace=name,role=role,language=lang,width=w,first=first,
                              placement='bottom-right' if floating else 'header'))


def layout(p):
    # A resize can briefly leave the previous bounds valid before the guide's
    # ResizeObserver measures the reflowed text and positions the dialog again.
    p.wait_for_function("""async () => {
      await document.fonts.ready;
      await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
      const d=document.querySelector('.guide-dialog[open]'), r=d?.getBoundingClientRect();
      // A new room limit can reflow the text again after the first placement.
      // Wait for stable geometry before applying all containment and focus assertions.
      for (let frame=0; frame<4 && r; frame++) {
        await new Promise(resolve=>requestAnimationFrame(resolve));
        const next=d.getBoundingClientRect();
        if (r.y!==next.y || r.height!==next.height || r.x!==next.x || r.width!==next.width) return false;
      }
      return r && r.left>=-1 && r.top>=-1 && r.bottom<=innerHeight+1 && r.right<=innerWidth+1;
    }""",timeout=3000)
    result = p.evaluate("""async () => {
      await document.fonts.ready;
      await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)));
      const d=document.querySelector('.guide-dialog[open]'), spot=d.querySelector('.guide-spotlight');
      const box=e=>e.getBoundingClientRect();
      const inside=r=>r.left>=-1&&r.top>=-1&&r.right<=innerWidth+1&&r.bottom<=innerHeight+1;
      const invalid=[d,...d.querySelectorAll('header button,footer button')].filter(e=>!inside(box(e)));
      return { viewport:[innerWidth,innerHeight], invalid: invalid.map(e=>[e.className,box(e).toJSON()]), overflow:d.scrollWidth-d.clientWidth,
        page:document.documentElement.scrollWidth-innerWidth, focus:d.contains(document.activeElement),
        spot:!spot || inside(box(spot)), unnamed:[...d.querySelectorAll('button')].filter(e=>!e.innerText&&!e.ariaLabel).length };
    }""")
    assert result['page'] <= 1 and result['overflow'] <= 1 and result['spot'] and not result['invalid'] and result['focus'] and not result['unnamed'], result


def visible_anchor(p,target):
    # A unique selector alone is insufficient. Verify the step's ring overlaps the visible
    # part of the target and that the tooltip leaves at least part of the target exposed.
    p.wait_for_function('''key=>{
      const el=document.querySelector('[data-guide-target="'+key+'"]');
      const ring=document.querySelector('.guide-spotlight');
      const modal=document.querySelector('.guide-dialog[open]');
      if(!el||!ring||!modal||!el.checkVisibility({opacityProperty:true,visibilityProperty:true}))return false;
      const r=el.getBoundingClientRect(), s=ring.getBoundingClientRect(), d=modal.getBoundingClientRect();
      let x=Math.max(0,r.left,s.left),y=Math.max(0,r.top,s.top);
      let right=Math.min(innerWidth,r.right,s.right),bottom=Math.min(innerHeight,r.bottom,s.bottom);
      for(let node=el.parentElement;node;node=node.parentElement){
        const b=node.getBoundingClientRect(), style=getComputedStyle(node);
        if(style.overflowX!=='visible'){x=Math.max(x,b.left);right=Math.min(right,b.right)}
        if(style.overflowY!=='visible'){y=Math.max(y,b.top);bottom=Math.min(bottom,b.bottom)}
      }
      const area=(right-x)*(bottom-y);
      const covered=Math.max(0,Math.min(right,d.right)-Math.max(x,d.left))*
        Math.max(0,Math.min(bottom,d.bottom)-Math.max(y,d.top));
      return right>x && bottom>y && area-covered>30;
    }''',arg=target,timeout=4000)


def sequence(p,owner=True,creator=True):
    toggle=p.locator('.guide-sequence')
    expect(toggle).to_be_visible()
    toggle.click()
    lessons=['create','fees','venue','confirmation','registrations','transfer','setup','schedule','publication','qr','helpers','live']
    if not owner:lessons.remove('confirmation')
    if not creator:lessons.remove('create')
    expect(toggle).to_have_attribute('aria-pressed','true')
    assert p.locator('.guide-card').evaluate_all('(items)=>items.map(n=>n.dataset.guide)')==lessons
    layout(p)


def tour(p, guide, width, language, image=None, index=0):
    print('Tour',guide,width,language,flush=True)
    check_sizes=width==320 and guide in ['account','registrations','duties','overview','checkout','score']
    if check_sizes:
        for w,h in sizes+[(320,568)]:
            p.set_viewport_size(dict(width=w,height=h))
            p.locator('.guide-help').scroll_into_view_if_needed()
            p.wait_for_function('''() => {
                const b=document.querySelector('.guide-help'), r=b.getBoundingClientRect();
                return r.left>=0 && r.right<=innerWidth && r.top>=0 && r.bottom<=innerHeight &&
                  b.contains(document.elementFromPoint(r.left+r.width/2,r.top+r.height/2));
            }''',timeout=3000)
    library(p)
    card=p.locator('[data-guide="'+guide+'"]')
    expect(card.locator('button')).to_be_enabled()
    if check_sizes:
        for w,h in sizes+[(320,568)]:
            p.set_viewport_size(dict(width=w,height=h))
            layout(p)
    if guide=='registrations' and width==1366:
        shot(p,'organizer')
        search=p.locator('.guide-dialog input')
        search.fill('zzzzxyz')
        expect(p.locator('.guide-card')).to_have_count(0)
        search.fill('venteliste')
        expect(p.locator('[data-guide=waiting]')).to_be_visible()
        search.fill('')
    expect(card).to_be_attached()
    if guide in ['account','duties'] and width==320:
        shot(p,guide+'-library')
    if guide=='duties':
        expect(p.locator('[data-guide=payments],[data-guide=registrations],[data-guide=users],[data-guide=account]')).to_have_count(0)
    if guide=='overview':
        expect(p.locator('[data-guide=create],[data-guide=payments],[data-guide=duties]')).to_have_count(0)
    card.locator('button').click()
    body=p.locator('.guide-body[aria-busy=false]')
    expect(body).to_be_visible()
    steps=[]
    n=p.locator('.guide-progress span').count()
    assert n
    for i in range(n):
        expect(body).to_be_visible()
        try: p.locator('.guide-spotlight').wait_for(timeout=4000)
        except Exception:
            raise AssertionError((guide,i,body.inner_text()))
        key=body.get_attribute('data-step')
        steps.append(key)
        target='receipt' if key=='recovery' else key
        expect(p.locator('[data-guide-target="'+target+'"]')).to_have_count(1)
        layout(p)
        try:
            visible_anchor(p,target)
        except Exception as error:
            boxes=p.evaluate('''key=>[document.querySelector('[data-guide-target="'+key+'"]'),
                document.querySelector('.guide-dialog'),document.querySelector('.guide-spotlight')].map(e=>{
                  if(!e)return null;
                  const {x,y,width,height}=e.getBoundingClientRect();
                  return {x,y,width,height,visible:e.checkVisibility()};
                })''', target)
            raise AssertionError((guide,target,boxes)) from error
        if check_sizes and i==0:
            for w,h in sizes+[(320,568)]:
                p.set_viewport_size(dict(width=w,height=h))
                layout(p)
                expect(p.locator('.guide-spotlight')).to_be_visible()
        if i==index and image: shot(p,image)
        if guide=='fees' and i==1:
            p.locator('.previous').click()
            expect(body).to_have_attribute('data-step',steps[0])
            p.locator('footer .guide-primary').click()
            expect(body).to_have_attribute('data-step',key)
        if guide=='score' and i==1:
            for w,h in sizes+[(844,390),(320,568)]:
                p.set_viewport_size(dict(width=w,height=h))
                layout(p)
            p.set_viewport_size(dict(width=width,height=dict(sizes)[width]))
            p.locator('.guide-dialog .language').click()
            expect(body).to_have_attribute('data-step',key)
            layout(p)
            p.locator('.guide-dialog .language').click()
        p.locator('footer .guide-primary').click()
        if i<n-1: expect(body).not_to_have_attribute('data-step',key)
    expect(p.locator('.guide-dialog')).to_have_count(0)
    expect(p.locator('.guide-help')).to_be_focused()
    library(p)
    expect(card.locator('.guide-complete')).to_be_visible()
    if guide=='waiting' and width==1366: shot(p,'completed')
    card.locator('button').click()
    expect(body).to_be_visible()
    p.keyboard.press('Escape')
    expect(p.locator('.guide-dialog')).to_have_count(0)
    expect(p.locator('.guide-help')).to_be_focused()
    cases.append(dict(guide=guide,width=width,language=language,steps=steps))


def run(pw,password,site):
    with pw.chromium.launch(channel='msedge',args=['--disable-gpu','--disable-backgrounding-occluded-windows']) as browser:
        print(browser.version,flush=True)
        api=browser.new_context().request
        auth,a,b,call=fixture.seed(api,password)
        print('Seeded',flush=True)
        t=call(fixture.root+fixture.slug,method='GET')['tournament']
        call(fixture.root+str(a),dict(t,trackPlayers=True),'PUT')
        admin='/admin/tournaments/'+fixture.slug
        errors=[]
        writes=[]
        def watch(req):
            path=urlparse(req.url).path
            if req.method not in ('GET','HEAD','OPTIONS') and not (path.startswith('/api/payments/') and path.endswith('/status')) and not path.endswith(('/negotiate','/capacity','/entries/search','/website-users/search','/enquiries/search','/auth/refresh','/discover')):
                writes.append(req.method+' '+path.split('/')[2])
        def page(actor=None,lang='da',w=1366):
            p=browser.new_page(viewport=dict(width=w,height=dict(sizes)[w]),locale='da-DK',timezone_id='Europe/Copenhagen',
                               has_touch=entry_only,reduced_motion='reduce')
            p.set_default_timeout(20000)
            p.on('pageerror',lambda err:errors.append(str(err)[:128]))
            p.goto(base.WEB)
            p.evaluate("""([lang,user])=>{localStorage.setItem('ligacup.language',lang);
                if(user)localStorage.setItem('ligacup.auth',JSON.stringify(user))}""",[lang,actor])
            return p
        owner=page(auth)
        owner.goto(base.WEB+admin+'/commercial')
        fixture.button(owner,'Offentliggør').click()
        owner.locator('.confirm-action:visible').click()
        expect(fixture.button(owner,'Afpublicer')).to_be_visible()
        owner.close()
        def visit(p,path,marker):
            p.goto(base.WEB+path)
            p.locator(marker).first.wait_for()
        def mail(address):
            for _ in range(80):
                for f in (site/'App_Data/account-mail').glob('*.json'):
                    msg=json.loads(f.read_text(encoding='utf-8'))
                    if msg['To']==address:
                        return msg['Body']
                time.sleep(.1)
            raise AssertionError('No local capture')

        def helper():
            import re
            for w,lang in [(320,'da'),(1366,'en')]:
                address='helper'+lang+'@example.test'
                call('/api/admin/helpers/'+str(a),dict(action='invite',email=address,language=lang,entire=True))
                link=re.search(r'http://127[.]0[.]0[.]1:42755/match-day/invitation#[A-F0-9]{64}[.](da|en)',mail(address))
                assert link
                p=page(None,lang,w)
                visit(p,link[0].removeprefix(base.WEB),'.accept')
                p.on('request',watch)
                if not entry_only: tour(p,'invitation',w,lang)
                assert not writes,writes
                p.remove_listener('request',watch)
                p.locator('input[autocomplete=given-name]').fill('Maja')
                p.locator('input[autocomplete=family-name]').fill('Fjord')
                p.locator('#new-password').fill(password)
                p.locator('#confirmation').fill(password)
                p.locator('.accept').click()
                p.locator('.game').first.wait_for()
                p.on('request',watch)
                if entry_only: entry(p,'duties','duties','helper')
                else: tour(p,'duties',w,lang)
                p.remove_listener('request',watch)
                p.locator('.game').first.click()
                p.locator('.start,.finish').first.wait_for()
                if p.locator('.start').count(): p.locator('.start').click()
                p.locator('.finish').wait_for()
                p.on('request',watch)
                if entry_only:
                    entry(p,'controller','score','helper')
                    p.close()
                    return
                for g in ['score','finish','reconnect']:
                    tour(p,g,w,lang,'controller' if g=='score' and w==320 else None,1)
                assert not writes,writes
                library(p)
                p.locator('[data-guide=score] button').click()
                p.locator('.guide-spotlight').wait_for()
                duties=call('/api/admin/helpers/'+str(a),method='GET')['duties']
                d=next(x for x in duties if x['email']==address)
                call('/api/admin/helpers/'+str(a),dict(action='revoke',id=d['id'],version=d['version']))
                expect(p.locator('.guide-spotlight')).to_have_count(0,timeout=20000)
                p.close()

        def participant():
            email='coach@example.test'
            actor=dict(person=dict(firstName='Maja',lastName='Nielsen',phone='12345678'),email=email,password=password,
                       confirmation=password,language='en',team=dict(name='Fjordby BK',club='Fjordby',country='DK',teamType='Youth',ageGroup='U9'))
            assert api.post(base.API+'/api/account/signup',data=actor).ok
            assert api.post(base.API+'/api/account/verify',data=dict(token=mail(email).split('#')[1][:64])).ok
            coach=api.post(base.API+'/api/auth/login',data=dict(username=email,password=password)).json()
            for w,lang in [(320,'en'),(1366,'da')]:
                p=page(coach,lang,w)
                visit(p,'/account','[data-guide-target=account]')
                p.on('request',watch)
                if entry_only:
                    for tab in ['overview','teams','registrations','tournaments','payments','settings']:
                        control=p.locator('[data-guide-target='+tab+']')
                        if tab!='overview': control.click()
                        expect(control).to_have_attribute('aria-current','page')
                        entry(p,tab,'my-entries' if tab in ('registrations','tournaments','payments') else 'account','participant')
                    visit(p,'/'+fixture.slug+'/registration','.registration .create-team')
                    entry(p,'managed-registration','register','participant')
                    p.close()
                    return
                tour(p,'account',w,lang)
                tour(p,'my-entries',w,lang)
                assert not writes,writes
                p.close()

        def guest():
            # Guest credentials stay in their original browser throughout.
            config=call('/api/admin/commercial/'+str(a),method='GET')
            config['offerings'][0].update(manuallyClosed=False,pricingModel='PerTeam',feeMinor=35000,capacity=15)
            config['offerings'][1].update(manuallyClosed=False)
            call('/api/admin/commercial/'+str(a),config)
            call('/api/admin/payments/configuration',dict(active=True,currencies=['DKK','EUR','SEK']))
            for w,lang in [(1366,'da'),(320,'en')]:
                p=page(None,lang,w)
                if entry_only:
                    match=call(fixture.root+fixture.slug,method='GET')['matches'][0]['id']
                    p.on('request',watch)
                    for path,marker,name,guide in [
                        ('/','calendar','home','discover'),
                        ('/staevner/oversigt','search','directory','discover'),
                        ('/signup','signup','signup','signup'),
                        ('/t/'+str(a),'tournament-header','tournament-id','entry-options'),
                        ('/'+fixture.slug+'/matches/'+str(match),'match-scoreboard','match','match'),
                        ('/'+fixture.slug,'tournament-header','tournament','entry-options')]:
                        visit(p,path,'[data-guide-target='+marker+']')
                        entry(p,name,guide)
                else:
                    visit(p,'/'+fixture.slug,'[data-guide-target=tournament-header]')
                    p.on('request',watch)
                    tour(p,'entry-options',w,lang)
                for paid in ([True] if entry_only else [False,True]):
                    cat=config['offerings'][0 if paid else 1]
                    p.remove_listener('request',watch)
                    visit(p,'/'+fixture.slug+'/registration?category='+str(cat['id']),'[data-guide-target=entries]')
                    p.on('request',watch)
                    if entry_only: entry(p,'registration','register')
                    if not paid: tour(p,'register',w,lang)
                    assert not writes,writes
                    p.remove_listener('request',watch)
                    if p.locator("html").get_attribute("lang")!="en":p.locator("button[appLanguage]").click()
                    def fill(label,value): p.get_by_label(label,exact=True).fill(value)
                    def click(label): p.get_by_role('button',name=label,exact=True).click()
                    fill('Team name','Sundby '+lang+str(paid))
                    click('Continue')
                    fill('Club name','Sundby IF')
                    fill('Full name','Kim Jensen')
                    fill('Email address','kim@example.test')
                    fill('Telephone number','+45 4444 0001')
                    click('Review registration')
                    click('Continue to payment' if paid else 'Submit registration')
                    p.locator('[data-guide-target='+('checkout-status' if paid else 'receipt')+']').wait_for()
                    if lang=='da':p.locator('button[appLanguage]').click()
                    p.on('request',watch)
                    if entry_only:
                        entry(p,'checkout','checkout')
                        p.close()
                        return
                    tour(p,'checkout' if paid else 'reference',w,lang)
                    assert not writes,writes
                p.close()

        def boundary_checks():
            print('Checking permissions, delayed and missing markers, history and draft guards',flush=True)
            for role in ['Viewer','TournamentManager','Administrator']:
                name='guide-'+role.lower()
                call('/api/admin/organization/staff',dict(username=name,password=password,role=role))
                response=api.post(base.API+'/api/auth/login',data=dict(username=name,password=password))
                assert response.ok
                p=page(response.json(),'en')
                visit(p,'/admin','[data-guide-target=account]' if role=='Viewer' else '[data-guide-target=workspace-home]')
                library(p)
                expect(p.locator('[data-guide=workspace]')).to_have_count(0 if role=='Viewer' else 1)
                expect(p.locator('[data-guide=users],[data-guide=payments],[data-guide=mail],[data-guide=enquiries]')).to_have_count(0)
                expect(p.locator('[data-guide=create]')).to_have_count(1 if role=='Administrator' else 0)
                if role=='Viewer':
                    expect(p.locator('.guide-sequence')).to_have_count(0)
                else:
                    sequence(p,False,role=='Administrator')
                    expect(p.locator('[data-guide=confirmation]')).to_have_count(0)
                    p.locator('.guide-sequence').click()
                if role=='Administrator':
                    # Use genuine sessions in one profile, without copying progress between accounts.
                    p.on('request',watch)
                    p.locator('[data-guide=workspace] button').click()
                    for key in ['workspace-home','workspace-cups']:
                        expect(p.locator('.guide-body[aria-busy=false]')).to_have_attribute('data-step',key)
                        p.locator('.guide-spotlight').wait_for()
                        p.locator('footer .guide-primary').click()
                    expect(p.locator('.guide-dialog')).to_have_count(0)
                    for user,completed in [(auth,0),(response.json(),1)]:
                        p.evaluate("u=>localStorage.setItem('ligacup.auth',JSON.stringify(u))",user)
                        visit(p,'/admin','[data-guide-target=workspace-home]')
                        library(p)
                        expect(p.locator('[data-guide=workspace]')).to_be_visible()
                        expect(p.locator('[data-guide=workspace] .guide-complete')).to_have_count(completed)
                        if not completed:
                            p.keyboard.press('Escape')
                            expect(p.locator('.guide-dialog')).to_have_count(0)
                    p.locator('[data-guide=create] button').click()
                    p.locator('.guide-spotlight').wait_for()
                    members='/api/admin/organization/members'
                    membership=next(m for m in call(members,method='GET') if m['username']==name)
                    call(members,dict(membership,role='Viewer'),'PUT')
                    expect(p.locator('.guide-dialog')).to_have_count(0,timeout=40000)
                    expect(p.locator('[data-guide-target=account]')).to_be_visible()
                    library(p)
                    expect(p.locator('[data-guide=workspace]')).to_have_count(0)
                    expect(p.locator('[data-guide=create]')).to_have_count(0)
                    assert not writes,writes
                    print('Shared-profile isolation and live role downgrade passed',flush=True)
                p.close()
            p=page(auth,'en',375)
            visit(p,'/admin','[data-guide-target=workspace-home]')
            p.on('request',watch)
            library(p)
            expect(p.locator('[data-guide=payments]')).to_have_count(1)
            expect(p.locator('[data-guide=users]')).to_have_count(1)
            p.locator('.guide-library input').fill('zzzzxyz')
            expect(p.locator('.guide-list [role=status]')).to_be_visible()
            p.keyboard.press('Escape')
            expect(p.locator('.guide-dialog')).to_have_count(0)
            expect(p.locator('.guide-help')).to_be_focused()
            p.keyboard.press('Enter')
            expect(p.locator('.guide-library[open]')).to_be_visible()
            p.locator('[data-guide=create] button').click()
            spot=p.locator('.guide-spotlight')
            spot.wait_for()
            p.go_back()
            expect(p.locator('.guide-dialog')).to_have_count(0)
            expect(p.locator('[data-guide-target=workspace-home]')).to_be_visible()
            visit(p,'/admin/org/create','[data-guide-target=event-name]')
            library(p)
            expect(p.locator('[data-guide=create] .guide-complete')).to_have_count(0)
            p.locator('[data-guide=create] button').click()
            spot.wait_for()
            # Simulate lazy mounting and withdrawal without changing component data.
            def hide(key):
                p.locator('[data-guide-target='+key+']').evaluate(
                    "el=>{el.dataset.testAnchor=el.dataset.guideTarget;delete el.dataset.guideTarget}")
            def restore(key):
                p.locator('[data-test-anchor='+key+']').evaluate(
                    "el=>{el.dataset.guideTarget=el.dataset.testAnchor;delete el.dataset.testAnchor}")
            hide('event-name')
            p.locator('footer .guide-primary').click()
            expect(p.locator('.guide-body')).to_have_attribute('aria-busy','true')
            restore('event-name')
            spot.wait_for()
            hide('event-name')
            expect(spot).to_have_count(0)
            hide('wizard-actions')
            p.locator('footer .guide-primary').click()  # Skip the unavailable optional name.
            expect(p.locator('.guide-body')).to_have_attribute('data-step','wizard-actions')
            expect(p.locator('.guide-body')).to_have_attribute('aria-busy','false')
            expect(spot).to_have_count(0)
            expect(p.locator('footer .guide-primary')).to_have_count(0)
            p.keyboard.press('Escape')
            restore('event-name')
            restore('wizard-actions')
            draft=p.locator('[data-guide-target=event-name]')
            draft.fill('Fjordby Draft')
            library(p)
            expect(p.locator('[data-guide=create] .guide-complete')).to_have_count(0)
            p.locator('[data-guide=workspace] button').click()
            p.locator('.cancel-action:visible').click()
            expect(p.locator('.guide-dialog')).to_have_count(0)
            expect(draft).to_have_value('Fjordby Draft')
            assert p.url.endswith('/admin/org/create') and not writes,writes
            p.close()
            print('Boundary checks passed',flush=True)

        if entry_only:
            guest()
            participant()
            helper()
            p=page(auth)
            p.on('request',watch)
            for path,marker,name,guide in [
                ('/admin','[data-guide-target=workspace-home]','organization','workspace'),
                (admin,'.daily','admin','registrations'),
                (admin+'/registrations','[data-guide-target=allocations]','admin-registrations','registrations'),
                (admin+'/registrations/new','[data-guide-target=entries]','manual','registrations'),
                (admin+'/live','[data-guide-target=admin-match-picker]','live','live')]:
                visit(p,path,marker)
                entry(p,name,guide,'owner')
            p.close()
            assert not writes and not errors,(writes,errors)
            print('Entry points passed',len(cases),flush=True)
            (base.OUT/'entry-points.json').write_text(json.dumps(cases,indent=2))
            return
        if '--sequence' in sys.argv:
            for w,lang in [(320,'en'),(1366,'da')]:
                p=page(auth,lang,w)
                visit(p,'/admin','[data-guide-target=workspace-home]')
                p.on('request',watch)
                library(p)
                sequence(p)
                expect(p.locator('[data-guide=create] button')).to_be_enabled()
                expect(p.locator('[data-guide=fees] button')).to_be_disabled()
                if w==320: shot(p,'local-prerequisites')
                p.locator('[data-guide=create] button').click()
                for key in ['wizard','event-name','wizard-actions']:
                    expect(p.locator('.guide-body[aria-busy=false]')).to_have_attribute('data-step',key)
                    visible_anchor(p,key)
                    if key=='event-name' and w==320: shot(p,'local-continue')
                    p.locator('footer .guide-primary').click()
                expect(p.locator('.guide-dialog')).to_have_count(0)
                for slug in [fixture.slug,'fjordlys-u13']:
                    visit(p,'/admin/tournaments/'+slug+'/schedule','[data-guide-target=admin-fixtures]')
                    library(p)
                    sequence(p)
                    expect(p.locator('.sequence-progress')).to_contain_text('1 ')
                    expect(p.locator('[data-guide=create] .guide-complete')).to_be_visible()
                    if w==1366 and slug==fixture.slug: shot(p,'local-sequence')
                    p.locator('[data-guide=setup] button').click()
                    visible_anchor(p,'admin-rule-settings')
                    assert '/admin/tournaments/'+slug+'/settings' in p.url
                    p.keyboard.press('Escape')
                    expect(p.locator('.guide-dialog')).to_have_count(0)
                p.close()
            assert not writes and not errors,(writes,errors)
            print('Sequence, progress, competition switch and independent lesson choice passed')
            return
        if '--queue' in sys.argv:
            # Exercise the same lessons with a non-empty queue as well as an empty one.
            from uuid import uuid4
            settings='/api/admin/commercial/'+str(a)
            config=call(settings,method='GET')
            category=config['offerings'][0]
            category.update(manuallyClosed=False,capacity=12)
            call(settings,config)
            manage='/api/admin/registrations/'+fixture.slug
            board=call(manage+'/capacity',{})
            call(manage+'/settings',dict(version=board['version'],offeringId=category['id'],capacity=12,
                                         waitingList=True,inheritWaitingLimit=True,offerMinutes=30))
            url=base.API+'/api/listings/'+fixture.slug+'/registration'
            ids=[category['id']]*2
            quote=api.post(url+'/review',data=ids)
            assert quote.ok
            result=api.post(url,data=dict(club='Dalby',country='DK',acknowledgeWaiting=True,
                reviewToken=quote.json()['reviewToken'],contact=dict(name='Maja Fjord',email='dalby@example.test',phone='44440001'),
                teams=[dict(name='Dalby '+str(i),offeringId=key) for i,key in enumerate(ids,1)]),
                headers={'Idempotency-Key':str(uuid4())})
            assert result.ok
            for w,lang in [(320,'en'),(1366,'da')]:
                p=page(auth,lang,w)
                visit(p,admin+'/registrations','[data-guide-target=allocations]')
                expect(p.locator('[data-guide-target=waiting] strong')).to_have_text('2')
                p.on('request',watch)
                tour(p,'registrations',w,lang,'registrations' if w==1366 else None)
                tour(p,'waiting',w,lang,'waiting' if w==1366 else None,1)
                assert not writes and not errors,(writes,errors)
                p.close()
            print('Populated waiting list passed',flush=True)
            return
        if '--edges' in sys.argv or '--all' in sys.argv:
            boundary_checks()
        if '--edges' in sys.argv:
            assert not errors,errors
            return
        if '--people' in sys.argv or '--all' in sys.argv:
            guest()
            helper()
            participant()
        if '--people' not in sys.argv:
            for w,lang in [(320,'en'),(1366,'da')]:
                p=page(auth,lang,w)
                p.on('request',watch)
                def examine(id,pic=None,step=0):
                    tour(p,id,w,lang,pic if w==1366 else None,step)
                    assert not errors,errors[:1]
                    assert not writes,writes
                visit(p,'/admin','[data-guide-target=workspace-home]')
                library(p)
                expect(p.locator('[data-guide=schedule] button')).to_be_disabled()
                if w==1366:
                    p.locator('.guide-library input').fill('kampprogram')
                    shot(p,'prerequisite')
                p.locator('.guide-close').click()
                examine('workspace')
                library(p)
                sequence(p)
                expect(p.locator('.sequence-progress')).to_contain_text('0 ')
                expect(p.locator('[data-guide=schedule] button')).to_be_disabled()
                expect(p.locator('[data-guide=schedule] .reason')).to_be_visible()
                p.locator('.guide-dialog .language').click()
                expect(p.locator('.sequence-progress')).to_contain_text('12')
                p.locator('.guide-dialog .language').click()
                p.locator('[data-guide=create] button').click()
                visible_anchor(p,'wizard')
                p.locator('footer .guide-primary').click()
                visible_anchor(p,'event-name')
                p.locator('.guide-continue').click()
                expect(p.locator('.guide-dialog')).to_have_count(0)
                expect(p.locator('[data-guide-target=event-name]')).to_be_focused()
                library(p)
                sequence(p)
                expect(p.locator('.sequence-progress')).to_contain_text('0 ')
                p.keyboard.press('Escape')
                expect(p.locator('.guide-dialog')).to_have_count(0)
                examine('create','create')
                library(p)
                sequence(p)
                expect(p.locator('.sequence-progress')).to_contain_text('1 ')
                p.locator('[data-guide=create] button').click()
                visible_anchor(p,'wizard')
                p.keyboard.press('Escape')
                expect(p.locator('.guide-dialog')).to_have_count(0)
                library(p)
                sequence(p)
                expect(p.locator('.sequence-progress')).to_contain_text('1 ')
                p.locator('.guide-library input').fill('zzzzxyz')
                expect(p.locator('.guide-card')).to_have_count(0)
                p.keyboard.press('Escape')
                expect(p.locator('.guide-dialog')).to_have_count(0)
                visit(p,admin+'/registrations','[data-guide-target=allocations]')
                library(p)
                sequence(p)
                expect(p.locator('[data-guide=fees] button')).to_be_enabled()
                p.locator('[data-guide=fees] button').click()
                visible_anchor(p,'category-add')
                assert '/admin/org/plan/'+fixture.slug+'/categories' in p.url
                p.keyboard.press('Escape')
                visit(p,admin+'/registrations','[data-guide-target=allocations]')
                for g in ['registrations','waiting','payments','transfer','fees','venue','practical','confirmation','setup',
                          'rules','schedule','publication','qr','helpers','live','events','squads','enquiries','mail','users','website-users']:
                    if g=='squads' and w==320:
                        visit(p,admin+'/teams','.team-choice')
                        p.locator('.team-choice').first.click()
                    examine(g,g if g in ['registrations','waiting','schedule','qr','helpers'] else None,1 if g in ['waiting','schedule','qr'] else 0)
                p.close()
                p=page(None,lang,w)
                p.on('request',watch)
                visit(p,'/','[data-guide-target=calendar]')
                examine('discover')
                visit(p,'/contact' if lang=='en' else '/kontakt','[data-guide-target=topic]')
                examine('contact')
                visit(p,'/signup','[data-guide-target=signup]')
                examine('signup')
                visit(p,'/t/'+str(a)+'?category='+str(a),'[data-guide-target=tournament-header]')
                examine('overview','spectator',2)
                examine('fixtures')
                examine('knockout')
                examine('connectivity')
                examine('share')
                assert 'category='+str(a) in p.url and '/t/'+str(a) in p.url
                match=call(fixture.root+fixture.slug,method='GET')['matches'][0]['id']
                visit(p,'/'+fixture.slug+'/matches/'+str(match),'[data-guide-target=match-scoreboard]')
                examine('match')
                p.close()
        assert not errors,errors
        print('Passed',len(cases),flush=True)
        (base.OUT/'cases.json').write_text(json.dumps(cases))


if __name__=='__main__':
    base.main(run,with_media=False,account_review=True)
