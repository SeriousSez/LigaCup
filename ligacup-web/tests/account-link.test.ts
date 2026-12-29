import assert from 'node:assert/strict';
import test from 'node:test';
import { accountLink, readAccountLink, stagingLogin, takeAccountLink, takeInvitation } from '../src/app/core/account-link';

test('only an exact helper invitation survives the staging challenge, in the fragment only', () => {
  const token='B'.repeat(64), path='/match-day/invitation';
  for(const hash of ['#'+token+'.en','#'+token+'.da','#'+token,'#'+token+'.en?next=/admin','#short']){
    let replaced='';
    Object.assign(globalThis,{location:{pathname:path,hash},history:{replaceState:(_:unknown,__:string,url:string)=>replaced=url}});
    readAccountLink();
    assert.equal(replaced,path);
    const target=new URL(stagingLogin(),'https://staging.ligacupfodbold.dk');
    const valid=hash.endsWith('.en')||hash.endsWith('.da');
    assert.equal(target.searchParams.get('ReturnUrl'),valid?path:null);
    assert.equal(target.hash,valid?hash:'');
    assert.ok(!target.search.includes(token));
    assert.deepEqual(takeInvitation(),valid?{token,language:hash.slice(-2)}:null);
    assert.equal(takeInvitation(),null);
    assert.equal(stagingLogin(),'/staging-login.aspx');
  }
});

test('strip the account proof before routing and keep only a recognized staging action', () => {
  const token = 'A'.repeat(64);
  for (const action of ['verify','confirm-email','reset']) {
    const path = '/account/'+action;
    const hash = '#'+token+'.en';
    let replaced = '';
    Object.assign(globalThis, {location:{pathname:path, hash}, history:{
      replaceState:(_:unknown, __:string, url:string)=>replaced=url
    }});
    readAccountLink();
    assert.equal(replaced,path);
    const target = new URL(stagingLogin(),'https://staging.ligacupfodbold.dk');
    assert.equal(target.searchParams.get('ReturnUrl'),path);
    assert.ok(!target.search.includes(token));
    assert.equal(target.hash,hash);
    assert.deepEqual(takeAccountLink(action),{path,token,language:'en'});
    assert.equal(takeAccountLink(action),null);
    assert.equal(stagingLogin(),'/staging-login.aspx');
    assert.equal(accountLink(path,'#'+token)?.token,token);
    assert.equal(accountLink(path,'#'+token+'.da')?.language,'da');
    for (const invalid of ['#short','#'+token+'.en/evil','#'+token+'.da?next=//bad','#'+token+'a'])
      assert.equal(accountLink(path,invalid),null);
  }
  for(const unsafe of ['//evil','https://evil','/account/reset/../admin','/account/change','/admin'])
    assert.equal(accountLink(unsafe,'#'+token),null);
});
