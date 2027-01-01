import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';

interface Contact { id:number; email:string; purpose:string }
interface Choice { contactId:number; registrations:boolean; payments:boolean; exceptions:boolean; enquiries:boolean }
interface Preference { tournamentId:number; version:number; inherit:boolean; language:string; routes:Choice[] }
interface Notice {
 id:string; tournamentId:number; registrationId:number; enquiryReference:string|null; kind:string; recipient:string; state:string; retry:boolean;
 attempts:number; createdUtc:string; lastUtc:string|null; retryUtc:string|null; failure:string|null;
}
interface Settings {
 tournaments:{id:number;name:string}[]; contacts:Contact[]; preferences:Preference[]; history:Notice[];
}
const labels:Record<string,[string,string]>={
 HelperInvitation:['Invitation til kampdagen','Match day invitation'], ClubEnquiry:['Henvendelse fra hjemmesiden','Website enquiry'],EnquiryAcknowledgement:['Kvittering for henvendelse','Enquiry acknowledgement'],
 SyntheticOnly:['Kun testadresse','Synthetic address only'],PolicyBlocked:['Udsendelse deaktiveret','Delivery disabled'],Superseded:['Ikke længere aktuel','No longer current'],
 Registration:['Tilmelding','Registration'], Waiting:['Venteliste','Waiting list'], Offer:['Pladstilbud','Place offer'],
 OfferAccepted:['Plads accepteret','Offer accepted'],OfferDeclined:['Plads afslået','Offer declined'],
 OfferExpired:['Tilbud udløbet','Offer expired'],Confirmed:['Plads bekræftet','Participation confirmed'],
 Payment:['Betaling','Payment'],Refund:['Refundering','Refund'],Review:['Betaling til gennemgang','Payment review'],
 CheckoutExpired:['Reservation udløbet','Reservation expired'],Cancelled:['Annullering','Cancellation'],Rejected:['Afvisning','Rejection'],
 GuestRecovery:['Gæsteadgang','Guest access'],Accepted:['Accepteret af SMTP','Accepted by SMTP'],
 Queued:['I kø','Queued'],Scheduled:['Planlagt','Scheduled'],Processing:['Behandles','Processing'],
 RetryScheduled:['Nyt forsøg planlagt','Retry scheduled'],Failed:['Mislykket','Failed'],Expired:['Udløbet','Expired'],
 Uncertain:['Uvist resultat','Outcome uncertain'],Captured:['Testmail','Local capture']
};

@Component({
 selector:'app-notification-settings',imports:[FormsModule, DatePipe],
 template:`
 <section class="panel stack">
  <h2>{{tr('Interne beskeder','Organizer notifications')}}</h2>
  <p>{{tr('Vælg aktive, bekræftede kontakter til intern brug. Valgene ændrer ikke offentlige adresser eller beskeder til deltagere.',
  'Choose active, verified contacts for internal email. These settings leave public addresses and participant messages unchanged.')}}</p>
  @if(data();as d){
    <fieldset [disabled]="busy()" class="stack">
    <div data-guide-target="mail-rules" class="scope">
    <label>{{tr('Gælder for','Applies to')}}<select [disabled]="dirty()" [ngModel]="rule.tournamentId" (ngModelChange)="reset($event)">
     <option [ngValue]="0">{{tr('Hele organisationen','Organization default')}}</option>
     @for(t of d.tournaments;track t.id){<option [ngValue]="t.id">{{t.name}}</option>}
    </select></label>
    @if(!rule.inherit){
    <label>{{tr('Sprog','Language')}}<select [(ngModel)]="rule.language"><option value="da">Dansk</option><option value="en">English</option></select></label>}
    </div>
    @if(rule.tournamentId){
      <label class="check"><input type="checkbox" [(ngModel)]="rule.inherit">{{tr('Brug organisationens valg','Use organization defaults')}}</label>
    }
    @if(!rule.inherit){
      @if(!rule.tournamentId){<p>{{tr('Vælg en bekræftet driftsadresse til alle typer henvendelser fra hjemmesiden.',
        'Choose a verified operational address for all website enquiries.')}}</p>}
      @for(c of d.contacts;track c.id;let pos=$index){
       <div class="contact"><strong>{{c.email}}</strong>
         @if(!rule.tournamentId && c.purpose==='Operational'){
          <label class="check"><input type="checkbox" [(ngModel)]="rule.routes[pos].enquiries">{{tr('Henvendelser fra hjemmesiden','Website enquiries')}}</label>
         }
         @if(c.purpose!=='Payment'){<label class="check"><input type="checkbox" [(ngModel)]="rule.routes[pos].registrations">{{tr('Tilmeldinger og afbud','Registrations and cancellations')}}</label>}
         @if(c.purpose!=='Registration'){
          <label class="check"><input type="checkbox" [(ngModel)]="rule.routes[pos].payments">{{tr('Betaling og refundering','Payments and refunds')}}</label>
          <label class="check"><input type="checkbox" [(ngModel)]="rule.routes[pos].exceptions">{{tr('Afvigelser','Discrepancies')}}</label>
         }
       </div>
      } @empty { <p>{{tr('Tilføj en bekræftet kontakt til drift, tilmelding eller betaling ovenfor.','Add a verified operational, registration or payment contact above.')}}</p> }
    }
    <div><button class="primary" [disabled]="!dirty()" (click)="save()">{{tr('Gem beskeder','Save notifications')}}</button>
    @if(dirty()){ <button class="outlined" (click)="reset(rule.tournamentId)">{{tr('Fortryd','Discard changes')}}</button> }</div>
    </fieldset>
  }
  @if(error()){<p role="alert">{{tr('Ændringen kunne ikke gennemføres. Genindlæs og kontrollér kontakterne.','Could not update notifications. Reload and check the contacts.')}}</p>}
  @if(saved()){<p role="status">{{tr('Gemt','Saved')}}</p>}
 </section>
 <section class="panel stack">
  <div data-guide-target="mail-history" class="bar"><h2>{{tr('Mailhistorik','Notification history')}}</h2>
   <button class="outlined" [disabled]="busy() || dirty()" (click)="load()">{{tr('Opdater','Refresh')}}</button></div>
  <p>{{tr('SMTP kan acceptere en mail, selvom den ikke når indbakken.','SMTP acceptance does not guarantee inbox delivery.')}}</p>
  @for(n of history();track n.id){
    <div class="event">
     <div><strong>{{label(n.kind)}}</strong> · {{n.recipient}}
       <small>@if(n.enquiryReference){ {{n.enquiryReference}} · }@if(n.registrationId){ {{name(n.tournamentId)}} · #{{n.registrationId}} · }{{n.createdUtc|date:'short':undefined:i.locale()}}</small></div>
     <div><span [class.warn]="n.failure">{{n.state==='Cancelled'?tr('Annulleret','Cancelled'):label(n.state)}}</span>
      <small>{{tr('Forsøg','Attempts')}} {{n.attempts}} @if(n.lastUtc){ · {{n.lastUtc|date:'short':undefined:i.locale()}} }</small>
      @if(n.failure){<small>{{label(n.failure)}}</small>}
      @if(n.retryUtc){<small>{{tr('Næste forsøg','Next attempt')}} {{n.retryUtc|date:'short':undefined:i.locale()}}</small>}
      @if(n.retry){<button class="outlined" [disabled]="dirty() || busy()" (click)="retry(n.id)">{{tr('Prøv igen','Retry')}}</button>}
     </div>
    </div>
  } @empty { <p>{{tr('Ingen beskeder endnu.','No notifications yet.')}}</p> }
 </section>`,
 changeDetection: ChangeDetectionStrategy.Eager,
 styles:`
 .panel{margin:1rem 0;overflow-wrap:anywhere}p,h2{margin:0}fieldset{border:0;min-width:0;padding:0}
 .scope,.bar,.contact,.check{display:flex;align-items:center;gap:1rem;flex-wrap:wrap}
 .bar{justify-content:space-between}.scope label{flex:1 1 11rem;min-width:0}
 select{width:100%;padding:.75rem;border-radius:.5rem;border:1px solid var(--surface-line);color:inherit;background:var(--surface)}
 .check{gap:.5rem;font-weight:500;flex-wrap:nowrap;min-height:var(--tap)}.check input{width:1.15rem;height:1.15rem;accent-color:var(--accent)}
 .event,.contact{padding:1rem 0;border-top:1px solid var(--surface-line)}
 .event{display:grid;grid-template-columns:1.45fr 1fr;gap:1rem}.contact strong{width:100%}
 small{display:block;color:var(--text-muted);margin:.3rem 0}.event span{display:inline-block;background:var(--success-fill);color:var(--success);font-size:.86rem;font-weight:700;border-radius:.4rem;padding:.3rem .6rem}
 .event .warn{background:var(--warning-fill);color:var(--warning)}@media(max-width:600px){.event{grid-template-columns:1fr;gap:.3rem}}
 `
})
export class NotificationSettings{
 readonly i=inject(I18nService);
 private readonly http=inject(HttpClient);
 private readonly url=environment.apiBaseUrl+'/api/admin/organization/notifications';
 readonly data=signal<Settings|null>(null);
 readonly busy=signal(false);
 readonly error=signal(false);
 readonly saved=signal(false);
 rule:Preference={tournamentId:0,version:0,inherit:false,language:'da',routes:[]};
 private baseline='';
 ngOnInit(){void this.load();}
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 label(key:string){const s=labels[key];return s?this.tr(...s):key;}
 name(id:number){return this.data()?.tournaments.find(t=>t.id===id)?.name;}
 history(){return this.data()?.history.filter(n=>!this.rule.tournamentId||n.tournamentId===this.rule.tournamentId)??[];}
 dirty(){return !!this.baseline && this.baseline!==JSON.stringify(this.rule);}
 reset(id:number){
   const d=this.data()!;
   this.saved.set(false);
   const p=d.preferences.find(x=>x.tournamentId===id);
   this.rule={tournamentId:id,version:p?.version??0,inherit:p?.inherit??id!==0,language:p?.language??'da',
     routes:d.contacts.map(c=>({...p?.routes.find(r=>r.contactId===c.id)??{contactId:c.id,registrations:false,payments:false,exceptions:false,enquiries:false}}))};
   this.baseline=JSON.stringify(this.rule);
 }
 async load(path='',body:unknown={}){
   this.busy.set(true);this.error.set(false);this.saved.set(false);
   try{
     if(path)await firstValueFrom(this.http.post(this.url+path,body));
     this.data.set(await firstValueFrom(this.http.get<Settings>(this.url)));
     this.reset(this.rule.tournamentId);this.saved.set(!!path);
   }catch{this.error.set(true);}finally{this.busy.set(false);}
 }
 save(){void this.load('/preferences/'+this.rule.tournamentId,{...this.rule,routes:this.rule.routes.filter(r=>r.registrations||r.payments||r.exceptions||r.enquiries)});}
 retry(id:string){void this.load('/'+id+'/retry');}
}
