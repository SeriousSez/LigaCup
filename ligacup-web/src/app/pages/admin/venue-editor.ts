import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { Venue } from '../../core/organizer';
import { ImageUpload } from '../../shared/image-upload';
import { VenueMap } from './venue-map';
@Component({selector:'app-venue-editor',imports:[FormsModule,VenueMap,ImageUpload],template:`
  <fieldset class="panel stack" [disabled]="busy()"><legend>{{ tr('Spillested','Venue') }}</legend>
  <p class="muted">{{ tr('Søg efter stedet på Google Maps, eller udfyld adressen nedenfor.','Search for the location on Google Maps or enter the address below.') }}</p>
  <app-venue-map (placeId)="venue().details.placeId=$event" />
  @let d=venue().details;
  <div class="form-grid">@for(field of fields;track field[0]){<label>{{ tr(field[1],field[2]) }}<input [(ngModel)]="d[field[0]]" [required]="field[0]==='name'"></label>}</div>
  <details><summary>{{ tr('Rute og koordinater','Directions and coordinates') }}</summary><div class="form-grid">
    <label>{{ tr('Eget rutelink','Custom directions link') }}<input type="url" [(ngModel)]="d.directions"></label>
    <label>Google Place ID<input [(ngModel)]="d.placeId"></label>
    <label>{{ tr('Breddegrad','Latitude') }}<input type="number" step="any" [(ngModel)]="d.latitude"></label>
    <label>{{ tr('Længdegrad','Longitude') }}<input type="number" step="any" [(ngModel)]="d.longitude"></label></div></details>
  <details><summary>{{ tr('Parkering og praktisk information','Parking and practical information') }}</summary><label>{{ tr('Parkering','Parking') }}<textarea [(ngModel)]="d.parking"></textarea></label>
  <app-image-upload [label]="tr('Parkeringskort','Parking map')" [src]="d.parkingMap && d.parkingMap.startsWith('/uploads/')?base+d.parkingMap:null"
      [busy]="busy()" (selected)="upload($event)" (remove)="d.parkingMap=''" />
  <details><summary>{{ tr('Link til parkeringskort','Parking map link') }}</summary><input type="url" [attr.aria-label]="tr('Link','Link')" [(ngModel)]="d.parkingMap"></details>
  <label>{{ tr('Praktisk information','Practical information') }}<textarea [(ngModel)]="d.practical"></textarea></label>
  </details><h3>{{ tr('Baner','Pitches') }}</h3>
  @for(p of d.pitches;track p;let n=$index){<div class="form-grid">
    <label>{{ tr('Banenavn','Pitch name') }}<input [(ngModel)]="p.name"></label>
    <label>{{ tr('Banenummer eller kode','Pitch number or code') }}<input [(ngModel)]="p.identifier"></label>
    <details><summary>{{ tr('Indstillinger','Settings') }}</summary>
      <label>{{ tr('Beskrivelse','Description') }}<input [(ngModel)]="p.description"></label>
      <label>{{ i.t().commercial.playingFormat }}<input [(ngModel)]="p.format"></label>
      <label class="checkbox"><input type="checkbox" [(ngModel)]="p.active">{{ i.t().commercial.active }}</label>
      <button [disabled]="!n" (click)="d.pitches.splice(n-1,0,d.pitches.splice(n,1)[0])">↑ {{ tr('Flyt op','Move up') }}</button>
      <button (click)="d.pitches.splice(n,1)">{{ i.t().commercial.remove }}</button>
    </details></div>}
  <div><button (click)="d.pitches.push({name:'',identifier:'',description:'',format:'',active:true})">+ {{ tr('Tilføj bane','Add pitch') }}</button></div>
  @if(venue().id){<label class="checkbox"><input type="checkbox" [(ngModel)]="venue().archived">{{ tr('Arkiveret','Archived') }}</label>}
  <div class="row"><button class="primary" [disabled]="!d.name.trim()" (click)="save()">{{ tr('Gem spillested','Save venue') }}</button>
  <button (click)="cancel.emit()">{{ i.t().common.cancel }}</button></div>
  @if(error()){<p role="alert">{{ error() }}</p>}</fieldset>`})
export class VenueEditor {
 readonly venue=input.required<Venue>();readonly saved=output<Venue>();readonly cancel=output<void>();
 readonly i=inject(I18nService);private http=inject(HttpClient);readonly busy=signal(false);readonly error=signal('');
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 readonly fields=[['name','Navn','Name'],['street','Vejadresse','Street address'],['postalCode','Postnummer','Postal code'],
   ['city','By','City'],['country','Land','Country']] as const;
 readonly base=environment.apiBaseUrl;
 async upload(file:File){if(this.busy())return;this.busy.set(true);this.error.set('');
   try{const data=new FormData();data.append('file',file);const result=await firstValueFrom(this.http.post<{url:string}>(this.base+'/api/admin/organizer/venues/images',data));
     this.venue().details.parkingMap=new URL(result.url).pathname;
   }catch{this.error.set(this.i.t().setup.rulesImageUploadFailed);}finally{this.busy.set(false);}}
 async save(){if(this.busy())return;this.busy.set(true);this.error.set('');
   try{const v=this.venue();this.saved.emit(await firstValueFrom(this.http.post<Venue>(environment.apiBaseUrl+'/api/admin/organizer/venues/'+v.id,
     {version:v.version,archived:v.archived,details:v.details})));}catch(e){this.error.set((e as HttpErrorResponse).status===409?this.i.t().commercial.conflict:this.i.t().organization.changeFailed+' · '+Object.keys((e as HttpErrorResponse).error?.errors??{}).join(', '));}finally{this.busy.set(false);}}
}
