import { TournamentCard } from './tournament-card';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, computed, effect, inject, input, linkedSignal, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, map, of, switchMap, timer } from 'rxjs';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faMagnifyingGlass, faSliders, faXmark } from '@fortawesome/free-solid-svg-icons';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { ClubLocationField } from '../../shared/club-location';
import { Drawer } from '../../shared/drawer';
import { ExternalContentConsent } from '../../core/external-content-consent';
import { countryOptions } from '../../core/countries';
import { ageGroups, playingFormats, playingLevels } from '../../core/organizer';
import { Accounts, ManagedTeam, classification } from '../../core/accounts';
import { environmentOptions } from '../../core/playing-conditions';
import { Availability, Listing } from '../../core/commercial';
import { TournamentStatus } from '../../core/models';
import { CardListSkeleton } from '../../shared/loading-skeletons';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';
import { ChipKey, DiscoveryState, Search, classify, customized, defaults, locate, origin, periods,
  radii, removeFilter, requestBody, selectTeam } from './discovery-state';
export { preferences } from './discovery-state';

type Dated = { tournamentDateUtc: string | null; endsUtc?: string | null; resultsOnly?: boolean; status: TournamentStatus };
function upcoming(item: Dated, today: Date) {
  return !item.resultsOnly && !!item.tournamentDateUtc &&
    Date.parse(item.endsUtc || item.tournamentDateUtc) >= new Date(today).setHours(0,0,0,0)
    && item.status !== 'InProgress' && item.status !== 'Completed' && item.status !== 'Archived';
}
export function periodFor(item: Dated, today: Date) {
  if (item.status === 'InProgress') return 'live';
  if (upcoming(item,today)) return 'upcoming';
  if (item.status === 'Completed' || item.status === 'Archived' ||
      Date.parse(item.endsUtc || item.tournamentDateUtc || '') < new Date(today).setHours(0,0,0,0)) return 'past';
  return null;
}
export function upcomingTournaments<T extends Dated>(list: T[], today = new Date()): T[] {
  return list.filter(item => upcoming(item, today))
    .sort((a,b) => Date.parse(a.tournamentDateUtc!) - Date.parse(b.tournamentDateUtc!)).slice(0,3);
}

const fields=['age','playingFormat','level','availability'] as const;
type Field=typeof fields[number];
interface DiscoveryResult {
  total:number;
  options:Record<Field,string[]>;
  items:{listing:Listing;distanceKm:number|null;matchingIds:number[]}[];
}

@Component({
  selector:'app-tournament-list',
  imports:[TournamentCard,FormsModule,SelectField,DateTimePicker,CardListSkeleton,ClubLocationField,Drawer,FontAwesomeModule],
  templateUrl:'./tournament-list.html',changeDetection: ChangeDetectionStrategy.Eager,
styleUrl:'./tournament-list.scss'
})
export class TournamentList implements OnInit {
  readonly upcoming=input(false);
  readonly i18n=inject(I18nService);
  readonly da=computed(()=>this.i18n.language()==='da');
  readonly t=this.i18n.t;
  readonly c=computed(()=>this.t().commercial);
  readonly icons={search:faMagnifyingGlass,filter:faSliders,close:faXmark};
  readonly periods=periods;
  readonly size=12;
  readonly categoryFields=['age','playingFormat','level'] as const;
  readonly drawer=viewChild(Drawer);
  private readonly place=viewChild(ClubLocationField);
  private readonly http=inject(HttpClient);
  private readonly accounts=inject(Accounts);
  private readonly consent=inject(ExternalContentConsent);
  private readonly memory=inject(DiscoveryState);
  private readonly identity=this.memory.identity;
  private readonly navigation=inject(Router).currentNavigation();
  private requestedTeam=(this.navigation?.extras.info as {teamId?:number}|undefined)?.teamId;
  private readonly initialView=inject(ActivatedRoute).snapshot.queryParamMap.get('view');
  private readonly url=environment.apiBaseUrl+'/api/listings';
  readonly applied=this.memory.applied;
  readonly teams=linkedSignal<ManagedTeam[]>(()=>{this.identity();return [];});
  readonly draft=signal<Search|null>(null);
  readonly editing=signal(false);
  readonly retry=signal(0);
  readonly origin=origin;
  readonly nextRadius=computed(()=>radii.find(km=>km>this.applied().radius));
  readonly currentTeam=computed(()=>this.teams().find(t=>t.id===this.draft()?.team));
  readonly changed=computed(()=>{
    const team=this.currentTeam(), d=this.draft();
    return !!team && !!d && customized(d,team);
  });

  // Debounce inside switchMap so the old HTTP subscription is cancelled immediately.
  private readonly request=computed(()=>({home:this.upcoming(),state:this.upcoming()?defaults():this.applied(),
    identity:this.identity(),retry:this.retry()}));
  private readonly response=toSignal(toObservable(this.request).pipe(switchMap(key=>timer(150).pipe(
    switchMap(()=>{
      const source=key.home?this.http.get<Listing[]>(this.url).pipe(map(list=>({
        total:list.length,options:{age:[],playingFormat:[],level:[],availability:[]},
        items:upcomingTournaments(list).map(listing=>({listing,matchingIds:[],distanceKm:null}))
      }))) : this.search(key.state,this.size);
      return source.pipe(map(data=>({key,data})),catchError(()=>of({key,data:null})));
    })
  ))));
  readonly loading=computed(()=>this.response()?.key!==this.request());
  readonly result=computed(()=>{
    const response=this.response();
    if(!response || response.key.identity!==this.identity())return undefined;
    if(this.loading() && !response.data?.items.length)return undefined;
    return response.data;
  });
  private search(state:Search,size:number){
    return this.http.post<DiscoveryResult>(this.url+'/discover',requestBody(state,size));
  }

  private readonly previewKey=computed(()=>this.editing()?null:this.draft());
  private readonly preview=toSignal(toObservable(this.previewKey).pipe(switchMap(key=>key?
    timer(230).pipe(switchMap(()=>this.search({...key,page:1},1)),
      map(data=>({key,count:data.total})),catchError(()=>of({key,count:null}))) : of(null))));
  readonly count=computed(()=>{
    const preview=this.preview();
    return preview?.key===this.draft()?preview?.count:undefined;
  });
  readonly showLabel=computed(()=>{
    const count=this.count();
    return count==null ? (this.da()?'Vis stævner':'Show tournaments') : (this.da()?'Vis ':'Show ')+this.total(count);
  });
  total(n:number){
    return n+' '+(n===1?(this.da()?'stævne':'tournament'):(this.da()?'stævner':'tournaments'));
  }
  readonly sections=computed(()=>{
    const items=this.result()?.items??[];
    if(this.upcoming() || this.applied().period!=='all' || this.applied().nearest)return [{label:'',items}];
    return (['upcoming','live','past',null] as const).map(period=>({label:period?this.c()[period]:this.t().brand.directory,
      items:items.filter(i=>periodFor(i.listing,new Date())===period)})).filter(s=>s.items.length);
  });
  readonly countries=computed(()=>countryOptions(this.i18n.locale()));
  readonly teamOptions=computed(()=>[{value:0,label:this.da()?'Uden hold':'No team'},
    ...this.teams().map(t=>({value:t.id,label:[t.name,t.club,classification(t,this.da()),t.playingFormat,t.level].filter(Boolean).join(' · ')}))]);
  readonly distances=computed(()=>[{value:0,label:this.da()?'Ingen grænse':'No distance limit'},
    ...radii.map(value=>({value,label:value+' km'}))]);
  readonly sorts=computed(()=>[{value:false,label:this.da()?'Dato':'Date'},
    ...origin(this.applied())?[{value:true,label:this.da()?'Nærmest først':'Nearest first'}]:[]]);
  readonly environments=computed(()=>[{value:'',label:this.da()?'Alle spillemiljøer':'All environments'},...environmentOptions(this.da()).slice(1)]);
  readonly choices=computed(()=>{
    const standard={age:[...ageGroups,'Senior'],playingFormat:playingFormats,level:playingLevels,availability:[]};
    const options=this.result()?.options, d=this.draft();
    const compare=new Intl.Collator(this.i18n.locale(),{numeric:true}).compare;
    const fieldOptions=(field:Field)=>{
      const values=[...new Set([...standard[field],...(options?.[field]??[]),d?.[field]??''])].filter(Boolean).sort(compare);
      return [{value:'',label:this.c().all},
        ...field==='age'?[{value:'*youth',label:this.da()?'Alle ungdomsrækker':'All youth groups'}]:[],
        ...values.map(value=>({value,label:field==='availability'?this.availability(value):value}))];
    };
    return {age:fieldOptions('age'),level:fieldOptions('level'),playingFormat:fieldOptions('playingFormat'),
      availability:fieldOptions('availability')};
  });
  private availability(value:string){
    return value==='Open'?(this.da()?'Åben tilmelding':'Registration open'):this.c()[value as Availability];
  }
  periodLabel(period:Search['period']){
    return period==='past'?(this.da()?'Tidligere':'Past'):this.c()[period];
  }
  readonly chips=computed(()=>{
    const s=this.applied(), chips:{key:ChipKey,label:string}[]=[];
    const add=(key:ChipKey,label?:string)=>{if(label)chips.push({key,label});};
    add('query',s.query.trim());
    if(s.period!=='upcoming')add('period',this.periodLabel(s.period));
    if(s.team)add('team',this.teams().find(t=>t.id===s.team)?.name);
    if(s.location)add('location',s.location.displayName==='Google Maps'?(this.da()?'Gemt sted':'Saved place'):s.location.displayName);
    if(s.radius)add('radius',s.radius+' km');
    add('age',s.age || (s.teamType==='Youth'?(this.da()?'Ungdom':'Youth'):s.teamType));
    add('playingFormat',s.playingFormat);
    if(s.level)add('level',(this.da()?'Niveau ':'Level ')+s.level);
    if(s.from)add('from',(this.da()?'Fra ':'From ')+new Date(s.from+'T00:00').toLocaleDateString(this.i18n.locale()));
    if(s.availability)add('availability',this.availability(s.availability));
    if(s.environment)add('environment',this.environments().find(o=>o.value===s.environment)?.label);
    return chips;
  });
  readonly filterCount=computed(()=>this.chips().filter(k=>k.key!=='query' && k.key!=='period').length);
  readonly emptyText=computed(()=>{
    const s=this.applied();
    if(this.upcoming())return this.t().brand.noUpcoming;
    if(s.radius)return this.da()?'Ingen stævner matcher inden for den valgte afstand.':'No tournaments match within this distance.';
    if(this.filterCount() || s.query.trim())return this.c().noResults;
    if(s.period==='upcoming')return this.t().brand.noUpcoming;
    if(s.period==='all')return this.da()?'Der er ingen offentliggjorte stævner endnu.':'No tournaments have been published yet.';
    return this.da()?'Ingen stævner i denne periode.':'No tournaments in this period.';
  });

  constructor(){
    let lastIdentity=this.identity();
    effect(cleanup=>{
      const identity=this.identity();
      if(this.upcoming())return;
      if(lastIdentity!==identity){
        lastIdentity=identity;
        this.requestedTeam=undefined;
        this.drawer()?.close();
        this.discard();
      }
      if(!identity || !this.accounts.enabled())return;
      let disposed=false;
      cleanup(()=>disposed=true);
      void this.accounts.get<ManagedTeam[]>('/teams').then(rows=>{
        if(disposed || this.identity()!==identity)return;
        const active=rows.filter(t=>!t.archivedUtc);
        this.teams.set(active);
        const team=active.find(t=>t.id===this.requestedTeam);
        this.requestedTeam=undefined;
        if(team)this.applied.set(selectTeam(defaults(),team));
        else if(this.applied().team && !active.some(t=>t.id===this.applied().team))this.applied.set(defaults());
      }).catch(()=>{
        if(!disposed && this.applied().team)this.applied.set(defaults());
      });
    });
    effect(()=>{
      const d=this.draft();
      if(d?.google && !this.consent.allows('googleMaps'))this.draft.set(locate(d,null));
    });
    effect(()=>{
      const data=this.result();
      if(!this.upcoming() && !this.loading() && data && !data.items.length && this.applied().page>1){
        this.change({page:Math.max(1,Math.ceil(data.total/this.size))});
      }
    });
  }
  ngOnInit(){
    if(this.upcoming() || this.navigation?.trigger==='popstate')return;
    const period=periods.find(p=>p===this.initialView);
    if(period && period!==this.applied().period)this.change({period});
  }

  change(patch:Partial<Search>){
    this.applied.update(s=>({...s,page:1,...patch}));
  }
  remove(key:ChipKey){this.applied.update(s=>removeFilter(s,key));}
  clear(period:Search['period']='upcoming'){this.applied.set({...defaults(),period});}
  open(button:HTMLElement){
    this.draft.set({...this.applied()});
    this.drawer()!.open(button);
  }
  edit(patch:Partial<Search>){this.draft.update(s=>s && {...s,...patch});}
  filter(field:Field,value:string){
    this.draft.update(s=>s && (field==='age'?classify(s,value):{...s,[field]:value}));
  }
  choose(id:number){
    this.place()?.reset();
    this.draft.update(s=>s && selectTeam(s,this.teams().find(t=>t.id===id)));
  }
  locate(location:Search['location'],google:Search['google']=null){
    this.draft.update(s=>s && locate(s,location,google));
  }
  reset(){
    this.place()?.reset();
    const {period,query}=this.applied();
    this.draft.set({...defaults(),period,query});
  }
  discard(){this.draft.set(null);this.editing.set(false);}
  apply(){
    const d=this.draft();
    if(!d || this.editing())return;
    this.applied.set({...d,page:1});
    this.drawer()!.close();
    this.discard();
  }
}
