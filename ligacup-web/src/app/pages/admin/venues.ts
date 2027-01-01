import { Component, inject, signal, HostListener, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { conditionLabel } from '../../core/playing-conditions';
import { Venue, emptyVenue } from '../../core/organizer';
import { Confirmation } from '../../shared/confirmation';
import { VenueDialog } from './venue-dialog';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faLocationDot } from '@fortawesome/free-solid-svg-icons';
@Component({imports:[FormsModule,RouterLink,VenueDialog,FontAwesomeModule],template:`
  <header class="page-head"><h1>{{ tr('Spillesteder','Venues') }}</h1><button class="primary" (click)="edit(blank())">+ {{ tr('Nyt spillested','New venue') }}</button></header>
  <section class="panel venue-directory">
    <div class="venue-filters"><label>{{ tr('Søg efter spillesteder eller adresser','Search venues or addresses') }}<input type="search" [(ngModel)]="query"></label>
      <label class="checkbox"><input type="checkbox" [(ngModel)]="archived">{{ tr('Vis arkiverede','Show archived') }}</label></div>
    @for(v of visible();track v.id){<article>
      <div class="venue-main"><span class="pin"><fa-icon [icon]="pin" /></span><div><h2>{{ v.details.name || address(v) }}</h2>@if(v.details.name){<p>{{ address(v) }}</p>}
        <small>{{ label(v.details.environment,i.language()==='da') }} · {{ v.details.pitches.length }} {{ tr('baner','pitches') }} · {{ v.tournaments?.length || 0 }} {{ tr('stævner','tournaments') }}
          @if(v.archived){ · {{ tr('Arkiveret','Archived') }}}</small></div></div>
      <div class="row"><button class="outlined" [attr.aria-expanded]="shown===v.id" (click)="shown=shown===v.id?0:v.id">{{ shown===v.id?tr('Skjul','Hide'):tr('Vis','View') }}</button>
        <button class="outlined compact" (click)="edit(v)">{{ tr('Rediger','Edit') }}</button><button class="outlined" [class.danger]="!v.archived" [disabled]="saving()" (click)="archive(v)">{{ v.archived?tr('Genaktivér','Restore'):tr('Arkivér','Archive') }}</button></div>
      @if(shown===v.id){<div class="venue-details"><div><h3>{{ tr('Baner','Pitches') }}</h3>
        @for(p of v.details.pitches;track p.identifier){<p>{{ p.name }} · {{ p.identifier }} · {{ label(p.environment,i.language()==='da') }} · {{ label(p.surface,i.language()==='da') }}</p>} @empty{—}</div>
        <div><h3>{{ tr('Tilknyttede stævner','Associated tournaments') }}</h3>
        @for(t of v.tournaments;track t.slug){<a [routerLink]="['/admin/tournaments',t.slug]">{{ t.name }} →</a>} @empty{—}</div>
        @if(v.details.parking){<div><h3>{{ tr('Parkering','Parking') }}</h3><p>{{ v.details.parking }}</p></div>}</div>}
    </article>} @empty{<p>{{ tr('Ingen spillesteder','No venues') }}</p>}
  </section>
  @if(draft();as v){<app-venue-dialog [venue]="v" (saved)="done()" (cancel)="draft.set(null)" />}
  @if(message()){<p role="status">{{ message() }}</p>}`,changeDetection: ChangeDetectionStrategy.Eager,
styles:`
  .venue-directory{max-width:65rem}.venue-filters,article{display:flex;gap:1rem;align-items:center;justify-content:space-between;flex-wrap:wrap}
  .venue-filters{margin-bottom:1rem}.venue-filters>label:first-child{width:min(100%,26rem)}.checkbox{display:inline-flex;align-items:center;gap:.55rem}
  article{padding:1rem 0;border-top:1px solid var(--surface-line)}.venue-main{display:flex;align-items:flex-start;gap:.8rem}
  .pin{display:grid;place-items:center;width:2.5rem;height:2.5rem;background:var(--surface-raised);border-radius:.65rem;color:var(--text)}
  h2,h3,p{margin:0 0 .25rem}h2{font-size:1.15rem}h3{font-size:1rem}small{color:var(--text-muted)}
  .venue-details{flex-basis:100%;display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr));gap:1rem;background:var(--surface);padding:1rem;border-radius:.5rem}.venue-details a{display:block;padding:.25rem 0}`})
export class Venues {
 readonly i=inject(I18nService);private http=inject(HttpClient);private confirm=inject(Confirmation);readonly blank=emptyVenue;
 readonly rows=signal<Venue[]>([]);readonly draft=signal<Venue|null>(null);readonly message=signal('');query='';archived=false;private baseline='';
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 readonly label=conditionLabel;
 readonly pin=faLocationDot;readonly saving=signal(false);shown=0;
 address(v:Venue){return [v.details.street,[v.details.postalCode,v.details.city].filter(Boolean).join(' '),v.details.country].filter(Boolean).join(', ');}
 async archive(v:Venue){
   if(this.saving() || !await this.confirm.ask(v.archived?this.tr('Genaktivér spillestedet?','Restore this venue?'):this.tr('Arkivér spillestedet? Tilknyttede stævner beholder deres oplysninger.','Archive this venue? Associated tournaments keep their saved details.'), !v.archived))return;
   this.saving.set(true);
   try{await firstValueFrom(this.http.post(environment.apiBaseUrl+'/api/admin/organizer/venues/'+v.id,{version:v.version,archived:!v.archived,details:v.details}));this.done();}
   catch{this.message.set(this.i.t().organization.changeFailed);}finally{this.saving.set(false);}
 }
 constructor(){void this.load();}
 async load(){try{this.rows.set(await firstValueFrom(this.http.get<Venue[]>(environment.apiBaseUrl+'/api/admin/organizer/venues')));}catch{this.message.set(this.i.t().organization.listFailed);}}
 visible(){return this.rows().filter(v=>(this.archived || !v.archived) && (v.details.name+' '+this.address(v)).toLowerCase().includes(this.query.trim().toLowerCase()));}
 async edit(v:Venue){if(!await this.canDeactivate())return;this.draft.set(structuredClone(v));this.baseline=JSON.stringify(v);this.message.set('');}
 dirty(){return !!this.draft() && JSON.stringify(this.draft())!==this.baseline;}
 canDeactivate(){return !this.dirty() || this.confirm.ask(this.i.t().workspace.discard);}
 @HostListener('window:beforeunload',['$event']) warn(e:BeforeUnloadEvent){if(this.dirty())e.preventDefault();}
 async close(){if(await this.canDeactivate())this.draft.set(null);}
 done(){this.draft.set(null);this.message.set(this.i.t().common.saved);void this.load();}
}
