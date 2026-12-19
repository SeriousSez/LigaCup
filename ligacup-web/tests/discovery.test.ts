import assert from 'node:assert/strict';
import test from 'node:test';
import { readFileSync } from 'node:fs';
import type { ManagedTeam } from '../src/app/core/accounts';

globalThis.window = {location:{hostname:'localhost'}} as any;
const { searchCities, resolvePlace } = await import('../src/app/shared/club-location');
const { defaults, selectTeam, customized, locate, classify, removeFilter, origin, requestBody } =
  await import('../src/app/pages/home/discovery-state');
const cities=JSON.parse(readFileSync('src/app/assets/cities.json','utf8'));

test('GeoNames uses local country, alternate names, Danish characters and exact hits first',()=>{
  for(const [text,city] of [['KoGe','Køge'],['KØGE','Køge'],['koege','Køge'],['Copenhagen','København / Copenhagen'],
    ['Århus','Aarhus / Århus'],['Aarhus','Aarhus / Århus'],['Ålborg','Aalborg'],['naestved','Næstved']]){
    assert.equal(searchCities(cities,'DK',text)[0][0],city);
  }
  assert.deepEqual(searchCities(cities,'DK',' oDeNsE ')[0],['Odense',55.39594,10.38831]);
  assert.deepEqual(searchCities(cities,'SE','Odense'),[]);
  assert.deepEqual(searchCities(cities,'DK','  '),[]);
  assert.deepEqual(searchCities(cities,'DK','anything at all'),[]);
});

const club={displayName:'Private label',country:'DK',latitude:55.39594,longitude:10.38831,placeId:null,locality:null};
const north={id:97,teamType:'Youth',ageGroup:'U9',country:'DK',level:'C',playingFormat:'5v5',location:club} as ManagedTeam;
const south={id:98,teamType:'Senior',ageGroup:null,country:'SE',location:null} as ManagedTeam;

test('Team change replaces independent overrides and origin without mutating the profile',()=>{
  const inherited=selectTeam(defaults(),north);
  assert.equal(customized(inherited,north),false);
  const draft={...classify(inherited,'U10'),radius:500,level:'A',playingFormat:'7v7',environment:'Indoor'};
  assert.equal(customized(draft,north),true);
  assert.equal(selectTeam(draft,north).age,'U9');
  assert.equal(north.level,'C');
  const next=selectTeam(draft,south);
  assert.deepEqual(next,{...defaults(),team:98,teamType:'Senior',country:'SE',environment:'Indoor'});
  assert.equal(classify(next,'U8 / U9').teamType,'');
  assert.equal(classify(next,'*youth').teamType,'Youth');
  assert.equal(classify(next,'Senior').teamType,'Senior');
  assert.equal(removeFilter(inherited,'age').teamType,'');
  assert.equal(removeFilter(inherited,'level').playingFormat,'5v5');
  assert.deepEqual(removeFilter(inherited,'team'),defaults());
});

test('Radius, page, order and request contain only applicable public discovery fields',()=>{
  const s={...selectTeam(defaults(),north),page:2,radius:250};
  const body=requestBody(s,12);
  assert.equal(body.latitude,55.39594);
  assert.equal(body.longitude,10.38831);
  assert.equal(body.radius,250);
  assert.equal(body.page,2);
  assert.ok(body.nearest);
  assert.equal('team' in body,false);
  assert.equal('location' in body,false);
  assert.ok(!JSON.stringify(body).includes('Private label'));
  assert.equal(removeFilter(s,'radius').nearest,true);
  const cleared=removeFilter(s,'location');
  assert.equal(cleared.radius,0);
  assert.equal(cleared.page,1);
  assert.equal(cleared.nearest,false);
  assert.equal(origin(cleared),null);
  const unresolved=locate(s,{...club,latitude:null,longitude:null,placeId:'test'});
  assert.equal(origin(unresolved),null);
  assert.equal(requestBody({...unresolved,nearest:true,radius:10},1).radius,null);
  assert.equal(requestBody({...unresolved,nearest:true,radius:10},1).nearest,false);
  assert.equal(origin({...s,country:'SE'}),null);
});

test('A malformed provider location fails resolution even with matching country',async()=>{
  for(const location of [undefined,{lat:55,lng:181},{lat:NaN,lng:10}]){
    await assert.rejects(resolvePlace({id:'id',location,fetchFields:async()=>{},
      addressComponents:[{types:['country'],shortText:'DK',longText:'Denmark'}]},'DK'));
  }
});
