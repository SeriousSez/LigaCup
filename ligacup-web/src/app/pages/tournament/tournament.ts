import { PRIVATE_PREVIEW, PublicPage } from '../../core/public-page';
import { TournamentContacts } from './tournament-contacts';
import { ListingDetail } from './listing-detail';
import { listingConditions } from '../../core/playing-conditions';
import { Listing } from '../../core/commercial';
import { environment } from '../../../environments/environment';
import { HttpClient } from '@angular/common/http';
import { toSignal, toObservable } from '@angular/core/rxjs-interop';
import { switchMap, catchError, of, startWith } from 'rxjs';
import { DatePipe } from '@angular/common';
import { Component, DestroyRef, effect, computed, inject, input, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faLocationDot } from '@fortawesome/free-solid-svg-icons';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { mapsUrl } from '../../core/maps';
import { TournamentStore } from '../../core/tournament.store';
import { HeadingSkeleton, StandingsSkeleton } from '../../shared/loading-skeletons';
import { MatchCard } from '../../shared/match-card';
import { StandingsTable } from '../../shared/standings-table';

type Tab = 'tables' | 'fixtures' | 'bracket' | 'scorers' | 'rules' | 'parking';
type FixtureView = 'rounds' | 'all';

@Component({
  selector: 'app-tournament',
  imports: [ListingDetail, TournamentContacts, DatePipe, RouterLink, FontAwesomeModule, StandingsTable, MatchCard, HeadingSkeleton, StandingsSkeleton],
  template: `
    @if (store.loading()) {
      <p class="sr-only" role="status">{{ t().common.loading }}</p>
      <app-heading-skeleton />
      <app-standings-skeleton [groups]="2" [rows]="4" />
    } @else if (store.error()) {
      <p class="error">{{ t().tournament.notFound }}</p>
    } @else if (detail(); as data) {
      @if(privatePreview){<aside class="card"><strong>{{ t().commercial.preview }}</strong> · <a [routerLink]="auth.canEdit()?['/admin/org/plan',slug()]:['/admin/org/tournaments']">{{ auth.canEdit()?t().workspace.workspace:t().workspace.tournaments }}</a></aside>}
      <a class="back-directory" routerLink="/staevner/oversigt">← {{ t().brand.all }}</a>
      @if (listing(); as event) { @if (!event.resultsOnly) {
        <app-listing-detail [listing]="event" [rules]="data.rules" [parking]="data.tournament.parking" />
      } }
      @if (!listing() || listing()!.resultsOnly || data.matches.length) {
      <section class="spread heading" data-guide-target="tournament-header">
        <div>
          @if (listing() && !listing()!.resultsOnly) { <h2>{{ t().commercial.sports }}</h2> } @else { <h1>{{ listing()?.title || data.tournament.name }}</h1> }
          <p class="muted">
            @if (listing(); as event) {
              @if (event.resultsOnly && conditions(event,locale().startsWith('da')); as text) { {{ text }} &middot; }
            }
            {{ data.teams.length }} {{ t().common.teams }} &middot;
            {{ t().format[data.tournament.format] }}
            @if (data.tournament.tournamentDateUtc) {
              &middot; {{ data.tournament.tournamentDateUtc | date: 'd MMM yyyy HH:mm' : undefined : locale() }}
            }
            @if ((!listing()?.locationUrl || listing()?.resultsOnly) && !data.tournament.hideMatchAddresses && data.tournament.location; as address) {
              &middot;
              <a
                class="tournament-location"
                [href]="mapsUrl(address)"
                target="_blank"
                rel="noopener noreferrer"
                [attr.aria-label]="mapsLabel(address)"
              >
                <fa-icon [icon]="faLocationDot" aria-hidden="true" />
                <span>{{ address }}</span>
              </a>
            }
          </p>
        </div>

        <div class="row">
          <span class="badge" data-guide-target="tournament-status">{{ t().tournamentStatus[data.tournament.status] }}</span>
          @if(data.tournament.status === 'InProgress' || liveMatches().length) {<span class="badge" [class.connected]="store.connectionState() === 'connected'">
            @if (store.connectionState() === 'connected') {
              <span class="pulse"></span> {{ t().commercial.liveUpdates }}
            } @else {
              {{
                store.connectionState() === 'connecting'
                  ? t().connection.connecting
                  : t().connection.offline
              }}
            }
          </span>
          }
          @if (auth.canEdit()) {
            <a class="action outlined" [routerLink]="['/admin', data.tournament.slug]">{{ t().tournament.setup }}</a>
            <a class="action secondary" [routerLink]="['/admin', data.tournament.slug, 'live']">
              {{ t().tournament.liveConsole }}
            </a>
          }
        </div>
      </section>

      @if (liveMatches().length) {
        <section class="stack live-strip">
          <h2>{{ t().tournament.playingNow }}</h2>
          <div class="grid-auto">
            @for (match of liveMatches(); track match.id) {
              <app-match-card [match]="match" [tournament]="data.tournament" />
            }
          </div>
        </section>
      }

      <nav class="tabs" data-guide-target="tournament-tabs">
        @for (option of tabs(); track option.id) {
          @if (option.id !== 'bracket' || data.bracket.length) {
            @if (option.id !== 'scorers' || data.tournament.trackPlayers) {
              <button
                type="button"
                [attr.data-guide-tab]="option.id"
                [class.active]="tab() === option.id"
                [attr.aria-pressed]="tab() === option.id"
                (click)="tab.set(option.id)"
              >
                {{ option.label }}
              </button>
            }
          }
        }
      </nav>

      @switch (tab()) {
        @case ('tables') {
          <div class="tables-grid" data-guide-target="tournament-table">
            @for (table of data.tables; track table.groupId) {
              <app-standings-table [table]="table" />
            } @empty {
              <p class="muted">{{ t().tournament.noTables }}</p>
            }
          </div>
        }
        @case ('fixtures') {
          <div class="stack" data-guide-target="tournament-fixtures">
            @if (data.matches.length) {
              <div class="fixture-view" role="group" [attr.aria-label]="t().tournament.fixtureViewLabel">
                <button
                  type="button"
                  [class.active]="fixtureView() === 'rounds'"
                  [attr.aria-pressed]="fixtureView() === 'rounds'"
                  (click)="fixtureView.set('rounds')"
                >
                  {{ t().tournament.byRounds }}
                </button>
                <button
                  type="button"
                  [class.active]="fixtureView() === 'all'"
                  [attr.aria-pressed]="fixtureView() === 'all'"
                  (click)="fixtureView.set('all')"
                >
                  {{ t().tournament.allMatches }}
                </button>
              </div>
            }

            @if (fixtureView() === 'rounds') {
              @for (round of fixtureRounds(); track round.key) {
                <section class="stack">
                  <h3>{{ round.key }}</h3>
                  @if (round.byeTeams.length) {
                    <p class="muted bye-team">
                      {{ t().tournament.bye }}: {{ round.byeTeams.join(', ') }}
                    </p>
                  }
                  <div class="grid-auto">
                    @for (match of round.matches; track match.id) {
                      <div data-guide-target="tournament-match">
                        <app-match-card [match]="match" [tournament]="data.tournament" [timeOnly]="data.tournament.showMatchTimesOnly" />
                      </div>
                    }
                  </div>
                </section>
              } @empty {
                <p class="muted">{{ t().tournament.noFixtures }}</p>
              }
            } @else {
              <div class="grid-auto">
                @for (match of fixtureMatches(); track match.id) {
                  <div data-guide-target="tournament-match">
                    <app-match-card [match]="match" [tournament]="data.tournament" [timeOnly]="data.tournament.showMatchTimesOnly" />
                  </div>
                } @empty {
                  <p class="muted">{{ t().tournament.noFixtures }}</p>
                }
              </div>
            }
          </div>
        }
        @case ('bracket') {
          <div class="bracket" data-guide-target="tournament-bracket">
            @for (stage of bracketStages(); track stage.key) {
              <section class="stage">
                <h3>{{ stage.key }}</h3>
                @for (item of stage.matches; track item.match.id) {
                  <div data-guide-target="tournament-match">
                    <app-match-card [match]="item.match" [tournament]="data.tournament" />
                  </div>
                }
              </section>
            }
          </div>
        }
        @case ('scorers') {
          <div class="card scroll-x">
            <table>
              <thead>
                <tr>
                  <th class="numeric">#</th>
                  <th>{{ t().tournament.scorers.player }}</th>
                  <th>{{ t().tournament.scorers.team }}</th>
                  <th class="numeric">{{ t().tournament.scorers.goals }}</th>
                  <th class="numeric">{{ t().tournament.scorers.assists }}</th>
                </tr>
              </thead>
              <tbody>
                @for (scorer of data.topScorers; track scorer.playerId) {
                  <tr>
                    <td class="numeric">{{ $index + 1 }}</td>
                    <td>{{ scorer.playerName }}</td>
                    <td class="muted">{{ scorer.teamName }}</td>
                    <td class="numeric">{{ scorer.goals }}</td>
                    <td class="numeric">{{ scorer.assists }}</td>
                  </tr>
                } @empty {
                  <tr>
                    <td colspan="5" class="muted">{{ t().tournament.scorers.empty }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        @case ('rules') {
          <article class="card rules-page">
            <h2>{{ t().setup.rulesContent }}</h2>
            @if (data.rules; as rules) {
              <div class="rules-content" [innerHTML]="rules"></div>
            } @else {
              <p class="muted">{{ t().tournament.noRules }}</p>
            }
          </article>
        }
        @case ('parking') {
          <article class="card rules-page">
            <h2>{{ t().setup.parkingContent }}</h2>
            @if (data.tournament.parking; as parking) {
              <div class="rules-content" [innerHTML]="parking"></div>
            } @else {
              <p class="muted">{{ t().tournament.noParking }}</p>
            }
          </article>
        }
      }
      }
      @if (listing(); as event) {
        @if (event.resultsOnly && event.contacts.length) {
          <section class="contact" [tournamentContacts]="event.contacts"></section>
        }
      }
    }
  `,
  styles: `
    .back-directory { display: inline-flex; align-items: center; min-height: var(--tap); font-size: .9rem; font-weight: 650; }
    .heading {
      margin-bottom: 1rem;
    }

    .heading p {
      margin: 0;
      font-size: 0.9rem;
    }

    .tournament-location {
      display: inline-flex;
      align-items: center;
      gap: 0.4rem;
      color: var(--text-muted);
    }

    .live-strip {
      margin-bottom: 1.25rem;
    }

    .bye-team {
      margin: 0;
      font-size: 0.85rem;
    }

    .fixture-view {
      display: inline-flex;
      width: fit-content;
      padding: 0.2rem;
      border: 1px solid var(--surface-line);
      border-radius: 8px;
      background: var(--surface);
    }

    .fixture-view button {
      min-height: var(--tap);
      padding: 0.4rem 0.75rem;
      border-color: transparent;
      background: transparent;
      color: var(--text-muted);
    }

    .fixture-view button.active {
      background: var(--surface-raised);
      color: var(--text);
      border-color: var(--accent);
    }

    /* Sticks under the site header so switching view never needs a scroll back up. */
    .tabs {
      display: flex;
      gap: 0.35rem;
      margin-bottom: 1rem;
      overflow-x: auto;
      -webkit-overflow-scrolling: touch;
      scrollbar-width: none;
      position: sticky;
      top: var(--header-h);
      z-index: 5;
      background: var(--surface);
      border-block: 1px solid var(--surface-line);
      padding-block: 0.5rem;
      margin-inline: calc(var(--gutter) * -1);
      padding-inline: var(--gutter);
    }

    .tabs::-webkit-scrollbar {
      display: none;
    }

    .tabs button {
      background: transparent;
      border-color: transparent;
      color: var(--text-muted);
      white-space: nowrap;
      flex: none;
      padding-inline: 0.75rem;
    }

    .tabs button.active {
      background: var(--surface-raised);
      border-color: var(--accent);
      color: var(--text);
    }

    .tables-grid {
      display: grid;
      gap: 0.75rem;
      grid-template-columns: repeat(auto-fit, minmax(min(520px, 100%), 1fr));
    }

    .bracket {
      display: grid;
      gap: 1.25rem;
    }

    .stage {
      display: grid;
      gap: 0.75rem;
      align-content: start;
    }

    .rules-page {
      display: grid;
      gap: 0.8rem;
    }

    .rules-page p {
      margin: 0;
      white-space: pre-wrap;
    }

    @media (min-width: 700px) {
      .back-directory { display: inline-flex; align-items: center; min-height: var(--tap); font-size: .9rem; font-weight: 650; }
    .heading {
        margin-bottom: 1.5rem;
      }

      .tables-grid {
        gap: 1rem;
      }

      /* Wide screens show the rounds side by side like a real bracket. */
      .bracket {
        display: flex;
        gap: 1rem;
        overflow-x: auto;
        padding-bottom: 0.5rem;
      }

      .stage {
        min-width: 280px;
      }
    }
  `,
})
export class Tournament {
  readonly privatePreview=inject(PRIVATE_PREVIEW,{optional:true})===true;
  readonly slug = input.required<string>();
  private readonly http = inject(HttpClient);
  readonly listing = toSignal(toObservable(this.slug).pipe(switchMap(slug => this.http.get<Listing>(environment.apiBaseUrl + (this.privatePreview ? '/api/admin/commercial/preview/' : '/api/listings/') + encodeURIComponent(slug))
    .pipe(startWith(null), catchError(() => of(null))))));
  protected readonly faLocationDot = faLocationDot;
  protected readonly conditions = listingConditions;
  protected readonly mapsUrl = mapsUrl;

  protected readonly store = inject(TournamentStore);
  protected readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly locale = this.i18n.locale;
  protected readonly tab = signal<Tab>(inject(ActivatedRoute).snapshot.queryParamMap.get('view')==='fixtures'?'fixtures':'tables');
  protected readonly fixtureView = signal<FixtureView>('rounds');
  protected readonly tabs = computed<{ id: Tab; label: string }[]>(() => {
    const labels = this.t().tournament.tabs;
    return [
      { id: 'tables', label: labels.tables },
      { id: 'fixtures', label: labels.fixtures },
      { id: 'bracket', label: labels.bracket },
      { id: 'scorers', label: labels.scorers },
      { id: 'rules', label: labels.rules },
      { id: 'parking', label: labels.parking },
    ];
  });

  protected readonly detail = this.store.detail;
  protected readonly liveMatches = this.store.liveMatches;

  protected mapsLabel(address: string): string {
    return this.i18n.format(this.t().matchCard.openMaps, { address });
  }

  protected readonly fixtureMatches = computed(() =>
    [...(this.detail()?.matches ?? [])].sort((left, right) => {
      if (left.kickoffUtc && right.kickoffUtc) {
        return left.kickoffUtc.localeCompare(right.kickoffUtc);
      }

      if (left.kickoffUtc) {
        return -1;
      }

      if (right.kickoffUtc) {
        return 1;
      }

      return left.round - right.round;
    }),
  );

  protected readonly fixtureRounds = computed(() => {
    const detail = this.detail();
    const matches = detail?.matches ?? [];
    const strings = this.t();
    const buckets = new Map<string, typeof matches>();
    const isLeague = detail?.tournament.format === 'League';

    for (const match of matches) {
      const key =
        match.stage === 'Group' && isLeague
          ? `${strings.tournament.matchday} ${match.round}`
          : match.stage === 'Group'
            ? `${match.groupName ?? strings.tournament.league} - ${strings.tournament.matchday} ${match.round}`
            : strings.stagePlural[match.stage];

      buckets.set(key, [...(buckets.get(key) ?? []), match]);
    }

    return [...buckets.entries()].map(([key, group]) => {
      const firstMatch = group[0];
      const eligibleTeams = firstMatch.stage === 'Group'
        ? detail?.teams.filter((team) => isLeague || team.groupId === firstMatch.groupId) ?? []
        : [];
      const playingTeamIds = new Set(group.flatMap((match) => [match.homeTeamId, match.awayTeamId]));

      return {
        key,
        byeTeams: eligibleTeams
          .filter((team) => !playingTeamIds.has(team.id))
          .map((team) => this.i18n.teamName(team.name, team.id)),
        matches: [...group].sort((left, right) => {
          if (left.stage === right.stage && left.round === right.round && left.groupId === right.groupId) {
            const leftOrder = left.sortOrder ?? 0;
            const rightOrder = right.sortOrder ?? 0;
            if (leftOrder !== rightOrder) {
              return leftOrder - rightOrder;
            }
          }

          if (isLeague && firstMatch.stage === 'Group' && firstMatch.round === 1) {
            const leftIsFirstHome = left.homeTeamId === detail?.tournament.firstHomeTeamId;
            const rightIsFirstHome = right.homeTeamId === detail?.tournament.firstHomeTeamId;
            if (leftIsFirstHome !== rightIsFirstHome) {
              return Number(rightIsFirstHome) - Number(leftIsFirstHome);
            }
          }

          if (!left.kickoffUtc && right.kickoffUtc) {
            return 1;
          }

          if (left.kickoffUtc && !right.kickoffUtc) {
            return -1;
          }

          return left.kickoffUtc && right.kickoffUtc
            ? left.kickoffUtc.localeCompare(right.kickoffUtc)
            : left.round - right.round;
        }),
      };
    });
  });

  protected readonly bracketStages = computed(() => {
    const bracket = this.detail()?.bracket ?? [];
    const strings = this.t();
    const buckets = new Map<string, typeof bracket>();

    // Grouped by stage rather than the server's English label so the heading follows the language.
    for (const item of bracket) {
      const key = strings.stagePlural[item.stage as keyof typeof strings.stagePlural] ?? item.stageName;
      buckets.set(key, [...(buckets.get(key) ?? []), item]);
    }

    return [...buckets.entries()].map(([key, matches]) => ({ key, matches }));
  });

  private readonly publicPage = inject(PublicPage);
  constructor() {
    if(!this.privatePreview) effect(() => this.publicPage.listing.set(this.listing() ?? null));
    inject(DestroyRef).onDestroy(() => this.publicPage.listing.set(null));
    effect(() => { const slug = this.slug(); void this.store.load(slug,this.privatePreview); });
  }
}
