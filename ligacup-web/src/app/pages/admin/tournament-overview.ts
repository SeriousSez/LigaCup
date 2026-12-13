import { WorkspaceEvent } from '../../core/admin.guard';
import { HttpClient } from '@angular/common/http';
import { toObservable,toSignal } from '@angular/core/rxjs-interop';
import { catchError,of,startWith,switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { PlanEditor } from '../../core/organizer';
import { DatePipe } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [RouterLink, DatePipe],
  template: `@if (workspace.store.detail(); as data) {
    @if(context.eventFor(workspace.slug())!==workspace.slug()){<a class="action neutral" [routerLink]="['/admin/org/plan',context.eventFor(workspace.slug())]" [queryParams]="{step:2,workspace:'event'}">← {{ t().commercial.offerings }}</a>}
    @else if(plan();as event){<section class="panel"><div class="page-head"><h2>{{ t().commercial.publication }}</h2><span class="badge">{{ t().commercial[event.publication] }}</span></div>
      <p>{{ event.preview.venue || data.tournament.location }} · {{ data.tournament.tournamentDateUtc|date:'mediumDate':undefined:workspace.i18n.locale() }}</p>
      <p>{{ t().commercial.offerings }} · @for(o of event.offerings;track o.id){<span>{{ o.name }} </span>} @empty{—}</p>
      <p>{{ t().commercial.registration }} · {{ (event.opensUtc|date:'short':undefined:workspace.i18n.locale()) || '—' }} – {{ (event.closesUtc|date:'short':undefined:workspace.i18n.locale()) || '—' }}</p>
      @if(event.required.length){<p>{{ t().commercial.required }} · {{ missing(event) }}</p>}
      <a class="action primary" [routerLink]="['/admin/org/plan',data.tournament.slug]" [queryParams]="{step:nextStep(event),workspace:'event'}">{{ nextLabel(event) }}</a>
      <a class="action secondary" [routerLink]="['/preview',data.tournament.slug]">{{ t().commercial.preview }}</a>
      @if(!event.resultsOnly){<a class="action neutral" routerLink="registrations">{{ workspace.i18n.language()==='da'?'Holdtilmeldinger':'Team registrations' }}</a>}
    </section>}
    @if(categoryEvent();as event){<section class="panel event-progress"><h2>{{ t().workspace.preparation }}</h2>
      @for(category of event.offerings;track category.id){<div class="work-row">
        @if(competition(category.competitionId);as cup){<a [routerLink]="['/admin/tournaments',cup.slug]">{{ category.name }}</a>
          <span>{{ cup.teamCount }} {{ t().setup.teams }} · {{ cup.matchCount }} {{ t().common.matches }}</span>}
        @else{<a [routerLink]="['/admin/org/plan',data.tournament.slug]" [queryParams]="{step:2,workspace:'event'}">{{ category.name }}</a>
          <span>{{ category.competitionId ? t().workspace.done : t().workspace.pending }}</span>}
      </div>}</section>}
    @if(!categoryEvent() || data.teams.length || data.matches.length || data.groups.length){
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
    </div></div>}
  }`,
  styles: `.overview-grid {display:grid;grid-template-columns: minmax(0,1fr) minmax(0,1.35fr);gap:1rem;align-items:start;} @media(max-width:1000px){.overview-grid{display:block;}}`,
})
export class TournamentOverview {
  readonly context=inject(WorkspaceEvent);
  protected readonly workspace = inject(AdminSetup);
  protected readonly t = this.workspace.t;
  private readonly detail = this.workspace.store.detail;
  private readonly http=inject(HttpClient);
  readonly plan=toSignal(toObservable(computed(()=>this.detail()?.tournament.id)).pipe(switchMap(id=>{
    return id?this.http.get<PlanEditor>(environment.apiBaseUrl+'/api/admin/commercial/'+id).pipe(startWith(null),catchError(()=>of(null))):of(null);
  })));
  readonly categoryEvent=computed(()=>{
    const event=this.plan();
    return event?.planning.wizardStep && !event.resultsOnly && event.offerings.length ? event : null;
  });
  competition(id:number|null){return this.context.current()?.categories.find(c=>c.id===id);}
  missing(e:PlanEditor){const c=this.t().commercial;return e.required.map(key=>c[key as keyof typeof c]??key).join(', ');}
  nextStep(e:PlanEditor){return e.required.includes('venue')||e.required.includes('dates')?1:e.required.includes('offerings')?2:e.required.includes('contacts')?4:e.publication==='Published' && this.categoryEvent()?2:5;}
  nextLabel(e:PlanEditor){return e.publication==='Published' && this.nextStep(e)===2 ? (this.workspace.i18n.language()==='da'?'Åbn sportslig planlægning':'Prepare categories') : this.nextStep(e)===2?this.t().commercial.newOffer:this.nextStep(e)===4?this.t().commercial.contacts:
    this.nextStep(e)===5?this.t().commercial.publication:this.t().workspace.settings;}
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
