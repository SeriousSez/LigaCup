import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { capacityText } from '../../core/i18n/capacity';
import { I18nService } from '../../core/i18n/i18n.service';
import { price } from '../../core/commercial';
import { Allocation, Fee } from '../../core/registration';

interface Offer extends Fee { name: string; category: string; allocation: Allocation; expiresUtc: string; canAccept:boolean }

@Component({
  imports:[DatePipe, FormsModule],
  template:`<section class="card"><h1>{{ s().offer }}</h1>
    @if (message(); as m){<p role="status">{{ s()[m] }}</p>}
    @if (offer(); as o){
      <h2>{{ o.name }}</h2><p>{{ o.category }} · <span class="money">{{ price(o,i.locale()) }}</span></p>
      <p>{{ s()[o.allocation] }}</p>
      @if (o.allocation === 'Offered'){
        <p>{{ s().expiry }} · {{ o.expiresUtc | date:'medium':undefined:i.locale() }}</p>
        @if(!o.canAccept){<p>{{ s().blocked }}</p>}
        <div class="actions"><button class="primary" [disabled]="busy() || !o.canAccept" (click)="decide('accept')">{{ s().accept }}</button>
        <button class="outlined" [disabled]="busy()" (click)="decide('decline')">{{ s().decline }}</button></div>
      }
    } @else if(!busy()){
      <form (ngSubmit)="decide('inspect')"><label>{{ s().code }}
        <input type="password" maxlength="64" required autocomplete="off" name="credential" [(ngModel)]="credential"></label>
        <button class="primary" [disabled]="credential.length !== 64">{{ s().inspect }}</button></form>
    }
  </section>`,
  styles:'section{max-width:38rem;margin:2rem auto;padding:clamp(1rem,4vw,2.4rem)}form,label{display:grid;gap:.6rem}button{justify-self:start}.actions{display:flex;flex-wrap:wrap;gap:.7rem}'
})
export class PlaceOffer {
  readonly i = inject(I18nService);
  readonly s = computed(()=>capacityText[this.i.language()]);
  readonly price = price;
  readonly offer = signal<Offer|null>(null);
  readonly busy = signal(false);
  readonly message = signal<'invalid'|'blocked'|'failed'|null>(null);
  private readonly http = inject(HttpClient);
  credential = '';
  constructor(){
    const info = inject(Router).currentNavigation()?.extras.info as {credential?:string}|undefined;
    if (info?.credential) {
      this.credential = info.credential;
      delete info.credential;
      void this.decide('inspect');
    }
  }
  async decide(action:'inspect'|'accept'|'decline'){
    if(this.busy()) return;
    this.busy.set(true);
    this.message.set(null);
    try {
      this.offer.set(await firstValueFrom(this.http.post<Offer>(environment.apiBaseUrl+'/api/place-offers',{credential:this.credential,action})));
      if(action !== 'inspect') this.credential = '';
    } catch (e) {
      if(e instanceof HttpErrorResponse && [404,410].includes(e.status)){
        this.credential = ''; this.offer.set(null); this.message.set('invalid');
      } else this.message.set(e instanceof HttpErrorResponse && e.status === 409 ? 'blocked' : 'failed');
    } finally { this.busy.set(false); }
  }
}
