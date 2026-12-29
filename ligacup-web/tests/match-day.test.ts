import { test } from 'node:test';
import assert from 'node:assert/strict';
import { publicLink } from '../src/app/core/public-link';
import { active, competitions, filterSchedule, fixtures, pitchList, rounds } from '../src/app/pages/tournament/match-day';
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
  const script = template.split('const path = ')[1].split('if (location.hash)')[0];
  for (const path of ['/t/42', '/t/0', '/t/12345678910', '//other.test', '/admin', '/preview/x', '/t/1/../admin', '/t/2?token=3']) {
    const location = {pathname:path, hash:'#ignore', search:'?ReturnUrl='+encodeURIComponent(path)};
    Object.assign(globalThis, {location});
    const expected = path === '/t/42' ? path : null;
    assert.equal(new URL(stagingLogin(),'https://staging.ligacupfodbold.dk').searchParams.get('ReturnUrl'),expected);
    assert.equal(runInNewContext('const path = '+script+';action',{location,URLSearchParams}),expected);
  }
});
