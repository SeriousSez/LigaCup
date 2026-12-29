import assert from 'node:assert/strict';
import test from 'node:test';

globalThis.window = { location: { hostname:'localhost' } } as any;
const { identity } = await import('../src/app/shared/account-menu');
const account = { username:'local', firstName:'Åse', lastName:'Lund', email:'ase@example.test', phone:'', verifiedUtc:null };

test('name and initials use only configured fields, including a missing surname', () => {
  assert.deepEqual(identity(account,'local','Konto'), { name:'Åse Lund', initials:'ÅL', email:account.email });
  assert.equal(identity({...account,lastName:''},'local','Konto').initials,'Å');
  assert.equal(identity({...account,firstName:'  '},'local','Konto').initials,'L');
});

test('email fallback never invents personal names or repeats an email', () => {
  const email = 'long.first-name.with.many.segments@example.test';
  assert.deepEqual(identity({...account,firstName:'',lastName:'',email},'local','Konto'),
    { name:email, initials:'L', email:undefined });
});

test('a late response from another account cannot replace the current identity', () => {
  assert.deepEqual(identity(account,'other','Account'), {name:'other',initials:'O',email:undefined});
  assert.equal(identity(account,'lc-'+'a'.repeat(32),'Account').name,'Account');
});
