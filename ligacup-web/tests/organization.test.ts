import { Confirmation } from '../src/app/shared/confirmation';
import '@angular/compiler';
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Injector, runInInjectionContext } from '@angular/core';
import { of } from 'rxjs';

globalThis.window = { location: { hostname: 'localhost', origin: 'http://localhost:4200' }, confirm: () => true } as any;
const stored = new Map<string, string>();
const storage = { getItem: (key: string) => stored.get(key) ?? null,
  setItem: (key: string, value: string) => stored.set(key, value), removeItem: (key: string) => stored.delete(key) };
globalThis.localStorage = storage as any;
globalThis.sessionStorage = storage as any;
const { AuthService } = await import('../src/app/core/auth.service');
const { ApiService } = await import('../src/app/core/api.service');
const { tournamentAdminGuard } = await import('../src/app/core/admin.guard');
const { I18nService } = await import('../src/app/core/i18n/i18n.service');
const { english } = await import('../src/app/core/i18n/strings');
const { OrganizationPanel } = await import('../src/app/pages/admin/organization-panel');

function setup() {
  stored.clear();
  stored.set('ligacup.auth', JSON.stringify({ username: 'staff', refreshToken: 'test', role: 'Viewer' }));
  const organizations = [{ id: 8, name: 'Local', role: 'Viewer', revision: 'o1' }];
  const writes: any[] = [];
  const members = [{ username: 'staff', role: 'Viewer', isActive: true, revision: 'm1' }];
  const http = { get: (url: string) => of(url.endsWith('/members') ? structuredClone(members) : structuredClone(organizations)),
    put: (url: string, value: any) => { writes.push({ url, value }); return of(null); } };
  const injector = Injector.create({ providers: [AuthService, { provide: Confirmation, useValue: { ask: (message: string) => window.confirm(message) } },
    { provide: I18nService, useValue: { t: () => english } }, { provide: HttpClient, useValue: http },
    { provide: Router, useValue: { createUrlTree: (paths: string[]) => paths[0] } },
    { provide: ApiService, useValue: { getTournaments: (privateList: boolean) => { assert.equal(privateList, true); return of([{ slug: 'mine' }]); } } }] });
  return { injector, auth: injector.get(AuthService), organizations, writes };
}

test('editing scope takes precedence over a viewer selection and is cleared on revocation', async () => {
  const x = setup();
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization()?.id, 8);
  assert.equal(x.auth.canEdit(), false);
  assert.equal(x.auth.canAdminister(), false);
  x.auth.selectOrganization(8);
  x.organizations.push({ id: 9, name: 'Club', role: 'TournamentManager', revision: 'o2' });
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization()?.id,9);
  x.organizations.push({ id: 10, name: 'Site', role: 'Owner', revision: 'o3' });
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization(), null);
  Object.assign(x.organizations[2],{isWebsite:true});
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization()?.id,10);
  x.auth.selectOrganization(9);
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization()?.name, 'Club');
  assert.equal(x.auth.canEdit(), true);
  x.organizations.pop();
  x.organizations.pop();
  await x.auth.loadOrganizations();
  assert.equal(x.auth.organization()?.role, 'Viewer');
  assert.equal(x.auth.canAdminister(), false);
});

test('administration guard checks current editing permissions and tournament scope', async () => {
  const x = setup();
  const guard = (slug: string) => runInInjectionContext(x.injector,
    () => tournamentAdminGuard({ paramMap: { get: () => slug } } as any, { url: '/admin/' + slug } as any));
  assert.equal(await guard('mine'), '/admin');
  x.organizations[0].role = 'Owner';
  assert.equal(await guard('foreign'), '/admin');
  assert.equal(await guard('mine'), true);
});

test('member editor limits assignable roles and submits the loaded membership revision', async () => {
  const x = setup();
  x.organizations[0].role = 'Administrator';
  await x.auth.loadOrganizations();
  const page = runInInjectionContext(x.injector, () => new OrganizationPanel()) as any;
  page.organization = x.auth.organization();
  page.ngOnChanges();
  await Promise.resolve();
  assert.deepEqual(page.roles(), ['Viewer', 'TournamentManager']);
  assert.equal(page.editable({ role: 'Owner' }), false);
  const member = page.members()[0];
  member.isActive = false;
  await page.save(member);
  assert.equal(x.writes[0].value.revision, 'm1');
  assert.equal(x.writes[0].value.isActive, false);
  assert.match(x.writes[0].url, /organization\/members$/);
});
