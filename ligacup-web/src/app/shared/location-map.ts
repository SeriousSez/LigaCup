import { Component, ElementRef, OnChanges, OnDestroy, ViewChild, inject, input, signal } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';
import { displayMarker, MapLocation } from './google-location';

@Component({selector:'app-location-map',template:`
  @if(state()!=='shown'){
    <p>{{ da()?'Google Maps modtager din IP-adresse, når du indlæser kortet.':'Google Maps receives your IP address when you load the map.' }}
      <a href="https://policies.google.com/privacy" target="_blank" rel="noopener noreferrer">{{ da()?'Privatliv hos Google':'Google privacy policy' }}</a></p>
    <button type="button" [disabled]="state()==='loading'" (click)="open()">{{ da()?'Indlæs Google Maps':'Load Google Maps' }}</button>}
  @if(state()==='failed'){<p role="status">{{ da()?'Kortet er utilgængeligt. Brug rutevejledningen.':'Map unavailable. Use the directions link.' }}</p>}
  <div #host class="map" [hidden]="state()!=='shown' && state()!=='loading'" [attr.aria-label]="da()?'Kort over spillestedet':'Map of the venue'"></div>
  `,styles:':host{display:block;margin-block:.6rem 1rem}.map{width:100%;height:clamp(15rem,38vw,26rem)}'})
export class LocationMap implements OnChanges,OnDestroy{
  readonly location=input.required<MapLocation>();readonly i=inject(I18nService);
  readonly state=signal<'idle'|'loading'|'shown'|'failed'>('idle');
  @ViewChild('host',{static:true}) host!:ElementRef<HTMLElement>;
  private session=new AbortController();
  da(){return this.i.language()==='da';}
  ngOnChanges(){this.session.abort();this.session=new AbortController();this.state.set('idle');}
  ngOnDestroy(){this.session.abort();}
  async open(){
    const signal=this.session.signal;this.state.set('loading');
    window.addEventListener('ligacup-maps-error',()=>this.state.set('failed'),{signal,once:true});
    try{
      await displayMarker(this.host.nativeElement,this.location(),this.i.language(),this.da()?'Spillested':'Venue location',signal);
      if(!signal.aborted && this.state()==='loading')this.state.set('shown');
    }catch{if(!signal.aborted)this.state.set('failed');}
  }
}
