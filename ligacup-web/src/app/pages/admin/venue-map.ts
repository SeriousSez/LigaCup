import { Component, ElementRef, OnDestroy, ViewChild, inject, output, signal } from '@angular/core';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';

type Point = {lat:number;lng:number};
interface Place {id:string; location?:Point; fetchFields(options:{fields:string[]}):Promise<unknown>}
interface Maps {
  importLibrary(name:'places'):Promise<{PlaceAutocompleteElement:new (options:object)=>HTMLElement}>;
  importLibrary(name:'maps'):Promise<{Map:new (host:HTMLElement,options:object)=>{setCenter(point:Point):void}}>;
}
declare global { interface Window { google?:{maps:Maps}; ligaCupMapsReady?:()=>void } }
let loading:Promise<Maps>|undefined;
function loadMaps(key:string, language:string):Promise<Maps> {
  if(window.google?.maps)return Promise.resolve(window.google.maps);
  if(loading)return loading;
  loading=new Promise<Maps>((resolve,reject)=>{
    const script=document.createElement('script');
    const finish=(ok:boolean)=>{clearTimeout(timer);delete window.ligaCupMapsReady;
      if(ok && window.google?.maps)resolve(window.google.maps);else{script.remove();reject(new Error('unavailable'));}};
    const timer=setTimeout(()=>finish(false),12000);
    window.ligaCupMapsReady=()=>finish(true);script.onerror=()=>finish(false);
    script.async=true;script.referrerPolicy='strict-origin-when-cross-origin';
    script.src='https://maps.googleapis.com/maps/api/js?'+new URLSearchParams({key,v:'weekly',language,region:'DK',loading:'async',callback:'ligaCupMapsReady'});
    document.head.appendChild(script);
  }).catch(e=>{loading=undefined;throw e;});
  return loading;
}
@Component({selector:'app-venue-map',template:`
  <button type="button" [disabled]="pending()" (click)="open()" [hidden]="ready()">{{ da()?'Søg med Google Maps':'Search with Google Maps' }}</button>
  @if(ready()){<small><a href="https://maps.google.com/help/terms_maps/" target="_blank" rel="noopener">{{ da()?'Google Maps-vilkår':'Google Maps terms' }}</a> ·
    <a href="https://policies.google.com/privacy" target="_blank" rel="noopener">{{ da()?'Privatliv hos Google':'Google privacy policy' }}</a></small>}
  <div #search></div><div #map [hidden]="!selected()" class="map" [attr.aria-label]="da()?'Kortvisning':'Map preview'"></div>
  @if(failed()){<p role="status">{{ da()?'Kortet er utilgængeligt. Indtast spillestedet nedenfor.':'Map unavailable. Enter the venue details below.' }}</p>}
  `,styles:'.map{height:15rem;margin-block:.6rem;position:relative}.map:not([hidden])::after{content:"+";position:absolute;top:50%;left:50%;transform:translate(-50%,-50%);font:bold 2rem system-ui;color:#245639;text-shadow:0 0 2px white;pointer-events:none}'})
export class VenueMap implements OnDestroy {
  readonly i=inject(I18nService);da(){return this.i.language()==='da';}
  readonly placeId=output<string>();readonly pending=signal(false);readonly failed=signal(false);
  readonly selected=signal(false);readonly ready=signal(false);private lifetime=new AbortController();
  @ViewChild('search',{static:true}) search!:ElementRef<HTMLElement>;
  @ViewChild('map',{static:true}) map!:ElementRef<HTMLElement>;
  ngOnDestroy(){this.lifetime.abort();}
  async open(){
    if(this.pending() || this.ready())return;
    this.pending.set(true);this.failed.set(false);
    try {
      const key=await environment.mapsKey();
      if(!key)throw new Error('unavailable');
      const maps=await loadMaps(key,this.i.language());
      const {PlaceAutocompleteElement}=await maps.importLibrary('places');
      if(this.lifetime.signal.aborted)return;
      const widget=new PlaceAutocompleteElement({requestedRegion:'dk',locationBias:{north:57.76,south:54.55,east:15.2,west:8.0}});
      this.search.nativeElement.replaceChildren(widget);this.ready.set(true);
      widget.addEventListener('gmp-error',()=>this.failed.set(true),{signal:this.lifetime.signal});
      widget.addEventListener('gmp-select',async event=>{
        const place=(event as Event & {placePrediction:{toPlace():Place}}).placePrediction.toPlace();
        try {
          await place.fetchFields({fields:['id','location']});
          const {Map}=await maps.importLibrary('maps');
          if(this.lifetime.signal.aborted || !place.location)return;
          this.placeId.emit(place.id);this.selected.set(true);this.failed.set(false);
          new Map(this.map.nativeElement,{center:place.location,zoom:17,streetViewControl:false});
        }catch{this.failed.set(true);}
      },{signal:this.lifetime.signal});
    }catch{this.failed.set(true);}finally{this.pending.set(false);}
  }
}
