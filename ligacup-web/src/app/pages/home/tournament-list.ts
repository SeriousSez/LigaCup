import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subject, catchError, map, of, startWith, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { Availability, Listing, price } from '../../core/commercial';
import { TournamentStatus } from '../../core/models';
import { CardListSkeleton } from '../../shared/loading-skeletons';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';

type Dated = { tournamentDateUtc: string | null; endsUtc?: string | null; resultsOnly?: boolean; status: TournamentStatus };
function upcoming(item: Dated, today: Date) {
  return !item.resultsOnly && !!item.tournamentDateUtc &&
    Date.parse(item.endsUtc || item.tournamentDateUtc) >= new Date(today).setHours(0,0,0,0)
    && item.status !== 'Completed' && item.status !== 'Archived';
}
export function upcomingTournaments<T extends Dated>(list: T[], today = new Date()): T[] {
  return list.filter(item => upcoming(item, today))
    .sort((a,b) => Date.parse(a.tournamentDateUtc!) - Date.parse(b.tournamentDateUtc!)).slice(0,3);
}

@Component({
  selector: 'app-tournament-list', imports: [DatePipe, FormsModule, RouterLink, SelectField, DateTimePicker, CardListSkeleton],
  template: `
    @if (result(); as result) {
      @if (result.error) {
        <div class="empty" role="alert">{{ t().organization.listFailed }} <button (click)="retry.next()">{{ t().brand.retry }}</button></div>
      } @else {
        @if (!upcoming() && result.list.length) {
          <nav class="periods" [attr.aria-label]="c().dates">
            @for (period of periods; track period) { <button [class.selected]="view() === period" [attr.aria-pressed]="view() === period" (click)="view.set(period)">{{ c()[period] }}</button> }
          </nav>
          <div class="filters"><label>{{ c().search }}<input type="search" [(ngModel)]="query"></label>
            <label>{{ c().from }}<app-date-time-picker [ariaLabel]="c().from" [(ngModel)]="from" /></label>
            @for (field of fields; track field) { <label>{{ c()[field] }}<app-select [label]="c()[field]" [options]="options(field)" [ngModel]="filters()[field]" (ngModelChange)="filter(field,$event)" /></label> }
          </div>
        }
        <div class="cards">
          @for (cup of visible(); track cup.id) {
            <article class="card listing">
              @if (cup.coverUrl) { <img class="cover" [src]="base + cup.coverUrl" alt="" loading="lazy"> }
              <div class="meta">@if (cup.tournamentDateUtc) { <time>{{ cup.tournamentDateUtc | date:'d MMM y':undefined:i18n.locale() }}</time> }
                @if (cup.venue) { <span>{{ cup.venue }}</span> } @if (cup.resultsOnly) { <span>{{ c().history }}</span> }</div>
              <h3><a [routerLink]="['/',cup.slug]">{{ cup.title }}</a></h3>
              @if (cup.summary) { <p>{{ cup.summary }}</p> }
              @for (o of cup.offerings; track o.id) {
                <div class="category"><div><strong>{{ o.name }}</strong><small>{{ [o.age,o.playingFormat,o.level].filter(truthy).join(' · ') }}</small></div>
                  <div><b>{{ price(o,i18n.locale()) }}</b><small>{{ c()[o.availability] }}</small></div></div>
              }
              <a class="detail" [routerLink]="['/',cup.slug]">{{ c().view }} <span aria-hidden="true">↗</span></a>
            </article>
          } @empty { <p class="empty">{{ upcoming() ? t().brand.noUpcoming : result.list.length ? c().noResults : c().empty }}
            @if (!upcoming() && result.list.length) { <button (click)="clear()">{{ c().reset }}</button> }</p> }
        </div>
      }
    } @else { <p class="sr-only" role="status">{{ t().common.loading }}</p><app-card-list-skeleton [count]="2" /> }
  `,
  styles: `
    .periods,.filters,.meta {display:flex;flex-wrap:wrap;gap:.65rem;align-items:center}
    .periods {margin:1rem 0}.periods .selected{background:var(--forest);color:white}
    .filters {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,11rem),1fr));align-items:end;background:white;border:1px solid var(--surface-line);padding:1rem;margin-bottom:1.2rem}
    .cards{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,20rem),1fr));gap:1.1rem}
    .listing {display:flex;flex-direction:column;gap:.8rem;min-width:0}.listing h3,.listing p{margin:0}.listing h3{font-size:1.55rem}
    .cover {width:100%;height:11rem;object-fit:cover}.meta,small{font-size:.85rem;color:var(--text-muted)}.meta time{font-weight:750;color:var(--forest)}
    .category,.detail {border-top:1px solid var(--surface-line);display:flex;justify-content:space-between;align-items:center;gap:.8rem;padding-top:.7rem}.category small{display:block}.category>div:last-child{text-align:right}
    .detail {margin-top:auto;min-height:44px;font-weight:700}.detail span{font-size:1.3rem}
  `,
})
export class TournamentList {
  readonly upcoming = input(false);
  readonly i18n = inject(I18nService);
  readonly t = this.i18n.t;
  readonly c = computed(() => this.t().commercial);
  readonly base = environment.apiBaseUrl;
  readonly price = price;
  readonly truthy = Boolean;
  readonly periods = ['all','upcoming','past'] as const;
  readonly view = signal<typeof this.periods[number]>(inject(ActivatedRoute).snapshot.queryParamMap.get('view') === 'upcoming' ? 'upcoming' : 'all');
  readonly fields = ['age','level','playingFormat','availability'] as const;
  readonly query = signal('');
  readonly from = signal('');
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
  clear() { this.query.set(''); this.view.set('all'); this.from.set(''); this.filters.set({age:'',level:'',playingFormat:'',availability:''}); }
  readonly visible = computed(() => {
    const list = this.result()?.list ?? [];
    if (this.upcoming()) return upcomingTournaments(list);
    const query = this.query().trim().toLocaleLowerCase(this.i18n.locale());
    const selected = this.fields.filter(f => this.filters()[f]);
    return list.filter(l => (this.view() === 'all' || (this.view() === 'upcoming') === upcoming(l,new Date()))
      && (!this.from() || Date.parse(l.endsUtc || l.tournamentDateUtc || '') >= Date.parse(this.from()))
      && [l.title,l.venue,l.address].some(s => s?.toLocaleLowerCase(this.i18n.locale()).includes(query))
      && (!selected.length || l.offerings.some(o => selected.every(f => o[f] === this.filters()[f]))))
      .sort((a,b) => (a.tournamentDateUtc ?? '').localeCompare(b.tournamentDateUtc ?? '') * (this.view() === 'past' ? -1 : 1));
  });
}
