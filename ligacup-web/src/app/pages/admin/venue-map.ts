import { Component, ElementRef, OnDestroy, ViewChild, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';
import { VenueDetails } from '../../core/organizer';
import { addressFields, displayMarker, googleMaps, GooglePlace, Point } from '../../shared/google-location';

@Component({selector:'app-venue-map',template:`
  <div class="actions">
    <button class="outlined" type="button" [disabled]="pending()" (click)="searchPlaces()">{{ da()?'Søg med Google Maps':'Search with Google Maps' }}</button>
    @if(!confirmAddress() && (details().placeId || details().street || details().latitude != null)){
      <button class="outlined" type="button" [disabled]="pending()" (click)="showMarker()">{{ da()?'Placér markør':'Position marker' }}</button>}
  </div>
  <div #search [hidden]="mode()!=='search'"></div>
  @if(mode()==='map'){<p>{{ da()?'Træk markøren til spillestedets indgang.':'Drag the marker to the venue entrance.' }}</p>}
  <div #map [hidden]="mode()!=='map'" class="map" [attr.aria-label]="da()?'Spillested':'Venue location'"></div>
  @if(mode()!=='idle' || confirmAddress()){<small>Google Maps · <a href="https://maps.google.com/help/terms_maps/" target="_blank" rel="noopener">{{ da()?'Vilkår':'Terms' }}</a> ·
    <a href="https://policies.google.com/privacy" target="_blank" rel="noopener">{{ da()?'Privatliv':'Privacy' }}</a></small>}
  @if(failed()){<p role="status">{{ da()?'Kortet er utilgængeligt. Indtast spillestedet nedenfor.':'Map unavailable. Enter the venue details below.' }}</p>}
  `,changeDetection: ChangeDetectionStrategy.Eager,
styles:'.actions{display:flex;flex-wrap:wrap;gap:.5rem}.map{height:clamp(15rem,38vh,24rem);margin-block:.6rem} [hidden]{display:none}'})
export class VenueMap implements OnDestroy {
  readonly i=inject(I18nService);da(){return this.i.language()==='da';}
  readonly details=input.required<VenueDetails>();readonly confirmAddress=input(false);
  readonly selected=output<{id:string;fields:ReturnType<typeof addressFields>}>();
  readonly searching=output<void>();readonly moved=output<Point>();readonly pending=signal(false);readonly failed=signal(false);
  readonly mode=signal<'idle'|'map'|'search'>('idle');private session=new AbortController();
  @ViewChild('search',{static:true}) search!:ElementRef<HTMLElement>;
  @ViewChild('map',{static:true}) map!:ElementRef<HTMLElement>;
  ngOnDestroy(){this.session.abort();}
  reset(){
    this.session.abort();this.search.nativeElement.replaceChildren();this.mode.set('idle');
    this.pending.set(false);this.failed.set(false);
  }
  private begin(mode:'search'|'map'){
    this.session.abort();this.session=new AbortController();this.search.nativeElement.replaceChildren();
    this.pending.set(true);this.failed.set(false);this.mode.set(mode);
    window.addEventListener('ligacup-maps-error',()=>this.failed.set(true),{signal:this.session.signal});
    return this.session.signal;
  }
  async searchPlaces(){
    this.searching.emit();
    const signal=this.begin('search');
    try{
      const maps=await googleMaps(this.i.language());
      const {PlaceAutocompleteElement}=await maps.importLibrary('places');
      if(signal.aborted)return;
      const widget=new PlaceAutocompleteElement({requestedRegion:'dk',locationBias:{north:57.76,south:54.55,east:15.2,west:8.0}});
      widget.setAttribute('placeholder',this.da()?'Søg efter spillested eller vejadresse':'Search by venue name or street address');
      this.search.nativeElement.replaceChildren(widget);widget.focus();
      widget.addEventListener('gmp-error',()=>this.failed.set(true),{signal});
      widget.addEventListener('gmp-select',async event=>{
        const place=(event as Event & {placePrediction:{toPlace():GooglePlace}}).placePrediction.toPlace();
        this.pending.set(true);
        try{
          await place.fetchFields({fields:['id','displayName','types','addressComponents']});
          if(signal.aborted)return;
          this.selected.emit({id:place.id,fields:addressFields(place)});
          this.mode.set('idle');this.search.nativeElement.replaceChildren();this.failed.set(false);
        }catch{this.failed.set(true);}finally{this.pending.set(false);}
      },{signal});
    }catch{this.failed.set(true);this.mode.set('idle');}finally{this.pending.set(false);}
  }
  async showMarker(){
    const signal=this.begin('map'), d=this.details();
    try{
      await displayMarker(this.map.nativeElement,{...d,query:[d.street,d.postalCode,d.city,d.country].filter(Boolean).join(' ')},
        this.i.language(),this.da()?'Spillestedets indgang':'Venue entrance',signal,p=>this.moved.emit(p));
    }catch{this.failed.set(true);this.mode.set('idle');}finally{this.pending.set(false);}
  }
}
