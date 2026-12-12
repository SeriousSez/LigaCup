import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, HostListener, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Editor, Publication } from '../../core/commercial';
import { utcDateTime } from '../../core/date-time';
import { Confirmation } from '../../shared/confirmation';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';
import { StatusToast } from '../../shared/status-toast';
import { ListingDetail } from '../tournament/listing-detail';
import { AdminSetup } from './admin-setup';

@Component({
 imports:[FormsModule, DateTimePicker, SelectField, ListingDetail, StatusToast],
 template:`
  <h2>{{ c().publication }}</h2>
  @if(draft(); as d) {
   <nav class="tabs" [attr.aria-label]="c().publication">@for(key of sections; track key){
    <button type="button" [attr.aria-pressed]="section() === key" (click)="section.set(key)">{{ c()[key] }}</button> }</nav>
   <fieldset class="panel stack" [disabled]="busy()">
   @switch(section()){
    @case('publication'){
      <div class="row"><h3>{{ c().checklist }}</h3><span class="badge">{{ c()[d.publication] }}</span></div>
      <label class="row"><input type="checkbox" [(ngModel)]="d.resultsOnly">{{ c().resultsOnly }}</label>
      @if(d.required.length){ <p>{{ c().required }}</p><ul>@for(key of d.required;track key){<li>{{ label(key) }}</li>}</ul> }
      @else {<p>{{ c().ready }}</p>}
      <div class="row">@if(d.publication !== 'Published'){<button type="button" class="primary" (click)="publish('Published')">{{ c().publish }}</button>}
      @else{<button type="button" (click)="publish('Unpublished')">{{ c().unpublish }}</button>}
      <button (click)="section.set('preview')">{{ c().preview }}</button></div>
    }
    @case('presentation'){
      <h3>{{ c().presentation }}</h3>
      <label>{{ c().publicTitle }}<input maxlength="120" [placeholder]="d.preview.title" [(ngModel)]="d.publicTitle"></label>
      <label>{{ c().summary }}<textarea maxlength="320" [(ngModel)]="d.summary"></textarea></label>
      <label>{{ c().details }}<textarea rows="4" maxlength="4000" [(ngModel)]="d.details"></textarea></label>
      <label>{{ c().coverUrl }}<input type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="upload($event)"></label>
      @if(d.coverUrl){<div><img class="thumb" [src]="base+d.coverUrl" alt=""><button (click)="d.coverUrl=null">{{ c().remove }}</button></div>}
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
      <div class="row"><h3>{{ c().offerings }}</h3><button (click)="add()">{{ c().newOffer }}</button></div>
      @for(o of d.offerings;track o){
       <details class="offer" [open]="o.id === 0"><summary>{{ o.name || c().newOffer }} · {{ o.currency }}</summary><div class="fields">
        <label>{{ w.t().common.name }}<input maxlength="120" [(ngModel)]="o.name"></label>
        @for(key of categoryFields;track key){<label>{{ c()[key] }}<input [maxLength]="key==='level'?60:40" [(ngModel)]="o[key]"></label>}
        <label>{{ c().competition }}<app-select [label]="c().competition" [options]="competitions()" [ngModel]="o.competitionId || 0" (ngModelChange)="o.competitionId=$event || null" /></label>
        <label>{{ c().feeMinor }}<input type="number" step="1" min="0" [(ngModel)]="o.feeMinor"></label>
        <label>{{ c().currency }}<app-select [label]="c().currency" [options]="currencies" [(ngModel)]="o.currency" /></label>
        <label>{{ c().capacity }}<input type="number" step="1" min="0" [(ngModel)]="o.capacity"></label>
        <label>{{ c().order }}<input type="number" step="1" [(ngModel)]="o.sortOrder"></label>
        @for(key of windows;track key){<label>{{ c()[key] }}<app-date-time-picker [ariaLabel]="c()[key]" [(ngModel)]="o[key]" /></label>}
        <label class="row"><input type="checkbox" [(ngModel)]="o.active">{{ c().active }}</label>
        <label class="row"><input type="checkbox" [(ngModel)]="o.manuallyClosed">{{ c().manuallyClosed }}</label>
       </div><button (click)="remove(o)">{{ c().remove }}</button></details>
      }
    }
    @case('contacts'){
     <h3>{{ c().contacts }}</h3><p>{{ c().fallbackContacts }}</p>
     @for(contact of d.contactOptions;track contact.id){<label class="row"><input type="checkbox" [checked]="d.contactIds.includes(contact.id)" (change)="toggle(contact.id)">{{ contact.label }} {{ contact.email }}</label>}
    }
    @case('preview'){@if(dirty()){<p role="status">{{ c().savedPreview }}</p>}<p class="badge">{{ c().preview }} · {{ c()[d.publication] }}</p><app-listing-detail [listing]="d.preview" />}
   }
   @if(section() !== 'preview'){<div><button class="primary" [disabled]="!dirty()" (click)="save(d.publication)">{{ c().save }}</button></div>}
   </fieldset>
  } @else if(!failure()){<p role="status">{{ w.t().common.loading }}</p>}
  @if(failure()){<p role="alert">{{ failure() }} <button (click)="reload()">{{ w.t().editing.reload }}</button></p>}
  @if(saved()){<app-status-toast [message]="w.t().common.saved" (dismissed)="saved.set(false)" />}
 `,
 styles:`.tabs{display:flex;flex-wrap:wrap;gap:.45rem;margin-bottom:1rem}.tabs button[aria-pressed=true]{background:var(--forest);color:white}.fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,13rem),1fr));gap:.9rem}.offer{padding:1rem;border:1px solid var(--surface-line)}summary{cursor:pointer;font-weight:700;min-height:44px}.offer .fields{margin-block:1rem}.thumb{max-height:6rem}fieldset{min-width:0}.row input[type=checkbox]{width:auto}`
})
export class CommercialEditor {
 readonly w=inject(AdminSetup); readonly c=computed(()=>this.w.t().commercial);
 private readonly http=inject(HttpClient); private readonly confirm=inject(Confirmation);
 readonly base=environment.apiBaseUrl; readonly draft=signal<Editor|null>(null);
 readonly sections=['publication','presentation','offerings','registration','contacts','preview'] as const;
 readonly section=signal<typeof this.sections[number]>('publication');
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
 add(){this.draft()!.offerings.push({id:0,name:'',age:null,level:null,playingFormat:null,competitionId:null,capacity:null,feeMinor:0,currency:'DKK',opensUtc:null,closesUtc:null,active:true,manuallyClosed:false,sortOrder:this.draft()!.offerings.length});}
 async remove(o:Editor['offerings'][number]){if(await this.confirm.ask(this.w.t().common.confirmDelete))this.draft()!.offerings=this.draft()!.offerings.filter(item=>item!==o);}
 toggle(id:number){const d=this.draft()!;d.contactIds=d.contactIds.includes(id)?d.contactIds.filter(v=>v!==id):[...d.contactIds,id];}
 async upload(event:Event){
   const file=(event.target as HTMLInputElement).files?.[0]; if(!file)return;
   this.busy.set(true);
   try{const r=await firstValueFrom(this.w.api.uploadRulesImage(file,this.currentId));this.draft()!.coverUrl=new URL(r.url).pathname;}
   catch{this.failure.set(this.w.t().setup.rulesImageUploadFailed);}finally{this.busy.set(false);}
 }
 async publish(state:Publication){if(await this.confirm.ask(this.c()[state==='Published'?'publish':'unpublish']+'?'))await this.save(state);}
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
