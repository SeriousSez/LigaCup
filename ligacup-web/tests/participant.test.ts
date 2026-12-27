import assert from 'node:assert/strict';
import test from 'node:test';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { validNewPassword, validPassword } from '../src/app/core/password-policy';
import { danish, english } from '../src/app/core/i18n/strings';
import { playingFormats, playingLevels } from '../src/app/core/organizer';

globalThis.window = {location:{hostname:'localhost'}} as any;
const { validLocation, resolvePlace } = await import('../src/app/shared/club-location');
const { preferences } = await import('../src/app/pages/home/tournament-list');
const { Accounts, newProfile, classification } = await import('../src/app/core/accounts');
const { TeamFields } = await import('../src/app/pages/account/fields');
const { RegistrationFees } = await import('../src/app/pages/tournament/registration-fees');
const { ConditionalFee } = await import('../src/app/shared/conditional-fee');
const { I18nService } = await import('../src/app/core/i18n/i18n.service');

test('New credentials count Unicode characters without trimming, truncation or composition rules', () => {
  for (const password of ['x'.repeat(11),' '.repeat(12),'🔑'.repeat(11),'a'.repeat(257)])
    assert.equal(validNewPassword(password),false);
  for (const password of ['a'.repeat(12),'🔑'.repeat(12),'ø'.repeat(95),'x'.repeat(255)+' ']) {
    assert.ok(validPassword(password,password));
    assert.equal(validPassword(password,password.slice(0,-1)),false);
  }
  for(const lang of [danish,english]) assert.match(lang.users.passwordHint,/12–256/);
});

test('Team fields share organizer choices, preserve legacy selections and allow omitted optional details', () => {
  const profile={...newProfile(),club:'IF',name:'Blue',teamType:'Youth' as const,ageGroup:'U9'};
  assert.ok(TeamFields.valid(profile));
  for (const squadSize of [-1,0,1.2,2147483648]) assert.equal(TeamFields.valid({...profile,squadSize}),false);
  assert.equal(TeamFields.valid({...profile,ageGroup:null}),false);
  const da=signal(true);
  const providers=[{provide:Accounts,useValue:{da}}];
  const fields=runInInjectionContext(Injector.create({providers}),()=>new TeamFields());
  const team=signal({...profile,playingFormat:'local format',level:'custom'});
  Object.assign(fields,{team});
  assert.ok(fields.ages.some(o=>o.value==='U5') && fields.ages.some(o=>o.value==='U19'));
  assert.equal(TeamFields.valid({...profile,ageGroup:'U88'}),false);
  assert.equal(TeamFields.valid({...profile,teamType:'Senior'}),false);
  fields.type('Senior');
  assert.equal(team().ageGroup,null);
  assert.ok(TeamFields.valid(team()));
  fields.type('Youth');
  assert.equal(TeamFields.valid(team()),false);
  const old={...profile,id:1,birthYear:2017,teamType:null,ageGroup:null};
  assert.ok(TeamFields.valid(old));
  assert.equal(classification(old,true),'Årgang 2017');
  assert.equal(classification(profile,false),'Youth · U9');
  assert.deepEqual(fields.formats().map(o=>o.value),['',...playingFormats,'local format']);
  assert.deepEqual(fields.levels().map(o=>o.value),['',...playingLevels,'custom']);
  da.set(false);
  assert.match(fields.levels().at(-1)!.label,/legacy value/);
  team.set({...profile,playingFormat:'5v5',level:'B'});
  assert.deepEqual(fields.levels().map(o=>o.value),['',...playingLevels]);
  assert.deepEqual(fields.formats().map(o=>o.value),['',...playingFormats]);
});

test('Club coordinates are paired and country-bound. Google Places requires a matching country and stores no coordinates',async()=>{
  const place={displayName:'IF',locality:null,latitude:0,longitude:0,placeId:null,country:'SE'};
  assert.ok(validLocation(place,'SE'));
  assert.ok(!validLocation(place,'DE'));
  for(const p of [{latitude:91},{longitude:null},{longitude:181},{placeId:'id'},{latitude:NaN}])
    assert.ok(!validLocation({...place,...p},'SE'));
  assert.ok(validLocation({...place,latitude:null,longitude:null,placeId:'id'},'SE'));
  const mock={id:'id',location:{lat:1,lng:2},fetchFields:async()=>{},
    addressComponents:[{types:['country'],shortText:'SE',longText:'Sweden'}]};
  await assert.rejects(resolvePlace(mock,'DE'));
  assert.deepEqual(await resolvePlace(mock,'SE'),{lat:1,lng:2});
});
test('Discovery copies sporting preferences without identity or historical classification',()=>{
  const old={id:1,country:'DE',birthYear:2017,teamType:null,ageGroup:null,playingFormat:'7v7',level:'A'};
  assert.deepEqual(preferences(old as any),{teamType:'',age:'',playingFormat:'7v7',level:'A',availability:''});
  assert.deepEqual(preferences({...old,teamType:'Youth',ageGroup:'U11'} as any),
    {teamType:'Youth',age:'U11',playingFormat:'7v7',level:'A',availability:''});
  assert.deepEqual(preferences(),{teamType:'',age:'',playingFormat:'',level:'',availability:''});
});

test('Conditional fees group waiting teams by currency without changing the allocated quote', () => {
  const language=signal('da');
  const providers=[{provide:I18nService,useValue:{language}}];
  const fees=runInInjectionContext(Injector.create({providers}),()=>new RegistrationFees());
  const allocated=[{currency:'DKK',feeMinor:40000}];
  const lines=[{...allocated[0],allocation:'Submitted'},
    {allocation:'Waiting',currency:'DKK',feeMinor:25000},{allocation:'Waiting',currency:'DKK',feeMinor:15000},
    {allocation:'Waiting',currency:'EUR',feeMinor:0}];
  const entries=signal(lines);
  Object.assign(fees,{lines:entries,totals:signal(allocated)});
  assert.deepEqual(fees.waiting(),[{currency:'DKK',feeMinor:40000}]);
  assert.deepEqual(fees.totals(),[{currency:'DKK',feeMinor:40000}]);
  assert.equal(fees.totalLabel(),'Samlet deltagergebyr');
  language.set('en');
  assert.equal(fees.totalLabel(),'Total participation fee');
  assert.equal(fees.multipleWaiting(),false);
  entries.set(lines.slice(0,3));
  assert.equal(fees.multipleWaiting(),true);
});

test('Only known, positive waiting-list prices get a conditional currency label', () => {
  const language=signal('da');
  const providers=[{provide:I18nService,useValue:{language,locale:()=>language()==='da'?'da':'en-GB'}}];
  const display=runInInjectionContext(Injector.create({providers}),()=>new ConditionalFee());
  const feeMinor=signal<number|null>(40000), currency=signal('DKK');
  Object.assign(display,{feeMinor,currency});
  assert.match(display.amount()!,/^400\s*kr\.$/);
  assert.equal(display.text().noDue,'Intet at betale nu');
  language.set('en');
  assert.match(display.amount()!,/^DKK\s*400$/);
  assert.equal(display.text().potential,'Fee if a place is accepted');
  currency.set('XXX');
  assert.equal(display.amount(),null);
  currency.set('DKK');
  for(const unknown of [null,0,-1,1.2,NaN]) {
    feeMinor.set(unknown);
    assert.equal(display.amount(),null);
  }
});
