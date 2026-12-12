import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [RouterLink, DatePipe],
  template: `@if (workspace.store.detail(); as data) {
    <dl class="metric-strip">
      <div><dt>{{ t().setup.teams }}</dt><dd>{{ data.teams.length }}</dd></div>
      @if (hasGroups()) { <div><dt>{{ t().workspace.groups }}</dt><dd>{{ data.groups.length }}</dd></div> }
      <div><dt>{{ t().common.matches }}</dt><dd>{{ data.matches.length }}</dd></div>
      <div><dt>{{ t().workspace.finished }}</dt><dd>{{ finished() }}</dd></div>
    </dl>
    <div class="overview-grid"><section class="panel"><h2>{{ t().workspace.preparation }}</h2>
      @for (step of steps(); track step.path) { <div class="work-row"><a [routerLink]="step.path">{{ step.label }}</a><span>{{ step.done ? t().workspace.done : t().workspace.pending }}</span></div> }
    </section><div>
      @for (section of [{title:t().workspace.activeMatches,fixtures:active()}, {title:t().workspace.nextMatches,fixtures:upcoming()}]; track $index) {
        <section class="panel"><h2>{{ section.title }}</h2>
          @for (match of section.fixtures; track match.id) { <div class="work-row">
            <a [routerLink]="['live']" [queryParams]="{match:match.id}">{{ workspace.i18n.teamName(match.homeTeamName,match.homeTeamId) }} · {{ workspace.i18n.teamName(match.awayTeamName,match.awayTeamId) }}</a>
            <time>{{ match.kickoffUtc | date:'d MMM HH:mm':undefined:workspace.i18n.locale() }}</time>
          </div> } @empty { <p class="muted">{{ t().workspace.noMatches }}</p> }
        </section> }
    </div></div>
  }`,
  styles: `.overview-grid {display:grid;grid-template-columns: minmax(0,1fr) minmax(0,1.35fr);gap:1rem;align-items:start;} @media(max-width:1000px){.overview-grid{display:block;}}`,
})
export class TournamentOverview {
  protected readonly workspace = inject(AdminSetup);
  protected readonly t = this.workspace.t;
  private readonly detail = this.workspace.store.detail;
  protected readonly hasGroups = computed(() => ['GroupsOnly','GroupsThenKnockout'].includes(this.detail()?.tournament.format ?? ''));
  protected readonly finished = computed(() => this.detail()?.matches.filter(m => m.status === 'Finished').length ?? 0);
  protected readonly active = this.workspace.store.liveMatches;
  protected readonly upcoming = computed(() => (this.detail()?.matches ?? []).filter(m => m.status === 'Scheduled' && !!m.kickoffUtc)
    .sort((a,b) => Date.parse(a.kickoffUtc!) - Date.parse(b.kickoffUtc!)).slice(0,5));
  protected readonly steps = computed(() => {
    const d = this.detail(), w = this.t().workspace;
    return [
      { path:'teams', label:w.teamsAdded, done:!!d?.teams.length },
      ...(this.hasGroups() ? [{ path:'groups', label:w.groupsAdded, done:!!d?.groups.length }] : []),
      { path:'schedule', label:w.fixturesAdded, done:!!d?.matches.length },
    ];
  });
}
