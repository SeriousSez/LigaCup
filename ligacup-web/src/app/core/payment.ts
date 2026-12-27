export const paymentStates = {
  Outstanding: ['Afventer betaling', 'Awaiting payment'],
  Pending: ['Betaling i gang', 'Payment pending'],
  Authorized: ['Beløb reserveret', 'Payment authorized'],
  Paid: ['Betalt', 'Paid'],
  PartiallyPaid: ['Delvist betalt', 'Partially paid'],
  Cancelled: ['Annulleret', 'Cancelled'],
  Expired: ['Reservation udløbet', 'Reservation expired'],
  Failed: ['Betaling mislykkedes', 'Payment failed'],
  Refunded: ['Refunderet', 'Refunded'],
  RefundPending: ['Afventer refundering', 'Refund pending'],
  PartiallyRefunded: ['Delvist refunderet', 'Partially refunded'],
  Free: ['Gratis', 'Free'],
  Unavailable: ['Onlinebetaling ikke tilgængelig','Online payment unavailable'],
  NothingDue: ['Intet at betale nu', 'Nothing to pay now'],
  ReconciliationRequired: ['Kræver afklaring', 'Needs review'],
};

export type PaymentState = keyof typeof paymentStates;
export interface EntryPayment {
  state:PaymentState; originalMinor:number; amountMinor:number; capturedMinor:number;
  dueMinor:number; refundedMinor:number; enrolled:boolean; canPay:boolean;
}
export function paymentLabel(state:PaymentState,language:string) {
  return paymentStates[state][language==='da'?0:1];
}

export const mobileBrand = { name:'MobilePay', logo:'assets/mobilepay-blue.svg' };
export type Method = 'mobilepay'|'card';
export interface Provider { provider:string; reservationMinutes:number; methods:Method[] }
export interface Choice { id:string; method:Method; provider:string; minutes:number; currency:string; dueMinor:number }
export interface Balance {
  currency:string; amountMinor:number; dueMinor:number; capturedMinor:number; refundedMinor:number;
}
export function choices(totals:(Balance & {providers:Provider[]})[]):Choice[] {
  return totals.filter(t=>t.dueMinor>0).flatMap(t=>t.providers.flatMap(p=>p.methods.map(method=>({
    id:[t.currency,p.provider,method].join('-'), provider:p.provider, method, minutes:p.reservationMinutes,
    currency:t.currency, dueMinor:t.dueMinor
  }))));
}
export function timeLeft(seconds:number) {
  const part=(n:number)=>String(n).padStart(2,'0');
  return part(Math.floor(seconds/60))+':'+part(seconds%60);
}
