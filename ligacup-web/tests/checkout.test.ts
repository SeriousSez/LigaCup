import assert from 'node:assert/strict';
import test from 'node:test';
import { choices, paymentStates, paymentLabel, timeLeft, type PaymentState } from '../src/app/core/payment';
import { readCheckoutLink, takeCheckoutLink } from '../src/app/core/checkout-access';

const balance = {amountMinor:35000,capturedMinor:0,dueMinor:35000,refundedMinor:0,currency:'DKK'};
test('only server-listed methods appear for positive balances and simulations keep the simulation provider',()=>{
  const provider={provider:'simulation',reservationMinutes:15,methods:['mobilepay','card'] as ('mobilepay'|'card')[]};
  const items=choices([{...balance,providers:[provider]},{...balance,dueMinor:0,providers:[provider]},
    {...balance,currency:'SEK',providers:[]},{...balance,currency:'EUR',providers:[{...provider,provider:'stripe',methods:['card']}]}]);
  assert.deepEqual(items.map(i=>i.id),['DKK-simulation-mobilepay','DKK-simulation-card','EUR-stripe-card']);
  assert.ok(items.every(i=>i.minutes===15 && i.dueMinor===35000));
});
test('payment labels cover both languages and distinguish historical, reviewed and partial balances',()=>{
  for(const key of Object.keys(paymentStates) as PaymentState[]){
    assert.ok(paymentLabel(key,'da') && paymentLabel(key,'en'));
    assert.notEqual(paymentLabel(key,'da'),paymentLabel(key,'en'));
  }
  assert.equal(paymentLabel('Unavailable','da'),'Onlinebetaling ikke tilgængelig');
  assert.equal(paymentLabel('PartiallyRefunded','en'),'Partially refunded');
  assert.deepEqual([900,61,1,0].map(timeLeft),['15:00','01:01','00:01','00:00']);
});
test('a guest link leaves the address bar before startup and is delivered to only one confirmation screen',()=>{
  const token='A'.repeat(64);
  const path='/checkout/recover';
  const replaced:string[]=[];
  Object.assign(globalThis,{location:{pathname:path,hash:'#LC-ABCD-2233.'+token},
    history:{replaceState:(_:unknown,__:unknown,url:string)=>replaced.push(url)}});
  readCheckoutLink();
  assert.deepEqual(replaced,[path]);
  assert.deepEqual(takeCheckoutLink(),{reference:'LC-ABCD-2233',token});
  assert.equal(takeCheckoutLink(),null);
  location.hash='#LC-ABCD-2233.short';
  readCheckoutLink();
  assert.equal(takeCheckoutLink(),null);
});
