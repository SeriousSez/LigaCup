import { test, type TestContext } from 'node:test';
import assert from 'node:assert/strict';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { Subject, of, throwError, type Observable } from 'rxjs';

const settle = () => new Promise(resolve => setImmediate(resolve));
const goal = {event:'Goal',home:true};

async function setup(t:TestContext) {
  let expire!:()=>void;
  let arm!:()=>void;
  const storage=new Map<string,string>();
  const win={location:{hostname:'localhost'},scrollTo(){},setInterval:()=>undefined,
    setTimeout:(callback:()=>void,ms:number)=>{
      if(ms===450)arm=callback;
      else {assert.equal(ms,2200);expire=callback;}
    }};
  Object.assign(globalThis,{window:win, document:{hidden:false}, localStorage:{
    getItem:(k:string)=>storage.get(k),setItem:(k:string,v:string)=>storage.set(k,v),removeItem:(k:string)=>storage.delete(k)
  }});
  Object.defineProperty(navigator,'onLine',{configurable:true,value:true});
  const {Day}=await import('../src/app/pages/day/day');
  const {LiveService}=await import('../src/app/core/live.service');
  const {AuthService}=await import('../src/app/core/auth.service');
  const {I18nService}=await import('../src/app/core/i18n/i18n.service');
  const language=signal('da'), state=signal('connected');
  const route=convertToParamMap({cup:1,match:7});
  const params=new Subject<typeof route>();
  const match={id:7,home:'Æbleby',away:'Fjord',homeScore:1,awayScore:0,revision:'a',status:'Live',
    stage:'Group',clock:{period:1,elapsedSeconds:7499,isRunning:true}};
  const data={matches:[match],id:1};
  const cups=[{id:1,assigned:true}];
  const writes:{body:unknown;key:string;response:Subject<{revision:string}>}[]=[];
  let failRead=false;
  const http={
    get:(url:string):Observable<unknown>=>failRead?throwError(()=>new HttpErrorResponse({status:503}))
      :of(structuredClone(url.endsWith('/1')?data:{cups,participant:false})),
    post:(_:string,body:unknown,options:{headers:Record<string,string>})=>{
      const response=new Subject<{revision:string}>();
      writes.push({body,key:options.headers['Idempotency-Key'],response});
      return response;
    }
  };
  const injector=Injector.create({providers:[
    {provide:HttpClient,useValue:http},
    {provide:Router,useValue:{navigate(){}}},
    {provide:ActivatedRoute,useValue:{queryParamMap:params,snapshot:{queryParamMap:route}}},
    {provide:AuthService,useValue:{user:()=>({username:'fixture'}),setDuties:()=>{}}},
    {provide:I18nService,useValue:{language}},
    {provide:LiveService,useValue:{state,watch:async()=>{}}}
  ]});
  t.after(()=>injector.destroy());
  const day=runInInjectionContext(injector,()=>new Day());
  params.next(route);
  await settle();
  assert.equal(day.sync(),'Opdateret');
  return {day,match,state,writes,params,cups,language,http,data,arm:()=>arm(),expire:()=>expire(),failReads:()=>failRead=true};
}

test('match statistics use the selected pitch and keep saved live and finished filter IDs',async t=>{
  const {day, language}=await setup(t);
  const sheet=day.sheet()!;
  const games=sheet.matches[0];
  const states=['Live','Paused','HalfTime','Scheduled','Finished','Postponed','Abandoned'] as const;
  day.sheet.set({...sheet,matches:states.map((status,id)=>({...games,id:id+1,status,pitch:id===1?'N:2':'N:1'}))});
  const counts=()=>day.filters().map(f=>[f.id,f.games.length]);
  assert.deepEqual(counts(),[[0,7],[1,3],[3,1],[2,1]]);
  day.pos.set({cup:1,match:0,pitch:'N:1',filter:1});
  assert.deepEqual(counts(),[[0,6],[1,2],[3,1],[2,1]]);
  assert.deepEqual(day.visible().map(g=>g.status),['Live','HalfTime']);
  day.pos.update(p=>({...p,filter:2}));
  assert.deepEqual(day.visible().map(g=>g.status),['Finished']);
  language.set('en');
  assert.equal(day.filters()[2].label,'Upcoming');
  day.pos.update(p=>({...p,filter:3,pitch:'N:2'}));
  assert.deepEqual(day.visible(),[]);
  day.sheet.set(null);
  assert.deepEqual(counts(),[[0,0],[1,0],[3,0],[2,0]]);
});

test('one goal waits for a matching authoritative snapshot, announces briefly and never replays on return',async t=>{
  const {day,match,writes,expire,params,language}=await setup(t);
  assert.equal(day.clock(),'124:59');
  day.play('event',goal);
  day.play('event',goal);
  assert.equal(writes.length,1);
  assert.equal(day.sync(),'Gemmer…');
  assert.equal(day.saved(),null);
  assert.equal(day.current()?.homeScore,1);
  Object.assign(match,{revision:'b',homeScore:2});
  writes[0].response.next({revision:'b'});
  await settle();
  assert.equal(day.current()?.homeScore,2);
  assert.equal(day.sync(),'Gemt');
  assert.equal(day.saved()?.goalHome,true);
  language.set('en');
  assert.equal(day.sync(),'Saved');
  day.play('event',goal);
  assert.equal(writes.length,1);
  expire();
  assert.equal(day.sync(),'Up to date');
  params.next(convertToParamMap({cup:1}));
  params.next(convertToParamMap({cup:1,match:7}));
  assert.equal(day.saved(),null);
});

test('stale or superseding snapshots cannot draw a success highlight',async t=>{
  const {day,match,writes,failReads}=await setup(t);
  day.play('event',goal);
  Object.assign(match,{revision:'c',homeScore:3});
  writes[0].response.next({revision:'b'});
  await settle();
  assert.equal(day.current()?.homeScore,3);
  assert.equal(day.saved(),null);
  day.play('correct',{homeScore:4,awayScore:0});
  failReads();
  writes[1].response.next({revision:'d'});
  await settle();
  assert.equal(day.current()?.homeScore,3);
  assert.equal(day.sync(),'Forbinder igen');
  assert.equal(day.blocked(),true);
});

test('a later personal invalidation can win the refresh without losing the goal receipt',async t=>{
  const {day,match,writes,http,data}=await setup(t);
  const reads=[new Subject<typeof data>(),new Subject<typeof data>()];
  const initial=http.get;
  let index=0;
  http.get=url=>url.endsWith('/1')?reads[index++]:initial(url);
  day.play('event',goal);
  writes[0].response.next({revision:'b'});
  await settle();
  const newer=day.refresh(true);
  await settle();
  reads[0].next(data);
  await settle();
  assert.equal(day.saved(),null);
  Object.assign(match,{revision:'b',homeScore:2});
  reads[1].next(data);
  await newer;
  assert.equal(day.saved()?.goalHome,true);
});

test('offline and reconnect block edits, new commands and stale successes',async t=>{
  const {day,match,writes,state,language}=await setup(t);
  day.play('correct',{homeScore:2,awayScore:0});
  Object.assign(match,{revision:'b',homeScore:2});
  writes[0].response.next({revision:'b'});
  await settle();
  assert.equal(day.sync(),'Gemt');
  assert.equal(day.saved()?.goalHome,undefined);
  day.lost();
  assert.equal(day.sync(),'Afventer forbindelse');
  assert.equal(day.saved(),null);
  day.edit('finish',day.current()!);
  assert.equal(day.mode(),'');
  language.set('en');
  assert.equal(day.sync(),'Waiting for connection');
  day.play('pause');
  state.set('connecting');
  day.wake();
  await settle();
  assert.equal(day.sync(),'Reconnecting');
  day.play('event',goal);
  assert.equal(writes.length,1);
  assert.equal(day.pending(),null);
  state.set('connected');
  assert.equal(day.sync(),'Up to date');
});

for(const committed of [false,true])test('interrupted goal, server committed = '+committed,async t=>{
  const {day,match,writes,language}=await setup(t);
  day.play('event',goal);
  if(committed)Object.assign(match,{revision:'b',homeScore:2});
  writes[0].response.error(new HttpErrorResponse({status:0}));
  await settle();
  assert.equal(day.sync(),'Ikke bekræftet');
  assert.equal(day.current()?.homeScore,committed?2:1);
  const pending=day.pending()!;
  day.lost();
  language.set('en');
  assert.equal(day.sync(),'Unconfirmed');
  await day.submit(pending);
  day.wake();
  await settle();
  day.play('pause');
  assert.equal(writes.length,1);
  const retry=day.submit(pending);
  assert.equal(day.sync(),'Saving…');
  assert.equal(writes[1].key,writes[0].key);
  assert.deepEqual(writes[1].body,writes[0].body);
  Object.assign(match,{revision:'b',homeScore:2});
  writes[1].response.next({revision:'b'});
  await retry;
  assert.equal(day.sync(),'Saved');
  assert.equal(day.saved()?.goalHome,undefined);
  assert.equal(day.pending(),null);
  await day.submit(pending);
  assert.equal(writes.length,2);
});

for(const status of [400,409])test('rejected goal '+status+' shows only the authoritative score and a localised failure',async t=>{
  const {day,match,writes,language}=await setup(t);
  day.play('event',goal);
  if(status===409)Object.assign(match,{revision:'other',awayScore:1});
  writes[0].response.error(new HttpErrorResponse({status}));
  await settle();
  assert.equal(day.saved(),null);
  assert.equal(day.sync(),'Kunne ikke gemme');
  assert.equal(day.problem(),status===409?'conflict':'failed');
  assert.equal(day.current()?.homeScore,1);
  assert.equal(day.current()?.awayScore,match.awayScore);
  assert.equal(day.blocked(),false);
  language.set('en');
  assert.equal(day.sync(),'Could not save');
  assert.match(day.problemText(),/score/);
});

test('assignment removal during recovery clears the pending command and points to the organizer',async t=>{
  const {day,writes,cups}=await setup(t);
  day.play('event',goal);
  writes[0].response.error(new HttpErrorResponse({status:0}));
  await settle();
  cups.length=0;
  await day.refresh(true);
  assert.equal(day.current(),undefined);
  assert.equal(day.pending(),null);
  assert.match(day.problemText(),/arrangøren/);
});

test('a second finish tap cannot confirm, then a group draw can be saved without penalties',async t=>{
  const {day,match,writes,arm}=await setup(t);
  match.awayScore=1;
  await day.refresh();
  day.edit('finish',day.current()!);
  day.confirm();
  assert.equal(writes.length,0);
  arm();
  assert.equal(day.canConfirm(),true);
  day.confirm();
  assert.deepEqual(writes[0].body,{action:'finish',revision:'a'});
  Object.assign(match,{status:'Finished',revision:'final'});
  writes[0].response.next({revision:'final'});
  await settle();
  assert.equal(day.sync(),'Gemt');
});

test('a tied knockout requires unequal nonnegative shootout scores and a current review',async t=>{
  const {day,match,writes,arm}=await setup(t);
  Object.assign(match,{stage:'Final',awayScore:1});
  await day.refresh();
  day.edit('finish',day.current()!);
  arm();
  for(const [a,b] of [[3,3],[2,-1],[0.5,2],[null,1]]){
    day.scoreA=a;day.scoreB=b;
    day.confirm();
    assert.equal(writes.length,0);
  }
  day.scoreA=4;day.scoreB=3;
  assert.equal(day.canConfirm(),true);
  match.revision='new';
  await day.refresh();
  day.confirm();
  assert.equal(writes.length,0);
  assert.equal(day.mode(),'');
  assert.equal(day.problem(),'conflict');
});

test('only scoring events highlight a side, including the opponent for an own goal',async t=>{
  for(const [event,side] of [['PenaltyGoal',false],['OwnGoal',true],['PenaltyMissed',undefined]] as const){
    const {day,match,writes}=await setup(t);
    day.play('event',{event,home:false});
    if(side===true)match.homeScore++;
    if(side===false)match.awayScore++;
    match.revision='event';
    writes[0].response.next({revision:'event'});
    await settle();
    assert.equal(day.saved()?.goalHome,side);
  }
});
