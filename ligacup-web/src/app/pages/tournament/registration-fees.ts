import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';
import { Allocation, Fee } from '../../core/registration';
import { price } from '../../core/commercial';
import { registrationText } from '../../core/i18n/registration';

@Component({selector:'app-registration-fees',template:`
  @if(totals().length){
    <div class="total"><strong>{{ hasWaiting() ? (da()?'Gebyr for tildelte pladser':'Fee for allocated places') : totalLabel() }}</strong>
      <span>@for(f of totals(); track f.currency){<strong class="money">{{ price(f,i.locale()) }}</strong>}</span></div>
  }
  @if(hasWaiting()){
    @if(multipleWaiting()){
      <div>{{ da()?'Gebyr, hvis alle ventelistehold accepterer en plads':'Fee if all waiting teams accept a place' }}
        <span>@for(f of waiting();track f.currency){<b class="money">{{ price(f,i.locale()) }}</b>}</span></div>
    }
    @if(!totals().length){
      <p>{{ da()?'Der er intet gebyr nu. Gebyret gælder først, hvis I accepterer en tilbudt plads.':'No fee is due now. The fee applies only if you accept an offered place.' }}</p>
    }
  }`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:':host{display:block;border-block:1px solid var(--surface-line);padding:.55rem 0}div{display:flex;justify-content:space-between;flex-wrap:wrap;gap:.45rem;padding:.45rem 0}span{display:grid;text-align:end;margin-inline-start:auto}p{margin:.5rem 0;line-height:1.55}.total{font-weight:700}'
})
export class RegistrationFees {
  readonly i=inject(I18nService); readonly da=computed(()=>this.i.language()==='da');
  readonly totalLabel=computed(()=>registrationText[this.i.language()].total);
  readonly price=price; readonly lines=input.required<(Fee & {allocation:Allocation})[]>(); readonly totals=input.required<Fee[]>();
  readonly hasFee=(f:Fee)=>Number.isSafeInteger(f.feeMinor) && f.feeMinor>0;
  readonly queued=computed(()=>this.lines().filter(line=>line.allocation==='Waiting'));
  readonly hasWaiting=computed(()=>this.queued().length>0);
  readonly multipleWaiting=computed(()=>this.queued().length>1 && this.queued().every(this.hasFee));
  readonly waiting=computed(()=>{
    const sums=new Map<string,bigint>();
    for(const f of this.queued()) if(this.hasFee(f)) sums.set(f.currency,(sums.get(f.currency)??0n)+BigInt(f.feeMinor));
    return [...sums].map(([currency,feeMinor])=>({currency,feeMinor:Number(feeMinor)}));
  });
}
