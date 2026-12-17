import assert from 'node:assert/strict';
import test from 'node:test';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { validNewPassword, validPassword } from '../src/app/core/password-policy';
import { danish, english } from '../src/app/core/i18n/strings';
import { playingFormats, playingLevels } from '../src/app/core/organizer';

globalThis.window = {location:{hostname:'localhost'}} as any;
const { Accounts, newProfile } = await import('../src/app/core/accounts');
const { TeamFields } = await import('../src/app/pages/account/fields');
const { RegistrationFees } = await import('../src/app/pages/tournament/registration-fees');
const { I18nService } = await import('../src/app/core/i18n/i18n.service');

test('New credentials count Unicode characters without trimming, truncation or composition rules', () => {
  for (const password of ['x'.repeat(14),' '.repeat(15),'🔑'.repeat(14),'a'.repeat(257)])
    assert.equal(validNewPassword(password),false);
  for (const password of ['a'.repeat(15),'🔑'.repeat(15),'ø'.repeat(95),'x'.repeat(255)+' ']) {
    assert.ok(validPassword(password,password));
    assert.equal(validPassword(password,password.slice(0,-1)),false);
  }
  for(const lang of [danish,english]) assert.match(lang.users.passwordHint,/15–256/);
});

test('Team fields share organizer choices, preserve legacy selections and allow omitted optional details', () => {
  const profile={...newProfile(),club:'IF',name:'Blue',birthYear:2017};
  assert.ok(TeamFields.valid(profile));
  for (const squadSize of [-1,0,1.2,2147483648]) assert.equal(TeamFields.valid({...profile,squadSize}),false);
  assert.equal(TeamFields.valid({...profile,birthYear:null}),false);
  const da=signal(true);
  const providers=[{provide:Accounts,useValue:{da}}];
  const fields=runInInjectionContext(Injector.create({providers}),()=>new TeamFields());
  const team=signal({...profile,playingFormat:'local format',level:'custom'});
  Object.assign(fields,{team});
  assert.ok(fields.years.some(o=>o.value===2017));
  assert.deepEqual(fields.formats().map(o=>o.value),['',...playingFormats,'local format']);
  assert.deepEqual(fields.levels().map(o=>o.value),['',...playingLevels,'custom']);
  da.set(false);
  assert.match(fields.levels().at(-1)!.label,/legacy value/);
  team.set({...profile,playingFormat:'5v5',level:'B'});
  assert.deepEqual(fields.levels().map(o=>o.value),['',...playingLevels]);
  assert.deepEqual(fields.formats().map(o=>o.value),['',...playingFormats]);
});

test('Conditional fees group waiting teams by currency without changing the allocated quote', () => {
  const language=signal('da');
  const providers=[{provide:I18nService,useValue:{language}}];
  const fees=runInInjectionContext(Injector.create({providers}),()=>new RegistrationFees());
  const allocated=[{currency:'DKK',feeMinor:40000}];
  const lines=[{...allocated[0],allocation:'Submitted'},
    {allocation:'Waiting',currency:'DKK',feeMinor:25000},{allocation:'Waiting',currency:'DKK',feeMinor:15000},
    {allocation:'Waiting',currency:'EUR',feeMinor:0}];
  Object.assign(fees,{lines:signal(lines),totals:signal(allocated)});
  assert.deepEqual(fees.waiting(),[{currency:'DKK',feeMinor:40000},{currency:'EUR',feeMinor:0}]);
  assert.deepEqual(fees.totals(),[{currency:'DKK',feeMinor:40000}]);
  assert.equal(fees.totalLabel(),'Samlet deltagergebyr');
  language.set('en');
  assert.equal(fees.totalLabel(),'Total participation fee');
  assert.match(fees.price(fees.waiting()[1],'en-GB'),/€\s*0/);
});
