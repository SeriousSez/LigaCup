import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, computed, DestroyRef, effect, inject, signal, untracked, ChangeDetectionStrategy } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { dateRange } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { LiveService } from '../../core/live.service';
import { conditionLabel, listingConditions } from '../../core/playing-conditions';
import { PRIVATE_PREVIEW, PublicPage } from '../../core/public-page';
import { TournamentStore } from '../../core/tournament.store';
import { HeadingSkeleton, StandingsSkeleton } from '../../shared/loading-skeletons';
import { MatchCard } from '../../shared/match-card';
import { StandingsTable } from '../../shared/standings-table';
import { TournamentShare } from '../../shared/tournament-share';
import { UpdateStatus } from '../../shared/update-status';
import { ListingDetail } from './listing-detail';
import type { Match } from '../../core/models';
import { active, competitions, filterSchedule, fixtures, Fixture, groupBy, involves, pitchList, rounds,
  roundSelection, teamHighlight } from './match-day';

type Tab = 'overview' | 'fixtures' | 'pitches' | 'tables' | 'bracket' | 'scorers' | 'info';

@Component({
  selector: 'app-tournament',
  providers: [TournamentStore, LiveService],
  imports: [DatePipe, NgTemplateOutlet, RouterLink, ListingDetail, StandingsTable, MatchCard,
    HeadingSkeleton, StandingsSkeleton, TournamentShare, UpdateStatus],
  templateUrl: './tournament.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './tournament.scss'
})
export class Tournament {
  readonly privatePreview = inject(PRIVATE_PREVIEW,{optional:true}) === true;
  readonly store = inject(TournamentStore);
  readonly detail = this.store.detail;
  readonly listing = this.store.listing;
  readonly eventId = computed(() => this.listing()?.id);
  readonly auth = inject(AuthService);
  readonly i = inject(I18nService);
  readonly t = this.i.t;
  readonly da = computed(() => this.i.language() === 'da');
  readonly dates = dateRange;
  readonly conditions = listingConditions;
  readonly condition = conditionLabel;
  readonly active = active;
  readonly involves = involves;
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly params = toSignal(this.route.paramMap, {requireSync: true});
  private readonly query = toSignal(this.route.queryParamMap, {requireSync: true});
  private readonly page = inject(PublicPage);
  readonly stale = this.store.pending;
  readonly announcement = computed(() => {
    const m = this.store.lastUpdate()?.match;
    return m && !this.stale() ? [this.i.teamName(m.homeTeamName,m.homeTeamId), m.homeScore,
      this.i.teamName(m.awayTeamName,m.awayTeamId), m.awayScore, this.t().matchStatus[m.status]].join(' ') : '';
  });
  readonly all = computed(() => this.listing() && this.detail()
    ? competitions(this.listing()!,this.detail()!,this.store.linked()) : []);
  readonly category = computed(() => this.all().find(c => c.data.tournament.id === Number(this.query().get('category'))));
  readonly cups = computed(() => this.category() ? [this.category()!] : this.all());
  readonly games = computed(() => this.listing() ? fixtures(this.listing()!, this.cups()) : []);
  readonly teams = computed(() => this.cups().flatMap(c => c.data.teams.map(team => ({
    ...team, context: [c.label, team.groupName, team.shortName !== team.name && team.shortName].filter(Boolean).join(' · ')
  }))).sort((a,b) => a.name.localeCompare(b.name, this.i.locale())));
  readonly search = signal('');
  readonly finding = signal(false);
  readonly options = computed(() => {
    const term = this.search().trim().toLocaleLowerCase();
    return this.teams().filter(team => (team.name + ' ' + team.context).toLocaleLowerCase().includes(term));
  });
  readonly selected = signal(0);
  readonly team = computed(() => this.teams().find(t => t.id === this.selected()));
  readonly teamId = computed(() => this.team()?.id ?? 0);
  readonly focused = computed(() => this.games().filter(g => involves(g.match, this.teamId())));
  readonly playing = computed(() => this.focused().filter(g => active(g.match)));
  readonly upcoming = computed(() => this.focused().filter(g => g.match.status === 'Scheduled'));
  readonly results = computed(() => this.focused().filter(g => g.match.status === 'Finished').reverse());
  readonly deciders = computed(() => this.results().filter(g => g.match.stage === 'Final' || g.match.stage === 'ThirdPlacePlayOff'));
  readonly otherResults = computed(() => this.results().filter(g => !this.deciders().includes(g)));
  readonly ended = computed(() => ['Completed','Archived'].includes(this.detail()?.tournament.status ?? ''));
  readonly highlight = computed(() => this.ended() ? undefined : teamHighlight(this.focused(), this.teamId()));
  readonly pitches = computed(() => this.listing() ? pitchList(this.listing()!, this.games()) : []);
  readonly pitch = signal('');
  readonly status = signal<Match['status'] | ''>('');
  readonly day = signal('');
  readonly byRound = signal(false);
  readonly selectedRounds = signal<Record<number, string>>({});
  selectRound(id: number, stage: string) {
    this.selectedRounds.update(rounds => ({ ...rounds, [id]: stage }));
  }
  readonly days = computed(() => [...new Set(this.games().map(g => g.day).filter(Boolean))]);
  readonly states = computed(() => {
    const current = this.status();
    const available: Match['status'][] = this.games().map(g => g.match.status);
    if (current) available.push(current);
    return [...new Set(available)];
  });
  readonly schedule = computed(() => filterSchedule(this.games(), this.teamId(), this.pitch(), this.status(), this.day()));
  readonly rows = computed(() => {
    if (!this.byRound()) return groupBy(this.schedule(), g => g.day).map(r => ({
      ...r, title: r.items[0].match.kickoffUtc, bye: ''
    }));
    const key = (g: Fixture) => [g.match.tournamentId, g.match.groupId, g.match.stage,
      g.match.stage === 'Group' ? g.match.round : ''].join('/');
    const complete = new Map(groupBy(this.games(), key).map(r => [r.label, r.items]));
    return groupBy(this.schedule(), key).map(r => {
      const {match:m, data, label} = r.items[0];
      const title = [label, m.groupName, m.stage === 'Group' ? this.t().tournament.matchday + ' ' + m.round
        : this.t().stagePlural[m.stage]].filter(Boolean).join(' · ');
      const group = complete.get(r.label)!;
      const bye = m.stage === 'Group' ? data.teams.filter(t => (data.tournament.format === 'League' || t.groupId === m.groupId)
        && !group.some(g => involves(g.match,t.id))).map(t => t.name).join(', ') : '';
      return { ...r, title, bye };
    });
  });
  readonly tables = computed(() => this.cups().filter(c => c.data.tournament.format !== 'KnockoutOnly'
    && c.data.tables.some(table => table.rows.length)));
  readonly brackets = computed(() => this.cups().filter(c => c.data.bracket.length).map(c => {
    const ties = new Set(c.data.bracket.map(b => b.match.id));
    const stages = rounds(this.games().filter(g => ties.has(g.match.id)));
    return { ...c, rounds: stages, selection: roundSelection(stages, this.selectedRounds()[c.data.tournament.id]) };
  }));
  readonly scorers = computed(() => this.cups().filter(c => c.data.tournament.trackPlayers && c.data.topScorers.length));
  readonly tabs = computed(() => {
    const l = this.listing();
    const d = this.detail();
    const tabs: {id: Tab; label: string}[] = [{id:'overview', label:this.tr('Overblik','Overview')}];
    if (this.games().length) tabs.push({id:'fixtures', label:this.tr('Kampprogram','Schedule')});
    if (this.pitches().length) tabs.push({id:'pitches', label:this.tr('Baner','Pitches')});
    if (this.tables().length) tabs.push({id:'tables', label:this.tr('Stillinger','Standings')});
    if (this.brackets().length) tabs.push({id:'bracket', label:this.tr('Slutspil','Knockout stage')});
    if (this.scorers().length) tabs.push({id:'scorers', label:this.t().tournament.tabs.scorers});
    if (l && (l.venue || l.address || l.locationUrl || l.parking || l.parkingMap || l.practical ||
        l.contacts.length || l.rules || d?.rules || d?.tournament.parking || d?.tournament.location))
      tabs.push({id:'info', label:this.tr('Praktisk','Info')});
    return tabs;
  });
  readonly tab = computed<Tab>(() => {
    const view = this.query().get('view');
    if (view === 'rules' || view === 'parking') return 'info';
    return this.tabs().find(o => o.id === view)?.id ?? 'overview';
  });

  constructor() {
    effect(cleanup => {
      const params = this.params();
      const id = params.get('publicId');
      const route = id === null ? params.get('slug')! : /^[1-9]\d{0,9}$/.test(id) ? Number(id) : 0;
      untracked(() => {
        this.reset();
        this.selectedRounds.set({});
        this.select(0, false);
        cleanup(this.store.follow(route, this.privatePreview));
      });
    });
    if (!this.privatePreview) {
      effect(() => this.page.listing.set(this.listing()));
      effect(() => {
        const id = this.eventId();
        if (id) try { this.selected.set(Number(localStorage.getItem('ligacup.team.' + id))); } catch { /* session only */ }
      });
      inject(DestroyRef).onDestroy(() => this.page.listing.set(null));
    }
  }

  tr(da: string, en: string) { return this.da() ? da : en; }
  navigate(view: Tab, category = this.category()?.data.tournament.id) {
    this.finding.set(false);
    void this.router.navigate([], {relativeTo:this.route, queryParams:{view, category}, replaceUrl:true});
  }
  changeCategory(id: number) {
    this.reset();
    if (id && !this.all().find(c => c.data.tournament.id === id)?.data.teams.some(t => t.id === this.teamId()))
      this.select(0);
    this.navigate(this.tab(), id || 0);
  }
  select(id: number, remember = true) {
    this.selected.set(id);
    this.finding.set(false);
    this.search.set('');
    this.reset();
    if (remember && !this.privatePreview && this.listing()) try {
      const key = 'ligacup.team.' + this.listing()!.id;
      if (id) localStorage.setItem(key, String(id));
      else localStorage.removeItem(key);
    } catch { /* Blocked storage must not block team discovery. */ }
  }
  reset() {
    this.pitch.set(''); this.status.set(''); this.day.set(''); this.byRound.set(false);
  }
  showPitch(key: string) {
    this.reset();
    this.pitch.set(key);
    this.navigate('fixtures');
  }
  pitchGames(games: Fixture[], live: boolean) {
    return games.filter(g => live ? active(g.match) : g.match.status === 'Scheduled');
  }
}
