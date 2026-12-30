import { WorkspaceEvent } from '../../core/admin.guard';
import { requestError } from '../../core/request-error';
import { EditDrafts, scheduleFields, teamFields } from '../../core/edit-drafts';
import { FormsModule } from '@angular/forms';
import { CommonModule } from '@angular/common';
import { effect, untracked, Component, HostListener, computed, inject, input, signal, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { defaultTournamentRulesWithoutDate } from '../../core/default-rules';
import { TournamentStore } from '../../core/tournament.store';
import { FormSkeleton, HeadingSkeleton } from '../../shared/loading-skeletons';
import { PlanEditor } from '../../core/organizer';
import { SelectField, SelectOption } from '../../shared/select-field';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { Match, SaveTournamentRequest, Team, TiebreakerRule, TournamentFormat, TournamentStatus } from '../../core/models';
import { ActivatedRoute, Router, RouterOutlet } from '@angular/router';
import { ViewEncapsulation } from '@angular/core';
import { AuthService } from '../../core/auth.service';
import { LiveService } from '../../core/live.service';
import { RosterEditing } from './roster-editing';
import { ScheduleEditing } from './schedule-editing';

@Component({
  selector: 'app-admin-setup',
  providers: [TournamentStore, LiveService],
  imports: [CommonModule, FormsModule, SelectField, RouterLink, RouterOutlet, ConfirmDialog, HeadingSkeleton, FormSkeleton],
  encapsulation: ViewEncapsulation.None,
  styles: `@use './tournament-workspace';`,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <fieldset [disabled]="busy()">
    @if (!authorized()) { <p>{{ t().organization.noMembership }}</p> }
    @else if (settingsLoaded() ? detail() : null; as data) {
      <header class="page-head"><div><h1>{{ data.tournament.name }}</h1><div class="cup-meta">
        <time>{{ data.tournament.tournamentDateUtc | date:'d MMM y, HH:mm':undefined:i18n.locale() }}</time>
        <span>{{ auth?.organization()?.name }}</span><span>{{ data.tournament.location }}</span><span class="badge">{{ t().commercial.progress }} · {{ t().tournamentStatus[data.tournament.status] }}</span></div></div>
        @if(!needsCategory()){<div class="row">@if(data.tournament.publication === 'Published'){<a class="action secondary" [routerLink]="['/',slug()]">{{ t().setup.publicPage }} ↗</a>}
        @else{<a class="action secondary" [routerLink]="['/admin/org/preview',slug()]">{{ t().commercial.preview }}</a>}
        <a class="action secondary" routerLink="live">{{ t().workspace.live }}</a></div>}
      </header>
    @if (currentSection() !== '' && currentSection() !== 'helpers' && currentSection() !== 'live' && currentSection() !== 'commercial' || hasUnsavedChanges() || settingsConflict()) {
    <section class="save-panel" [class.dirty]="hasUnsavedChanges()">
      <span class="edit-status" role="status">{{ statusText() }}</span>
      @if (schedule.hasUnsavedScheduleChanges() && currentSection() !== 'schedule') {
        <button class="outlined" (click)="schedule.saveAllSchedules()">{{ t().setup.saveAllSchedule }}</button>
      }
      @if (hasUnsavedSettingsChanges()) { <button class="primary" (click)="saveSettings()">{{ t().editing.saveSettings }}</button> }
      <details><summary>{{ t().editing.saveHelp }}</summary>
      <p>{{ t().editing.scope }}</p>

      <button class="outlined" type="button" [disabled]="busy()" (click)="reload()">{{ t().editing.reload }}</button></details>
      @if (settingsConflict()) {
        <p>{{ t().editing.settingsChanged }}</p>
        <details><summary>{{ t().editing.compare }}</summary><strong>{{ t().workspace.draft }}</strong><pre>{{ conflictValues(settings) }}</pre><strong>{{ t().editing.settings }}</strong><pre>{{ conflictValues($safeNavigationMigration(store.detail()?.tournament)) }}</pre></details>
        <button class="outlined" (click)="resolveSettings(true)">{{ t().editing.keepSettings }}</button>
        <button class="danger" (click)="resolveSettings(false)">{{ t().editing.discardSettings }}</button>
      }
      @for (conflict of matchDrafts.conflicts(); track conflict.id) {
        <p>{{ i18n.format(t().editing.matchChanged, { id: conflict.id, fields: conflict.fields.join(', ') }) }}</p>
        <details><summary>{{ t().editing.compare }}</summary><pre>{{ conflictValues(conflict.local) }}</pre><pre>{{ conflictValues(conflict.server) }}</pre></details>
        @if (conflict.server) { <button class="outlined" (click)="resolveDraft('matches', conflict.id, true)">{{ t().editing.keepMatch }}</button> }
        <button class="danger" (click)="resolveDraft('matches', conflict.id, false)">{{ t().editing.discardMatch }}</button>
      }
      @for (conflict of teamDrafts.conflicts(); track conflict.id) {
        <p>{{ i18n.format(t().editing.teamChanged, { id: conflict.id, fields: conflict.fields.join(', ') }) }}</p>
        <details><summary>{{ t().editing.compare }}</summary><pre>{{ conflictValues(conflict.local) }}</pre><pre>{{ conflictValues(conflict.server) }}</pre></details>
        @if (conflict.server) { <button class="outlined" (click)="resolveDraft('teams', conflict.id, true)">{{ t().editing.keepTeam }}</button> }
        <button class="danger" (click)="resolveDraft('teams', conflict.id, false)">{{ t().editing.discardTeam }}</button>
      }
    </section>
    }

      @if (fixturesNeedReview()) {
        <aside class="fixture-warning" role="status">
          <div>
            <strong>{{ t().setup.fixturesNeedReviewTitle }}</strong>
            <p>{{ t().setup.fixturesNeedReviewMessage }}</p>
          </div>
          <a class="action secondary" routerLink="schedule">{{ t().setup.reviewFixtures }}</a>
        </aside>
      }

      @if (message()) { <p class="feedback" role="status">{{ feedback() }}</p> }
      @if (busy()) { <p role="status">{{ t().workspace.saving }}</p> }
      @if(isSport() && needsCategory()){
        @if(plan();as event){
          <div class="action-row category-selection">
            @if(categories().length>1){
              <label>{{ tr('Række','Category') }}
                <app-select #picker [label]="tr('Række','Category')" [placeholder]="tr('Vælg række','Select category')" [options]="categories()"
                  [ngModel]="category()?.id??null" (ngModelChange)="picker.writeValue(category()?.id??null);openCategory($event)"/></label>
            } @else if(category();as selected){<strong>{{ selected.name }}</strong>}
            @if(category() && squadLimit()){<span>{{ tr('Maks. spillere pr. hold','Maximum squad size') }} · {{ squadLimit() }}</span>}
            @if(!category() && categories().length===1){<button class="primary" (click)="openCategory(categories()[0].value)">{{ tr('Åbn','Open') }} {{ categories()[0].label }}</button>}
            @if(!categories().length){<a [routerLink]="['/admin/org/plan',event.preview.slug,'categories']">{{ tr('Tilføj en aktiv række','Add an active category') }}</a>}
          </div>
          @if(event.preparation?.warnings?.length){<p class="notice">{{ tr('Ret spillerantallet eller hæv trupgrænsen','Correct player counts or raise the squad limit') }} · {{ event.preparation?.warnings?.join(', ') }}</p>}
        }
      }
      @if(!isSport() || !needsCategory() || category()){<router-outlet />}
      <app-confirm-dialog
        [open]="schedule.replaceFixturesConfirmation()"
        [title]="t().setup.replaceExisting"
        [message]="t().setup.replaceFixturesWarning"
        [confirmLabel]="t().setup.replaceExisting"
        [cancelLabel]="t().common.cancel"
        (confirmed)="schedule.generate(true)"
        (cancelled)="schedule.replaceFixturesConfirmation.set(false)"
      />
      <app-confirm-dialog
        [open]="pendingConfirmation() !== null"
        [title]="t().common.remove"
        [message]="pendingConfirmation()?.message ?? ''"
        [confirmLabel]="t().common.remove"
        [cancelLabel]="t().common.cancel"
        (confirmed)="confirmPendingAction()"
        (cancelled)="pendingConfirmation.set(null)"
      />
      <app-confirm-dialog
        [open]="leaveConfirmation() !== null"
        [title]="t().setup.unsavedScheduleTitle"
        [message]="t().setup.unsavedScheduleMessage"
        [confirmLabel]="t().setup.discardScheduleChanges"
        [cancelLabel]="t().setup.stayOnPage"
        [alternateLabel]="t().common.save"
        (confirmed)="resolveLeave(true)"
        (cancelled)="resolveLeave(false)"
        (alternate)="saveAllAndLeave()"
      />
      <app-confirm-dialog
        [open]="fixtureReviewConfirmation() !== null"
        [title]="t().setup.fixturesNeedReviewTitle"
        [message]="t().setup.fixturesNeedReviewMessage"
        [confirmLabel]="t().setup.leaveAnyway"
        [cancelLabel]="t().setup.reviewFixtures"
        (confirmed)="resolveFixtureReview(true)"
        (cancelled)="reviewFixturesBeforeLeaving()"
      />
    } @else if (store.error()) { <p role="alert">{{ t().workspace.loadFailed }} <button class="outlined" (click)="ngOnInit()">{{ t().brand.retry }}</button></p>
    } @else {
      <p class="sr-only" role="status">{{ t().common.loading }}</p>
      <app-heading-skeleton />
      <app-form-skeleton [sections]="2" [fields]="4" />
    }
    </fieldset>
  `,
})
export class AdminSetup {
  protected readonly eventContext = inject(WorkspaceEvent,{optional:true});
  protected readonly auth = inject(AuthService, { optional: true });
  private readonly account = this.auth?.user()?.username;
  private readonly organizationId = this.auth?.organization()?.id;
  readonly authorized = computed(() => !this.auth || (this.auth.user()?.username === this.account &&
    this.auth.organization()?.id === this.organizationId && this.auth.canEdit()));
  readonly schedule = new ScheduleEditing(this);
  readonly roster = new RosterEditing(this);
  readonly contentVersion = signal(0);
  private readonly router = inject(Router, { optional: true });
  private readonly route = inject(ActivatedRoute, { optional: true });
  readonly currentSection = computed(() => {
    this.router?.lastSuccessfulNavigation();
    return this.route?.snapshot.firstChild?.routeConfig?.path ?? '';
  });
  readonly slug = input.required<string>();
  readonly plan=signal<PlanEditor|null>(null);
  private readonly selectSingle=this.eventContext && effect(()=>{
    const choices=this.categories();
    if(this.settingsLoaded() && this.isSport() && this.needsCategory() && !this.category() && choices.length===1)
      untracked(()=>void this.openCategory(choices[0].value,true));
  });
  readonly isSport=computed(()=>['teams','groups','schedule','live','helpers','settings'].includes(this.currentSection()));
  readonly needsCategory=computed(()=>{
    const ctx=this.eventContext?.current();
    return !!ctx?.parent || !!ctx?.event.hasParticipationCategories && !ctx.event.teamCount && !ctx.event.matchCount;
  });
  readonly category=computed(()=>this.plan()?.offerings.find(o=>o.competitionId===this.store.detail()?.tournament.id));
  readonly categories=computed(()=>this.plan()?.offerings.filter(o=>o.active||o.competitionId).map(o=>({value:o.id,label:o.name}))??[]);
  readonly squadLimit=computed(()=>this.category()?.inheritSquadLimit?this.plan()?.defaultSquadLimit:this.category()?.squadLimit);
  tr(da:string,en:string){return this.i18n.language()==='da'?da:en;}
  async openCategory(id:number,replaceUrl=false){
    const event=this.plan(),section=this.currentSection();
    if(!event || !this.isSport() || this.busy() || this.category()?.id===id)return;
    const offering=event.offerings.find(o=>o.id===id);
    if(!offering)return;
    let slug=this.eventContext?.current()?.categories.find(c=>c.id===offering.competitionId)?.slug;
    if(!slug){
      this.busy.set(true);
      try{
        const latest=await firstValueFrom(this.api.eventPlan(event.preview.id));
        const target=latest.offerings.find(o=>o.id===id);
        if(!target || !target.active && !target.competitionId)throw new Error('category');
        slug=(await firstValueFrom(this.api.prepareCategory(event.preview.id,id,latest.version))).slug;
      }
      catch{this.message.set(this.t().commercial.conflict);return;}
      finally{this.busy.set(false);}
    }
    if(this.currentSection()===section && this.eventContext?.current()?.slug===this.slug())
      await this.router?.navigate(['/admin/tournaments',slug,section],{replaceUrl});
  }

  readonly api = inject(ApiService);
  readonly i18n = inject(I18nService);
  readonly t = this.i18n.t;
  readonly store = inject(TournamentStore);
  readonly matchDrafts = new EditDrafts<Match>(scheduleFields);
  readonly teamDrafts = new EditDrafts<Team>(teamFields);
  readonly draftRefresh = signal(0);
  readonly detail = computed(() => {
    this.draftRefresh();
    const server = this.store.detail();
    return server ? { ...server, matches: this.matchDrafts.reconcile(server.matches), teams: this.teamDrafts.reconcile(server.teams) } : null;
  });
  resolveDraft(scope: 'matches' | 'teams', id: number, keep: boolean): void {
    (scope === 'matches' ? this.matchDrafts : this.teamDrafts).resolve(id, keep);
    this.draftRefresh.update(v => v + 1);
    this.clearConflictFeedback();
  }
  settingsConflict(): boolean {
    return this.settingsLoaded() && !!this.settings.revision && this.settings.revision !== this.store.detail()?.tournament.revision;
  }
  resolveSettings(keep: boolean): void {
    const server = this.store.detail()?.tournament;
    if (!server) return;
    if (!keep) {
      for (const key of Object.keys(this.settings)) if (key in server) (this.settings as any)[key] = structuredClone((server as any)[key]);
      this.tiebreakers.set([...server.tiebreakers]);
      this.contentVersion.update(v => v + 1);
      this.settingsSnapshot = this.settingsState();
    }
    this.settings.revision = server.revision;
    if (!keep) this.settingsSnapshot = this.settingsState();
    this.clearConflictFeedback();
  }
  private clearConflictFeedback(): void {
    this.lastFailure.set(null);
    this.message.set(null);
  }
  conflictValues(value: unknown): string { return JSON.stringify(value, null, 2); }
  async saveFailure(failure: unknown): Promise<void> {
    const message = requestError(failure, this.t(), this.t().editing.requestFailed);
    this.lastFailure.set({ failure, message });
    this.message.set(message);
    if ((failure as any)?.status === 409) { try { await this.store.reload(); } catch { /* Draft stays available. */ } }
  }

  private readonly lastFailure = signal<{failure: unknown; message: string} | null>(null);
  protected feedback(): string | null {
    const failed = this.lastFailure();
    return failed && this.message() === failed.message
      ? requestError(failed.failure, this.t(), this.t().editing.requestFailed) : this.message();
  }
  statusText(): string {
    if (this.busy()) return this.t().workspace.saving;
    if (this.settingsConflict() || this.matchDrafts.conflicts().length || this.teamDrafts.conflicts().length) return this.t().workspace.conflictLabel;
    if (this.lastFailure()?.message === this.message()) return this.t().workspace.failed;
    return this.hasUnsavedChanges() ? this.t().workspace.unsaved : this.t().workspace.allSaved;
  }

  readonly busy = signal(false);

  readonly message = signal<string | null>(null);

  readonly pendingConfirmation = signal<{ message: string; action: () => Promise<void> | void } | null>(null);
  readonly leaveConfirmation = signal<{ resolve: (canLeave: boolean) => void } | null>(null);
  readonly fixtureReviewConfirmation = signal<{ resolve: (canLeave: boolean) => void } | null>(null);
  readonly structuralFixtureChange = signal(false);
  readonly tiebreakers = signal<TiebreakerRule[]>([]);

  private settingsSnapshot: string | null = null;

  readonly allRules: TiebreakerRule[] = [
    'GoalDifference',
    'GoalsScored',
    'GoalsConceded',
    'Wins',
    'HeadToHeadPoints',
    'HeadToHeadGoalDifference',
    'HeadToHeadGoalsScored',
    'DisciplinaryPoints',
    'TeamName',
    'Lottery',
  ];

  readonly availableRules = computed(() =>
    this.allRules.filter((rule) => !this.tiebreakers().includes(rule)),
  );

  readonly availableRuleOptions = computed<SelectOption<TiebreakerRule>[]>(() =>
    this.availableRules().map((rule) => ({ value: rule, label: this.t().tiebreaker[rule] })),
  );

  readonly statusOptions = computed<SelectOption<TournamentStatus>[]>(() => {
    const labels = this.t().tournamentStatus;
    return [
      { value: 'Draft', label: labels.Draft },
      { value: 'InProgress', label: labels.InProgress },
      { value: 'Completed', label: labels.Completed },
      { value: 'Archived', label: labels.Archived },
    ];
  });

  readonly formatOptions = computed<SelectOption<TournamentFormat>[]>(() => {
    const labels = this.t().format;
    return [
      { value: 'League', label: labels.League },
      { value: 'GroupsThenKnockout', label: labels.GroupsThenKnockout },
      { value: 'GroupsOnly', label: labels.GroupsOnly },
      { value: 'KnockoutOnly', label: labels.KnockoutOnly },
    ];
  });


  readonly playerRegistrationOptions = computed<SelectOption<'Names' | 'Numbers' | 'NamesAndNumbers'>[]>(() => [
    { value: 'Names', label: this.t().setup.playerRegistrationNames },
    { value: 'Numbers', label: this.t().setup.playerRegistrationNumbers },
    { value: 'NamesAndNumbers', label: this.t().setup.playerRegistrationBoth },
  ]);

  ruleToAdd: TiebreakerRule | null = null;

  settings: SaveTournamentRequest = {
    name: '',
    slug: null,
    description: null,
    rules: defaultTournamentRulesWithoutDate,
    parking: null,
    location: null,
    tournamentDateUtc: '2026-09-06T08:00',
    season: new Date().getFullYear(),
    format: 'League',
    status: 'Draft',
    pointsForWin: 3,
    pointsForDraw: 1,
    pointsForLoss: 0,
    groupRounds: 1,
    teamsAdvancingPerGroup: 2,
    includeBestThirdPlaced: false,
    hasThirdPlacePlayOff: false,
    trackPlayers: false,
    playerRegistrationMode: 'NamesAndNumbers',
    trackCards: false,
    periodCount: 1,
    periodDurationMinutes: 10,
    breakDurationMinutes: 5,
    matchIntervalMinutes: 5,
    matchesPerTimeSlot: 4,
    showMatchTimesOnly: true,
    hideMatchAddresses: false,
    trackMatchClock: true,
    allowTimeouts: false,
    useStoppageTime: true,
    tiebreakers: null,
  };

  readonly settingsLoaded = signal(false);

  async reload(): Promise<void> {
    try { await this.store.reload(); }
    catch { this.message.set(this.t().workspace.loadFailed); }
  }

  async ngOnInit(): Promise<void> {
    this.settingsLoaded.set(false);
    await this.store.load(this.slug(), true);
    const data = this.detail();
    if (!data) {
      return;
    }

    this.syncStages(data.tournament.format);
    this.schedule.byeTeamIds = this.schedule.byeRounds(data).map(() => null);
    this.schedule.firstHomeTeamId = data.tournament.firstHomeTeamId;

    this.settings = {
      ...this.settings,
      revision: data.tournament.revision,
      name: data.tournament.name,
      slug: data.tournament.slug,
      description: data.tournament.description,
      rules: data.tournament.rules ?? defaultTournamentRulesWithoutDate,
      parking: data.tournament.parking,
      location: data.tournament.location,
      tournamentDateUtc: data.tournament.tournamentDateUtc,
      season: data.tournament.tournamentDateUtc
        ? new Date(data.tournament.tournamentDateUtc).getFullYear()
        : data.tournament.season,
      format: data.tournament.format,
      status: data.tournament.status,
      pointsForWin: data.tournament.pointsForWin,
      pointsForDraw: data.tournament.pointsForDraw,
      pointsForLoss: data.tournament.pointsForLoss,
      groupRounds: data.tournament.groupRounds,
      teamsAdvancingPerGroup: data.tournament.teamsAdvancingPerGroup,
      includeBestThirdPlaced: data.tournament.includeBestThirdPlaced,
      hasThirdPlacePlayOff: data.tournament.hasThirdPlacePlayOff,
      trackPlayers: data.tournament.trackPlayers,
      playerRegistrationMode: data.tournament.playerRegistrationMode,
      trackCards: data.tournament.trackCards,
      periodCount: data.tournament.periodCount,
      periodDurationMinutes: data.tournament.periodDurationMinutes,
      breakDurationMinutes: data.tournament.breakDurationMinutes,
      matchIntervalMinutes: data.tournament.matchIntervalMinutes,
      matchesPerTimeSlot: data.tournament.matchesPerTimeSlot,
      showMatchTimesOnly: data.tournament.showMatchTimesOnly,
      hideMatchAddresses: data.tournament.hideMatchAddresses,
      trackMatchClock: data.tournament.trackMatchClock,
      allowTimeouts: data.tournament.allowTimeouts,
      useStoppageTime: data.tournament.useStoppageTime,
    };

    this.tiebreakers.set(data.tournament.tiebreakers);
    this.settingsSnapshot = this.settingsState();
    this.schedule.generatorSnapshot = this.schedule.generationState();
    if(this.needsCategory()){
      try{this.plan.set(await firstValueFrom(this.api.eventPlan(this.eventContext!.current()!.event.id)));}
      catch{this.message.set(this.t().workspace.loadFailed);}
    }
    this.settingsLoaded.set(true);
  }

  addRule(): void {
    const rule = this.ruleToAdd ?? this.availableRules()[0];
    if (rule && !this.tiebreakers().includes(rule)) {
      this.tiebreakers.update((rules) => [...rules, rule]);
      this.ruleToAdd = null;
    }
  }

  confirmRemoveRule(index: number, ruleName: string): void {
    this.requestConfirmation(ruleName, () => this.removeRule(index));
  }

  removeRule(index: number): void {
    this.tiebreakers.update((rules) => rules.filter((_, position) => position !== index));
  }

  moveRule(index: number, offset: number): void {
    this.tiebreakers.update((rules) => {
      const next = [...rules];
      const target = index + offset;
      [next[index], next[target]] = [next[target], next[index]];
      return next;
    });
  }

  async saveSettings(): Promise<void> {
    if (this.busy()) return;
    if (this.settingsConflict()) { this.message.set(this.t().editing.settingsConflict); return; }
    const data = this.detail();
    if (!data) {
      return;
    }

    this.busy.set(true);
    this.message.set(null);

    try {
      await this.saveSettingsRequest(data.tournament.id);
      try { await this.store.reload(); }
      catch { this.message.set(this.t().editing.savedReload); return; }
      this.message.set(this.t().common.saved);
    } catch (failure) {
      await this.saveFailure(failure);
    } finally {
      this.busy.set(false);
    }
  }


  hasUnsavedSettingsChanges(): boolean {
    return this.settingsSnapshot !== null && this.settingsSnapshot !== this.settingsState();
  }

  hasUnsavedChanges(): boolean {
    this.detail(); // Reconcile before rendering dirty/conflict indicators, even when settings are dirty.
    return this.hasUnsavedSettingsChanges() || this.schedule.hasUnsavedScheduleChanges() || this.teamDrafts.dirty()
      || (this.schedule.generatorSnapshot !== null && this.schedule.generatorSnapshot !== this.schedule.generationState())
      || Object.keys(this.roster.playerEdits).length > 0
      || !!(this.roster.bulkNames || this.roster.newGroupName || this.roster.newTeamName || this.roster.newTeamShort || this.roster.newTeamGroupId !== null || Object.values(this.roster.playerDrafts).some(Boolean) || Object.values(this.roster.playerNumberDrafts).some(Boolean));
  }

  fixturesNeedReview(): boolean {
    if (this.structuralFixtureChange() && this.detail()?.matches.length) return true;

    const data = this.detail();
    const groupMatches = data?.matches.filter((match) => match.stage === 'Group') ?? [];
    if (!data || !groupMatches.length) return false;

    const league = data.tournament.format === 'League' || data.groups.length === 0;
    const scheduledTeamIds = new Set(
      groupMatches.flatMap((match) => [match.homeTeamId, match.awayTeamId]).filter((id): id is number => id !== null),
    );
    if (data.teams.some((team) => !scheduledTeamIds.has(team.id))) return true;

    return !league && groupMatches.some((match) => {
      const home = data.teams.find((team) => team.id === match.homeTeamId);
      const away = data.teams.find((team) => team.id === match.awayTeamId);
      return home?.groupId !== match.groupId || away?.groupId !== match.groupId;
    });
  }

  private settingsState(): string {
    return JSON.stringify({ ...this.settings, tiebreakers: this.tiebreakers() });
  }


  private syncStages(format:TournamentFormat) {
    const clean=this.schedule.generatorSnapshot===this.schedule.generationState();
    this.schedule.generateGroups=format!=='KnockoutOnly';
    this.schedule.generateKnockout=['KnockoutOnly','GroupsThenKnockout'].includes(format);
    if(clean)this.schedule.generatorSnapshot=this.schedule.generationState();
  }
  changeFormat(format:TournamentFormat) {
    this.settings.format=format;
    this.syncStages(format);
  }

  async saveSettingsRequest(tournamentId: number) {
    const submitted = structuredClone({ ...this.settings, tiebreakers: this.tiebreakers() });
    const saved = await firstValueFrom(this.api.updateTournament(tournamentId, submitted));
    const baseline = { ...submitted, revision: saved.revision };
    for (const key of Object.keys(submitted)) {
      if (key === 'tiebreakers' || !(key in saved)) continue;
      (baseline as any)[key] = (saved as any)[key];
      if (JSON.stringify((this.settings as any)[key]) === JSON.stringify((submitted as any)[key]))
        (this.settings as any)[key] = structuredClone((saved as any)[key]);
    }
    if (saved.tiebreakers) {
      baseline.tiebreakers = [...saved.tiebreakers];
      if (JSON.stringify(this.tiebreakers()) === JSON.stringify(submitted.tiebreakers)) this.tiebreakers.set([...saved.tiebreakers]);
    }
    this.settings.revision = saved.revision;
    this.settingsSnapshot = JSON.stringify(baseline);
    return saved;
  }

  public canDeactivate(): boolean | Promise<boolean> {
    if (!this.authorized()) return true;
    if (this.busy()) return false;
    if (this.hasUnsavedChanges()) {
      return new Promise<boolean>((resolve) => this.leaveConfirmation.set({ resolve }));
    }
    if (this.fixturesNeedReview()) {
      return new Promise<boolean>((resolve) => this.fixtureReviewConfirmation.set({ resolve }));
    }
    return true;
  }

  resolveFixtureReview(canLeave: boolean): void {
    const confirmation = this.fixtureReviewConfirmation();
    this.fixtureReviewConfirmation.set(null);
    confirmation?.resolve(canLeave);
  }

  reviewFixturesBeforeLeaving(): void {
    void this.router?.navigate(['/admin/tournaments', this.slug(), 'schedule']);
    this.resolveFixtureReview(false);
  }

  resolveLeave(canLeave: boolean): void {
    const confirmation = this.leaveConfirmation();
    this.leaveConfirmation.set(null);
    confirmation?.resolve(canLeave);
  }

  async saveAllAndLeave(): Promise<void> {
    if (await this.saveAllChanges()) this.resolveLeave(true);
  }

  private async saveAllChanges(): Promise<boolean> {
    // Navigation never implies a universal save of creation, roster or account drafts.
    if (this.hasUnsavedSettingsChanges()) await this.saveSettings();
    if (this.hasUnsavedSettingsChanges()) return false;
    if (!(await this.schedule.saveAllSchedules())) return false;
    return !this.hasUnsavedChanges();
  }

  @HostListener('window:beforeunload', ['$event'])
  warnAboutUnsavedChanges(event: BeforeUnloadEvent): void {
    if (!this.hasUnsavedChanges() && !this.fixturesNeedReview()) return;
    event.preventDefault();
    event.returnValue = '';
  }

  async structuralCommand(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true); this.message.set(null);
    try { await action(); }
    catch (failure) { await this.saveFailure(failure); }
    finally { this.busy.set(false); }
  }


  async confirmPendingAction(): Promise<void> {
    const pending = this.pendingConfirmation();
    this.pendingConfirmation.set(null);
    if (pending) {
      await pending.action();
    }
  }

  requestConfirmation(name: string, action: () => Promise<void> | void): void {
    this.pendingConfirmation.set({
      message: `${this.t().common.confirmDelete}\n\n${name}`,
      action,
    });
  }

}
