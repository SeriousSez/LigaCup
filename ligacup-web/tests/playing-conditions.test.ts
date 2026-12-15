import { test } from 'node:test';
import assert from 'node:assert/strict';
import { conditionText, defaultConditions, listingConditions, matchesOpportunity, PlayingEnvironment,
  resolveConditions, suggestedEnvironment, suitable } from '../src/app/core/playing-conditions';
import type { Listing } from '../src/app/core/commercial';
import type { Pitch } from '../src/app/core/organizer';

const indoor = {environment:'Indoor',surface:'ArtificialGrass',active:true} as Pitch;
const grass = {environment:'Outdoor',surface:'NaturalGrass',active:true} as Pitch;
const unknown = {environment:'Unspecified',surface:'Unspecified',active:true} as Pitch;

test('Only explicit active pitch data provides defaults and verifies strict conditions',()=>{
  assert.equal(suggestedEnvironment([indoor]),'Indoor');
  assert.equal(suggestedEnvironment([grass,indoor]),'Mixed');
  assert.equal(suggestedEnvironment([indoor,unknown]),'Unspecified');
  assert.equal(suggestedEnvironment([]),'Unspecified');
  const required = {environment:'Indoor', surfaces:['ArtificialGrass'],requireSurface:true} as const;
  const defaults = {...required,surfaces:[...required.surfaces]};
  assert.deepEqual(resolveConditions(defaults,defaultConditions(true)),defaults);
  assert.deepEqual(resolveConditions(defaults,defaultConditions()),defaultConditions());
  assert.ok(suitable(indoor,defaults));
  assert.ok(!suitable({...indoor,active:false},defaults));
  assert.ok(!suitable(unknown,defaults));
  assert.ok(!suitable(grass,{...defaults,environment:'Mixed'}));
  assert.ok(suitable(grass,{...defaults,environment:'Mixed',requireSurface:false}));
  assert.equal(conditionText(defaults,true,'4v4'),'Indendørs · 4v4 · Kunstgræs');
  assert.equal(conditionText({...defaults,requireSurface:false},false,'4v4'),'Indoor · 4v4 · Artificial grass (preferred)');
});

function event(environment:PlayingEnvironment, ...categories:PlayingEnvironment[]) {
  return {environment,offerings:categories.map((env,i)=>({age:'U'+(9+i),playingFormat:'5v5',
    conditions:{...defaultConditions(),environment:env}}))} as Listing;
}
test('Split and flexible tournaments appear for both opportunities and in Mixed',()=>{
  for (const l of [event('Mixed','Indoor','Outdoor'),event('Mixed','Mixed')]) {
    for(const filter of ['Indoor','Outdoor','Mixed',''])assert.ok(matchesOpportunity(l,filter,()=>true,false));
    assert.equal(listingConditions(l,true),'Blandet · 5v5');
  }
  const split=event('Mixed','Indoor','Outdoor');
  assert.ok(!matchesOpportunity(split,'Indoor',o=>o.age==='U10',true));
  assert.ok(matchesOpportunity(split,'Outdoor',o=>o.age==='U10',true));
  assert.ok(!matchesOpportunity(event('Indoor','Indoor'),'Mixed',()=>true,false));
});
test('Unknown tournaments remain unfiltered and partial information is never generalized',()=>{
  for(const l of [event('Unspecified'),event('Unspecified','Unspecified')]){
    assert.ok(matchesOpportunity(l,'',()=>true,false));
    for(const filter of ['Indoor','Outdoor','Mixed'])assert.ok(!matchesOpportunity(l,filter,()=>true,false));
  }
  const partial=event('Unspecified','Indoor','Unspecified');
  assert.equal(listingConditions(partial,false),'');
  assert.ok(matchesOpportunity(partial,'Indoor',()=>true,false));
  assert.ok(!matchesOpportunity(partial,'Outdoor',()=>true,false));
});
