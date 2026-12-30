import { Component, ElementRef, effect, inject, input, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { ExternalContentConsent } from '../core/external-content-consent';
import { I18nService } from '../core/i18n/i18n.service';
import { displayMarker, MapLocation } from './google-location';

@Component({selector:'app-location-map',template:`
  @if(!consent.allows('googleMaps')){
    <div class="placeholder"><p>{{ da()?'Tillad Google Maps på stævnesider. Google modtager din IP-adresse, når et kort vises.':
      'Allow Google Maps on tournament pages. Google receives your IP address when a map is displayed.' }}
      <a href="https://policies.google.com/privacy" target="_blank" rel="noopener noreferrer">{{ da()?'Googles privatlivspolitik':'Google privacy policy' }}</a></p>
      <button class="secondary" type="button" (click)="consent.setAllowed('googleMaps',true)">{{ da()?'Tillad Google Maps':'Allow Google Maps' }}</button></div>
  } @else {
    <div class="panel">
      @if(state()==='failed'){
        <p role="status">{{ da()?'Kortet er utilgængeligt. Adressen øverst på siden åbner rutevejledningen.':
          'Map unavailable. The address at the top of the page opens directions.' }}</p>
        <button class="outlined" type="button" (click)="retry()">{{ da()?'Prøv igen':'Try again' }}</button>
      } @else {
        <div class="map" #surface [attr.aria-busy]="state()!=='shown'"></div>
        @if(state()==='loading'){<span role="status" class="loading">{{ da()?'Indlæser kort…':'Loading map…' }}</span>}
      }
    </div>
    <button class="withdraw" type="button" (click)="consent.setAllowed('googleMaps',false)">
      {{ da()?'Træk samtykke til Google Maps tilbage':'Withdraw Google Maps consent' }}</button>
  }`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:`:host{display:block}.placeholder{display:flex;align-items:center;justify-content:space-between;gap:.65rem 1rem;flex-wrap:wrap;
    background:var(--surface);border:1px solid var(--surface-line);border-radius:.5rem;padding:.65rem .9rem}
    .placeholder a{display:inline-block;min-height:1.75rem;text-decoration:underline}.placeholder p,.panel p{margin:0}.placeholder p{flex:1 1 24rem}.panel{position:relative}
    .map{height:clamp(15rem,38vw,26rem);background:var(--surface)}.loading{position:absolute;inset:.8rem auto auto .8rem}
    .withdraw{background:transparent;color:var(--text-muted);border:0;text-decoration:underline;padding-inline:0}`})
export class LocationMap {
  readonly location=input.required<MapLocation>();
  readonly consent=inject(ExternalContentConsent);
  private readonly i=inject(I18nService);
  private readonly surface=viewChild<ElementRef<HTMLElement>>('surface');
  readonly state=signal<'waiting'|'loading'|'shown'|'failed'>('waiting');
  private readonly attempt=signal(0);
  da(){return this.i.language()==='da';}
  retry(){this.state.set('waiting');this.attempt.update(n=>n+1);}

  constructor(){
    effect(cleanup=>{
      const allowed=this.consent.allows('googleMaps'), host=this.surface()?.nativeElement;
      const location=this.location(), language=this.i.language();
      this.attempt();
      if(!allowed){this.state.set('waiting');return;}
      if(!host)return;
      const session=new AbortController();
      let frame:HTMLIFrameElement|undefined;
      const failed=()=>{if(!session.signal.aborted)this.state.set('failed');};
      if(!('IntersectionObserver' in window)){failed();return;}
      this.state.set('waiting');
      const observer=new IntersectionObserver(entries=>{
        if(frame || !entries.some(entry=>entry.isIntersecting) || session.signal.aborted || !this.consent.allows('googleMaps'))return;
        observer.disconnect();
        this.state.set('loading');
        frame=document.createElement('iframe');
        frame.title=language==='da'?'Kort over spillestedet':'Map of the venue';
        frame.style.cssText='display:block;width:100%;height:100%;border:0';
        frame.allowFullscreen=true;
        frame.addEventListener('load',async ()=>{
          if(session.signal.aborted || !this.consent.allows('googleMaps'))return;
          const map=frame?.contentDocument?.getElementById('map');
          if(!map){failed();return;}
          frame?.contentWindow?.addEventListener('ligacup-maps-error',failed,{signal:session.signal});
          try {
            await displayMarker(map,location,language,language==='da'?'Spillested':'Venue location',session.signal);
            if(!session.signal.aborted && this.state()==='loading')this.state.set('shown');
          }catch{failed();}
        },{once:true,signal:session.signal});
        frame.onerror=failed;
        frame.src='assets/venue-map.html';
        host.appendChild(frame);
      },{rootMargin:'200px 0px'});
      observer.observe(host);
      cleanup(()=>{observer.disconnect();session.abort();frame?.remove();});
    });
  }
}
