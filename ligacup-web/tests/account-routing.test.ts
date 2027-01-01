import assert from 'node:assert/strict';
import test from 'node:test';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injector, runInInjectionContext } from '@angular/core';
import { Router } from '@angular/router';
import { of, Subject, throwError } from 'rxjs';
import { loginDestination } from '../src/app/core/login-destination';

globalThis.window = { location: { hostname:'localhost' } } as any;
const stored = new Map<string,string>();
globalThis.localStorage = globalThis.sessionStorage = {
  getItem:(key:string)=>stored.get(key)??null,
  setItem:(key:string,value:string)=>stored.set(key,value),
  removeItem:(key:string)=>stored.delete(key),
} as any;
const { AuthService } = await import('../src/app/core/auth.service');
const { adminGuard } = await import('../src/app/core/admin.guard');
const { Accounts, displayName } = await import('../src/app/core/accounts');
const { I18nService } = await import('../src/app/core/i18n/i18n.service');

function setup(role='Viewer') {
  stored.clear();
  const session={username:'test',role,token:'original',refreshToken:'old',expiresUtc:new Date(0).toISOString()};
  stored.set('ligacup.auth',JSON.stringify(session));
  const context = new Subject<any[]>();
  const http:any = {get:()=>context};
  const injector=Injector.create({providers:[AuthService,Accounts,{provide:HttpClient,useValue:http},
    {provide:I18nService,useValue:{language:()=>'en'}},
    {provide:Router,useValue:{createUrlTree:([path]:string[],options:any)=>({path, ...options})}}]});
  const auth=injector.get(AuthService);
  const admin=()=>runInInjectionContext(injector,()=>adminGuard({} as any,{url:'/admin'} as any));
  return {auth,admin,context,session,http,injector};
}

test('a late appearance response cannot overwrite a rotated session or revive a logout', () => {
  const {auth, session} = setup();
  const choice = {mode:'dark',theme:'crimson'} as const;
  auth.cacheAppearance('another', choice);
  assert.equal(auth.user()?.appearance, undefined);
  const rotated = JSON.stringify({...session, refreshToken:'new'});
  stored.set('ligacup.auth', rotated);
  auth.cacheAppearance('test', choice);
  assert.equal(stored.get('ligacup.auth'), rotated);
  auth.forget();
  auth.cacheAppearance('test', choice);
  assert.equal(stored.has('ligacup.auth'), false);
});

test('ordinary login and direct admin navigation wait for active permissions, never for a team',async()=>{
  for(const role of ['participant','Viewer','TournamentManager','Administrator','Owner','platform']){
    const {auth,context,admin}=setup(role==='platform'?'Admin':'Viewer');
    let finished=false;
    const result=Promise.resolve(admin()).finally(()=>finished=true);
    await Promise.resolve();
    assert.equal(finished,false);
    context.next(role==='platform'||role==='participant'?[]:[{id:1,role,isWebsite:true}]);
    const authorized=!['participant','Viewer'].includes(role);
    assert.deepEqual(await result,authorized?true:{path:'/account'});
    const access = auth.destinations();
    assert.equal(loginDestination(null,access),authorized?'/admin':'/account');
    assert.equal(loginDestination('/account?view=settings',access),'/account?view=settings');
    assert.equal(loginDestination('/admin/org/tournaments',access),authorized?'/admin/org/tournaments':'/account');
    if(role==='Viewer')assert.equal(loginDestination('/preview/cup',access),'/preview/cup');
  }
});

test('a scoped grant outside the website does not make administration the default or allow creation',async()=>{
  const {auth,context,admin}=setup();
  const explicit=admin();
  context.next([{id:9,role:'Owner',isWebsite:false,canCreateTournament:false}]);
  assert.equal(await explicit,true);
  assert.equal(loginDestination(null,auth.destinations()),'/account');
  assert.equal(loginDestination('/admin/org/tournaments',auth.destinations()),'/admin/org/tournaments');
  assert.equal(auth.canCreateTournament(),false);
  auth.setDuties({cups:[{assigned:true}],participant:true});
  assert.equal(loginDestination(null,auth.destinations()),'/match-day/matches');
});

test('failed or expired authorization cannot enter the administration shell',async()=>{
  const {auth,admin,context}=setup('Admin');
  const pending=admin();
  context.error(new HttpErrorResponse({status:503}));
  const login={path:'/login',queryParams:{returnUrl:'/admin'}};
  assert.deepEqual(await pending,login);
  assert.equal(auth.contextFailed(),true);
  auth.forget();
  assert.deepEqual(await admin(),login);
});

test('return paths preserve category and reject unsafe or recursive navigation',()=>{
  for(const allowed of [true,false]){
    const access={administration:allowed,internal:allowed,preview:allowed,assigned:false,matches:false};
    for (const target of ['/liga-cup/registration?category=63','/vinterstævne/registration?category=2',
      '/vinterst%C3%A6vne/registration?category=2','/account?view=registrations&filter=Waiting',
      '/checkout/LC-ABCD-EFGH']) assert.equal(loginDestination(target,access),target);
    for(const url of ['//example.org','https://example.org','/\\example.org','/%5Cexample.org','/%252Fevil',
      '/login?returnUrl=/login','/login','/account/reset#token','/account/verify','/../admin','/a//b','/(x:admin)',
      '/%61dmin','/match-day/invitation?token=proof','/admin/%2e%2e/account','/foo/%FF','/preview/a%2Fb',
      '/admin%2ftournaments','/foo?x=%0d%0a','/foo?x=%','/foo?x=%255c','/signup']){
      assert.equal(loginDestination(url,access),allowed?'/admin':'/account',url);
    }
  }
});

test('availability errors are retryable, independent of permissions and explicit disablement',async()=>{
  const {http,injector,auth}=setup();
  http.get=()=>throwError(()=>new HttpErrorResponse({status:503}));
  const accounts=injector.get(Accounts);
  await accounts.ready;
  assert.equal(accounts.availability(),'error');
  assert.equal(auth.canAdminister(),false);
  http.get=()=>of({enabled:false});
  await accounts.retry();
  assert.equal(accounts.availability(),'disabled');
  http.get=()=>of({enabled:true,staging:true});
  await accounts.retry();
  assert.ok(accounts.enabled() && accounts.staging());
  assert.equal(accounts.guestRecovery(),false);
  http.get=()=>of({enabled:true,staging:true,guestRecovery:true});
  await accounts.retry();
  assert.equal(accounts.guestRecovery(),false);
  http.get=()=>of({enabled:true,guestRecovery:true});
  await accounts.retry();
  assert.equal(accounts.guestRecovery(),true);
});

test('a shared refresh rotates once, preserves sessions on outage and clears a rejected credential',async()=>{
  const {auth,http,session}=setup();
  const calls:string[]=[];
  http.post=(_:string,body:any)=>{calls.push(body.refreshToken);return of({...session,token:'fresh',refreshToken:'next'});};
  assert.deepEqual(await Promise.all([auth.validToken(),auth.validToken()]),['fresh','fresh']);
  assert.deepEqual(calls,['old']);
  http.post=()=>throwError(()=>new HttpErrorResponse({status:503}));
  await assert.rejects(auth.refresh());
  assert.equal(auth.user()?.refreshToken,'next');
  http.post=()=>throwError(()=>new HttpErrorResponse({status:401}));
  assert.equal(await auth.refresh(),null);
  assert.equal(auth.expired(),true);
  assert.equal(auth.isLoggedIn(),false);
  assert.equal(stored.has('ligacup.auth'),false);
});

test('late responses cannot repopulate permissions or tokens after an identity switch',async()=>{
  const {auth,http,context,session}=setup();
  const refresh=new Subject<any>();
  http.post=(url:string)=>url.endsWith('refresh')?refresh:of({...session,username:'other',refreshToken:'other'});
  const permissions=auth.loadOrganizations(), rotation=auth.refresh();
  auth.forget();
  auth.login('other','test').subscribe();
  context.next([{id:9,role:'Owner'}]);
  refresh.next({...session,refreshToken:'late'});
  refresh.complete();
  assert.equal(await permissions,false);
  assert.equal(await rotation,null);
  assert.equal(auth.user()?.username,'other');
  assert.equal(auth.canAdminister(),false);
});

test('personal names precede email and generated identifiers are never the fallback',()=>{
  const username='lc-'+'a'.repeat(32);
  const profile={firstName:'Maja',lastName:'Lund',email:'coach@example.test',username,phone:'',verifiedUtc:null};
  assert.equal(displayName(profile,username,'Account'),'Maja Lund');
  assert.equal(displayName({...profile,firstName:'',lastName:''},username,'Account'),profile.email);
  assert.equal(displayName(null,username,'Account'),'Account');
  assert.equal(displayName(null,'review-owner','Account'),'review-owner');
});

test('active assignments outrank team membership, administration outranks assignments and explicit returns win',async()=>{
  const {auth,http}=setup();
  for(const participant of [true,false]){
    http.get=()=>of({cups:[{assigned:true}],participant});
    assert.ok(await auth.loadDuties());
    const access=auth.destinations();
    assert.equal(loginDestination(null,access),'/match-day/matches');
    assert.equal(loginDestination('/admin',access),'/match-day/matches');
    assert.equal(loginDestination('/match-day/invitation',access),'/match-day/matches');
    for (const target of ['/match-day/matches?cup=2&match=8&pitch=P:1','/spring/registration','/account?view=teams']){
      assert.equal(loginDestination(target,access),target);
      assert.equal(loginDestination(target,{...access,administration:true,internal:true}),target);
    }
    assert.equal(loginDestination(null,{...access,administration:true,internal:true}),'/admin');
  }
  auth.setDuties({cups:[],participant:true});
  assert.equal(loginDestination('/match-day/matches',auth.destinations()),'/account');
  assert.equal(auth.canAdminister(),false);
});

test('late duties do not reappear after logout or override a more recent match-day refresh',async()=>{
  const {auth,http}=setup();
  const response=new Subject<any>();
  http.get=()=>response;
  for(const change of [()=>auth.setDuties({cups:[],participant:true}),()=>auth.forget()]){
    const load=auth.loadDuties();
    change();
    response.next({cups:[{assigned:true}],participant:false});
    assert.equal(await load,false);
    assert.equal(auth.matchDay(),false);
    assert.equal(auth.assigned(),false);
  }
});
