import test from 'node:test';
import assert from 'node:assert/strict';
import {privateTestmail,requestNotice} from '../src/app/core/account-mail';

test('private pickup is exclusive to synthetic staging destinations',()=>{
  for(const address of ['p@example.test',' P+1@Example.COM ','p@coach.EXAMPLE.org','p@host.invalid','p@sub。test']){
    assert.equal(privateTestmail(true,address),true);
    assert.equal(privateTestmail(false,address),false);
  }
  for(const address of ['a@example.test.dk','name@test.dk','test@example.co.uk','a@notexample.com','x@x.dk@x.test'])
    assert.equal(privateTestmail(true,address),false);
});

test('both languages acknowledge the request without asserting inbox delivery',()=>{
  for(const da of [true,false]){
    for(const action of ['Verify','ChangeEmail','Reset'] as const){
      const text=requestNotice(action,da);
      assert.match(text,da?/bekræft/i:/verif|confirm/i);
      assert.doesNotMatch(text,/testmail|staging|was sent|delivered|er sendt/i);
    }
    assert.notEqual(requestNotice('Verify',da),requestNotice('Verify',da,true));
    assert.notEqual(requestNotice('Reset',da),requestNotice('Reset',da,true));
  }
});
