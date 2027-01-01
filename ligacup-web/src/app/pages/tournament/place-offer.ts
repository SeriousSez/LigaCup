import { takeOffer } from '../../core/checkout-access';
import { RegistrationStatus } from '../../shared/registration-status';
import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { capacityText } from '../../core/i18n/capacity';
import { I18nService } from '../../core/i18n/i18n.service';
import { price } from '../../core/commercial';
import { Allocation, Fee } from '../../core/registration';

interface Offer extends Fee { tournament:string; tournamentDateUtc:string|null; venue:string|null; name: string; category: string; allocation: Allocation; expiresUtc: string; canAccept:boolean }

@Component({
  imports:[RegistrationStatus, DatePipe, FormsModule],
  template:`<section class="offer-card"><header><h1>{{ s().offer }}</h1>
    @if(offer(); as o){<h2>{{ o.tournament }}</h2><p>{{ o.tournamentDateUtc|date:'longDate':undefined:i.locale() }} @if(o.venue){ · {{ o.venue }} }</p>}
    </header><div class="body">
    @if(message(); as m){<p role="status">{{ m==='expired' ? tr('Tilbuddet er udløbet. Fristen for at svare er passeret.','This offer has expired. Its response deadline has passed.') :
      m==='invalid' ? tr('Tilbuddet er ikke længere tilgængeligt.','This offer is no longer available.') : s()[m] }}</p>}
    @if(offer();as o){
      <app-registration-status [state]="o.allocation"/><h2>{{ o.name }}</h2>
      <dl><dt>{{ tr('Deltagerkategori','Participation category') }}</dt><dd>{{ o.category }}</dd>
        <dt>{{ tr('Deltagergebyr','Entry fee') }}</dt><dd class="money">{{ price(o,i.locale()) }}</dd>
        <dt>{{ s().expiry }}</dt><dd [class.deadline]="o.allocation==='Offered'">{{ o.expiresUtc|date:'mediumDate':undefined:i.locale() }} · {{ o.expiresUtc|date:'shortTime':undefined:i.locale() }}</dd></dl>
      @if(o.allocation==='Offered'){
        <p>{{ tr('Pladsen er reserveret til holdet frem til svarfristen. Accepter for at sikre pladsen til det viste gebyr. Afslår du, tilbydes pladsen til næste hold på ventelisten.',
          'This place is reserved for your team until the deadline. Accept to take the place at the fee shown. Declining releases it to the next team on the waiting list.') }}</p>
        @if(!o.canAccept){<p>{{ s().blocked }}</p>}
        <div class="actions"><button class="primary" [disabled]="busy() || !o.canAccept" (click)="decide('accept')">{{ s().accept }}</button>
        <button class="outlined" [disabled]="busy()" (click)="decide('decline')">{{ s().decline }}</button></div>
      } @else if(o.allocation==='Accepted'){<p>{{ tr('Jeres hold har en plads. Kontakt arrangøren om praktiske oplysninger og eventuel betaling.','Your team has a place. Contact the organizer for event details and any payment arrangements.') }}</p>}
      @else {<p>{{ tr('Pladsen er frigivet til ventelisten.','The place has been released to the waiting list.') }}</p>}
    } @else if(!busy()){
      <form (ngSubmit)="decide('inspect')"><label>{{ s().code }}
        <input type="password" maxlength="64" required autocomplete="off" name="credential" [(ngModel)]="credential"></label>
        <button class="primary" [disabled]="credential.length !== 64">{{ s().inspect }}</button></form>
    }</div></section>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:`.offer-card{max-width:38rem;margin:clamp(1rem,5vw,4rem) auto;background:var(--surface);border:1px solid var(--surface-line);border-radius:.7rem;overflow:hidden}
  header,.body{padding:clamp(1rem,4vw,2rem)}header{background:var(--masthead);color:var(--on-forest);border-bottom:4px solid var(--highlight)}header h1{font-size:clamp(1.7rem,5vw,2.4rem);margin:0 0 .75rem}header h2,header p{margin:.25rem 0}
  .deadline{background:var(--warning-fill);color:var(--warning);border-radius:var(--control-radius);padding:.5rem}dl{display:grid;grid-template-columns:1fr 1.4fr;gap:.65rem;border-block:1px solid var(--surface-line);padding:1rem 0}dd{margin:0;font-weight:650}p{line-height:1.55}form,label{display:grid;gap:.6rem}button{justify-self:start}.actions{display:flex;flex-wrap:wrap;gap:.7rem}`
})
export class PlaceOffer {
  readonly i = inject(I18nService);
  readonly s = computed(()=>capacityText[this.i.language()]);
  readonly price = price;
  readonly offer = signal<Offer|null>(null);
  readonly busy = signal(false);
  readonly message = signal<'invalid'|'expired'|'blocked'|'failed'|null>(null);
  private readonly http = inject(HttpClient);
  credential = takeOffer();
  constructor(){
    const info = inject(Router).currentNavigation()?.extras.info as {credential?:string}|undefined;
    if (info?.credential) {
      this.credential = info.credential;
      delete info.credential;
    }
    if(this.credential){
      void this.decide('inspect');
    }
  }
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  async decide(action:'inspect'|'accept'|'decline'){
    if(this.busy()) return;
    this.busy.set(true);
    this.message.set(null);
    try {
      this.offer.set(await firstValueFrom(this.http.post<Offer>(environment.apiBaseUrl+'/api/place-offers',{credential:this.credential,action})));
      if(action !== 'inspect') this.credential = '';
    } catch (e) {
      if(e instanceof HttpErrorResponse && [404,410].includes(e.status)){
        this.credential = ''; this.offer.set(null); this.message.set(e.status===410?'expired':'invalid');
      } else this.message.set(e instanceof HttpErrorResponse && e.status === 409 ? 'blocked' : 'failed');
    } finally { this.busy.set(false); }
  }
}
