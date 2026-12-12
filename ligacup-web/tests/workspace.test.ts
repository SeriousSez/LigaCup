import { Confirmation } from '../src/app/shared/confirmation';
import '@angular/compiler';
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { Injector, runInInjectionContext } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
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

test('creation validates before sending, blocks repeat submits and navigates to the returned slug', async () => {
  const acknowledgement = new Subject<string>();
  const writes: any[] = [], navigations: string[][] = [];
  const injector = Injector.create({ providers:[
    { provide: Confirmation, useValue: { ask: (message: string) => window.confirm(message) } },
    { provide:I18nService, useValue:{t:() => english} },
    { provide:ApiService, useValue:{createTournament:(body:unknown) => { writes.push(body); return acknowledgement; }} },
    { provide:Router, useValue:{navigate:(path:string[]) => { navigations.push(path); return Promise.resolve(true); }} },
  ] });
  const page = runInInjectionContext(injector,() => new CreateTournament()) as any;
  await page.create();
  assert.equal(writes.length,0);
  assert.equal(page.error(),english.adminHome.nameRequired);
  page.draft.name = 'Fjordby Vinterstævne';
  const submitted = page.create();
  await page.create();
  assert.equal(writes.length,1);
  assert.equal(page.canDeactivate(),false);
  acknowledgement.next('fjordby-vinterstævne');
  await submitted;
  assert.deepEqual(navigations,[['/admin/tournaments','fjordby-vinterstævne']]);
  assert.equal(page.dirty(),false);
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
  assert.deepEqual(cup.children!.filter(r => r.loadComponent).map(r => r.path),['','commercial','settings','teams','groups','schedule','rules','parking','live']);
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
