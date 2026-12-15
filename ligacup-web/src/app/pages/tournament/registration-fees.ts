import { Component, computed, inject, input } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';
import { Allocation, Fee } from '../../core/registration';
import { price } from '../../core/commercial';
import { registrationText } from '../../core/i18n/registration';

@Component({selector:'app-registration-fees',template:`
  @if(waiting().length){
    <div>{{ da()?'Gebyr for tildelte pladser':'Fees for allocated places' }} <span>@for(f of totals(); track f.currency){<b class="money">{{ price(f,i.locale()) }}</b>} @empty{0}</span></div>
    <div>{{ da()?'Muligt gebyr ved tilbud om plads':'Potential waiting-list fees' }} <span>@for(f of waiting();track f.currency){<b class="money">{{ price(f,i.locale()) }}</b>}</span></div>
  }
  <div class="total"><strong>{{ totalLabel() }}</strong><span>@for(f of totals(); track f.currency){<strong class="money">{{ price(f,i.locale()) }}</strong>} @empty{<strong>0</strong>}</span></div>`,
  styles:':host{display:block;border-block:1px solid var(--surface-line);padding:.55rem 0}div{display:flex;justify-content:space-between;gap:1rem;padding:.45rem 0}span{display:grid;text-align:end}.total{font-weight:700}'
})
export class RegistrationFees {
  readonly i=inject(I18nService); readonly da=computed(()=>this.i.language()==='da');
  readonly manual=input(false);
  readonly totalLabel=computed(()=>this.manual()
    ? registrationText[this.i.language()].total
    : (this.da()?'Beløb til betaling nu':'Amount currently due'));
  readonly price=price; readonly lines=input.required<(Fee & {allocation:Allocation})[]>(); readonly totals=input.required<Fee[]>();
  readonly waiting=computed(()=>{
    const sums=new Map<string,bigint>();
    for(const f of this.lines()) if(f.allocation==='Waiting') sums.set(f.currency,(sums.get(f.currency)??0n)+BigInt(f.feeMinor));
    return [...sums].map(([currency,feeMinor])=>({currency,feeMinor:Number(feeMinor)}));
  });
}
