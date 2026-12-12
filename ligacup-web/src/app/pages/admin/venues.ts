import { Component, inject, signal, HostListener } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { Venue, emptyVenue } from '../../core/organizer';
import { Confirmation } from '../../shared/confirmation';
import { VenueEditor } from './venue-editor';
@Component({imports:[FormsModule,RouterLink,VenueEditor],template:`
  <header class="page-head"><h1>{{ tr('Spillesteder','Venues') }}</h1><button class="primary" (click)="edit(blank())">+ {{ tr('Nyt spillested','New venue') }}</button></header>
  @if(draft();as v){<app-venue-editor [venue]="v" (saved)="done()" (cancel)="close()" />}
  @else{<section class="panel stack"><label>{{ i.t().workspace.search }}<input type="search" [(ngModel)]="query"></label>
  <label><input type="checkbox" [(ngModel)]="archived">{{ tr('Vis arkiverede','Show archived') }}</label>
  @for(v of visible();track v.id){<article><h2>{{ v.details.name }}</h2><p>{{ v.details.street }} · {{ v.details.city }}</p>
    <p>{{ v.details.pitches.length }} {{ tr('baner','pitches') }}</p>
    <button (click)="edit(v)">{{ tr('Rediger','Edit') }}</button>
    @for(t of v.tournaments;track t.slug){ <a [routerLink]="['/admin/tournaments',t.slug]">{{ t.name }}</a> }
  </article>} @empty{<p>{{ tr('Ingen spillesteder','No venues') }}</p>}</section>}
  @if(message()){<p role="status">{{ message() }}</p>}`})
export class Venues {
 readonly i=inject(I18nService);private http=inject(HttpClient);private confirm=inject(Confirmation);readonly blank=emptyVenue;
 readonly rows=signal<Venue[]>([]);readonly draft=signal<Venue|null>(null);readonly message=signal('');query='';archived=false;private baseline='';
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 constructor(){void this.load();}
 async load(){try{this.rows.set(await firstValueFrom(this.http.get<Venue[]>(environment.apiBaseUrl+'/api/admin/organizer/venues')));}catch{this.message.set(this.i.t().organization.listFailed);}}
 visible(){return this.rows().filter(v=>(this.archived || !v.archived) && (v.details.name+' '+v.details.city).toLowerCase().includes(this.query.toLowerCase()));}
 async edit(v:Venue){if(!await this.canDeactivate())return;this.draft.set(structuredClone(v));this.baseline=JSON.stringify(v);this.message.set('');}
 dirty(){return !!this.draft() && JSON.stringify(this.draft())!==this.baseline;}
 canDeactivate(){return !this.dirty() || this.confirm.ask(this.i.t().workspace.discard);}
 @HostListener('window:beforeunload',['$event']) warn(e:BeforeUnloadEvent){if(this.dirty())e.preventDefault();}
 async close(){if(await this.canDeactivate())this.draft.set(null);}
 done(){this.draft.set(null);this.message.set(this.i.t().common.saved);void this.load();}
}
