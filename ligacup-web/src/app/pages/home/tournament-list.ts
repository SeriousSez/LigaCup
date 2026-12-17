import { TournamentCard } from './tournament-card';
import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, linkedSignal, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { catchError, debounceTime, map, of, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { ClubLocationField, validLocation } from '../../shared/club-location';
import { Point } from '../../shared/google-location';
import { countryOptions } from '../../core/countries';
import { ageGroups, playingFormats, playingLevels } from '../../core/organizer';
import { Accounts, ClubLocation, ManagedTeam, teamTypes } from '../../core/accounts';
import { AuthService } from '../../core/auth.service';
import { environmentOptions } from '../../core/playing-conditions';
import { Availability, Listing } from '../../core/commercial';
import { TournamentStatus } from '../../core/models';
import { CardListSkeleton } from '../../shared/loading-skeletons';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';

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
export function preferences(team?:ManagedTeam){
  return {teamType:team?.teamType??'',age:team?.ageGroup??'',level:team?.level??'',playingFormat:team?.playingFormat??'',availability:''};
}

@Component({
  selector:'app-tournament-list',imports:[TournamentCard,FormsModule,SelectField,DateTimePicker,CardListSkeleton,ClubLocationField],
  templateUrl:'./tournament-list.html',styleUrl:'./tournament-list.scss'
})
export class TournamentList {
  readonly upcoming=input(false);
  readonly i18n=inject(I18nService);
  readonly da=computed(()=>this.i18n.language()==='da');
  readonly t=this.i18n.t;
  readonly c=computed(()=>this.t().commercial);
  private readonly http=inject(HttpClient);
  private readonly accounts=inject(Accounts);
  private readonly auth=inject(AuthService);
  private readonly identity=computed(()=>this.auth.user()?.username);
  private readonly requested=(inject(Router).currentNavigation()?.extras.info as {teamId?:number}|undefined)?.teamId;
  readonly periods=['upcoming','live','past','all'] as const;
  private readonly initialView=inject(ActivatedRoute).snapshot.queryParamMap.get('view');
  readonly view=signal(this.periods.find(p=>p===this.initialView)??'upcoming');
  readonly fields=fields;
  readonly teams=signal<ManagedTeam[]>([]);
  readonly selected=signal(0);
  readonly country=signal('DK');
  readonly location=signal<ClubLocation|null>(null);
  readonly googlePoint=signal<Point|null>(null);
  readonly origin=computed(()=>{
    const p=this.location();
    if(!p || !validLocation(p,this.country()))return null;
    if(p.placeId)return this.googlePoint();
    return p.latitude===null?null:{lat:p.latitude,lng:p.longitude!};
  });
  readonly radius=linkedSignal<number>(()=>{this.origin();return 0;});
  readonly nearest=linkedSignal<boolean>(()=>!!this.origin());
  readonly query=signal('');
  readonly from=signal('');
  readonly playingEnvironment=signal('');
  readonly filters=signal(preferences());
  readonly countries=computed(()=>countryOptions(this.i18n.locale()));
  readonly types=computed(()=>[{value:'',label:this.c().all},...teamTypes(this.da())]);
  readonly teamOptions=computed(()=>[{value:0,label:this.da()?'Alle stævner':'All tournaments'},
    ...this.teams().map(t=>({value:t.id,label:t.name+' · '+t.club}))]);
  readonly distances=computed(()=>[{value:0,label:this.da()?'Ingen grænse':'No distance limit'},
    ...[10,25,50,100,150,250].map(value=>({value,label:value+' km'}))]);
  readonly sorts=computed(()=>[{value:false,label:this.da()?'Dato':'Date'},{value:true,label:this.da()?'Nærmest først':'Nearest first',disabled:!this.origin()}]);
  readonly environments=computed(()=>[{value:'',label:this.da()?'Alle spillemiljøer':'All environments'},...environmentOptions(this.da()).slice(1)]);
  readonly active=computed(()=>!!(this.selected() || this.location() || this.query() || this.from() ||
    this.playingEnvironment() || Object.values(this.filters()).some(Boolean)));
  readonly search=computed(()=>({
    ...this.filters(),query:this.query(),period:this.view(),environment:this.playingEnvironment(),
    from:this.from()?new Date(this.from()+'T00:00').toISOString():null,
    today:new Date(new Date().setHours(0,0,0,0)).toISOString(),
    latitude:this.origin()?.lat,longitude:this.origin()?.lng,radius:this.radius()||null,nearest:this.nearest()
  }));
  readonly page=linkedSignal<number>(()=>{this.search();return 1;});
  readonly retry=signal(0);
  readonly size=12;
  readonly result=toSignal(toObservable(computed(()=>({upcoming:this.upcoming(),filters:this.search(),
    page:this.page(),retry:this.retry()}))).pipe(debounceTime(150),switchMap(({upcoming,filters,page})=>{
      const url=environment.apiBaseUrl+'/api/listings';
      const source=upcoming?this.http.get<Listing[]>(url).pipe(map(list=>({
        total:list.length,options:{age:[],playingFormat:[],level:[],availability:[]},
        items:upcomingTournaments(list).map(listing=>({listing,matchingIds:[],distanceKm:null}))
      }))):this.http.post<DiscoveryResult>(url+'/discover',{...filters,page,size:this.size});
      return source.pipe(catchError(()=>of(null)));
    })));
  readonly sections=computed(()=>{
    const items=this.result()?.items??[];
    if(this.upcoming() || this.view()!=='all' || this.nearest())return [{label:'',items}];
    return (['upcoming','live','past',null] as const).map(period=>({label:period?this.c()[period]:this.t().brand.directory,
      items:items.filter(i=>periodFor(i.listing,new Date())===period)})).filter(s=>s.items.length);
  });
  constructor(){
    effect(cleanup=>{
      const identity=this.identity();
      if(this.upcoming())return;
      if(!identity || !this.accounts.enabled()){
        this.teams.set([]);
        if(this.selected())this.clear();
        return;
      }
      let disposed=false;
      cleanup(()=>disposed=true);
      void this.accounts.get<ManagedTeam[]>('/teams').then(rows=>{
        if(disposed || this.auth.user()?.username!==identity)return;
        const active=rows.filter(t=>!t.archivedUtc);
        this.teams.set(active);
        if(this.requested && active.some(t=>t.id===this.requested))this.choose(this.requested);
      }).catch(()=>{ /* The directory is also available without a participant profile. */ });
    });
  }
  choose(id:number){
    const t=this.teams().find(team=>team.id===id);
    this.clear();
    if(!t)return;
    this.view.set('upcoming');
    this.selected.set(id);
    this.country.set(t.country);
    this.filters.set(preferences(t));
    this.locate(t.location);
  }
  locate(p:ClubLocation|null){
    this.googlePoint.set(null);
    this.location.set(p);
  }
  clear(){
    this.view.set('all');this.selected.set(0);this.locate(null);this.country.set('DK');
    this.playingEnvironment.set('');this.query.set('');this.from.set('');this.filters.set(preferences());
  }
  options(field:Field){
    const standard={age:ageGroups,playingFormat:playingFormats,level:playingLevels,availability:[]}[field];
    const values=[...new Set([...standard,...(this.result()?.options[field]??[]),this.filters()[field]])].filter(Boolean)
      .sort(new Intl.Collator(this.i18n.locale(),{numeric:true}).compare);
    const choices=field==='age' && this.filters().teamType==='Youth'?values.filter(v=>ageGroups.includes(v)):values;
    return [{value:'',label:this.c().all},...choices.map(value=>({value,label:field==='availability'?this.c()[value as Availability]:value}))];
  }
  filter(field:Field|'teamType',value:string){
    this.filters.update(filters=>({...filters,[field]:value,...(field==='teamType' && value && (value==='Senior' || !ageGroups.includes(filters.age))?{age:''}:{})}));
  }
}
