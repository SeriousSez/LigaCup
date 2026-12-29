import { test } from 'node:test';
import assert from 'node:assert/strict';
import { publicLink } from '../src/app/core/public-link';
import { active, competitions, filterSchedule, fixtures, pitchList, rounds, roundSelection, teamHighlight } from '../src/app/pages/tournament/match-day';
import { danish, english } from '../src/app/core/i18n/strings';
import type { Match, TournamentDetail } from '../src/app/core/models';
import type { Listing } from '../src/app/core/commercial';

const event = {
  id: 1, venue: null, address: null, pitches: [{label:'A', name:'North', environment:'Outdoor',surface:'NaturalGrass'}],
  offerings: [{name:'U9', competitionId:1}, {name:'U11',competitionId:2}, {name:'U13',competitionId:null}]
} as Listing;
function game(id: number, patch: Partial<Match> = {}): Match {
  return { id, homeTeamId:id, awayTeamId:100+id, round:1, stage:'Group', sortOrder:0, status:'Scheduled',
    kickoffUtc:'2026-03-28T09:00:00Z', pitchLabel:'A', ...patch } as Match;
}
function cup(id:number, matches:Match[]) {
  return {tournament:{id},teams:[{id,name:'Øst'}],matches,tables:[]} as TournamentDetail;
}
const a = cup(1,[game(4,{kickoffUtc:null, pitchLabel:null}),game(2,{status:'Paused',pitchLabel:'B'}),
  game(1), game(3,{kickoffUtc:'2026-03-28T23:15:00Z',status:'Finished'})]);
const b = cup(2,[game(5,{status:'Live',venue:'South'}),game(6,{status:'HalfTime'})]);
const cups = competitions(event, a, [b]);
const games = fixtures(event,cups);

test('a team sees its own earliest fixture, then its active score ahead of any schedule', () => {
  const main = cup(1,[game(4,{homeTeamId:1,kickoffUtc:null}),game(2,{awayTeamId:1}),game(7,{homeTeamId:1,
    kickoffUtc:'2026-03-29T11:00:00Z'})]);
  const league = cup(2,[game(5,{homeTeamId:2,status:'Live'})]);
  const pick = (team=1) => teamHighlight(fixtures(event,competitions(event,main,[league])),team);
  assert.equal(pick()?.match.id,2); // A past kickoff is still scheduled.
  assert.equal(pick()?.label,'U9');
  assert.equal(pick(2)?.label,'U11');
  assert.equal(pick(0),undefined);
  Object.assign(main.matches[2],{status:'HalfTime',homeScore:3});
  assert.equal(pick()?.match.homeScore,3);
  Object.assign(main.matches[2],{status:'Paused',homeScore:4});
  assert.equal(pick()?.match.homeScore,4);
  Object.assign(main.matches[2],{status:'Scheduled',kickoffUtc:'2026-03-28T07:00:00Z',pitchLabel:'B'});
  assert.equal(pick()?.match.pitchLabel,'B');
});

test('no inferred knockout participant, kickoff, pitch or upcoming game after completion', () => {
  const main = cup(1,[game(1,{status:'Finished'}),game(2,{stage:'Final',homeTeamId:null,awayTeamId:null,
    homeSource:'Winner A',kickoffUtc:null,pitchLabel:null,pitchNumber:null})]);
  const pick = () => teamHighlight(fixtures(event,competitions(event,main,[])),1);
  assert.equal(pick(),undefined);
  main.matches[1].awayTeamId = 1;
  assert.deepEqual([pick()?.match.homeTeamId,pick()?.day,pick()?.pitch],[null,'','']);
  main.tournament.status='Completed';
  assert.equal(pick(),undefined);
  main.tournament.status='Archived';
  assert.equal(pick(),undefined);
});

test('each bracket steps through its actual stages, including bronze, without wrapping', () => {
  const first = rounds(fixtures(event,competitions(event,cup(1,[
    game(1,{stage:'SemiFinal'}),game(2,{stage:'Final'}),game(3,{stage:'ThirdPlacePlayOff'})]),[])));
  const second = first.slice(1,2);
  assert.deepEqual(roundSelection(first,''),{current:'',previous:'',next:'SemiFinal'});
  assert.deepEqual(roundSelection(first,'SemiFinal'),{current:'SemiFinal',previous:'',next:'Final'});
  assert.deepEqual(roundSelection(first,'Final'),{current:'Final',previous:'SemiFinal',next:'ThirdPlacePlayOff'});
  assert.deepEqual(roundSelection(first,'ThirdPlacePlayOff'),{current:'ThirdPlacePlayOff',previous:'Final',next:''});
  assert.deepEqual(roundSelection(second,'Final'),{current:'Final',previous:'',next:''});
  assert.equal(roundSelection(second,'SemiFinal').current,'');
  assert.equal(first[1].connects,false);
});

test('public update labels distinguish a transport join from a reconciled score in DA and EN', () => {
  assert.deepEqual(danish.updates,{active:'Liveopdatering aktiv',reconnecting:'Forbinder igen',
    lost:'Forbindelse afbrudt',awaiting:'Afventer opdatering',last:'Sidst opdateret'});
  assert.deepEqual(english.updates,{active:'Live updates active',reconnecting:'Reconnecting',
    lost:'Connection lost',awaiting:'Awaiting update',last:'Last updated'});
});

test('offline, failed retry, pending catch-up and a superseded snapshot never indicate live', async () => {
  const { Injector, runInInjectionContext, signal } = await import('@angular/core');
  const { of, Subject, throwError } = await import('rxjs');
  const win = Object.assign(new EventTarget(),{location:{hostname:'localhost'},setTimeout,clearTimeout});
  Object.assign(globalThis,{window:win, document:new EventTarget()});
  Object.defineProperty(navigator,'onLine',{value:true,configurable:true,writable:true});
  const { TournamentStore } = await import('../src/app/core/tournament.store');
  const { ApiService } = await import('../src/app/core/api.service');
  const { LiveService } = await import('../src/app/core/live.service');
  const state = signal('connected');
  let reconcile!: () => Promise<void>;
  const live = {state, stop:async()=>{},watch:async (_:unknown,__:unknown,fn:typeof reconcile)=>{ reconcile=fn; }};
  let response = of(cup(1,[game(1,{status:'Live',homeScore:1})]));
  const api = {listing:()=>of({...event,offerings:[]}),getTournament:()=>response};
  const injector = Injector.create({providers:[{provide:ApiService,useValue:api},{provide:LiveService,useValue:live}]});
  const store = runInInjectionContext(injector,()=>new TournamentStore());
  const stop = store.follow('example');
  try {
    await new Promise(resolve=>setImmediate(resolve));
    assert.equal(store.updateStatus(),'active');
    const last = store.lastUpdated();
    assert.ok(last);
    Object.assign(navigator,{onLine:false});
    win.dispatchEvent(new Event('offline'));
    assert.equal(store.updateStatus(),'lost');
    state.set('connecting');
    assert.equal(store.updateStatus(),'lost');
    response = throwError(()=>({status:503}));
    Object.assign(navigator,{onLine:true});
    win.dispatchEvent(new Event('online'));
    assert.equal(store.updateStatus(),'reconnecting');
    await new Promise(resolve=>setImmediate(resolve));
    state.set('disconnected');
    assert.equal(store.updateStatus(),'lost');
    state.set('connected');
    assert.equal(store.updateStatus(),'awaiting');
    assert.equal(store.lastUpdated(),last);
    assert.equal(store.detail()?.matches[0].homeScore,1);
    const delayed = new Subject<TournamentDetail>();
    response = delayed;
    const inflight = reconcile();
    await new Promise(resolve=>setImmediate(resolve));
    await reconcile();
    delayed.next(cup(1,[game(1,{homeScore:2})]));
    await inflight;
    assert.equal(store.updateStatus(),'awaiting');
    assert.equal(store.detail()?.matches[0].homeScore,1);
    response = of(cup(1,[game(1,{status:'Live',homeScore:3})]));
    await reconcile();
    assert.equal(store.updateStatus(),'active');
    assert.equal(store.detail()?.matches[0].homeScore,3);
    response = throwError(()=>({status:404}));
    await reconcile();
    assert.equal(store.detail(),null);
    assert.equal(store.lastUpdated(),null);
  } finally {
    stop();
    injector.destroy();
  }
});

test('only approved environment origins and a positive persisted ID form QR links', () => {
  for (const host of ['https://staging.ligacupfodbold.dk','https://ligacupfodbold.dk']) {
    assert.equal(publicLink(host,83),host+'/t/83');
    for (const suffix of ['/', '/preview/x','/admin', '?token=password','#fragment','.example.test'])
      assert.throws(() => publicLink(host+suffix,83));
    for (const id of [-2, 0, 0.1, NaN, 2147483648]) assert.throws(() => publicLink(host,id));
  }
  for (const url of ['http://localhost:4200','https://user:pw@ligacupfodbold.dk','javascript:alert(1)','http://ligacupfodbold.dk'])
    assert.throws(() => publicLink(url, 1));
  assert.equal(publicLink('http://127.0.0.1:4200', 2, true),'http://127.0.0.1:4200/t/2');
});

test('same names in different competitions stay separate and missing sports are not inferred', () => {
  assert.deepEqual(cups.map(c => c.label), ['U9','U11']);
  assert.deepEqual(competitions(event,a,[]).map(c => c.label),['U9']);
  assert.deepEqual(filterSchedule(games,105,'','','').map(g => g.label),['U11']);
  assert.equal(fixtures(event,cups.slice(0,1)).length,4);
});

test('chronological days include simultaneous, paused, missing and completed fixtures', () => {
  assert.deepEqual(games.map(g => g.match.id),[1,2,5,6,3,4]);
  assert.deepEqual(games.filter(g => active(g.match)).map(g => g.match.id),[2,5,6]);
  assert.equal(filterSchedule(games,103, games[0].pitch,'Finished','2026-03-29').length,1);
  assert.equal(filterSchedule(games,103, games[0].pitch,'Scheduled','2026-03-29').length,0);
  for (const status of ['Scheduled','Postponed','Abandoned','Finished'] as const)
    assert.equal(active(game(9,{status})),false);
});

test('pitch identity includes venue and only configured metadata is shown', () => {
  const pitches = pitchList(event,games);
  assert.equal(pitches.length,3);
  assert.equal(pitches[0].pitch?.surface,'NaturalGrass');
  assert.equal(pitches[2].venue,'South');
  assert.equal(pitches[2].pitch,undefined);
  assert.equal(games.at(-1)!.pitch,'');
  assert.deepEqual(pitchList({} as Listing,[]),[]);
});

test('32-team bracket joins only explicit winner tokens and separates the loser play-off', () => {
  const matches: Match[] = [];
  let previous: Match[] = [];
  for (const stage of ['RoundOf32','RoundOf16','QuarterFinal','SemiFinal','Final'] as const) {
    const current: Match[] = [];
    for (let i=0; i<(previous.length ? previous.length/2 : 16); i++) {
      const id = matches.length+1;
      const m = game(id,{stage,round:id,tie:'T'+id,homeTeamId:null,awayTeamId:null,
        homeSource:previous.length ? 'Winner '+previous[i*2].tie : null,
        awaySource:previous.length ? 'Winner '+previous[i*2+1].tie : null});
      current.push(m);
      matches.push(m);
    }
    previous = current;
  }
  matches.push(game(32,{stage:'ThirdPlacePlayOff',homeSource:'Loser T29',awaySource:'Loser T30'}));
  const bracket = fixtures(event,competitions(event,cup(1,matches),[]));
  assert.deepEqual(rounds(bracket).map(r=>r.connects),[true,true,true,true,false,false]);
  matches[16].homeSource = 'Manual';
  assert.equal(rounds(bracket)[0].connects,false);
});

test('a live score updates the schedule, tables and advanced knockout participants together', async () => {
  globalThis.window = {location:{hostname:'localhost'}} as Window & typeof globalThis;
  const { mergeUpdate } = await import('../src/app/core/tournament.store');
  const final = game(11,{stage:'Final',homeTeamId:null});
  const old = cup(1,[game(10),final]);
  const advanced = {...final,homeTeamId:10};
  const update = { slug:'cup', match:game(10,{homeScore:1,status:'Finished'}),
    bracket:[{stage:final.stage,stageName:'Final',match:advanced}], tables:[{groupName:'A',groupId:2,rows:[]}],topScorers:[]};
  const result = mergeUpdate(old,update);
  assert.equal(result.matches[1].homeTeamId,10);
  assert.equal(result.matches[0].homeScore,1);
  assert.equal(result.tables,update.tables);
  assert.equal(old.matches[1].homeTeamId,null);
  assert.equal(mergeUpdate(result,update).matches.length,2);
});

test('both password-gate paths preserve only a stable tournament path', async () => {
  const { stagingLogin } = await import('../src/app/core/account-link');
  const { readFile } = await import('node:fs/promises');
  const { runInNewContext } = await import('node:vm');
  const template = await readFile('../scripts/release/staging-login.aspx','utf8');
  const script = template.slice(template.indexOf('function destination()'), template.indexOf('const resume ='));
  for (const path of ['/t/42', '/t/0', '/t/12345678910', '//other.test', '/admin', '/preview/x', '/t/1/../admin', '/t/2?token=3']) {
    const location = {pathname:path, hash:'#ignore', search:'?ReturnUrl='+encodeURIComponent(path)};
    Object.assign(globalThis, {location});
    const expected = path === '/t/42' ? path : null;
    assert.equal(new URL(stagingLogin(),'https://staging.ligacupfodbold.dk').searchParams.get('ReturnUrl'),expected);
    assert.equal(runInNewContext(script+';destination()',{location:{...location,origin:'https://staging.ligacupfodbold.dk'},URL,URLSearchParams}),expected);
  }
});

test('staging reauthentication keeps the local destination in a fragment and rejects untrusted routes', async () => {
  const { readFile } = await import('node:fs/promises');
  const { runInNewContext } = await import('node:vm');
  const template = await readFile('../scripts/release/staging-login.aspx','utf8');
  const script = template.slice(template.indexOf('function destination()'), template.indexOf('const resume ='));
  const check = (path:string) => runInNewContext(script+';destination()', {URL, URLSearchParams,
    location:{origin:'https://staging.ligacupfodbold.dk',search:'',hash:'#resume='+encodeURIComponent(path)}});
  for (const path of ['/', '/t/42?category=2#fixtures', '/account?view=teams', '/admin/tournaments/summer',
    '/match-day/matches', '/staevner/oversigt', '/spring/matches/2', '/match-day/invitation#'+'B'.repeat(64)+'.en',
    '/checkout/recover#LC-ABCD-EFGH.'+'A'.repeat(64)]) assert.equal(check(path),path);
  for (const path of ['https://other.test','//other.test','/\\\\other.test','/%2fother.test','/t/9/../admin',
    '/t/42?token=3','/staging-login.aspx','/match-day/invitation#short','/checkout/recover#bad'])
    assert.equal(check(path),null);
});
