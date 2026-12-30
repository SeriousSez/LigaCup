import { TournamentShare } from '../../shared/tournament-share';
import { WorkspaceEvent } from '../../core/admin.guard';
import { HttpClient } from '@angular/common/http';
import { toObservable,toSignal } from '@angular/core/rxjs-interop';
import { catchError,of,startWith,switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { listingConditions } from '../../core/playing-conditions';
import { PlanEditor } from '../../core/organizer';
import { DatePipe } from '@angular/common';
import { Component, computed, inject, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [TournamentShare, RouterLink, DatePipe],
  template: `@if (workspace.store.detail(); as data) {
    @if(context.eventFor(workspace.slug())!==workspace.slug()){<a class="action neutral" [routerLink]="['/admin/org/plan',context.eventFor(workspace.slug()),'categories']">← {{ t().commercial.offerings }}</a>}
    @else if(plan();as event){
      @if(event.preparation;as stats){
        <dl class="metric-strip">
          <div><dt>{{ tr('Deltagende hold','Participating teams') }}</dt><dd>{{ stats.teams }}</dd></div>
          <div><dt>{{ tr('Tilmeldte hold','Registered teams') }}</dt><dd>{{ stats.registered }}</dd></div>
          <div><dt>{{ tr('Ledige pladser','Places available') }}</dt><dd>{{ stats.available ?? '∞' }}</dd></div>
          <div><dt>{{ t().workspace.groups }}</dt><dd>{{ stats.groups }}</dd></div>
          <div><dt>{{ tr('Planlagte kampe','Scheduled matches') }}</dt><dd>{{ stats.matches }}</dd></div>
          <div><dt>{{ tr('Baner','Pitches') }}</dt><dd>{{ event.planning.pitches.length }}</dd></div>
        </dl>
        <section class="panel stack daily">
          <h2>{{ tr('Stævneoverblik','Tournament overview') }}</h2>
          <p>{{ event.preview.venue || data.tournament.location || '—' }} · {{ t().commercial[event.publication] }}
            @if(conditions(event.preview,workspace.i18n.language()==='da');as text){ · {{ text }} }</p>
          @if(!event.resultsOnly){<p>{{ tr('Onlinetilmelding','Online registration') }} · {{ availability(event) }}</p>}
          @if(event.required.length){<p>{{ t().commercial.required }} · {{ missing(event) }}</p>}
          @if(stats.warnings.length){<p role="alert">{{ tr('Kontrollér trupstørrelser','Check squad sizes') }} · {{ stats.warnings.join(', ') }}</p>}
          <div class="action-row">
            <app-tournament-share [organizer]="true" [id]="event.preview.id" [published]="event.publication === 'Published'" />
            @let next = nextAction(event);
            <a class="action primary" [routerLink]="next.path">{{ next.label }}</a>
            @if(stats.manual){
              <a class="action secondary" routerLink="registrations/new">{{ tr('Opret manuel tilmelding','Create manual registration') }}</a>
              @if(next.path!=='registrations'){<a class="action outlined" routerLink="registrations">{{ tr('Gennemgå tilmeldinger','Review registrations') }}</a>}
            }
            <a class="action neutral" [routerLink]="['/preview',data.tournament.slug]">{{ t().commercial.preview }}</a>
          </div>
        </section>
      }
    }
    @if(categoryEvent();as event){<section class="panel event-progress"><h2>{{ t().workspace.preparation }}</h2>
      @for(category of event.offerings;track category.id){<div class="work-row">
        @if(competition(category.competitionId);as cup){<a [routerLink]="['/admin/tournaments',cup.slug,'teams']">{{ category.name }}</a>
          <span>{{ cup.teamCount }} {{ t().setup.teams }} · {{ cup.matchCount }} {{ t().common.matches }}</span>
          <a [routerLink]="['/admin/tournaments',cup.slug,'commercial']">
            {{ tr('Udgivelse af resultater','Results publication') }} · {{ t().commercial[cup.publication || 'Draft'] }}
          </a>}
        @else{<a routerLink="teams">{{ category.name }}</a>
          <span>{{ t().workspace.pending }}</span>}
      </div>}</section>}
    @if(!categoryEvent() || data.teams.length || data.matches.length || data.groups.length){
    @if(!plan()?.preparation || context.eventFor(workspace.slug())!==workspace.slug()){
    <dl class="metric-strip">
      <div><dt>{{ t().setup.teams }}</dt><dd>{{ data.teams.length }}</dd></div>
      @if (hasGroups()) { <div><dt>{{ t().workspace.groups }}</dt><dd>{{ data.groups.length }}</dd></div> }
      <div><dt>{{ t().common.matches }}</dt><dd>{{ data.matches.length }}</dd></div>
      <div><dt>{{ t().workspace.finished }}</dt><dd>{{ finished() }}</dd></div>
    </dl>}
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
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `.daily p,.daily h2 {margin:0}.daily {gap:.85rem} .overview-grid {display:grid;grid-template-columns: minmax(0,1fr) minmax(0,1.35fr);gap:1rem;align-items:start;} @media(max-width:1000px){.overview-grid{display:block;}}`,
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
  tr(da:string,en:string){return this.workspace.tr(da,en);}
  availability(e:PlanEditor){
    if(!e.preparation?.online)return this.tr('Ikke tilgængelig','Unavailable');
    const offers=e.preview.offerings;
    if(offers.some(o=>o.availability==='Open'))return this.t().commercial.Open;
    if(offers.some(o=>o.canWait))return this.tr('Venteliste','Waiting list');
    return this.t().commercial[offers[0]?.availability??'Closed'];
  }
  nextAction(e:PlanEditor){
    const s=e.preparation!,plan='/admin/org/plan/'+e.preview.slug+'/';
    if(!e.resultsOnly && !e.offerings.length)return {path:plan+'categories',label:this.t().commercial.newOffer};
    if(s.manual && s.unconverted>0)return {path:'registrations',label:this.tr('Gennemgå tilmeldinger','Review registrations')};
    if(s.teams<2)return {path:'teams',label:this.tr('Tilføj hold','Add teams')};
    if(!s.groups && !s.matches)return {path:'groups',label:this.tr('Puljer og format','Groups and format')};
    if(!s.matches)return {path:'schedule',label:this.tr('Generer kampprogram','Generate schedule')};
    if(e.publication!=='Published')return {path:plan+'publication',label:this.tr('Gennemgå stævnet','Review tournament')};
    return {path:'live',label:this.tr('Åbn live-resultater','Open live results')};
  }
  protected readonly conditions=listingConditions;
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
