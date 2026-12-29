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

test('ordinary login and direct admin navigation wait for active permissions, never for a team',async()=>{
  for(const role of ['participant','Viewer','TournamentManager','Administrator','Owner','platform']){
    const {auth,context,admin}=setup(role==='platform'?'Admin':'Viewer');
    let finished=false;
    const result=Promise.resolve(admin()).finally(()=>finished=true);
    await Promise.resolve();
    assert.equal(finished,false);
    context.next(role==='platform'||role==='participant'?[]:[{id:1,role}]);
    const authorized=role!=='participant';
    assert.deepEqual(await result,authorized?true:{path:'/account'});
    assert.equal(loginDestination(null,auth.canAdminister()),authorized?'/admin':'/account');
    assert.equal(loginDestination('/account?view=settings',auth.canAdminister()),'/account?view=settings');
    assert.equal(loginDestination('/admin/org/tournaments',auth.canAdminister()),authorized?'/admin/org/tournaments':'/account');
  }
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
  const category='/liga-cup/registration?category=63';
  for(const allowed of [true,false]){
    assert.equal(loginDestination(category,allowed),category);
    for(const url of ['//example.org','https://example.org','/\\example.org','/%5Cexample.org','/%252Fevil',
      '/login?returnUrl=/login','/login','/account/reset#token','/account/verify','/../admin','/a//b','/(x:admin)',
      '/admin%2ftournaments','/foo?x=%0d%0a','/foo?x=%','/foo?x=%255c','/signup']){
      assert.equal(loginDestination(url,allowed),allowed?'/admin':'/account',url);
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

test('match assignments are independent of participant and organizer fallback routes',()=>{
  assert.equal(loginDestination(null,false,true),'/match-day/matches');
  assert.equal(loginDestination('/admin',false,true),'/match-day/matches');
  assert.equal(loginDestination('/match-day/invitation',false,true),'/match-day/matches');
  assert.equal(loginDestination('/match-day/matches?cup=2&match=8',false,true),'/match-day/matches?cup=2&match=8');
  assert.equal(loginDestination('/spring/registration',false,true),'/spring/registration');
  assert.equal(loginDestination(null,true,true),'/admin');
});
