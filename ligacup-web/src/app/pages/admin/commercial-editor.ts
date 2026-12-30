import { TournamentShare } from '../../shared/tournament-share';
import { defaultConditions } from '../../core/playing-conditions';
import { ConditionsEditor } from './conditions-editor';
import { ImageUpload } from '../../shared/image-upload';
import { minorUnits,moneyText } from '../../core/organizer';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, HostListener, computed, effect, inject, signal, untracked, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Editor, Publication, selectedContacts } from '../../core/commercial';
import { utcDateTime } from '../../core/date-time';
import { Confirmation } from '../../shared/confirmation';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';
import { StatusToast } from '../../shared/status-toast';
import { ListingDetail } from '../tournament/listing-detail';
import { AdminSetup } from './admin-setup';

@Component({
 imports:[TournamentShare,ConditionsEditor,ImageUpload,RouterLink, FormsModule, DateTimePicker, SelectField, ListingDetail, StatusToast],
 template:`
  <h2>{{ c().publication }}</h2>
  @if(draft(); as d) {
   <label class="section-choice">{{ c().manageSection }}
     <app-select [label]="c().manageSection" [options]="sectionOptions()" [ngModel]="section()" (ngModelChange)="section.set($event)" />
   </label>
   <fieldset class="panel stack" [disabled]="busy()">
   @switch(section()){
    @case('publication'){
      <div class="row"><h3>{{ c().checklist }}</h3><span class="badge">{{ c()[d.publication] }}</span></div>
      <label class="row"><input type="checkbox" [(ngModel)]="d.resultsOnly">{{ c().resultsOnly }}</label>
      @let items = readiness(d);
      <ul class="checklist">@for(item of items;track item.key){
        <li><span [class.done]="item.done">{{ item.done ? '✓' : '○' }} {{ label(item.key) }}</span>
          @if(item.key === 'dates' && !w.detail()?.tournament?.tournamentDateUtc){
            <a [routerLink]="['/admin/tournaments',$safeNavigationMigration(w.detail()?.tournament?.slug),'settings']">{{ c().missing }}</a>
          } @else {<button class="outlined" type="button" (click)="section.set(item.section)">{{ item.done ? c().complete : c().missing }}</button>}
        </li>
      }</ul>
      @if(!d.resultsOnly && (!d.summary || !d.coverUrl)){<p>{{ c().optional }} · <button class="outlined" (click)="section.set('presentation')">{{ [!d.summary ? c().summary : '',!d.coverUrl ? c().coverUrl : ''].filter(truthy).join(' · ') }}</button></p>}
      <p role="status">{{ ready(d) ? c().ready : c().required }}</p>
      <div class="row"><app-tournament-share [organizer]="true" [id]="d.preview.id" [published]="d.publication === 'Published'" />@if(d.publication !== 'Published'){<button type="button" class="primary" [disabled]="!ready(d)" (click)="publish('Published')">{{ c().publish }}</button>}
      @else{<button class="danger" type="button" (click)="publish('Unpublished')">{{ c().unpublish }}</button>}</div>
    }
    @case('presentation'){
      <h3>{{ c().presentation }}</h3><app-conditions-editor [value]="d.conditions" />
      <label>{{ c().publicTitle }}<input maxlength="120" [placeholder]="d.preview.title" [(ngModel)]="d.publicTitle"></label>
      <label>{{ c().summary }}<textarea maxlength="320" [(ngModel)]="d.summary"></textarea></label>
      <label>{{ c().details }}<textarea rows="4" maxlength="4000" [(ngModel)]="d.details"></textarea></label>
      <app-image-upload [label]="c().coverUrl" [src]="d.coverUrl ? base+d.coverUrl : null" [busy]="busy()" (selected)="upload($event)" (remove)="d.coverUrl=null" />
      <div class="fields"><label>{{ c().venue }}<input maxlength="160" [(ngModel)]="d.venue"></label>
      <label>{{ c().address }}<input maxlength="240" [(ngModel)]="d.address"></label></div>
      <label>{{ c().locationUrl }}<input type="url" maxlength="500" [(ngModel)]="d.locationUrl"></label>
      <label>{{ c().endsUtc }}<app-date-time-picker [ariaLabel]="c().endsUtc" [(ngModel)]="d.endsUtc" /></label><small>{{ c().detailsHelp }}</small>
    }
    @case('registration'){
      <h3>{{ c().registration }}</h3><div class="fields">
      @for(key of windows;track key){<label>{{ c()[key] }}<app-date-time-picker [ariaLabel]="c()[key]" [(ngModel)]="d[key]" /></label>}</div>
      <p>{{ c().defaultDates }}</p>
    }
    @case('offerings'){
      <div class="row"><h3>{{ c().offerings }}</h3><button class="outlined" (click)="add()">{{ c().newOffer }}</button></div>
      @for(o of d.offerings;track o){
       <details class="offer" [open]="o.id === 0"><summary>{{ o.name || c().newOffer }} · {{ o.currency }}</summary><div class="fields">
        <label>{{ w.t().common.name }}<input maxlength="120" [(ngModel)]="o.name"></label>
        @for(key of categoryFields;track key){<label>{{ c()[key] }}<input [maxLength]="key==='level'?60:40" [(ngModel)]="o[key]"></label>}
        <label>{{ c().competition }}<app-select [label]="c().competition" [options]="competitions()" [ngModel]="o.competitionId || 0" (ngModelChange)="o.competitionId=$event || null" /></label>
        <label>{{ o.pricingModel==='PerPlayer' ? (w.i18n.language()==='da'?'Gebyr pr. spiller':'Fee per player') : c().feeMinor }}<input inputmode="decimal" [ngModel]="amountText(o)" (ngModelChange)="editAmount(o,$event)"></label>
        <label>{{ c().currency }}<app-select [label]="c().currency" [options]="currencies" [(ngModel)]="o.currency" /></label>
        <label>{{ c().capacity }}<input type="number" step="1" min="0" [(ngModel)]="o.capacity"></label>
        <label>{{ c().order }}<input type="number" step="1" [(ngModel)]="o.sortOrder"></label>
        @for(key of windows;track key){<label>{{ c()[key] }}<app-date-time-picker [ariaLabel]="c()[key]" [(ngModel)]="o[key]" /></label>}
        <label class="row"><input type="checkbox" [(ngModel)]="o.active">{{ c().active }}</label>
        <label class="row"><input type="checkbox" [(ngModel)]="o.manuallyClosed">{{ c().manuallyClosed }}</label>
       </div><app-conditions-editor [value]="o.conditions" [defaults]="d.conditions" />
       <button class="danger" (click)="remove(o)">{{ c().remove }}</button></details>
      }
    }
    @case('contacts'){
     <h3>{{ c().contacts }}</h3><a [routerLink]="['/admin/org/plan',w.slug(),'practical']">{{ c().contacts }} ↗</a><p><strong>{{ d.contactIds.length ? c().customContacts : c().inheritedContacts }}</strong></p><p>{{ c().fallbackContacts }}</p>
     @for(contact of d.contactOptions;track contact.id){<label class="row"><input type="checkbox" [checked]="d.contactIds.length ? d.contactIds.includes(contact.id) : contact.tournamentDefault"
       [disabled]="selected(d).length===1 && selected(d)[0].id===contact.id" (change)="toggle(contact.id)">{{ contact.label }} {{ contact.email }}</label>}
     @if(d.contactIds.length){<button class="outlined" (click)="d.contactIds=[]">{{ c().restoreContacts }}</button>}
    }
    @case('preview'){@if(dirty()){<p role="status">{{ c().savedPreview }}</p>}<p class="badge">{{ c().preview }} · {{ c()[d.publication] }}</p><a [routerLink]="['/preview',w.slug()]">{{ c().preview }} ↗</a><app-listing-detail [listing]="d.preview" />}
   }
   @if(section() !== 'preview' && dirty()){<div><button class="primary" [disabled]="!dirty()" (click)="save(d.publication)">{{ c().save }}</button></div>}
   </fieldset>
  } @else if(!failure()){<p role="status">{{ w.t().common.loading }}</p>}
  @if(failure()){<p role="alert">{{ failure() }} <button class="outlined" (click)="reload()">{{ w.t().editing.reload }}</button></p>}
  @if(saved()){<app-status-toast [message]="w.t().common.saved" (dismissed)="saved.set(false)" />}
 `,
 changeDetection: ChangeDetectionStrategy.Eager,
 styles:`.section-choice{display:grid;gap:.3rem;max-width:23rem;margin-bottom:1rem}.checklist{padding:0;list-style:none;margin:0}.checklist li{display:flex;align-items:center;justify-content:space-between;gap:.5rem;padding:.3rem 0;border-bottom:1px solid var(--surface-line)}.checklist button{border:0;text-decoration:underline;color:var(--forest)}.checklist .done{font-weight:650}.fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,13rem),1fr));gap:.9rem}.offer{padding:1rem;border:1px solid var(--surface-line)}summary{cursor:pointer;font-weight:700;min-height:44px}.offer .fields{margin-block:1rem}.thumb{max-height:6rem}fieldset{min-width:0}.row input[type=checkbox]{width:auto}`
})
export class CommercialEditor {
 readonly w=inject(AdminSetup); readonly c=computed(()=>this.w.t().commercial);
 private readonly http=inject(HttpClient); private readonly confirm=inject(Confirmation);
 readonly base=environment.apiBaseUrl; readonly draft=signal<Editor|null>(null);
 readonly sections=['publication','presentation','offerings','registration','contacts','preview'] as const;
 readonly section=signal<typeof this.sections[number]>('publication');
 readonly sectionOptions = computed(() => this.sections.map(value => ({value, label:this.c()[value]})));
 readonly truthy = Boolean;
 readiness(d:Editor) {
   type Section = typeof this.sections[number];
   const item = (key:string, section:Section, done:boolean) => ({key, section, done});
   const title = !!(d.publicTitle?.trim() || this.w.detail()?.tournament.name);
   const rows = [item('publicTitle','presentation',title)];
   if (d.resultsOnly) return rows;
   const start = this.w.detail()?.tournament.tournamentDateUtc;
   const validWindow = (opens:string|null, closes:string|null) => !opens || !closes || Date.parse(closes) > Date.parse(opens);
   return [...rows, item('dates','presentation', !!start && (!d.endsUtc || Date.parse(d.endsUtc) >= Date.parse(start))),
     item('venue','presentation',!!(d.venue?.trim() || (d as Partial<import('../../core/organizer').PlanEditor>).planning?.venueSnapshot)),
     item('offerings','offerings',d.offerings.some(o=>o.active) && d.offerings.every(o=>!!o.name.trim() && Number.isInteger(o.feeMinor) && o.feeMinor>=0 && (!o.currency ? false : ['DKK','EUR','SEK'].includes(o.currency)) && (o.capacity===null || (Number.isInteger(o.capacity) && o.capacity>=0)))),
     item('registration','registration',validWindow(d.opensUtc,d.closesUtc) && d.offerings.every(o=>validWindow(o.opensUtc??d.opensUtc,o.closesUtc??d.closesUtc))),
     item('contacts','contacts',selectedContacts(d).length > 0)];
 }
 ready(d:Editor){return this.readiness(d).every(item=>item.done);}
 private amounts = new WeakMap<Editor['offerings'][number],string>();
 amountText(o:Editor['offerings'][number]){return this.amounts.get(o)??moneyText(o.feeMinor,o.currency,this.w.i18n.language()==='da');}
 editAmount(o:Editor['offerings'][number],s:string){this.amounts.set(o,s);o.feeMinor=minorUnits(s,o.currency)??-1;o.inheritFee=false;
   o.pricingModel=o.feeMinor===0?'Free':o.pricingModel==='PerPlayer'?'PerPlayer':'PerTeam';}
 readonly windows=['opensUtc','closesUtc'] as const;
 readonly currencies = ['DKK','EUR','SEK'].map(value => ({value,label:value}));
 readonly categoryFields=['age','level','playingFormat'] as const;
 readonly cups=signal<{id:number;name:string}[]>([]);
 readonly competitions=computed(()=>[{value:0,label:this.c().unassigned},...this.cups().map(t=>({value:t.id,label:t.name}))]);
 readonly saved=signal(false); readonly busy=signal(false); readonly failure=signal('');
 private baseline=''; private currentId=0;
 constructor(){effect(()=>{const id=this.w.detail()?.tournament.id; if(id && id!==this.currentId) untracked(()=>void this.load(id));});}
 label(key:string){return this.c()[key as keyof ReturnType<typeof this.c>] ?? key;}
 private url(){return this.base+'/api/admin/commercial/'+this.currentId;}
 private accept(d:Editor){this.draft.set(d);this.baseline=JSON.stringify(d);}
 private async load(id:number){
   this.currentId=id; this.draft.set(null);this.failure.set('');this.section.set('publication');
   try{const [d,cups]=await Promise.all([firstValueFrom(this.http.get<Editor>(this.url())),firstValueFrom(this.w.api.getTournaments(true))]);
     if(this.currentId===id){this.cups.set(cups);this.accept(d);}
   }catch{if(this.currentId===id)this.failure.set(this.w.t().organization.listFailed);}
 }
 dirty(){return !!this.draft() && JSON.stringify(this.draft()) !== this.baseline;}
 canDeactivate(){return !this.busy() && (!this.dirty() || this.confirm.ask(this.w.t().workspace.discard));}
 @HostListener('window:beforeunload',['$event']) warn(e:BeforeUnloadEvent){if(this.dirty())e.preventDefault();}
 async reload(){if(await this.canDeactivate())await this.load(this.currentId);}
 add(){this.draft()!.offerings.push({conditions:defaultConditions(true),id:0,name:'',age:null,level:null,playingFormat:null,competitionId:null,capacity:null,feeMinor:0,currency:'DKK',opensUtc:null,closesUtc:null,active:true,manuallyClosed:false,sortOrder:this.draft()!.offerings.length});}
 async remove(o:Editor['offerings'][number]){if(await this.confirm.ask(this.w.t().common.confirmDelete))this.draft()!.offerings=this.draft()!.offerings.filter(item=>item!==o);}
 readonly selected = selectedContacts;
 toggle(id:number){
   const d=this.draft()!;
   const selected=selectedContacts(d).map(c=>c.id);
   d.contactIds=selected.includes(id)?selected.filter(v=>v!==id):[...selected,id];
 }
 async upload(file:File){
   this.busy.set(true);
   try{const r=await firstValueFrom(this.w.api.uploadRulesImage(file,this.currentId));this.draft()!.coverUrl=new URL(r.url).pathname;}
   catch{this.failure.set(this.w.t().setup.rulesImageUploadFailed);}finally{this.busy.set(false);}
 }
 async publish(state:Publication){if(await this.confirm.ask(this.c()[state==='Published'?'publish':'unpublish']+'?', state === 'Unpublished'))await this.save(state);}
 async save(publication:Publication){
   const d=this.draft(); if(!d || this.busy())return;
   const {preview,required,contactOptions,...body}=structuredClone(d);
   this.busy.set(true);this.failure.set('');this.saved.set(false);
   try{const r=await firstValueFrom(this.http.post<Editor>(this.url(),{...body,publication,endsUtc:utcDateTime(body.endsUtc),opensUtc:utcDateTime(body.opensUtc),closesUtc:utcDateTime(body.closesUtc),
     offerings:body.offerings.map(o=>({...o,opensUtc:utcDateTime(o.opensUtc),closesUtc:utcDateTime(o.closesUtc)}))}));
     this.accept(r);this.saved.set(true);await this.w.reload();
   }catch(error){const e=error as HttpErrorResponse;const key=Object.keys(e.error?.errors ?? {})[0];
     this.failure.set(e.status===409?this.c().conflict:key?this.c().invalid+' · '+this.label(key):this.w.t().organization.changeFailed);
   }finally{this.busy.set(false);}
 }
}
