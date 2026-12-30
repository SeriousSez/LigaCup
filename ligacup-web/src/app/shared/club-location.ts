import { Component, ElementRef, OnDestroy, computed, effect, inject, input, output, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import type { ClubLocation } from '../core/accounts';
import { ExternalContentConsent } from '../core/external-content-consent';
import { I18nService } from '../core/i18n/i18n.service';
import { GooglePlace, Point, Prediction, googleMaps, point } from './google-location';

type City = [string,number,number];
type Cities = Record<string,City[]>;
let cities: Promise<Cities> | undefined;
let nextId = 0;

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
  const p = point(place.location);
  if (!(Math.abs(p.lat)<=90 && Math.abs(p.lng)<=180)) throw Error('location');
  return p;
}

function fold(text:string) {
  return text.toLowerCase().replaceAll('æ','ae').replaceAll('ø','oe').replaceAll('å','aa')
    .normalize('NFD').replace(/\p{M}/gu,'').trim();
}

export function searchCities(data:Cities, country:string, term:string) {
  const q = fold(term);
  if (!q) return [];
  // The catalogue is ordered by population. Use that order to break ties.
  return (data[country] ?? []).flatMap(city => {
    const names = city[0].split('/').flatMap(s => [fold(s),fold(s).replaceAll('aa','a').replaceAll('oe','o').replaceAll('ae','a')]);
    const rank = names.some(n => n===q) ? 0 : names.some(n => n.startsWith(q)) ? 1 :
      names.some(n => n.includes(q)) ? 2 : -1;
    return rank<0 ? [] : [{city,rank}];
  }).sort((a,b)=>a.rank-b.rank).slice(0,5).map(({city})=>city);
}

async function places(frame:HTMLIFrameElement, language:string, signal:AbortSignal) {
  const maps = await googleMaps(language, frame.contentWindow!, signal);
  signal.throwIfAborted();
  const api = await maps.importLibrary('places');
  return {api, sessionToken:new api.AutocompleteSessionToken()};
}

interface Suggestion { label:string; city?:City; prediction?:Prediction }

@Component({
  selector:'app-club-location',
  templateUrl:'./club-location.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl:'./club-location.scss'
})
export class ClubLocationField implements OnDestroy {
  readonly country=input.required<string>();
  readonly value=input.required<ClubLocation|null>();
  readonly changed=output<ClubLocation|null>();
  readonly discovery=input(false);
  readonly club=input('');
  readonly coordinates=output<Point|null>();
  readonly editing=output<boolean>();
  readonly resolved=input(false);
  readonly i=inject(I18nService);
  readonly da=computed(()=>this.i.language()==='da');
  readonly label=computed(()=>this.discovery()?(this.da()?'Søg nær':'Search near'):(this.da()?'Klubbens placering':'Club location'));
  readonly consent=inject(ExternalContentConsent);
  readonly allowed=computed(()=>this.consent.allows('googleMaps'));
  readonly id='places-'+nextId++;
  readonly term=signal<string|null>(null);
  readonly expanded=signal(false);
  readonly active=signal(-1);
  readonly asking=signal(false);
  readonly failed=signal(false);
  readonly busy=signal(false);
  readonly resolving=signal(false);
  private readonly profileSelection=signal<{id:string;label:string}|null>(null);
  readonly display=computed(()=>{
    const name=this.value()?.displayName;
    const selection=this.profileSelection();
    if(selection && this.allowed() && this.value()?.placeId===selection.id && this.term()===null)return selection.label;
    return this.term() ?? (name==='Google Maps' ? '' : name ?? '');
  });
  private readonly data=signal<Cities|null>(null);
  private readonly remote=signal<Suggestion[]>([]);
  readonly results=computed<Suggestion[]>(()=>[
    ...searchCities(this.data()??{},this.country(),this.term()??'').map(city=>({label:city[0],city})),
    ...this.remote()
  ]);
  readonly open=computed(()=>this.expanded() && !!this.term()?.trim() && !!this.results().length);
  readonly loaded=computed(()=>this.data()!==null);
  private readonly host=viewChild.required<ElementRef<HTMLElement>>('host');
  private readonly inputBox=viewChild.required<ElementRef<HTMLInputElement>>('inputBox');
  private frame?:HTMLIFrameElement;
  private session?:ReturnType<typeof places>;
  private lifetime=new AbortController();
  private revision=0;
  private timer?:ReturnType<typeof setTimeout>;

  constructor(){
    cities??=fetch('/assets/cities.json').then(r=>r.json()).catch(()=>{cities=undefined;return {};});
    void cities.then(data=>this.data.set(data));
    effect(()=>{
      this.country();
      this.value();
      this.reset();
    });
    effect(()=>{
      if(!this.allowed()){
        this.profileSelection.set(null);
        this.stop();
      }
    });
  }

  private stop(){
    this.invalidate();
    this.lifetime.abort();
    this.frame?.remove();
    this.frame=undefined;
    this.session=undefined;
  }
  private invalidate(){
    ++this.revision;
    clearTimeout(this.timer);
    this.remote.set([]);
    this.active.set(-1);
    this.busy.set(false);
    this.resolving.set(false);
  }
  ngOnDestroy(){this.stop();}
  reset(){
    this.stop();
    this.term.set(null);
    this.expanded.set(false);
    this.failed.set(false);
    this.asking.set(false);
    this.editing.emit(false);
  }
  clear(){
    this.reset();
    this.profileSelection.set(null);
    this.changed.emit(null);
    this.inputBox().nativeElement.focus();
  }
  private provider(){
    if(!this.allowed())throw Error('consent');
    if(this.session)return this.session;
    const frame=this.frame=document.createElement('iframe');
    frame.hidden=true;
    frame.title='Google Maps';
    this.lifetime=new AbortController();
    const signal=this.lifetime.signal;
    this.session=new Promise<Awaited<ReturnType<typeof places>>>((resolve,reject)=>{
      signal.addEventListener('abort',()=>reject(Error('closed')),{once:true});
      frame.addEventListener('load',()=>{
        frame.contentWindow!.addEventListener('ligacup-maps-error',()=>this.failure(),{signal});
        resolve(places(frame,this.i.language(),signal));
      },{once:true,signal});
      frame.src='assets/venue-map.html';
      this.host().nativeElement.appendChild(frame);
    });
    return this.session;
  }
  private failure(){
    this.stop();
    this.failed.set(true);
  }
  type(text:string){
    this.invalidate();
    this.failed.set(false);
    this.term.set(text);
    this.expanded.set(true);
    this.editing.emit(!!text.trim());
    if(!text.trim()){this.clear();return;}
    if(this.allowed() && text.trim().length>=3){
      const token=this.revision;
      this.busy.set(true);
      this.timer=setTimeout(()=>void this.suggest(text.trim(),token),300);
    }
  }
  private current(token:number){return token===this.revision && this.allowed();}
  private async suggest(text:string, token:number){
    try{
      const {api,sessionToken}=await this.provider();
      if(!this.current(token))return;
      const {suggestions}=await api.AutocompleteSuggestion.fetchAutocompleteSuggestions({
        input:text,sessionToken,language:this.i.language(),includedRegionCodes:[this.country().toLowerCase()]
      });
      if(!this.current(token))return;
      this.remote.set(suggestions.flatMap(({placePrediction:p})=>p?[{label:p.text.toString(),prediction:p}]:[]));
      this.busy.set(false);
    }catch{if(this.current(token))this.failure();}
  }
  allow(){
    this.consent.setAllowed('googleMaps',true);
    this.asking.set(false);
    if(this.term())this.type(this.term()!);
    this.inputBox().nativeElement.focus();
  }
  withdraw(){
    this.consent.setAllowed('googleMaps',false);
    this.stop();
  }
  select(s:Suggestion){
    if(s.city){
      const [name,latitude,longitude]=s.city;
      this.reset();
      this.changed.emit({displayName:name,locality:name,latitude,longitude,country:this.country(),placeId:null});
    }else if(s.prediction)void this.resolve(s.prediction);
  }
  async resolve(prediction?:Prediction){
    if(!this.allowed())return;
    this.invalidate();
    this.resolving.set(true);
    this.expanded.set(false);
    this.failed.set(false);
    const token=this.revision, country=this.country();
    try{
      const {api}=await this.provider();
      if(!this.current(token))return;
      const place=prediction ? prediction.toPlace() : new api.Place({id:this.value()!.placeId!});
      const coords=await resolvePlace(place,country);
      if(!this.current(token))return;
      // Only a club-supplied label and place ID can leave the profile form.
      const displayName=this.discovery() ? prediction?.text.toString() ||
        place.addressComponents?.find(c=>c.types.includes('locality')||c.types.includes('postal_town'))?.longText ||
        this.display() : this.club().trim();
      if(!displayName || !place.id)throw Error('label');
      if(!this.discovery() && prediction)this.profileSelection.set({id:place.id,label:prediction.text.toString()});
      this.reset();
      this.changed.emit({country,displayName,placeId:place.id,locality:null,latitude:null,longitude:null});
      if(this.discovery())this.coordinates.emit(coords);
    }catch{if(this.current(token)){this.failure();this.expanded.set(true);}}
  }
  key(event:KeyboardEvent){
    const choices=this.results();
    if(event.key==='Escape' && this.term()!==null){
      event.preventDefault();event.stopPropagation();
      if(this.open())this.expanded.set(false);
      else this.reset();
    }else if(choices.length && (event.key==='ArrowDown'||event.key==='ArrowUp')){
      event.preventDefault();
      this.expanded.set(true);
      const n=choices.length;
      this.active.set(event.key==='ArrowDown'?(this.active()+1)%n:(this.active()<1?n:this.active())-1);
      requestAnimationFrame(()=>document.getElementById(this.id+'-'+this.active())?.scrollIntoView({block:'nearest'}));
    }else if(this.open() && event.key==='Enter'){
      event.preventDefault();
      this.select(choices[Math.max(0,this.active())]);
    }
  }
}
