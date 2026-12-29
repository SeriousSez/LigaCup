import { Confirmation } from '../src/app/shared/confirmation';
import '@angular/compiler';
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { ChangeDetectorRef, Injector, runInInjectionContext } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Location } from '@angular/common';
import { unitPrice, offeringSummary } from '../src/app/core/commercial';
import { emptyPlan, emptyVenue, venueLabel, minorUnits, moneyText } from '../src/app/core/organizer';
import { ActivatedRoute, Router } from '@angular/router';
import { Subject, of, throwError } from 'rxjs';
import { english, danish } from '../src/app/core/i18n/strings';

globalThis.window = { location: { hostname:'localhost' }, confirm:() => true } as any;
const values = new Map<string,string>();
const storage = { getItem:(k:string) => values.get(k) ?? null, setItem:(k:string,v:string) => values.set(k,v), removeItem:(k:string) => values.delete(k) };
globalThis.localStorage = storage as any;
globalThis.sessionStorage = storage as any;
const { AuthService } = await import('../src/app/core/auth.service');
const { ApiService } = await import('../src/app/core/api.service');
const { I18nService } = await import('../src/app/core/i18n/i18n.service');
const { CreateTournament } = await import('../src/app/pages/admin/create-tournament');
const { workspaceRoutes } = await import('../src/app/pages/admin/workspace.routes');

test('address-only venues and mixed fee units stay unambiguous in both languages', () => {
  const v=emptyVenue().details;
  Object.assign(v,{street:'Parkvej 8',postalCode:'8000',city:'Aarhus'});
  assert.equal(venueLabel(v),'Parkvej 8, 8000 Aarhus, Danmark');
  v.name='Club Park';
  assert.equal(venueLabel(v),'Club Park');
  const player={feeMinor:5001,currency:'DKK',pricingModel:'PerPlayer' as const,availability:'Open'};
  const team={...player,pricingModel:'PerTeam' as const};
  assert.match(unitPrice(player,'da-DK'),/50,01.*pr. spiller/);
  assert.match(unitPrice(team,'en-GB'),/50\.01.*per team/);
  assert.equal(unitPrice({...player,pricingModel:'Free',feeMinor:0},'da-DK'),'Gratis');
  assert.equal(offeringSummary([player,team] as any,'en-GB',{feeFrom:'From',categoryPrices:'Varies'}).price,'Varies');
  assert.equal(minorUnits('21474836,47','DKK'),2147483647);
  assert.equal(minorUnits('21474836,48','DKK'),null);
});

test('planner validates, guards duplicate submissions, preserves edits on conflict and resumes the saved event', async () => {
  const acknowledgement = new Subject<any>();
  const writes: any[] = [], paths:string[]=[];
  const params={get:()=>null};
  const injector=Injector.create({providers:[
    {provide:Confirmation,useValue:{ask:()=>true}},{provide:I18nService,useValue:{t:()=>english,language:()=>'en'}},
    {provide:ApiService,useValue:{}},{provide:AuthService,useValue:{user:()=>({username:"tester"}),organization:()=>({id:9})}},{provide:Router,useValue:{}},
    {provide:ActivatedRoute,useValue:{snapshot:{paramMap:params,queryParamMap:params},queryParamMap:of(params)}},
    {provide:ChangeDetectorRef,useValue:{markForCheck:()=>{}}},{provide:Location,useValue:{replaceState:(p:string)=>paths.push(p)}},
    {provide:HttpClient,useValue:{get:()=>of([]),post:(_:string,body:unknown)=>{writes.push(body);return acknowledgement;}}}
  ]});
  const page=runInInjectionContext(injector,()=>new CreateTournament());
  await new Promise(resolve=>setTimeout(resolve,0));
  assert.equal(await page.save(),false);
  assert.equal(writes.length,0);
  page.d.planning.name='Fjord Cup';await page.go(3);page.model('default','PerTeam');page.amount('default','150');
  const pending=page.save();
  assert.equal(await page.save(),false);assert.equal(await page.canDeactivate(),false);
  assert.equal(writes.length,1);assert.equal(writes[0].defaultFeeMinor,15000);
  const state={...page.d,preview:{id:42,slug:'fjord-cup'},version:1};
  acknowledgement.next(state);assert.equal(await pending,true);
  assert.deepEqual(paths,['/admin/org/plan/fjord-cup']);assert.equal(page.dirty(),false);
  page.d.planning.name='Revised';const conflict=page.save();
  acknowledgement.error(new HttpErrorResponse({status:409}));
  assert.equal(await conflict,false);assert.equal(page.dirty(),true);assert.equal(page.error(),english.commercial.conflict);
});

test('organizer amounts round-trip decimal comma and point without changing the commercial integer',()=>{
  for(const currency of ['DKK','EUR','SEK']){
    for(const text of ['150,05','150.05'])assert.equal(minorUnits(text,currency),15005);
    assert.equal(minorUnits('150',currency),15000);
    assert.equal(moneyText(15005,currency,true),'150,05');assert.equal(moneyText(15005,currency,false),'150.05');
    for(const invalid of ['1.001','-1','1e2','21474836.48',''])assert.equal(minorUnits(invalid,currency),null);
  }
});

test('out-of-order context replies and transient network loss cannot replace the selected workspace', async () => {
  values.clear();
  values.set('ligacup.auth',JSON.stringify({ username:'synthetic',refreshToken:'local' }));
  const first = new Subject<any[]>();
  const current = [{id:9,role:'Owner',name:'Current',revision:'o2'}];
  let response:any = first;
  const injector = Injector.create({ providers:[AuthService,{provide:Router,useValue:{}},{provide:HttpClient,useValue:{get:() => response}}] });
  const auth = injector.get(AuthService);
  const stale = auth.loadOrganizations();
  response = of(current);
  assert.equal(await auth.loadOrganizations(),true);
  first.next([{...current[0],id:5}]);
  assert.equal(await stale,false);
  assert.equal(auth.organization()?.id,9);
  response = throwError(() => new HttpErrorResponse({status:503}));
  assert.equal(await auth.loadOrganizations(true),false);
  assert.equal(auth.organization()?.id,9);
  response = of([]);
  await auth.loadOrganizations(true);
  assert.equal(auth.organization(),null);
});

test('legacy destinations retain the slug and nested routes load each real management page', () => {
  const pages = workspaceRoutes[0].children!;
  assert.equal(pages.find(r => r.path === ':slug')?.redirectTo,'tournaments/:slug');
  assert.equal(pages.find(r => r.path === ':slug/live')?.redirectTo,'tournaments/:slug/live');
  assert.equal(pages.find(r => r.path === 'users')?.redirectTo,'platform/accounts');
  const cup = pages.find(r => r.path === 'tournaments/:slug')!;
  assert.ok(cup.canActivate?.length && cup.canActivateChild?.length && cup.canDeactivate?.length);
  assert.deepEqual(cup.children!.filter(r => r.loadComponent).map(r => r.path),['','registrations/new','registrations','commercial','settings','teams','groups','schedule','rules','parking','helpers','live']);
  assert.deepEqual(Object.keys(danish.workspace).sort(),Object.keys(english.workspace).sort());
});

test('saving one membership preserves unrelated rows, revision and add-account draft', async () => {
  const { OrganizationPanel } = await import('../src/app/pages/admin/organization-panel');
  const org = { id: 8, role: 'Owner' };
  const rows = ['one','two'].map(username => ({ username, role:'Viewer', isActive:true, revision:'r1' }));
  const injector = Injector.create({providers:[
    {provide:HttpClient, useValue:{get:() => of(structuredClone(rows)), put:() => of(null)}},
    {provide:AuthService, useValue:{organization:() => org,loadOrganizations:async () => true}},
    { provide: Confirmation, useValue: { ask: (message: string) => window.confirm(message) } },
    {provide:I18nService, useValue:{t:() => english}},
  ]});
  const editor = runInInjectionContext(injector, () => new OrganizationPanel()) as any;
  editor.organization = org;
  await editor.load();
  editor.members()[0].role = 'TournamentManager';
  editor.addition.username = 'pending';
  rows[0].revision = 'r2';
  await editor.save(editor.members()[1]);
  assert.equal(editor.members()[0].role, 'TournamentManager');
  assert.equal(editor.members()[0].revision, 'r1');
  assert.equal(editor.addition.username, 'pending');
  assert.equal(editor.dirty(), true);
});
