import { Component, ViewChild, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { conditionLabel, environmentOptions, surfaces } from '../../core/playing-conditions';
import { Pitch, Venue, playingFormats } from '../../core/organizer';
import { ImageUpload } from '../../shared/image-upload';
import { SelectField } from '../../shared/select-field';
import { addressFields } from '../../shared/google-location';
import { VenueMap } from './venue-map';
@Component({selector:'app-venue-editor',imports:[FormsModule,VenueMap,ImageUpload,SelectField],template:`
  <fieldset class="panel stack" [disabled]="busy()"><legend>{{ tr('Spillested','Venue') }}</legend>
  <p class="muted">{{ tr('Søg efter stedet på Google Maps, eller udfyld adressen nedenfor.','Search for the location on Google Maps or enter the address below.') }}</p>
  @let d=venue().details;
  <app-venue-map [details]="d" [confirmAddress]="!!lookup" (searching)="lookup=null" (selected)="selectPlace($event)"
    (moved)="d.latitude=$event.lat;d.longitude=$event.lng" />
  @if(!lookup && (d.name || d.street)){
    <small>{{d.latitude==null || d.longitude==null
      ? tr('Afstandssøgning kræver koordinater. Vælg Placér markør og træk markøren til den rigtige indgang. Et stednavn eller en adresse er ikke nok.',
        'Radius searches require coordinates. Choose Position marker and drag the marker to the correct entrance. A name or address alone is insufficient.')
      : tr('Der er angivet koordinater til afstandssøgning.','Coordinates are set for radius searches.')}}</small>
  }
  @let address=lookup?.fields ?? d;
  <div class="form-grid">@for(field of fields;track field[0]){<label>{{ tr(field[1],field[2]) }}<input [ngModel]="address[field[0]]" (ngModelChange)="editAddress(field[0],$event)" [required]="field[0]==='street' && !(address.name||'').trim()"></label>}</div>
  @if(lookup){<div class="lookup-review"><p>{{ tr('Kontrollér navn og adresse i klubbens egne oplysninger, før de gemmes til fremtidige stævner.',
    'Check the name and address against your own club records before saving them for future tournaments.') }}</p>
    <button class="outlined" type="button" (click)="confirmPlace()">{{ tr('Bekræftet i egne oplysninger','Confirmed against club records') }}</button>
    <button class="neutral" type="button" (click)="lookup=null">{{ i.t().common.cancel }}</button></div>}
  <details><summary>{{ tr('Avanceret','Advanced') }}</summary>
    <label>{{ tr('Eget rutelink','Custom directions link') }}<input type="url" [(ngModel)]="d.directions"></label></details>
  <details><summary>{{ tr('Parkering og praktisk information','Parking and practical information') }}</summary><label>{{ tr('Parkering','Parking') }}<textarea [(ngModel)]="d.parking"></textarea></label>
  <app-image-upload [label]="tr('Parkeringskort','Parking map')" [src]="d.parkingMap && d.parkingMap.startsWith('/uploads/')?base+d.parkingMap:null"
      [busy]="busy()" (selected)="upload($event)" (remove)="d.parkingMap=''" />
  <details><summary>{{ tr('Link til parkeringskort','Parking map link') }}</summary><input type="url" [attr.aria-label]="tr('Link','Link')" [(ngModel)]="d.parkingMap"></details>
  <label>{{ tr('Praktisk information','Practical information') }}<textarea [(ngModel)]="d.practical"></textarea></label>
  </details>
  <label>{{ tr('Spillemiljø på spillestedet (valgfrit)','Venue environment (optional)') }}
    <app-select [label]="tr('Spillemiljø på spillestedet','Venue environment')" [options]="environments()" [(ngModel)]="d.environment" /></label>
  <h3>{{ tr('Baner og haller','Pitches and halls') }}</h3>
  @for(p of d.pitches;track p;let n=$index){<section class="pitch"><div class="form-grid">
    <label>{{ tr('Banenavn','Pitch name') }}<input [(ngModel)]="p.name"></label>
    <label>{{ tr('Banenummer eller kode','Pitch number or code') }}<input [(ngModel)]="p.identifier"></label>
    <label>{{ tr('Spillemiljø (valgfrit)','Playing environment (optional)') }}
      <app-select [label]="tr('Spillemiljø','Playing environment')" [options]="environments(true)" [(ngModel)]="p.environment" /></label>
    <label>{{ tr('Underlag (valgfrit)','Surface (optional)') }}
      <app-select [label]="tr('Underlag','Surface')" [options]="surfaceOptions()" [(ngModel)]="p.surface" /></label></div>
    <details><summary>{{ tr('Indstillinger','Settings') }}</summary>
      <label>{{ tr('Beskrivelse','Description') }}<input [(ngModel)]="p.description"></label>
      <label>{{ i.t().commercial.playingFormat }}<app-select [label]="i.t().commercial.playingFormat"
        [options]="formatOptions()" [ngModel]="isCustom(p)?'*':p.format" (ngModelChange)="chooseFormat(p,$event)" /></label>
      @if(isCustom(p)){<label>{{ tr('Andet spilleformat','Custom playing format') }}<input maxlength="40" [(ngModel)]="p.format"></label>}
      <label class="checkbox"><input type="checkbox" [(ngModel)]="p.active">{{ i.t().commercial.active }}</label>
      <button class="outlined" [disabled]="!n" (click)="d.pitches.splice(n-1,0,d.pitches.splice(n,1)[0])">↑ {{ tr('Flyt op','Move up') }}</button>
      <button class="danger" (click)="d.pitches.splice(n,1)">{{ i.t().commercial.remove }}</button>
    </details></section>}
  <div><button class="outlined" (click)="d.pitches.push({name:'',identifier:'',description:'',format:'',active:true,environment:'Unspecified',surface:'Unspecified'})">+ {{ tr('Tilføj bane','Add pitch') }}</button></div>
  @if(venue().id){<label class="checkbox"><input type="checkbox" [(ngModel)]="venue().archived">{{ tr('Arkiveret','Archived') }}</label>}
  <div class="row"><button class="primary" [disabled]="!!lookup || (!(d.name||'').trim() && !(d.street||'').trim())" (click)="save()">{{ tr('Gem spillested','Save venue') }}</button>
  <button class="neutral" (click)="cancel.emit()">{{ i.t().common.cancel }}</button></div>
  @if(error()){<p role="alert">{{ error() }}</p>}</fieldset>`,changeDetection: ChangeDetectionStrategy.Eager,
styles:`.pitch{padding:.75rem;border:1px solid var(--surface-line);border-radius:.5rem}.pitch .form-grid{grid-template-columns:repeat(2,minmax(0,1fr))}@media(max-width:600px){.pitch .form-grid{grid-template-columns:minmax(0,1fr)}}.pitch details{margin-top:.65rem}.pitch details>label{margin-block:.5rem}.lookup-review{border-left:3px solid var(--accent);padding-inline:1rem}`})
export class VenueEditor {
 readonly venue=input.required<Venue>();readonly saved=output<Venue>();readonly cancel=output<void>();
 readonly i=inject(I18nService);private http=inject(HttpClient);readonly busy=signal(false);readonly error=signal('');
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 readonly fields=[['name','Navn (valgfrit)','Name (optional)'],['street','Vejadresse','Street address'],['postalCode','Postnummer','Postal code'],
   ['city','By','City'],['country','Land','Country']] as const;
 @ViewChild(VenueMap) map?:VenueMap;
 lookup:{id:string;fields:ReturnType<typeof addressFields>}|null=null;
 private customFormats=new WeakSet<Pitch>();
 editAddress(field:typeof this.fields[number][0],value:string){
   if(this.lookup){this.lookup.fields[field]=value;return;}
   const venue=this.venue().details;
   if(venue[field]===value)return;
   venue[field]=value;
   if(field!=='name'){
     venue.placeId='';venue.latitude=null;venue.longitude=null;this.map?.reset();
   }
 }
 selectPlace(result:NonNullable<typeof this.lookup>){
   this.lookup={id:result.id,fields:{...result.fields,name:result.fields.name || this.venue().details.name}};
 }
 confirmPlace(){
   if(!this.lookup)return;
   Object.assign(this.venue().details,this.lookup.fields,{placeId:this.lookup.id,latitude:null,longitude:null});
   this.lookup=null;void this.map?.showMarker();
 }
 environments(pitch=false){return environmentOptions(this.i.language()==='da').filter(o=>!pitch||o.value!=='Mixed');}
 surfaceOptions(){return (['Unspecified',...surfaces] as const).map(value=>({value,label:conditionLabel(value,this.i.language()==='da')}));}
 formatOptions(){return [{value:'',label:'—'},...playingFormats.map(value=>({value,label:value})),{value:'*',label:this.tr('Andet','Custom')}];}
 isCustom(p:Pitch){return this.customFormats.has(p)||!!p.format&&!playingFormats.includes(p.format);}
 chooseFormat(p:Pitch,value:string){this.customFormats.delete(p);if(value==='*')this.customFormats.add(p);p.format=value==='*'?'':value;}
 readonly base=environment.apiBaseUrl;
 async upload(file:File){if(this.busy())return;this.busy.set(true);this.error.set('');
   try{const data=new FormData();data.append('file',file);const result=await firstValueFrom(this.http.post<{url:string}>(this.base+'/api/admin/organizer/venues/images',data));
     this.venue().details.parkingMap=new URL(result.url).pathname;
   }catch{this.error.set(this.i.t().setup.rulesImageUploadFailed);}finally{this.busy.set(false);}}
 async save(){if(this.lookup || this.busy())return;this.busy.set(true);this.error.set('');
   try{const v=this.venue();this.saved.emit(await firstValueFrom(this.http.post<Venue>(environment.apiBaseUrl+'/api/admin/organizer/venues/'+v.id,
     {version:v.version,archived:v.archived,details:v.details})));}catch(e){this.error.set((e as HttpErrorResponse).status===409?this.i.t().commercial.conflict:this.i.t().organization.changeFailed+' · '+Object.keys((e as HttpErrorResponse).error?.errors??{}).join(', '));}finally{this.busy.set(false);}}
}
