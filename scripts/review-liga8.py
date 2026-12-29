"""Run against the local Release API, Angular development build and isolated synthetic SQLite."""
import importlib.util
import os
import secrets
import sys
from pathlib import Path
from playwright.sync_api import expect

spec = importlib.util.spec_from_file_location('fixture', Path(__file__).with_name('review-liga4.py'))
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
verify = '--verify' in sys.argv
base.OUT = base.ROOT / ('artifacts/transient/LIGA8-INT' if verify else 'artifacts/transient/LIGA8')
base.OUT.mkdir(exist_ok=True, parents=True)
base.WEB, base.API = 'http://127.0.0.1:42808', 'http://127.0.0.1:52808'
base.ThreadingHTTPServer.request_queue_size = 64
gallery = base.OUT/'checks' if verify else base.ROOT/'docs/reviews/LIGA8-gallery'
gallery.mkdir(parents=True, exist_ok=True)
os.environ.update(Jwt__Key=secrets.token_hex(32), Email__ExternalDelivery='false',
                  Notifications__ExternalOnly='true', Registration__Public='true')
os.environ.setdefault('LIGACUP_REVIEW_WEB_DIST', str(base.OUT/'web/browser'))


def baseline(pw, password, media):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        base.seed(browser.new_context(), password, None)
        for slug, width in [('review-spring', 390), ('review-live', 390), ('review-archive?view=fixtures', 1366)]:
            p = browser.new_page(viewport=dict(width=width, height=864), locale='da-DK', timezone_id='Europe/Copenhagen')
            p.goto(base.WEB+'/'+slug)
            p.locator('app-listing-detail, app-match-card').first.wait_for()
            p.wait_for_timeout(500)
            p.screenshot(path=gallery/f'baseline-{slug.split("?")[0]}.jpg', quality=84)


if __name__ == '__main__' and '--baseline' in sys.argv:
    base.main(baseline, with_media=False)
    sys.exit()

import json
import time
import subprocess
if __name__ == '__main__':
    import cv2
    import psutil
from concurrent.futures import ThreadPoolExecutor
from urllib.request import urlopen

widths = (320, 360, 390, 768, 1366, 1920)
problems = []
quick = '--quick' in sys.argv
slug = 'fjordlys-cup'
root = '/api/admin/tournaments/'
expect.set_options(timeout=12000)


def seed(api, password):
    auth = api.post(base.API+'/api/auth/login', data=dict(username='review-owner', password=password)).json()
    headers = {'Authorization': 'Bearer '+auth['token']}

    def call(path, body=None, method='POST'):
        r = api.fetch(base.API+path, method=method, headers=headers, data=body)
        assert r.ok, (path, r.status, r.text()[:300])
        return r.json() if r.body() else None

    def cup(name, url, fmt, date):
        call(root, dict(name=name, slug=url, tournamentDateUtc=date, season=2027, format=fmt,
                        location='Fjordlys Idrætspark', status='Draft', groupRounds=1, teamsAdvancingPerGroup=2,
                        hasThirdPlacePlayOff=True, periodDurationMinutes=12, periodCount=1, matchIntervalMinutes=3,
                        matchesPerTimeSlot=4, trackMatchClock=True, allowTimeouts=True, pointsForWin=3, pointsForDraw=1))
        return call(root+url, method='GET')['tournament']

    desk = call('/api/admin/organization/contacts', dict(email='cup@example.test', label='Stævnekontor', purpose='Tournament',
                active=True, verified=True, tournamentEligible=True, tournamentDefault=True))
    pitches = [dict(identifier=n, name=name, active=True, environment='Indoor' if n == 'H' else 'Outdoor', surface=surface)
               for n, name, surface in [('1','Nord','NaturalGrass'), ('2','Syd','ArtificialGrass'),
                                        ('3','Vest','NaturalGrass'), ('H','Hallen','SportsFloor')]]
    site = call('/api/admin/organizer/venues/0', dict(version=0, archived=False, details=dict(name='Fjordlys Idrætspark',
        street='Boldengen 8', city='Fjordlys', postalCode='8888', country='Danmark', pitches=pitches,
        parking='Brug P2 ved hallen. Hold indkørslen fri for udrykningskøretøjer.',
        practical='Stævnekontor og førstehjælp ved hallens hovedindgang. Husk en drikkedunk.')))
    main = cup('Fjordlys Cup', slug, 'GroupsThenKnockout', '2027-06-12T07:00:00Z')
    other = cup('Fjordlys U13', 'fjordlys-u13', 'League', '2027-06-13T07:00:00Z')
    a, b = main['id'], other['id']
    offers = [dict(id=0, name=age+' · '+fmt, age=age, playingFormat=fmt, competitionId=cid,
              currency='DKK', feeMinor=0, sortOrder=j, active=True, manuallyClosed=True)
              for j, (cid,age,fmt) in enumerate([(a,'U11','5v5'), (b,'U13','8v8')])]
    call('/api/admin/organizer/events/'+str(a), dict(name=main['name'], revision=main['revision'],
         tournamentDateUtc=main['tournamentDateUtc'], venueVersionId=site['versionId'], pitches=[p['identifier'] for p in pitches],
         wizardStep=5, defaultFeeMinor=0, defaultCurrency='DKK', rules='<p>12 minutter pr. kamp. Mød op ved banen 5 minutter før kampstart.</p>',
         listing=dict(version=0, publication='Draft', resultsOnly=False, endsUtc='2027-06-13T15:00:00Z',
                      offerings=offers, showVenueMap=True, contactIds=[desk['id']])))
    call('/api/admin/commercial/'+str(b), dict(version=0, publication='Published', resultsOnly=True, offerings=[], contactIds=[]))
    for j, teams in enumerate([['Søby IF', 'Lindely FK', 'Fjordlys BK'], ['Egeby Boldklub', 'Nordeng IF', 'Højmark'],
                               ['Solvang', 'Lillevig BK', 'Havblink'], ['Grønningen', 'Vesterholm', 'Skovlys IF']]):
        group = call(root+str(a)+'/groups', dict(name='Pulje '+chr(65+j), sortOrder=j))
        for k, team in enumerate(teams):
            call(root+str(a)+'/teams', dict(name=team, groupId=group['id'], sortOrder=k))
    for k, team in enumerate(['Fjordlys BK','Nørrevang','Sydby','Lyseng IF','Storebæltets Internationale Ungdomsfodboldforening',
                              'Nordkysten','Lynghøj','Skovby Boldklub','Søndervig']):
        call(root+str(b)+'/teams', dict(name=team, sortOrder=k))
    for cid in (a, b):
        call(root+str(cid)+'/fixtures', dict(includeGroupStage=True, includeKnockoutStage=cid==a, replaceExisting=True))
    return auth, a, b, call


def size(p, width, height=920):
    p.set_viewport_size(dict(width=width, height=height))
    p.evaluate('document.fonts.ready')
    p.wait_for_timeout(90)
    assert p.evaluate('document.documentElement.scrollWidth <= innerWidth'), (p.url, width, 'overflow')


def check(p, selector):
    for w in ([320] if quick else widths):
        size(p, w)
        issues = p.locator(selector).evaluate("""e => Array.from(e.querySelectorAll('input,button,select,a,summary'))
          .filter(c=>c.offsetWidth && (c.matches('summary') || !c.closest('details:not([open])')) && !c.closest('[aria-hidden=true]') &&
           (c.getBoundingClientRect().width<24 || c.getBoundingClientRect().height<24 ||
            !c.labels?.length && !c.innerText.trim() && !c.getAttribute('aria-label') ||
            c.matches('button,select,.match') && c.scrollWidth > c.clientWidth + 2))
          .map(c=>[c.tagName,c.className,c.textContent.slice(0,25),c.offsetWidth,c.offsetHeight,c.scrollWidth])""")
        if issues:
            print('SIZE',p.url,selector,w,issues,flush=True)
            problems.append(issues)


def shot(p, name, width=390, height=920):
    size(p, width, height)
    p.evaluate('scrollTo({top:0,behavior:"instant"})')
    p.wait_for_timeout(140)
    if not verify or name in ('next', 'round', 'pending'):
        p.screenshot(path=gallery/(name+'.jpg'), quality=90, animations='disabled')
    print(name, flush=True)


def tab(p, section):
    button = p.locator(f'[data-guide-tab="{section}"]')
    button.click()
    expect(button).to_have_attribute('aria-pressed','true')


def button(p, label):
    return p.get_by_role('button', name=label, exact=True)


def qr(owner, url):
    dialog = owner.locator('app-tournament-share dialog')
    owner.locator('app-tournament-share > button').click()
    expect(dialog.locator('.qr')).to_be_visible()
    assert dialog.locator('.poster a').get_attribute('href') == url
    check(owner, 'app-tournament-share dialog')
    shot(owner, 'qr', 1366)
    for ext in ('png', 'svg'):
        with owner.expect_download() as download:
            dialog.locator(f'a[download$=".{ext}"]').click()
        download.value.save_as(gallery/('fjordlys.'+ext))
    assert cv2.QRCodeDetector().detectAndDecode(cv2.imread(str(gallery/'fjordlys.png')))[0] == url
    import numpy as np
    svg = owner.context.browser.new_page()
    svg.set_viewport_size(dict(width=960, height=960))
    svg.set_content('<style>svg{width:900px;height:900px}</style>'+(gallery/'fjordlys.svg').read_text())
    pixels = cv2.imdecode(np.frombuffer(svg.locator('svg').screenshot(), np.uint8), cv2.IMREAD_COLOR)
    assert cv2.QRCodeDetector().detectAndDecode(pixels)[0] == url
    svg.close()
    button(dialog, 'Kopiér link').click()
    expect(dialog.locator('[role=status]')).to_have_text('Link kopieret')
    assert owner.evaluate('navigator.clipboard.readText()') == url
    button(dialog, 'Fuld skærm').click()
    check(owner, 'app-tournament-share dialog')
    shot(owner, 'fullscreen')
    button(dialog, 'Tilbage').click()
    size(owner, 1366)
    owner.pdf(path=gallery/'fjordlys.pdf',format='A4',print_background=True,display_header_footer=False)
    pdf = gallery/'fjordlys.pdf'
    links = subprocess.check_output(['pdfinfo','-url',pdf],text=True).splitlines()[1:]
    assert [item.split()[-1] for item in links]==[url], links
    subprocess.run(['pdftoppm','-scale-to','1300','-singlefile','-png',pdf,gallery/'poster'],check=True)
    assert cv2.QRCodeDetector().detectAndDecode(cv2.imread(str(gallery/'poster.png')))[0]==url
    button(dialog, 'Luk').click()


def run(pw, password, site, restart):
    with pw.chromium.launch(channel='msedge', headless=True) as browser:
        print(browser.version,flush=True)
        setup = browser.new_context()
        api = setup.request
        auth, a, b, call = seed(api, password)
        url = base.WEB+'/t/'+str(a)
        admin = base.WEB+'/admin/tournaments/'+slug
        errors, google, joins = [], [], []

        def page(lang='da', owner=False):
            p = browser.new_page(locale='da-DK' if lang=='da' else 'en-GB', timezone_id='Europe/Copenhagen',
                                 viewport=dict(width=1366 if owner else 390, height=920))
            p.set_default_timeout(12000)
            p.on('pageerror', lambda e: errors.append(str(e)[:150]))
            p.on('request', lambda r: google.append(True) if 'google' in r.url else None)
            p.goto(base.WEB)
            p.evaluate("""([lang,auth])=>{localStorage.setItem('ligacup.language',lang);
                         if(auth) localStorage.setItem('ligacup.auth',JSON.stringify(auth))}""", [lang,auth if owner else None])
            if owner:
                p.context.grant_permissions(['clipboard-read','clipboard-write'],origin=base.WEB)
            return p

        def get(name=slug):
            return call(root+name, method='GET')

        def status(state):
            call(root+str(a),dict(get()['tournament'],status=state),'PUT')

        print('Seeded', a, b, flush=True)
        owner = page(owner=True)
        owner.goto(admin+'/commercial')
        owner.locator('app-tournament-share > button').click()
        expect(owner.locator('app-tournament-share dialog')).to_contain_text('Udgiv stævnet')
        assert api.get(base.API+'/api/tournaments/public/'+str(a)).status == 404
        button(owner.locator('app-tournament-share'), 'Luk').click()
        button(owner,'Offentliggør').click()
        owner.locator('.confirm-action:visible').click()
        expect(button(owner,'Afpublicer')).to_be_visible()
        qr(owner,url)
        spectator, parent, coach = page(), page(), page('en')
        spectator.on('websocket', lambda ws: ws.on('framesent', lambda frame: joins.append(frame) if 'JoinTournament' in frame else None))
        start = time.perf_counter()
        spectator.goto(url)
        spectator.locator('.cards .match').first.wait_for()
        print('Initial scan to cards ms', round((time.perf_counter()-start)*1000),flush=True)
        shot(spectator,'before')
        assert not spectator.evaluate("localStorage.getItem('ligacup.auth')")
        parent.goto(url)
        # Intercept native sharing in this synthetic session. Never open an external recipient.
        coach.add_init_script("Object.defineProperty(navigator,'share',{value:async data=>window.shareIntent=data})")
        coach.goto(base.WEB+'/'+slug+'?view=fixtures')
        coach.locator('app-tournament-share > button').click()
        dialog = coach.locator('app-tournament-share dialog')
        button(dialog,'Share').click()
        assert coach.evaluate('window.shareIntent') == {'url':url,'title':'Fjordlys Cup'}
        button(dialog,'Close').click()
        expect(coach.locator('.schedule')).to_be_visible()
        first, second = get()['matches'][:2]
        print(first['homeTeamName'],first['awayTeamName'],first['pitchLabel'],flush=True)
        search = parent.get_by_role('searchbox')
        search.fill('Fjordlys')
        expect(parent.locator('.choices .option')).to_have_count(2)
        search.fill(first['homeTeamName'])
        parent.locator('.choices .option').filter(has_text='U11').click()
        expect(parent.locator('.chosen')).to_contain_text(first['homeTeamName'])
        tab(parent,'fixtures')
        expect(parent.locator('.schedule .match')).to_have_count(2)
        shot(parent,'team')
        parent.reload()
        expect(parent.locator('.chosen')).to_contain_text(first['homeTeamName'])
        tab(parent,'overview')
        expect(parent.locator('.cards .match').first).to_contain_text(first['awayTeamName'])
        expect(parent.locator('.highlight h2')).to_have_text('Jeres næste kamp')
        expect(parent.locator('.highlight .match')).to_have_count(1)
        check(parent,'app-tournament')
        shot(parent,'next',320)
        coach.locator('.finder select').select_option(str(a))
        expect(coach.locator('.schedule .match')).to_have_count(20)
        expect(coach.locator('.schedule .match').first).to_contain_text('Pitch 1')
        shot(coach,'schedule',360)
        coach.locator('.schedule .match').first.click()
        coach.locator('.back-link').click()
        expect(coach.locator('.schedule .match')).to_have_count(20)
        expect(coach.locator('.finder select')).to_have_value(str(a))
        tab(coach,'tables')
        expect(coach.locator('app-standings-table')).to_have_count(4)
        shot(coach,'tables-empty',390)
        coach.locator('.finder select').select_option(str(b))
        expect(coach.locator('app-standings-table tbody tr')).to_have_count(9)
        size(coach,320)
        button(coach,'All statistics').click()
        check(coach,'app-tournament')
        coach.locator('.finder select').select_option(str(a))
        status('InProgress')
        expect(spectator.locator('.flags')).to_contain_text('I gang')
        owner.goto(admin+'/live?match='+str(first['id']))
        statusbar = owner.locator('.statuses')
        button(statusbar,'Live').click()
        watch = f'[data-match="{first["id"]}"]'
        expect(spectator.locator(watch+' .live')).to_be_visible()
        button(owner,'Tilføj mål til hjemmeholdet').click()
        expect(parent.locator(watch+' .score').first).to_have_text('1')
        expect(parent.locator('.highlight h2')).to_have_text('Jeres kamp nu')
        expect(parent.locator(watch)).to_have_count(1)
        expect(parent.locator('app-update-status [role=status]')).to_have_text('Liveopdatering aktiv')
        expect(spectator.locator('header .sr-only[role=status]')).to_contain_text(first['homeTeamName'])
        call('/api/live/matches/'+str(second['id'])+'/status',dict(status='Live'),'PUT')
        expect(spectator.locator('.playing')).to_have_count(2)
        shot(spectator,'live')
        tab(spectator,'pitches')
        shot(spectator,'pitches',768)
        tab(spectator,'info')
        shot(spectator,'info')
        tab(spectator,'overview')
        assert len(joins)==2, len(joins)
        print('Initial live checks passed', flush=True)
        for view in ('overview','fixtures','pitches','tables','bracket','info'):
            tab(spectator, view)
            check(spectator,'app-tournament')
        assert len(joins) == 2, len(joins)
        tab(spectator,'fixtures')
        spectator.get_by_label('Spilledag').select_option('2027-06-13')
        expect(spectator.locator('.schedule .match')).to_have_count(36)
        spectator.get_by_label('Spilledag').select_option('')
        spectator.get_by_label('Kampstatus').select_option('Live')
        expect(spectator.locator('.schedule .match')).to_have_count(2)
        tab(spectator,'pitches')
        spectator.locator('.pitches section').first.locator('button').click()
        expect(spectator.locator('.schedule .match').first).to_contain_text('Bane 1')
        expect(spectator.locator('.filters select').nth(1).locator('option:checked')).to_contain_text('Bane 1')
        assert all('Bane 1' in s for s in spectator.locator('.schedule .match').all_inner_texts())
        button(spectator,'Nulstil').click()
        spectator.locator('.finder select').select_option(str(b))
        expect(spectator.locator('[data-guide-tab=bracket]')).to_have_count(0)
        expect(spectator.locator('.schedule')).to_contain_text('Internationale')
        tab(spectator,'tables')
        check(spectator,'app-tournament')
        spectator.locator('.finder select').select_option('0')
        tab(spectator,'overview')
        size(spectator,390)
        spectator.locator(watch).focus()
        spectator.keyboard.press('Tab')
        assert spectator.locator('.playing').nth(1).evaluate("e=>e.matches(':focus-visible') && getComputedStyle(e).outlineStyle !== 'none'")
        details = page('en')
        details.goto(base.WEB+spectator.locator(watch).get_attribute('href'))
        expect(details.locator('.scoreboard')).to_contain_text('1–0')
        check(details,'app-match-detail')
        button(statusbar,'Tid stoppet').click()
        expect(parent.locator(watch)).to_contain_text('Tid stoppet')
        expect(details.locator('.scoreboard')).to_contain_text('Clock stopped')
        shot(details,'clock',360)
        button(statusbar,'Live').click()
        expect(details.locator('.scoreboard')).to_contain_text('Live')
        first_live = '/api/live/matches/'+str(first['id'])
        if not quick or '--load' in sys.argv:
            load(call,first_live,first['homeTeamId'])
        else:
            call(first_live+'/events',dict(teamId=first['homeTeamId'],type='Goal',minute=2,note='Private note'))
        expect(parent.locator(watch+' .score').first).to_have_text('2')
        expect(details.locator('.timeline')).to_contain_text('Goal')
        assert 'Private note' not in details.locator('body').inner_text()
        # Browser offline mode can leave existing WebSockets open. Restart the disposable API
        # while offline to force a genuine gap and an entirely new transport.
        parent.context.set_offline(True)
        expect(parent.locator('.pending')).to_be_visible()
        expect(parent.locator('.pending')).to_have_text('Forbindelse afbrudt')
        expect(parent.locator('app-update-status')).to_contain_text('Sidst opdateret')
        expect(parent.locator('.highlight .status')).to_have_text('Afventer')
        expect(parent.locator('.highlight .live')).to_have_count(0)
        shot(parent,'pending')
        restart()
        call(first_live+'/score/home/1')
        expect(spectator.locator(watch+' .score').first).to_have_text('3',timeout=30000)
        expect(parent.locator(watch+' .score').first).to_have_text('2')
        parent.context.set_offline(False)
        expect(parent.locator(watch+' .score').first).to_have_text('3',timeout=30000)
        expect(parent.locator('.pending')).to_have_count(0,timeout=30000)
        expect(parent.locator('.highlight .score').first).to_have_text('3')
        print('Reconnected and reconciled',flush=True)
        button(statusbar,'Slut').click()
        expect(coach.locator('app-standings-table').first.locator('td.points').first).to_have_text('3')
        shot(coach,'standings')
        expect(parent.locator(watch)).to_contain_text('Slut')
        button(parent,'Ryd').click()
        expect(parent.locator('.highlight')).to_have_count(0)
        assert parent.evaluate("localStorage.getItem('ligacup.team.1')") is None
        tab(parent,'fixtures')
        # Move an assigned, unplayed fixture to a free pitch and later time.
        move = get()['matches'][2]
        call(root+str(a)+'/matches/'+str(move['id']),dict(move,kickoffUtc='2027-06-12T10:00:00Z',
             pitchLabel='2',pitchNumber=2),'PUT')
        moved = parent.locator(f'[data-match="{move["id"]}"]')
        expect(moved).to_contain_text('12:00')
        expect(moved).to_contain_text('Bane 2')
        call(root+str(a)+'/matches/'+str(move['id']),dict(move,revision=next(m['revision'] for m in get()['matches'] if m['id']==move['id'])),'PUT')
        tab(spectator,'bracket')
        expect(spectator.locator('.bracket .match')).to_have_count(8)

        def finish(m):
            live = '/api/live/matches/'+str(m['id'])
            if m['homeScore']==m['awayScore']:
                call(live+'/score/home/1')
            call(live+'/status',dict(status='Finished'),'PUT')

        for m in get()['matches']:
            if m['stage']=='Group' and m['status']!='Finished':
                finish(m)
        assert call(root+str(a)+'/knockout/seed')['seeded']==4
        quarter = get()['bracket'][0]['match']
        expect(spectator.locator('.bracket .match').first).to_contain_text(quarter['homeTeamName'])
        finish(quarter)
        expect(spectator.locator('.stage').nth(1)).to_contain_text(quarter['homeTeamName'])
        shot(spectator,'bracket-desktop',1366,1090)
        expect(spectator.locator('.rounds button').first).to_be_hidden()
        expect(spectator.locator('.stage.connected')).to_have_count(2)
        tab(coach,'bracket')
        shot(coach,'bracket-mobile',390)
        check(coach,'app-tournament')
        size(coach,320)
        prev, nxt = button(coach,'Previous round'),button(coach,'Next round')
        expect(prev).to_be_disabled()
        coach.locator('.rounds select').focus()
        coach.keyboard.press('Tab')
        expect(nxt).to_be_focused()
        assert nxt.evaluate("e=>e.matches(':focus-visible') && getComputedStyle(e).outlineStyle!='none' && e.offsetWidth>=44 && e.offsetHeight>=44")
        for stage in ['QuarterFinal','SemiFinal','Final','ThirdPlacePlayOff']:
            nxt.press('Enter')
            expect(coach.locator('.rounds select')).to_have_value(stage)
            expect(coach.locator('.stage')).to_have_count(1)
            if stage == 'QuarterFinal': expect(prev).to_be_disabled()
            if stage == 'SemiFinal': shot(coach,'round',320)
        expect(nxt).to_be_disabled()
        prev.press('Space')
        expect(coach.locator('.rounds select')).to_have_value('Final')
        expect(coach.locator('.finder select')).to_have_value(str(a))
        coach.locator('.spread select').select_option('')
        expect(coach.locator('.bracket .match')).to_have_count(8)
        coach.locator('.spread select').select_option('SemiFinal')
        expect(coach.locator('.bracket .match')).to_have_count(2)
        for stage in ['QuarterFinal','SemiFinal','ThirdPlacePlayOff','Final']:
            for m in get()['matches']:
                if m['stage']==stage and m['status']!='Finished':
                    assert m['homeTeamId'] and m['awayTeamId']
                    finish(m)
        # Complete the second day's league with the same sporting operations.
        for m in get('fjordlys-u13')['matches']:
            finish(m)
        call(root+str(b),dict(get('fjordlys-u13')['tournament'],status='Completed'),'PUT')
        status('Completed')
        expect(spectator.locator('.flags')).to_contain_text('Afsluttet')
        expect(spectator.locator('.bracket .winner')).to_have_count(8)
        tab(spectator,'overview')
        shot(spectator,'results',1366,1040)
        print('Group, semifinal, final, placement and league checks passed',flush=True)
        owner.goto(admin+'/commercial')
        button(owner,'Afpublicer').click()
        owner.locator('.confirm-action:visible').click()
        expect(button(owner,'Offentliggør')).to_be_visible()
        for p in (spectator,parent,coach,details):
            expect(p.locator('.error,[role=alert]').first).to_be_visible()
            assert 'Fjordlys Cup' not in p.locator('body').inner_text()
        for path in ('/api/tournaments/public/'+str(a),'/api/tournaments/'+slug,'/api/listings/'+slug):
            assert api.get(base.API+path).status==404
        spectator.goto(url)
        expect(spectator.locator('[role=alert]')).to_be_visible()
        # A standalone, undated bracket with no venue and a later slug change.
        call(root, dict(name='Vinter Cup',slug='vinter-cup',season=2027,format='KnockoutOnly',status='Draft',
                        groupRounds=1,periodCount=1,periodDurationMinutes=10,hasThirdPlacePlayOff=True,
                        matchesPerTimeSlot=1,teamsAdvancingPerGroup=2,pointsForWin=3,pointsForDraw=1))
        cid = str(get('vinter-cup')['tournament']['id'])
        call(root+cid+'/teams/bulk',dict(names=['Vinterby '+str(n+1) for n in range(32)],existingTeamIds=[]))
        call(root+cid+'/fixtures',dict(includeGroupStage=False,includeKnockoutStage=True,replaceExisting=True))
        call('/api/admin/commercial/'+cid,dict(publication='Published',version=0,resultsOnly=True,offerings=[],contactIds=[]))
        large = page('en')
        link = base.WEB+'/t/'+cid+'?view=bracket'
        large.goto(link)
        expect(large.locator('.bracket .match')).to_have_count(32)
        expect(large.locator('[data-guide-tab=tables]')).to_have_count(0)
        check(large,'app-tournament')
        call(root+cid,dict(get('vinter-cup')['tournament'],slug='vinterby-cup'),'PUT')
        large.reload()
        expect(large.locator('.bracket .match')).to_have_count(32)
        print('Large knockout and renamed slug passed',flush=True)
        assert not errors and not google and not problems, (errors,problems)
        print('Withdrawal passed, no page errors, no Google requests', flush=True)


def load(call, live, team):
    child = next(p for p in psutil.Process().children() if p.name()=='dotnet.exe')
    before = child.cpu_times()
    memory = [child.memory_info().rss]
    def read(path):
        start = time.perf_counter()
        with urlopen(base.API+path,timeout=15) as response:
            data = response.read()
        return round((time.perf_counter()-start)*1000,1), len(data)
    with subprocess.Popen(['node',Path(__file__).with_name('review-liga8-live.mjs')],
                          stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True) as clients:
        def send(s):
            print(s,file=clients.stdin,flush=True)
        try:
            print('SignalR',json.loads(clients.stdout.readline()),flush=True)
            call(live+'/events',dict(teamId=team,type='Goal',minute=2,note='Private note'))
            send('rejoin')
            assert json.loads(clients.stdout.readline())['counts']==[1]*11+[0]
            print('SignalR',json.loads(clients.stdout.readline()),flush=True)
            with ThreadPoolExecutor(max_workers=12) as pool:
                for path in ('/api/tournaments/public/1','/api/listings/'+slug,'/api/tournaments/'+slug,'/api/tournaments/fjordlys-u13'):
                    samples = sorted(pool.map(read,[path]*36))
                    memory.append(child.memory_info().rss)
                    print(path,'n, p50, p95, max ms, bytes',len(samples),samples[17][0],samples[34][0],
                          samples[-1][0],samples[0][1],flush=True)
            call(live+'/stoppage',dict(stoppageMinutes=1),'PUT')
            send('check')
            assert json.loads(clients.stdout.readline())['counts']==[1]*11+[0]
        finally:
            send('stop')
    after = child.cpu_times()
    print('API RSS samples',memory,'CPU seconds',round(after.user+after.system-before.user-before.system,2),flush=True)


if __name__ == '__main__':
    base.main(run, with_media=False, restart_review=True)
