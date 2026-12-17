import { Component, ElementRef, computed, effect, inject, input, output, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ClubLocation } from '../core/accounts';
import { ExternalContentConsent } from '../core/external-content-consent';
import { I18nService } from '../core/i18n/i18n.service';
import { GooglePlace, Point, googleMaps, point } from './google-location';
import { SelectField } from './select-field';

type Cities = Record<string,[string,number,number][]>;
let cities:Promise<Cities>|undefined;

export function validLocation(p:ClubLocation|null,country:string) {
  if(!p)return true;
  const {latitude:y, longitude:x}=p;
  return !!p.displayName.trim() && p.country===country && (
    y===null && x===null || !p.placeId && y!=null && x!=null && Math.abs(y)<=90 && Math.abs(x)<=180);
}

export async function resolvePlace(place:GooglePlace,country:string):Promise<Point> {
  await place.fetchFields({fields:['location','addressComponents']});
  const code=place.addressComponents?.find(c=>c.types.includes('country'))?.shortText;
  if(!place.location || code?.toUpperCase()!==country)throw Error('location');
  return point(place.location);
}

@Component({
  selector:'app-club-location',imports:[FormsModule,SelectField],
  template:`
    <label>{{label()}}
      <app-select [label]="label()" [options]="choices()" [placeholder]="da()?'Vælg by eller sted':'Select a city or place'"
        [ngModel]="value()?.displayName || null" (ngModelChange)="choose($event)"/>
    </label>
    @if(!discovery()){<small>{{da()?'Angiv klubbens by for at finde relevante stævner i nærheden.':'Choose your club’s city to find nearby tournaments.'}}</small>}
    <div class="tools">
      <button type="button" class="link" (click)="manual.set(!manual())">{{da()?'Angiv selv':'Enter manually'}}</button>
      <button type="button" class="link" (click)="mode.set(mode()?'':'search')">{{da()?'Søg med Google Maps':'Search with Google Maps'}}</button>
      @if(value()){<button type="button" class="link" (click)="clear()">{{da()?'Ryd sted':'Clear location'}}</button>}
    </div>
    @if(manual()){
      <div class="manual">
        <label>{{da()?'By eller klub':'City or club'}}<input maxlength="120" autocomplete="off" [ngModel]="value()?.displayName" (ngModelChange)="update('displayName',$event)"/></label>
        <label>{{da()?'Breddegrad':'Latitude'}}<input type="number" step="any" min="-90" max="90" [ngModel]="value()?.latitude" (ngModelChange)="update('latitude',$event)"/></label>
        <label>{{da()?'Længdegrad':'Longitude'}}<input type="number" step="any" min="-180" max="180" [ngModel]="value()?.longitude" (ngModelChange)="update('longitude',$event)"/></label>
      </div>
      <small>{{da()?'Brug kun klubbens placering. Begge koordinater kræves for at vise afstand.':'Use the club location only. Both coordinates are needed to show distances.'}}</small>
      @if(!valid()){<small role="alert">{{da()?'Kontrollér sted og koordinater.':'Check location name and coordinates.'}}</small>}
    }
    @if(value()?.placeId){
      <small>{{da()?'Sted tilknyttet via Google Maps':'Place linked through Google Maps'}}</small>
      @if(discovery() && !resolved()){
        <button type="button" class="outlined" (click)="mode.set('resolve')">{{da()?'Brug gemt sted':'Use saved place'}}</button>
      }
    }
    @if(mode()){
      <div class="provider">
        @if(!consent.allows('googleMaps')){
          <small>{{da()?'Google modtager din IP-adresse og din søgning.':'Google receives your IP address and search.'}}
            <a href="https://policies.google.com/privacy" target="_blank" rel="noopener noreferrer">{{da()?'Privatliv':'Privacy'}}</a></small>
          <button type="button" class="outlined" (click)="consent.setAllowed('googleMaps',true)">{{da()?'Tillad Google Maps':'Allow Google Maps'}}</button>
          <button type="button" class="neutral" (click)="mode.set('')">{{da()?'Nej tak':'No thanks'}}</button>
        }@else if(failed()){
          <small role="status">{{da()?'Stedet er utilgængeligt. Vælg en by eller angiv stedet selv.':'Place unavailable. Select a city or enter a location manually.'}}</small>
        }@else{
          @if(mode()==='search' && !discovery()){
            <label>{{da()?'Dit navn for stedet':'Your label for this place'}}<input maxlength="120" [(ngModel)]="nickname" [placeholder]="club()"/></label>
          }
          <div #host [hidden]="mode()==='resolve'"></div>
          <small>Google Maps · <a href="https://maps.google.com/help/terms_maps/" target="_blank" rel="noopener">{{da()?'Vilkår':'Terms'}}</a></small>
        }
      </div>
    }
    <small class="credit">{{da()?'Bydata':'City data'}} · <a href="https://www.geonames.org/" target="_blank" rel="noopener">GeoNames</a> · <a href="https://creativecommons.org/licenses/by/4.0/" target="_blank" rel="noopener">CC BY 4.0</a></small>
  `,
  styles:`
    :host,label,.provider{display:grid;min-width:0;gap:.38rem;align-content:start}
    .tools{display:flex;gap:.25rem .9rem;align-items:center;flex-wrap:wrap}
    .tools button{padding:0;min-height:1.75rem;background:none;color:var(--forest);font-size:.87rem;text-decoration:underline;border:0}
    .manual{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,9rem),1fr));gap:.5rem}
    .provider{padding:.75rem;border:1px solid var(--surface-line);border-radius:var(--control-radius)}
    small{color:var(--text-muted)}.credit{font-size:.72rem}.credit a{color:inherit}input,app-select{margin:0;width:100%;min-width:0}
  `
})
export class ClubLocationField {
  readonly country=input.required<string>();
  readonly value=input.required<ClubLocation|null>();
  readonly changed=output<ClubLocation|null>();
  readonly discovery=input(false);
  readonly club=input('');
  readonly coordinates=output<Point|null>();
  readonly resolved=input(false);
  readonly i=inject(I18nService);
  readonly da=computed(()=>this.i.language()==='da');
  readonly label=computed(()=>this.discovery()?(this.da()?'Søg nær':'Search near'):(this.da()?'Klubbens placering':'Club location'));
  readonly consent=inject(ExternalContentConsent);
  readonly manual=signal(false);
  readonly mode=signal<''|'search'|'resolve'>('');
  readonly failed=signal(false);
  readonly host=viewChild<ElementRef<HTMLElement>>('host');
  private readonly data=signal<Cities>({});
  readonly places=computed(()=>this.data()[this.country()]??[]);
  readonly choices=computed(()=>{
    const list=this.places().map(([value])=>({value,label:value}));
    const current=this.value()?.displayName;
    if(current && !list.some(o=>o.value===current))list.unshift({value:current,label:current});
    return list;
  });
  nickname='';
  valid(){return validLocation(this.value(),this.country());}
  private set(p:ClubLocation|null){
    this.changed.emit(p);
    this.mode.set('');
    this.manual.set(false);
  }
  clear(){this.set(null);}
  choose(name:string){
    const city=this.places().find(([n])=>n===name);
    if(city)this.set({displayName:name,locality:name,latitude:city[1],longitude:city[2],country:this.country(),placeId:null});
  }
  update(key:'displayName'|'latitude'|'longitude',v:string|number|null){
    const prior=this.value();
    const p={displayName:'',latitude:null,longitude:null,...prior,country:this.country(),placeId:null,locality:null,[key]:v};
    if(key==='displayName' && prior?.locality)p.latitude=p.longitude=null;
    this.changed.emit(!p.displayName && p.latitude==null && p.longitude==null?null:p);
  }

  constructor(){
    cities??=fetch('/assets/cities.json').then(r=>r.json()).catch(()=>({}));
    void cities.then(data=>this.data.set(data));
    effect(()=>{
      this.country();
      this.mode.set('');this.manual.set(false);
    });
    effect(()=>{
      if(!this.mode())this.failed.set(false);
      if(!this.consent.allows('googleMaps') && this.discovery())this.coordinates.emit(null);
    });
    // Match the public venue consent boundary. Destroy the SDK context on withdrawal or completion.
    effect(cleanup=>{
      const host=this.host()?.nativeElement, country=this.country(), mode=this.mode();
      const id=mode==='resolve'?this.value()?.placeId:null;
      if(!host || !mode || !this.consent.allows('googleMaps'))return;
      const frame=document.createElement('iframe'), language=this.i.language();
      const session=new AbortController(), signal=session.signal;
      const fail=()=>{if(!signal.aborted)this.failed.set(true);};
      frame.title=this.label();
      frame.style.cssText='width:100%;height:17rem;border:0;display:block';
      frame.addEventListener('load',async()=>{
        try{
          const context=frame.contentWindow!;
          context.addEventListener('ligacup-maps-error',fail,{signal});
          const maps=await googleMaps(language,context,signal);
          signal.throwIfAborted();
          const {PlaceAutocompleteElement,Place}=await maps.importLibrary('places');
          signal.throwIfAborted();
          const select=async(place:GooglePlace)=>{
            try{
              const coords=await resolvePlace(place,country);
              if(signal.aborted || !this.consent.allows('googleMaps'))return;
              if(!id)this.set({country,displayName:this.nickname.trim()||this.club().trim()||'Google Maps',
                locality:null,latitude:null,longitude:null,placeId:place.id});
              if(this.discovery())this.coordinates.emit(coords);
              this.mode.set('');
            }catch{fail();}
          };
          if(id){await select(new Place({id}));return;}
          const widget=new PlaceAutocompleteElement({includedRegionCodes:[country.toLowerCase()]});
          widget.setAttribute('placeholder',this.da()?'Søg efter by eller klub':'Search for a city or club');
          frame.contentDocument!.body.replaceChildren(widget);
          widget.addEventListener('gmp-error',fail,{signal});
          widget.addEventListener('gmp-select',e=>void select((e as Event & {placePrediction:{toPlace():GooglePlace}}).placePrediction.toPlace()),{signal});
          widget.focus();
        }catch{fail();}
      },{once:true,signal});
      frame.src='assets/venue-map.html';
      host.appendChild(frame);
      cleanup(()=>{session.abort();frame.remove();});
    });
  }
}
