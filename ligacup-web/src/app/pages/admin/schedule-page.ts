import { HttpClient } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { catchError, of, startWith, switchMap } from 'rxjs';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { environment } from '../../../environments/environment';
import type { Pitch } from '../../core/organizer';
import { Conditions, conditionLabel, conditionText } from '../../core/playing-conditions';
import { Match } from '../../core/models';
import { WorkspaceEvent } from '../../core/admin.guard';
import { CommonModule } from '@angular/common';
import { Component, computed, HostListener, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faFloppyDisk, faTrashCan } from '@fortawesome/free-solid-svg-icons';
import { SelectField } from '../../shared/select-field';
import { DateTimePicker } from '../../shared/date-time-picker';
import { AdminSetup } from './admin-setup';

type FilterKey = 'groupId' | 'stage' | 'round' | 'pitchNumber' | 'status';

interface Booking {
  id:number; category:string; venue?:string|null; kickoffUtc:string|null; pitchLabel?:string|null; pitchNumber:number|null; minutes:number;
  homeTeamId:number|null; awayTeamId:number|null; homeTeamName:string|null; awayTeamName:string|null;
}
interface PitchPlan {pitches:string[];conditions:Conditions[];facilities:(Pick<Pitch,'name'|'environment'|'surface'>|null)[];suitable:number[];requiresSelection:boolean;eventSlug:string|null;bookings:Booking[]}

@Component({
  imports: [RouterLink, CommonModule, FormsModule, SelectField, DateTimePicker, FontAwesomeModule],
  styles: `@use './schedule-page';`,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
@if (workspace.detail(); as data) {
        <details class="card"><summary>{{ t().setup.fixtureDisplay }}</summary><div class="stack">
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.showMatchTimesOnly" />
            {{ t().setup.showMatchTimesOnly }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.hideMatchAddresses" />
            {{ t().setup.hideMatchAddresses }}
          </label>
          <div class="row">
            <button class="primary" type="button" (click)="workspace.saveSettings()" [disabled]="workspace.busy() || !workspace.hasUnsavedSettingsChanges()">
              {{ t().editing.saveSettings }}
            </button>
          </div>
        </div></details>
        <section class="card stack" data-guide-target="admin-fixtures">
        <ng-template #generateSchedule>
          <button class="primary" type="button" (click)="workspace.schedule.generate()" [disabled]="workspace.busy() || (workspace.schedule.generateGroups && data.teams.length >= 2 && !workspace.schedule.validSitOutCount(data.teams.length))">
            {{ t().setup.generate }}
          </button>
        </ng-template>
        <div class="spread">
          <h3>{{ t().setup.fixtures }}</h3>
          @if (!data.matches.length) { <ng-container *ngTemplateOutlet="generateSchedule" /> }
        </div>
        @if(pitchPlan();as plan){@if(plan.eventSlug){<p>
          @for(c of plan.conditions;track $index){
            @if(conditionText(c,i18n.language()==='da');as text){<strong>{{ text }}</strong> · }
          }
          {{ workspace.tr('Egnede baner','Suitable pitches') }} · {{ suitableLabels(plan) || '—' }} ·
          <a [routerLink]="['/admin/org/plan',plan.eventSlug,'venue']">{{ workspace.i18n.language()==='da'?'Vælg baner':'Select pitches' }}</a></p>
          @if(plan.requiresSelection && !plan.suitable.length){
            <p role="alert">{{ workspace.tr('Ingen egnet bane. Vælg en aktiv bane eller hal med bekræftet spillemiljø og eventuelt krævet underlag, eller tilpas rækkens krav.',
              'No suitable pitch. Select an active pitch or hall with a verified environment and any required surface, or adjust the category requirements.') }}</p>
          }
          @if(needsReview(plan,data.matches)){
            <p role="alert">{{ workspace.tr('Kontrollér de eksisterende kampe. Mindst én banetildeling passer ikke længere. Ingen kampe er flyttet.',
              'Review existing fixtures. At least one pitch assignment no longer matches. No matches were moved.') }}</p>
          }
        }}
        <details class="fixture-tools" [open]="!data.matches.length"><summary>
          {{ data.matches.length ? t().setup.generate : workspace.tr('Indstillinger for kampprogram','Schedule settings') }}
        </summary>
          <div data-guide-target="fixture-times" class="form-grid"><label>{{ t().common.tournamentDateTime }}<app-date-time-picker [(ngModel)]="workspace.settings.tournamentDateUtc" /></label>
            <label>{{ t().setup.periodDuration }}<input type="number" min="1" max="90" [(ngModel)]="workspace.settings.periodDurationMinutes"></label>
            <label>{{ t().setup.matchInterval }}<input type="number" min="0" max="180" [(ngModel)]="workspace.settings.matchIntervalMinutes"></label>
            <label>{{ t().setup.matchesPerTimeSlot }}<input type="number" min="1" max="16" [(ngModel)]="workspace.settings.matchesPerTimeSlot"></label></div>
          <p class="muted">{{ t().setup.fixturesHelp }}</p><div class="row fixture-generator" data-guide-target="admin-fixture-generator">
          <label class="checkbox">
            <input type="checkbox" [disabled]="workspace.settings.format==='KnockoutOnly'" [(ngModel)]="workspace.schedule.generateGroups" />
            {{ t().setup.groupStage }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [disabled]="workspace.settings.format==='GroupsOnly'||workspace.settings.format==='League'" [(ngModel)]="workspace.schedule.generateKnockout" />
            {{ t().setup.knockoutBracket }}
          </label>
          @if (data.matches.length) {
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="workspace.schedule.replaceExisting" />
              {{ t().setup.replaceExisting }}
            </label>
          }
          @if (data.tournament.format === 'League' || data.groups.length === 0) {
            @if (data.teams.length >= 2) {
              <label class="first-home-control">
                <span>{{ t().setup.teamsSittingOut }}</span>
                <input
                  type="number"
                  inputmode="numeric"
                  min="0"
                  [max]="data.teams.length - 2"
                  step="1"
                  [ngModel]="workspace.schedule.selectedSitOutCount(data.teams.length)"
                  (ngModelChange)="workspace.schedule.teamsSittingOut = $event"
                />
              </label>
            }
            <label class="first-home-control">
              <span>{{ t().setup.firstHomeTeam }}</span>
              <app-select [label]="t().setup.firstHomeTeam"
                [options]="workspace.schedule.firstHomeTeamOptions(data.teams)"
                [(ngModel)]="workspace.schedule.firstHomeTeamId"
              />
            </label>
          }
        </div>
        @if ((data.tournament.format === 'League' || data.groups.length === 0) && data.teams.length >= 2) {
          <p class="muted fixture-bye-help">
            @if (!workspace.schedule.validSitOutCount(data.teams.length)) {
              {{ t().setup.invalidTeamsSittingOut }}
            } @else if ((data.teams.length - workspace.schedule.selectedSitOutCount(data.teams.length)) % 2 !== 0) {
              {{ t().setup.extraTeamSittingOut }}
            }
          </p>
        }
        @if (data.matches.length) {
          <div class="row"><ng-container *ngTemplateOutlet="generateSchedule" /></div>
        }
        </details>
        <div class="row">
          <button class="outlined" type="button" (click)="workspace.schedule.addMatch()" [disabled]="workspace.busy()">
            {{ t().setup.addMatchday }}
          </button>
          <button class="outlined" type="button" (click)="workspace.schedule.seedKnockout()" [disabled]="workspace.busy()">
            {{ t().setup.seedKnockout }}
          </button>
        </div>
        @if (workspace.schedule.fixtureMessage()) {
          <p class="feedback" role="status">{{ workspace.schedule.fixtureMessage() }}</p>
        }
        @if(pitchPlan()===null){<p role="alert">{{ i18n.language()==='da'?'Andre kategoriers banetider kunne ikke hentes.':'Pitch bookings for other categories could not be loaded.' }}
          <button class="outlined" type="button" (click)="refresh()">{{ i18n.language()==='da'?'Prøv igen':'Try again' }}</button></p>}
        @if(conflicts();as warnings){@if(warnings.length){<section class="booking-warnings">
          <h4>{{ i18n.language()==='da'?'Overlap i kampprogrammet':'Scheduling conflicts' }} ({{ warnings.length }})</h4>
          @for(w of warnings;track w.key){<p role="alert"><strong>{{ w.reason }}</strong><span>{{ w.first }}</span><span>{{ w.second }}</span></p>}
        </section>}}
        @if (data.matches.length) {
          <div class="schedule-filters">
            <label>{{ t().workspace.searchTeams }}<input type="search" [(ngModel)]="query" /></label>
            <details class="filter-options"><summary>{{ t().workspace.filters }} @if (filterCount()) { ({{ filterCount() }}) }</summary>
              <div class="filter-fields">
            @for (filter of filterOptions(); track filter.key) {
              <label>{{ filter.label }}<app-select [label]="filter.label" [options]="filter.options"
                [ngModel]="filters[filter.key]" (ngModelChange)="filters[filter.key] = $event" /></label>
            }
            <button class="neutral" type="button" (click)="resetFilters()">{{ t().workspace.clearFilters }}</button>
              </div>
            </details>
          </div>
          <div class="schedule-toolbar">
            <div class="fixture-view" role="group" [attr.aria-label]="t().tournament.fixtureViewLabel">
              <button
                type="button"
                [class.active]="workspace.schedule.fixtureView() === 'rounds'"
                [attr.aria-pressed]="workspace.schedule.fixtureView() === 'rounds'"
                (click)="workspace.schedule.fixtureView.set('rounds')"
              >
                {{ t().tournament.byRounds }}
              </button>
              <button
                type="button"
                [class.active]="workspace.schedule.fixtureView() === 'all'"
                [attr.aria-pressed]="workspace.schedule.fixtureView() === 'all'"
                (click)="workspace.schedule.fixtureView.set('all')"
              >
                {{ t().tournament.allMatches }}
              </button>
            </div>
            <button
              type="button"
              class="primary save-all-schedules"
              [disabled]="workspace.busy() || !workspace.schedule.hasUnsavedScheduleChanges()"
              (click)="workspace.schedule.saveAllSchedules()"
            >
              <fa-icon [icon]="faFloppyDisk" aria-hidden="true" />
              {{ t().setup.saveAllSchedule }}
            </button>
          </div>

          @let filtered = filterMatches(data.matches);
          @if (!filtered.length) { <p role="status">{{ t().workspace.noMatchesFound }}</p> }
          @else if (workspace.schedule.fixtureView() === 'rounds') {
            <div class="schedule-list" data-guide-target="admin-schedule-list">
              @for (round of workspace.schedule.scheduleRounds(filtered); track round.key) {
                <section class="round-schedule">
                  <div class="schedule-heading">
                    <h4>{{ t().stage[round.stage] }} · {{ t().tournament.matchday }} {{ round.round }}</h4>
                    @if (round.isGroupRound) {
                      <div class="schedule-heading-actions">
                        @if (workspace.schedule.selectedSitOutCount(data.teams.length) === 1 && workspace.schedule.byeRounds(data).includes(round.round)) {
                          <label>
                            {{ t().setup.byeTeamForRound }}
                            <app-select [label]="t().setup.byeTeamForRound"
                              [options]="workspace.schedule.byeTeamOptions(data.teams, fullRound(data.matches, round.round))"
                              [(ngModel)]="workspace.schedule.byeTeamIds[round.round - 1]"
                            />
                          </label>
                        }
                        <button class="outlined" type="button" (click)="workspace.schedule.addMatch(round.round)" [disabled]="workspace.busy()">
                          {{ t().setup.addMatch }}
                        </button>
                        <button class="outlined" type="button" (click)="workspace.schedule.copyRound(round.round)" [disabled]="workspace.busy()">
                          {{ t().setup.copyRound }}
                        </button>
                      </div>
                    }
                  </div>
                  @for (match of workspace.schedule.roundScheduleMatches(round.matches, round.round); track match.id) {
                    <ng-container [ngTemplateOutlet]="scheduleEditor" [ngTemplateOutletContext]="{ $implicit: match, teams: data.teams }" />
                  }
                </section>
              }
            </div>
          } @else {
          <div class="schedule-list" data-guide-target="admin-schedule-list">
            <div class="schedule-heading">
              <h4>{{ t().setup.schedule }}</h4>
            </div>
            @for (match of workspace.schedule.scheduleMatches(filtered); track match.id) {
              <ng-container [ngTemplateOutlet]="scheduleEditor" [ngTemplateOutletContext]="{ $implicit: match, teams: data.teams }" />
            }
          </div>
          }
        } @else { <p>{{ t().workspace.noMatches }}</p> }
        </section>
      <ng-template #scheduleEditor let-match let-teams="teams">
        <button type="button" class="fixture-summary" [attr.aria-expanded]="editing() === match.id"
          (click)="editing.set(editing() === match.id ? null : match.id)">
          <time>{{ match.kickoffUtc ? (match.kickoffUtc | date:'d MMM HH:mm':undefined:i18n.locale()) : '·' }}</time>
          <span><strong>{{ teamName(match, true) }} · {{ teamName(match, false) }}</strong>
            <small>{{ match.groupName || t().stage[matchStage(match)] }} · {{ t().tournament.matchday }} {{ match.round }}</small></span>
          <span>{{ t().setup.pitchNumber }} {{ match.pitchLabel ?? match.pitchNumber ?? '·' }}
            @if(pitchPlan();as plan){@if(incompatible(plan,match)){<small class="pitch-warning">{{ workspace.tr('Kontrollér bane','Review pitch') }}</small>}}
            @if (!workspace.settings.hideMatchAddresses) { <small>{{ match.venue || workspace.settings.location }}</small> }</span>
          <span>{{ t().matchStatus[matchStatus(match)] }}</span>
          <span class="edit-label">{{ workspace.schedule.hasScheduleChanges(match) ? t().workspace.unsaved : t().common.edit }}</span>
        </button>
        @if (editing() === match.id) {
        <div class="schedule-row" [class.no-venue]="workspace.settings.hideMatchAddresses" [class.knockout]="match.stage !== 'Group'">
          @if (match.stage === 'Group') {
            <label>
              {{ t().setup.homeTeam }}
              <app-select [label]="t().setup.homeTeam"
                [options]="workspace.schedule.teamOptions(teams, match.awayTeamId)"
                [(ngModel)]="match.homeTeamId"
              />
            </label>
            <label>
              {{ t().setup.awayTeam }}
              <app-select [label]="t().setup.awayTeam" [options]="workspace.schedule.teamOptions(teams, match.homeTeamId)" [(ngModel)]="match.awayTeamId" />
            </label>
          } @else {
            <strong>{{ match.homeTeamName }} - {{ match.awayTeamName }}</strong>
          }
          <label>
            {{ t().setup.kickoff }}
            @if (workspace.settings.showMatchTimesOnly) {
              <input type="time" [ngModel]="workspace.schedule.matchTime(match)" (ngModelChange)="workspace.schedule.setMatchTime(match, $event)" />
            } @else {
              <app-date-time-picker [(ngModel)]="match.kickoffUtc" />
            }
          </label>
          <label>
            {{ t().setup.pitchNumber }}
            @if(pitchPlan()?.requiresSelection){<app-select [label]="t().setup.pitchNumber" [options]="pitchOptions()" [ngModel]="currentPitch(match)"
              (ngModelChange)="match.pitchNumber=$event;match.pitchLabel=$event?pitchPlan()?.pitches?.[$event-1]:null" />}
            @else{<input type="number" min="1" [ngModel]="match.pitchNumber" (ngModelChange)="match.pitchNumber=$event;match.pitchLabel=null" />}
          </label>
          @if (!workspace.settings.hideMatchAddresses) {
            <label>
              {{ t().setup.location }}
              <input
                [(ngModel)]="match.venue"
                [placeholder]="t().setup.locationOverridePlaceholder" [attr.aria-label]="t().setup.locationOverridePlaceholder"
                maxlength="160"
              />
            </label>
          }
          <div class="schedule-order-controls" [attr.aria-label]="t().editing.reorder">
            <button
              type="button"
              class="outlined icon-button"
              [disabled]="!workspace.schedule.canMoveMatchOrder(match, -1)"
              [attr.aria-label]="t().setup.moveUp"
              [title]="t().setup.moveUp"
              (click)="workspace.schedule.moveMatchOrder(match, -1)"
            >
              ↑
            </button>
            <button
              type="button"
              class="outlined icon-button"
              [disabled]="!workspace.schedule.canMoveMatchOrder(match, 1)"
              [attr.aria-label]="t().setup.moveDown"
              [title]="t().setup.moveDown"
              (click)="workspace.schedule.moveMatchOrder(match, 1)"
            >
              ↓
            </button>
          </div>
          <div class="schedule-actions">
            <button
              type="button"
              class="primary icon-button"
              [disabled]="workspace.busy() || !workspace.schedule.hasScheduleChanges(match)"
              [attr.aria-label]="t().setup.saveSchedule"
              [title]="t().setup.saveSchedule"
              (click)="workspace.schedule.saveSchedule(match)"
            >
              <fa-icon [icon]="faFloppyDisk" aria-hidden="true" />
            </button>
            <button
              type="button"
              class="danger icon-button"
              [attr.aria-label]="t().common.remove"
              [title]="t().common.remove"
              (click)="workspace.schedule.confirmDeleteSchedule(match)"
            >
              <fa-icon [icon]="faTrashCan" aria-hidden="true" />
            </button>
          </div>
        </div>
        }
      </ng-template>
}
  `,
})
export class SchedulePage {
  private readonly eventContext=inject(WorkspaceEvent,{optional:true});
  conflicts() {
    const data=this.workspace.detail();
    if(!data)return [];
    const settings=this.workspace.settings;
    const minutes=settings.periodCount*settings.periodDurationMinutes+(settings.periodCount-1)*settings.breakDurationMinutes+(settings.matchIntervalMinutes??0);
    const rows=data.matches.map(m=>({...m,category:data.tournament.name,minutes,local:true}));
    const siblings=(this.pitchPlan()?.bookings??[]).map(b=>({...b,local:false}));
    const booked=[...rows,...siblings].filter(b=>b.kickoffUtc).sort((a,b)=>Date.parse(a.kickoffUtc!)-Date.parse(b.kickoffUtc!));
    const conflicts=[];
    const eventPrefix=(this.eventContext?.current()?.event.name??'')+' · ';
    const describe=(b:Booking)=>{
      const time=new Intl.DateTimeFormat(this.i18n.locale(),{dateStyle:'short',timeStyle:'short'}).format(new Date(b.kickoffUtc!));
      const teams=[this.i18n.teamName(b.homeTeamName??'',b.homeTeamId),this.i18n.teamName(b.awayTeamName??'',b.awayTeamId)].join(' – ');
      const category=b.category.startsWith(eventPrefix)?b.category.slice(eventPrefix.length):b.category;
      return [category,teams,this.t().setup.pitchNumber+' '+(b.pitchLabel??b.pitchNumber??'—'),time].join(' · ');
    };
    for(const [i,first] of booked.entries()){
      const end=Date.parse(first.kickoffUtc!)+first.minutes*60000;
      for(let j=i+1;j<booked.length;j++){
        const other=booked[j];
        if(Date.parse(other.kickoffUtc!)>=end)break;
        if(!first.local && !other.local)continue;
        const pitch=first.pitchLabel && other.pitchLabel ? first.pitchLabel.toLowerCase()===other.pitchLabel.toLowerCase()
          : first.pitchNumber!=null && first.pitchNumber===other.pitchNumber;
        const team=[first.homeTeamId,first.awayTeamId].some(id=>id!=null && (id===other.homeTeamId||id===other.awayTeamId));
        const sameVenue=!!(first.pitchLabel && other.pitchLabel) || (first.venue??'').trim().toLowerCase()===(other.venue??'').trim().toLowerCase()
          || (!first.venue || !other.venue) && [first.venue,other.venue].every(v=>!v || v.trim().toLowerCase()===data.tournament.location?.trim().toLowerCase());
        if((pitch && sameVenue)||team){
          const da=this.i18n.language()==='da';
          conflicts.push({key:first.id+'-'+other.id,
            reason:pitch && sameVenue?(da?'Banen er dobbeltbooket':'Pitch booked twice'):(da?'Holdet spiller samtidig':'Team scheduled twice'),
            first:describe(first),second:describe(other)});
        }
      }
    }
    return [...conflicts];
  }

  protected readonly editing = signal<number | null>(null);
  protected query = '';
  protected filters: Partial<Record<FilterKey, string>> = {};
  protected readonly teamNames = computed(() => new Map(this.workspace.detail()?.teams.map(team => [team.id, team])));
  protected teamName(match: Match, home: boolean): string {
    const id = home ? match.homeTeamId : match.awayTeamId;
    const saved = home ? match.homeTeamName : match.awayTeamName;
    return id === null ? this.i18n.teamName(saved, id) : this.teamNames().get(id)?.name ?? saved;
  }
  protected matchStage(match: Match) { return match.stage; }
  protected matchStatus(match: Match) { return match.status; }
  protected fullRound(matches: Match[], round: number) { return matches.filter(match => match.round === round); }
  protected filterCount(): number { return Object.values(this.filters).filter(Boolean).length; }
  protected resetFilters(): void { this.filters = {}; this.query = ''; }
  protected filterMatches(matches: Match[]): Match[] {
    const term = this.query.trim().toLocaleLowerCase(this.i18n.locale());
    const keys = Object.keys(this.filters) as FilterKey[];
    return matches.filter(match => keys.every(key => !this.filters[key] || String(match[key]) === this.filters[key])
      && (!term || [this.teamName(match, true), this.teamName(match, false)].some(name => name.toLocaleLowerCase(this.i18n.locale()).includes(term))));
  }
  protected readonly filterOptions = computed(() => {
    const data = this.workspace.detail(), t = this.t();
    const make = (key: FilterKey, label: string, values: {value: string; label: string}[]) =>
      ({ key, label, options: [{value: '', label: t.workspace.allValues}, ...values] });
    const distinct = <K extends FilterKey>(key: K) => [...new Set(data?.matches.map(match => match[key]))];
    const numbers = (key: 'round' | 'pitchNumber') => distinct(key).filter((n): n is number => n !== null)
      .sort((a,b) => a-b).map(n => ({value: String(n), label: String(n)}));
    return [
      make('groupId', t.workspace.groups, data?.groups.map(g => ({value: String(g.id), label: g.name})) ?? []),
      make('stage', t.workspace.stage, distinct('stage').map(value => ({value, label: t.stage[value]}))),
      make('round', t.tournament.matchday, numbers('round')),
      make('pitchNumber', t.setup.pitchNumber, numbers('pitchNumber')),
      make('status', t.setup.status, distinct('status').map(value => ({value, label: t.matchStatus[value]}))),
    ];
  });
  protected readonly workspace = inject(AdminSetup);
  private readonly http=inject(HttpClient);
  readonly refreshBookings=signal(0);
  @HostListener('window:focus') refresh(){this.refreshBookings.update(value=>value+1);}
  readonly pitchPlan=toSignal(toObservable(computed(()=>({detail:this.workspace.detail(),refresh:this.refreshBookings()}))).pipe(
    switchMap(({detail})=>detail?this.http.get<PitchPlan>(environment.apiBaseUrl+'/api/admin/organizer/competitions/'+detail.tournament.id+'/pitches')
      .pipe(startWith(undefined),catchError(()=>of(null))):of(undefined))));
  readonly conditionText=conditionText;
  suitableLabels(plan:PitchPlan){return plan.suitable.map(n=>plan.pitches[n-1]).join(', ');}
  currentPitch(m:Match){
    return m.pitchNumber && this.pitchPlan()?.pitches[m.pitchNumber-1]===m.pitchLabel ? m.pitchNumber : null;
  }
  incompatible(plan:PitchPlan,m:Match){
    return !!m.kickoffUtc && (plan.requiresSelection ? !plan.suitable.includes(this.currentPitch(m)??0) : !!m.pitchLabel);
  }
  needsReview(plan:PitchPlan,matches:Match[]){
    return matches.some(m=>this.incompatible(plan,m));
  }
  readonly pitchOptions=computed(()=>{
    const plan=this.pitchPlan();
    if(!plan)return [];
    const da=this.i18n.language()==='da';
    return [{value:null as number|null,label:'—'},...plan.pitches.map((code,i)=>{
      const p=plan.facilities[i];
      const label=p ? [code,p.name===code?'':p.name,conditionLabel(p.environment,da),conditionLabel(p.surface,da)]
        .filter(Boolean).join(' · ') : code;
      return {value:i+1,label,disabled:!plan.suitable.includes(i+1)};
    })];
  });
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
  protected readonly faFloppyDisk = faFloppyDisk;
  protected readonly faTrashCan = faTrashCan;
}
