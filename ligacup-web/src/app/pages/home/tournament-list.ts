import { DatePipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subject, catchError, map, of, startWith, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentSummary } from '../../core/models';
import { mapsUrl } from '../../core/maps';
import { CardListSkeleton } from '../../shared/loading-skeletons';

export function upcomingTournaments(list: TournamentSummary[], today = new Date()): TournamentSummary[] {
  const start = new Date(today).setHours(0, 0, 0, 0);
  return list.filter(item => item.tournamentDateUtc && Date.parse(item.tournamentDateUtc) >= start
      && item.status !== 'Completed' && item.status !== 'Archived')
    .sort((a, b) => Date.parse(a.tournamentDateUtc!) - Date.parse(b.tournamentDateUtc!))
    .slice(0, 3);
}

@Component({
  selector: 'app-tournament-list',
  imports: [DatePipe, RouterLink, CardListSkeleton],
  template: `
    @if (result(); as result) {
      @if (result.error) {
        <div class="empty" role="alert">{{ t().organization.listFailed }} <button (click)="retry.next()">{{ t().brand.retry }}</button></div>
      } @else if (visible().length) {
        <div class="grid-auto">
          @for (cup of visible(); track cup.id) {
            <article class="card listing">
              <div class="spread">
                <span class="badge" [class.live]="cup.status === 'InProgress'">{{ t().tournamentStatus[cup.status] }}</span>
                @if (cup.tournamentDateUtc) {
                  <time [attr.datetime]="cup.tournamentDateUtc">{{ cup.tournamentDateUtc | date:'d MMM yyyy':undefined:locale() }}</time>
                }
              </div>
              <h3><a [routerLink]="['/', cup.slug]">{{ cup.name }} <span aria-hidden="true">↗</span></a></h3>
              @if (cup.description) { <p>{{ cup.description }}</p> }
              @if (!cup.hideMatchAddresses && cup.location) {
                <a class="venue" [attr.aria-label]="i18n.format(t().matchCard.openMaps, { address: cup.location })" [href]="mapsUrl(cup.location)" target="_blank" rel="noopener noreferrer">{{ cup.location }}</a>
              }
              <div class="counts">{{ cup.teamCount }} {{ t().common.teams }} <span aria-hidden="true">·</span> {{ cup.matchCount }} {{ t().common.matches }}</div>
            </article>
          }
        </div>
      } @else {
        <p class="empty">{{ upcoming() ? t().brand.noUpcoming : t().home.empty }}</p>
      }
    } @else {
      <p class="sr-only" role="status">{{ t().home.loading }}</p><app-card-list-skeleton [count]="2" />
    }
  `,
  styles: `
    .listing { display: flex; flex-direction: column; gap: .85rem; position: relative; }
    @media (min-width: 760px) {
      .listing:only-child { grid-column: 1 / -1; display: grid; grid-template-columns: minmax(0,1fr) auto; align-items: start; gap: .55rem 2rem; }
      .listing:only-child .spread { grid-column: 1 / -1; justify-content: flex-start; }
      .listing:only-child h3, .listing:only-child p, .listing:only-child .venue { grid-column: 1; }
      .listing:only-child .counts { grid-column: 2; grid-row: 2; border: 0; padding: 0; }
    }
    .listing h3, .listing p { margin: 0; }
    h3 a { color: var(--text); }
    h3 a::after { content: ''; position: absolute; inset: 0; border-radius: var(--radius); }
    h3 span { color: var(--accent); }
    time, .counts { color: var(--text-muted); font-size: .86rem; }
    .counts { border-top: 1px solid var(--surface-line); padding-top: .75rem; margin-top: auto; }
    .counts span { margin-inline: .4rem; }
    .venue { width: fit-content; position: relative; z-index: 1; text-decoration: underline; }
  `,
})
export class TournamentList {
  readonly upcoming = input(false);
  protected readonly mapsUrl = mapsUrl;
  private readonly api = inject(ApiService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly locale = this.i18n.locale;
  protected readonly retry = new Subject<void>();
  protected readonly result = toSignal(this.retry.pipe(startWith(undefined), switchMap(() =>
    this.api.getTournaments().pipe(map(list => ({ list, error: false })),
      catchError(() => of({ list: [], error: true })), startWith(null)))));
  protected readonly visible = computed(() => {
    const list = this.result()?.list ?? [];
    return this.upcoming() ? upcomingTournaments(list) : list;
  });
}
