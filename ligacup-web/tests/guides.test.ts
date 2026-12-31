import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { guideCatalogue, destinations, type Guide } from '../src/app/core/i18n/guides';
import { authorized, completion, destination, organizerLessons, organizerSequence, progressKey, readProgress, recommended } from '../src/app/shared/guide-context';

const read = (file:string) => readFileSync('src/app/'+file,'utf8');
const guides = guideCatalogue('da','local',false);
const byId = (id:string) => guides.find(g => g.id === id)!;

test('guide and step identities, permission levels, text and revisions are stable across locales and deployments', () => {
  const shape = (g:Guide) => [g.id,g.access,g.revision,g.audience,g.steps.map(s=>[s.id,s.page,s.target,s.optional])];
  assert.equal(new Set(guides.map(g=>g.id)).size,guides.length);
  for (const language of ['da','en'] as const) for (const mode of ['production','local','staging'] as const) {
    const catalogue = guideCatalogue(language,mode,mode==='local');
    assert.deepEqual(catalogue.map(shape),guides.map(shape));
    for (const g of catalogue) {
      assert.match(g.id,/^[a-z-]+$/);
      assert.ok(g.steps.length && g.title.trim() && g.text.trim() && Number.isInteger(g.revision) && g.revision>0);
      assert.ok(['member','edit','create','website','owner','platform','participant','helper','public','invitation'].includes(g.access));
      assert.ok(['organizer','participant','helper','spectator'].includes(g.audience));
      assert.equal(new Set(g.steps.map(s=>s.id)).size,g.steps.length);
      for (const s of g.steps) {
        assert.match(s.id,/^[a-z-]+$/);
        assert.ok(s.title.trim() && s.text.trim());
        assert.deepEqual(Object.keys(s).sort(),['id','optional','page','target','text','title']);
        assert.ok(s.page in destinations || ['here','tables','bracket','fixtures','pitches'].includes(s.page));
        if (s.page in destinations) assert.ok(destination(s.page,'event','sport')!.startsWith('/'));
      }
    }
    const content=JSON.stringify(catalogue);
    if (mode==='production') assert.doesNotMatch(content,/simulat|testmail|staging|testbetaling|test checkout/i);
    if (mode==='staging') assert.match(content,/simulat/i);
    if (mode!=='local') assert.doesNotMatch(content,/Use Find your guest|Brug Find din gæste/);
  }
});

test('semantic targets still exist in Angular templates, with no executable guide actions', () => {
  const sources = readdirSync('src/app',{recursive:true,encoding:'utf8'}).filter(f=>
    /\.(ts|html)$/.test(f) && !f.includes('guide')).map(read).join('\n');
  for (const {steps} of guides) for (const {target} of steps) {
    const dynamic = sources.includes('[attr.data-guide-target]="guideTabs[$index]"') &&
      sources.match(/readonly guideTabs=\[([^\]]+)\]/)?.[1].includes("'"+target+"'");
    assert.ok(dynamic || sources.includes('data-guide-target="'+target+'"') ||
      sources.includes('? \''+target+'\' : null'),target);
  }
  for(const file of ['shared/admin-guide.ts','shared/guide-context.ts','core/i18n/guides.ts']) {
    assert.doesNotMatch(read(file), /\.click\(|dispatchEvent\(|requestSubmit|\.submit\(|HttpClient|ApiService|fetch\(|\.post\(/);
  }
});

test('destinations match real routes and keep competition and event separate', () => {
  const routes=read('pages/admin/workspace.routes.ts').replaceAll(' ','');
  const publicRoutes=read('app.routes.ts').replaceAll(' ','');
  for(const path of Object.values(destinations)) {
    const sub=path.replace('/admin/','').replace(/:(sport|event)/,':slug');
    if(path.startsWith('/admin/org/plan/')) {
      assert.ok(routes.includes("path:'org/plan/:slug/'+section") && routes.includes("'"+sub.split('/').pop()+"'"));
    } else if(path.startsWith('/admin/')) assert.ok(routes.includes("path:'"+sub.replace('tournaments/:slug/','')+"'"),path);
    else assert.ok(publicRoutes.includes("path:'"+path.slice(1)+"'"),path);
  }
  assert.equal(destination('teams','event','u11'),'/admin/tournaments/u11/teams');
  assert.equal(destination('registrations','event','u11'),'/admin/tournaments/event/registrations');
  assert.equal(destination('teams','event'),null);
  assert.equal(destination('policy'),null);
});

test('actual permissions are additive, scoped and independent of guessed URLs', () => {
  const visitor={platform:false,participant:false,helper:false,enquiries:false,invitation:false};
  for(const role of [undefined,'Viewer','TournamentManager','Administrator','Owner'] as const) {
    const user={...visitor,role,create:role==='Owner'||role==='Administrator',website:role==='Owner'};
    assert.equal(authorized(byId('website-users'),user),role==='Owner');
    assert.ok(!authorized(byId('website-users'),{...user,website:false}));
    assert.ok(!authorized(byId('create'),{...user,create:false}));
    assert.equal(authorized(byId('workspace'),user),!!role && role!=='Viewer');
    assert.equal(authorized(byId('create'),user),role==='Administrator' || role==='Owner');
    assert.equal(authorized(byId('payments'),user),role==='Owner');
    assert.equal(authorized(byId('mail'),user),role==='Owner');
    assert.equal(authorized(byId('enquiries'),user),false);
    assert.equal(authorized(byId('enquiries'),{...user,enquiries:true}),role==='Owner');
    assert.equal(authorized(byId('users'),user),false);
  }
  for (const g of guides.filter(g=>g.audience==='organizer')) assert.equal(authorized(g,{...visitor,helper:true}),false);
  const combo={...visitor,role:'TournamentManager' as const,participant:true,helper:true};
  assert.ok(!authorized(byId('create'),combo));
  for (const id of ['fees','duties','account','overview']) assert.ok(authorized(byId(id),combo));
  assert.ok(authorized(byId('users'),{...visitor,platform:true}));
  assert.ok(!authorized(byId('payments'),{...visitor,platform:true}));
  assert.ok(!authorized(byId('invitation'),visitor));
  assert.ok(authorized(byId('overview'),visitor));
  for (const id of ['signup','register','reference','checkout','entry-options']) {
    assert.equal(byId(id).audience,'participant');
    assert.ok(authorized(byId(id),visitor));
  }
});

test('recommendations are tied to the selected page', () => {
  for(const [id,path] of [['waiting','registrations'],['registrations','registrations'],['helpers','helpers'],['schedule','schedule']]) {
    assert.ok(recommended(byId(id),'/admin/tournaments/cup/'+path,'','cup','cup'));
    assert.ok(!recommended(byId(id),'/admin/org/plan/cup/publication','','cup','cup'));
  }
  assert.ok(!recommended(byId('duties'),'/admin/tournaments/cup/registrations',''));
  assert.ok(recommended(byId('reconnect'),'/match-day/matches',''));
  assert.ok(recommended(byId('qr'),'/admin/org/plan/cup/publication','','cup','cup'));
  assert.ok(recommended(byId('my-entries'),'/account','registrations'));
  assert.ok(recommended(byId('my-entries'),'/account','payments'));
});

test('tournament overviews prioritize the selected competition and keep registration with its event', () => {
  const picks = (path:string, sport:string) => guides
    .filter(g => g.audience === 'organizer' && recommended(g,path,'','cup',sport)).map(g => g.id);
  assert.deepEqual(picks('/admin/tournaments/cup','cup'),['registrations','setup','schedule','live']);
  assert.deepEqual(picks('/admin/tournaments/u13','u13'),['setup','schedule','live']);
  assert.deepEqual(picks('/admin/tournaments/cup/registrations/new','cup'),['registrations']);
  assert.deepEqual(picks('/admin/tournaments/unknown','cup'),[]);
});

test('completion does not cross identities, legacy storage or guide revisions', async () => {
  const one=await progressKey('one'), two=await progressKey('two');
  assert.ok(one && two && one !== two && !one.includes('one'));
  const store=new Map([['ligacup.completed-guides','["create"]'],[one,JSON.stringify([completion(byId('create'))])]]);
  const storage={getItem:(key:string)=>store.get(key)} as Storage;
  assert.deepEqual(readProgress(storage,(await progressKey())!),[]);
  assert.deepEqual(readProgress(storage,two),[]);
  const list=readProgress(storage,one);
  assert.ok(list.includes('create@2') && !list.includes('create@1') && !list.includes('users@1'));
  store.set(one,'{');
  assert.deepEqual(readProgress(storage,one),[]);
});

test('organizer learning order references existing lessons with independent access and completion', () => {
  const order=['create','fees','venue','confirmation','registrations','transfer','setup','schedule','publication','qr','helpers','live'];
  assert.deepEqual(organizerSequence,order);
  const capabilities={platform:true,helper:true,participant:true,enquiries:true,invitation:false};
  for (const locale of ['da','en'] as const) {
    const catalogue=guideCatalogue(locale,'staging',false);
    for(const role of [undefined,'Viewer','TournamentManager','Administrator','Owner'] as const) {
      const lessons=organizerLessons(catalogue,{...capabilities,role,create:role==='Owner'||role==='Administrator'});
      const ids=!role || role==='Viewer' ? [] : order.filter(id=>(id!=='confirmation' || role==='Owner') && (id!=='create'||role!=='TournamentManager'));
      assert.deepEqual(lessons.map(g=>g.id),ids);
      for(const g of lessons) {
        assert.ok(catalogue.includes(g));
        assert.equal(completion(g),completion(byId(g.id)));
      }
    }
    const inbox=catalogue.find(g=>g.id==='enquiries')!;
    assert.equal(inbox.title,locale==='da'?'Administrér henvendelser':'Manage enquiries');
    assert.doesNotMatch(JSON.stringify(inbox),/klubhenvendelser|club enquiries|svar klubben|reply to the club/i);
  }
});

test('only ACCESS1 and ACCOUNT-NAV1 extend the accepted catalogue', () => {
  const baseline=JSON.parse(readFileSync('../docs/reviews/LIGA5-GUIDES-catalogue.json','utf8'));
  const current=guides.map(g=>[g.id,g.revision,g.steps.map(s=>s.id+(s.optional?'?':''))]);
  const accepted=baseline.guides.map((g:{id:string,revision:number,targets:string[]})=>[g.id,g.revision,g.targets]);
  const entries = accepted.findIndex((g:string[])=>g[0]==='my-entries');
  assert.deepEqual(accepted[entries],['my-entries',1,['overview','registrations']]);
  accepted[entries]=['my-entries',2,['overview','registrations','payments']];
  assert.deepEqual(current.filter(g=>g[0]!=='website-users'),accepted);
  assert.deepEqual(current.filter(g=>g[0]==='website-users'),[['website-users',1,['website-search','website-results']]]);
  assert.equal(guides.length,43);
  assert.equal(guides.flatMap(g=>g.steps).length,99);
});
