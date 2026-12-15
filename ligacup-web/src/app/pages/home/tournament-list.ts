import { TournamentCard } from './tournament-card';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { Subject, catchError, map, of, startWith, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { environmentOptions, matchesOpportunity } from '../../core/playing-conditions';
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

@Component({
  selector: 'app-tournament-list', imports: [TournamentCard, FormsModule, SelectField, DateTimePicker, CardListSkeleton],
  template: `
    @if (result(); as result) {
      @if (result.error) {
        <div class="empty" role="alert">{{ t().organization.listFailed }} <button class="outlined" (click)="retry.next()">{{ t().brand.retry }}</button></div>
      } @else {
        @if (!upcoming() && result.list.length) {
          <nav class="periods" [attr.aria-label]="c().dates">
            @for (period of periods; track period) { <button [class.selected]="view() === period" [attr.aria-pressed]="view() === period" (click)="view.set(period)">{{ c()[period] }}</button> }
          </nav>
          <div class="filters"><label>{{ c().search }}<input type="search" [(ngModel)]="query"></label>
            <label>{{ c().from }}<app-date-time-picker [dateOnly]="true" [placeholder]="c().showDate" [ariaLabel]="c().from" [(ngModel)]="from" /></label>
            <label>{{ environmentLabel() }}<app-select [label]="environmentLabel()" [options]="environmentOptions()" [(ngModel)]="playingEnvironment" /></label>
            @for (field of fields; track field) { <label>{{ c()[field] }}<app-select [label]="c()[field]" [options]="options(field)" [ngModel]="filters()[field]" (ngModelChange)="filter(field,$event)" /></label> }
            @if (query() || from() || playingEnvironment() || hasCategoryFilter()) { <button class="neutral" (click)="clear()">{{ c().reset }}</button> }
          </div>
        }
        @if(view()==='all' && !upcoming() && visible().length){
          @for(section of grouped();track section.label){<h2>{{ section.label }}</h2><div class="cards">@for(cup of section.items;track cup.id){<app-tournament-card [listing]="cup" />}</div>}
        }@else{<div class="cards">
          @for (cup of visible(); track cup.id) {
            <app-tournament-card [listing]="cup" />
          } @empty { <p class="empty">{{ upcoming() ? t().brand.noUpcoming : result.list.length ? c().noResults : c().empty }}
            @if (!upcoming() && result.list.length) { <button class="neutral" (click)="clear()">{{ c().reset }}</button> }</p> }
        </div>}
      }
    } @else { <p class="sr-only" role="status">{{ t().common.loading }}</p><app-card-list-skeleton [count]="2" /> }
  `,
  styles: `
    .periods {display:flex;flex-wrap:wrap;gap:.45rem;margin:1rem 0}.periods .selected{background:var(--forest);color:white}
    .filters {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));align-items:end;gap:.8rem;background:white;border:1px solid var(--surface-line);padding:1rem;margin-bottom:1.2rem}
    .filters label {min-width:0;display:grid;gap:.3rem}.filters input,.filters app-select,.filters app-date-time-picker {margin:0}
    .cards{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:1.1rem;align-items:stretch}.cards .empty{grid-column:1/-1}
    @media(max-width:1050px){.cards{grid-template-columns:repeat(2,minmax(0,1fr))}}
    @media(max-width:640px){.cards{grid-template-columns:minmax(0,1fr)}}
  `,
})
export class TournamentList {
  grouped(){return (['upcoming','live','past',null] as const).map(period=>({label:period?this.c()[period]:this.t().brand.directory,
    items:this.visible().filter(c=>periodFor(c,new Date())===period)})).filter(s=>s.items.length);}
  readonly upcoming = input(false);
  readonly i18n = inject(I18nService);
  readonly t = this.i18n.t;
  readonly c = computed(() => this.t().commercial);
  private readonly base = environment.apiBaseUrl;
  readonly periods = ['upcoming','live','past','all'] as const;
  private readonly initialView = inject(ActivatedRoute).snapshot.queryParamMap.get('view');
  readonly view = signal(this.periods.find(p => p === this.initialView) ?? 'upcoming');
  readonly fields = ['age','level','playingFormat','availability'] as const;
  readonly query = signal('');
  readonly from = signal('');
  readonly playingEnvironment = signal('');
  environmentLabel() { return this.i18n.language()==='da' ? 'Spillemiljø' : 'Playing environment'; }
  environmentOptions() {
    const da = this.i18n.language()==='da';
    return [{value:'',label:da?'Alle spillemiljøer':'All environments'}, ...environmentOptions(da).slice(1)];
  }
  readonly filters = signal({age:'', level:'', playingFormat:'', availability:''});
  private readonly http = inject(HttpClient);
  readonly retry = new Subject<void>();
  readonly result = toSignal(this.retry.pipe(startWith(undefined), switchMap(() => this.http.get<Listing[]>(this.base + '/api/listings')
    .pipe(map(list => ({list, error:false})), catchError(() => of({list:[],error:true})),startWith(null)))));
  options(field: typeof this.fields[number]) {
    const values = (this.result()?.list ?? []).flatMap(l => l.offerings.map(o => o[field])).filter((s): s is string => !!s);
    return [{value:'',label:this.c().all}, ...Array.from(new Set(values)).sort().map(value => ({value, label:field === 'availability' ? this.c()[value as Availability] : value}))];
  }
  filter(field: typeof this.fields[number], value: string) { this.filters.update(filters => ({...filters,[field]:value})); }
  readonly hasCategoryFilter = computed(() => Object.values(this.filters()).some(Boolean));
  clear() { this.playingEnvironment.set(''); this.query.set(''); this.from.set(''); this.filters.set({age:'',level:'',playingFormat:'',availability:''}); }
  readonly visible = computed(() => {
    const list = this.result()?.list ?? [];
    if (this.upcoming()) return upcomingTournaments(list);
    const query = this.query().trim().toLocaleLowerCase(this.i18n.locale());
    const selected = this.fields.filter(f => this.filters()[f]);
    const today = new Date();
    return list.filter(l => (this.view() === 'all' || this.view() === periodFor(l,today))
      && (!this.from() || Date.parse(l.endsUtc || l.tournamentDateUtc || '') >= new Date(this.from() + 'T00:00').getTime())
      && [l.title,l.venue,l.address].some(s => s?.toLocaleLowerCase(this.i18n.locale()).includes(query))
      && matchesOpportunity(l, this.playingEnvironment(), o => selected.every(f => o[f] === this.filters()[f]), !!selected.length))
      .sort((a,b) => (a.tournamentDateUtc ?? '').localeCompare(b.tournamentDateUtc ?? '') * (this.view() === 'past' ? -1 : 1));
  });
}
