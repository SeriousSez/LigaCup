import { RouterLink } from '@angular/router';
import { ColourPicker } from '../../shared/colour-picker';
import { Team } from '../../core/models';
import { Component, ElementRef, inject, signal, ViewChild, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [RouterLink, FormsModule, SelectField, ColourPicker],
  styles: `
    .roster-layout { display:grid; grid-template-columns:minmax(12rem,1fr) minmax(0,2fr); align-items:start; }
    .capacity { display:flex; flex-wrap:wrap; gap:.4rem 1.25rem; color:var(--text-muted); }
    .capacity strong { color:var(--text); }
    .create-team { display:flex; flex-wrap:wrap; align-items:end; gap:.75rem; border-top:1px solid var(--surface-line); padding-top:1rem; }
    .create-team label { flex:1 1 11rem; min-width:0; }
    .create-team label:first-child { flex-grow:2; }
    .roster-layout > .spread { grid-column:1/-1; }
    .team-detail,.team-directory,.team-choice { min-width:0; }
    .team-properties { display:grid;align-items:start; grid-template-columns:repeat(auto-fit,minmax(min(100%,12rem),1fr)); gap:.65rem; }
    .team-properties label { align-content:start; }
    .team-properties app-colour-picker { grid-column:1/-1;order:1; }
    .team-properties .tiny-input { width:100%;max-width:none; }
    .team-choice { text-align:start; border:0; border-top:1px solid var(--surface-line); border-radius:0; background:var(--surface); }
    .team-choice small { display:block; color:var(--text-muted); } .team-choice[aria-pressed=true] { box-shadow:inset 3px 0 var(--accent); background:var(--surface); }
    .team-rows { max-height:55vh; overflow-y:auto; } .back-teams { display:none; }
    .roster-layout .team-row,.roster-layout .team-main { display:grid; grid-template-columns:minmax(0,1fr); }
    .roster-layout .controls,.player-row { display:flex; flex-wrap:wrap; align-items:center; gap:8px; }
    .player-row { border-top:1px solid var(--surface-line); padding:.25rem 0; width:100%; } .player-row > span { flex:1; }
    @media(max-width:700px) { .roster-layout {grid-template-columns:minmax(0,1fr);} .team-detail,.mobile-detail .team-directory {display:none;}
      .mobile-detail .team-detail,.back-teams {display:block;} }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
@if (workspace.detail(); as data) {
        <section class="panel stack">
          <div class="spread">
            <h3 data-guide-target="sport-teams">{{ t().setup.teams }}</h3>
            @if (data.rosterCapacity; as places) {
              <div class="capacity" aria-live="polite">
                <span>{{ tr('Optagne pladser','Occupied places') }} <strong>{{ places.occupied }}@if(places.limit !== null){ / {{ places.limit }}}</strong></span>
                @if (places.reserved) { <span>{{ tr('Reserverede pladser','Reserved places') }} <strong>{{ places.reserved }}</strong></span> }
                <span>{{ tr('Ledige pladser','Available places') }} <strong>{{ places.available ?? tr('Ubegrænset','Unlimited') }}</strong></span>
              </div>
            }
          </div>
          <div class="action-row">
            <button type="button" class="primary" #singleTrigger [attr.aria-expanded]="entry()==='single'" (click)="toggle('single')">{{ t().setup.addTeam }}</button>
            <button type="button" class="secondary" [attr.aria-expanded]="entry()==='bulk'" (click)="toggle('bulk')">{{ tr('Tilføj flere hold','Add multiple teams') }}</button>
            @let importLabel = tr('Hent fra tilmeldinger','Import from registrations');
            @if (workspace.plan()?.preparation?.manual && workspace.category(); as category) {
              <a class="action outlined" [routerLink]="['/admin/tournaments',$safeNavigationMigration(workspace.plan()?.preview?.slug),'registrations']" [queryParams]="{convert:category.id}">{{ importLabel }}</a>
            } @else {
              <button type="button" class="outlined" disabled [title]="tr('Kræver en række med adgang til tilmeldinger','Requires a category with registration management enabled')">{{ importLabel }}</button>
            }
          </div>
          @if (added(); as count) {
            <p class="feedback" role="status">{{ tr(count+' hold tilføjet', count===1 ? '1 team added' : count+' teams added') }}</p>
          }
          @if (entry()==='single') {
            <form class="create-team" (ngSubmit)="saveTeam()">
              <label>{{ t().setup.teamPlaceholder }}<input #teamName name="teamName" maxlength="120" required [(ngModel)]="workspace.roster.newTeamName" /></label>
              <label>{{ t().setup.shortPlaceholder }} ({{ tr('valgfrit','optional') }})<input name="shortName" maxlength="10" [(ngModel)]="workspace.roster.newTeamShort" /></label>
              @if(data.groups.length){
                <label>{{ tr('Pulje','Group') }}<app-select name="groupId" [label]="tr('Pulje','Group')" [options]="workspace.roster.groupOptions(data.groups)" [(ngModel)]="workspace.roster.newTeamGroupId" /></label>
              }
              <div class="action-row">
                <button class="primary" type="submit" [disabled]="!workspace.roster.newTeamName.trim()">{{ tr('Gem hold','Save team') }}</button>
                <button class="neutral" type="button" (click)="workspace.roster.resetTeam(); entry.set(null); singleTrigger.focus()">{{ t().common.cancel }}</button>
              </div>
            </form>
          }
          @if(entry()==='bulk'){
            <label>{{ tr('Ét holdnavn pr. linje','One team name per line') }}
              <textarea rows="6" [ngModel]="workspace.roster.bulkNames" (ngModelChange)="workspace.roster.bulkNames=$event;preview=null"></textarea></label>
            <div class="action-row">
              <button class="outlined" (click)="review(data.teams)">{{ tr('Gennemse listen','Preview list') }}</button>
              <button class="neutral" (click)="workspace.roster.bulkNames='';entry.set(null);preview=null">{{ t().common.cancel }}</button>
            </div>
            @if(preview;as list){
              <strong>{{ workspace.category()?.name || data.tournament.name }} · {{ list.names.length }} {{ tr('hold','teams') }}</strong>
              <ol>@for(name of list.names;track $index){<li>{{ name }} @if(list.issues[$index]){<b class="danger-text">{{ list.issues[$index] }}</b>}</li>}</ol>
              @if(!list.names.length||list.names.length>100){<p role="alert">{{ tr('Angiv 1–100 hold.','Enter 1–100 teams.') }}</p>}
              @if(list.valid){<div><button class="primary" (click)="saveList()">{{ tr('Gem alle hold','Save all teams') }}</button></div>}
            }
          }
        </section>
        <section class="card stack roster-layout" [class.mobile-detail]="mobileDetail()">
        <div class="spread">
          <h3 data-guide-target="roster">{{ tr('Deltagende hold','Participating teams') }} · {{ data.teams.length }}</h3>
          @if(data.teams.length>=2){<a routerLink="../groups">{{ tr('Puljer og format','Groups and format') }} →</a>}
        </div>
        <aside class="team-directory">
          <label>{{ t().workspace.searchTeams }}<input type="search" [(ngModel)]="query" /></label>
          <div class="team-rows">
            @for (team of visible(data.teams); track team.id) {
              <button type="button" class="team-choice" [attr.aria-pressed]="selected(data.teams)?.id === team.id" (click)="select(team)">
                <strong>{{ team.name }}</strong><small>{{ team.shortName }} {{ team.groupName || t().common.unassigned }}
                  @if (data.tournament.trackPlayers) { · {{ team.players.length }} {{ t().workspace.players }} }</small>
              </button>
            } @empty { <p>{{ data.teams.length ? t().workspace.noTeamsFound : tr('Ingen hold endnu.','No teams yet.') }}</p> }
          </div>
        </aside>
        <div class="team-detail">
          <button type="button" class="neutral back-teams" (click)="mobileDetail.set(false)">← {{ t().workspace.backTeams }}</button>
          @if (selected(data.teams); as team) {
            <div class="team-row">
              <div class="team-main">
                @if (workspace.roster.editingTeamId() === team.id) {
                  <div class="team-properties">
                    <label>{{ t().setup.teamPlaceholder }}<input maxlength="120" [(ngModel)]="team.name" /></label>
                    <label>{{ t().setup.shortPlaceholder }}<input class="tiny-input" maxlength="10" [(ngModel)]="team.shortName" /></label>
                    <label>{{ tr('Antal spillere (valgfrit)','Squad size (optional)') }}<input type="number" min="1" step="1" [attr.max]="workspace.squadLimit()" [(ngModel)]="team.squadSize"></label>
                    <label>{{ t().workspace.manager }} <input maxlength="120" [(ngModel)]="team.manager" /></label>
                    <app-colour-picker [(value)]="team.colorHex" />
                    <label>{{ t().workspace.teamLogo }}<input type="url" maxlength="500" [(ngModel)]="team.logoUrl" /></label>
                    <label>{{ t().workspace.adjustment }}<input type="number" step="1" [(ngModel)]="team.pointsAdjustment" /></label>
                  </div>
                } @else {
                  <strong>{{ team.name }}</strong>
                  <span>{{ tr('Trup','Squad') }} · {{ team.squadSize || team.players.length || tr('Ikke oplyst','Unknown') }}</span>
                  <span class="muted">
                    {{ team.shortName ?? t().setup.noShortName }}
                    @if (team.pointsAdjustment !== 0) {
                      &middot; {{ team.pointsAdjustment > 0 ? '+' : '' }}{{ team.pointsAdjustment }}
                      {{ t().setup.pointsSuffix }}
                    }
                  </span>
                }
              </div>
              <div class="controls">
                <app-select [label]="t().workspace.groups"
                  [options]="workspace.roster.groupOptions(data.groups)"
                  [ngModel]="team.groupId"
                  (ngModelChange)="teamGroup.writeValue(team.groupId); workspace.roster.assignGroup(team.id, $event)" #teamGroup
                />
                @if (workspace.roster.editingTeamId() === team.id) {
                  <button
                    class="primary icon-button"
                    type="button"
                    [attr.aria-label]="t().common.save"
                    [title]="t().common.save"
                    (click)="workspace.roster.saveTeam(team)"
                  >
                    &#10003;
                  </button>
                  <button
                    class="neutral icon-button"
                    type="button"
                    [attr.aria-label]="t().common.cancel"
                    [title]="t().common.cancel"
                    (click)="workspace.roster.cancelTeamEdit()"
                  >
                    &times;
                  </button>
                } @else {
                  <button
                    class="outlined icon-button"
                    type="button"
                    [attr.aria-label]="t().common.edit"
                    [title]="t().common.edit"
                    (click)="workspace.roster.editTeam(team.id)"
                  >
                    &#9998;
                  </button>
                  <button
                    type="button"
                    class="danger icon-button"
                    [attr.aria-label]="t().common.remove"
                    [title]="t().common.remove"
                    (click)="workspace.roster.confirmRemoveTeam(team.id, team.name)"
                  >
                    &#128465;
                  </button>
                }
              </div>
            </div>
      @if (data.tournament.trackPlayers) {
          <h3>{{ t().setup.squads }}</h3>
            <div class="squad" data-guide-target="admin-squads">
              <strong>{{ team.name }}</strong>
              <div class="row players">
                @for (player of team.players; track player.id) {
                  <div class="player-row">
                    @if (workspace.roster.playerEdits[player.id]; as draft) {
                      @if (data.tournament.playerRegistrationMode !== 'Numbers') { <input [(ngModel)]="draft.name" [attr.aria-label]="t().setup.playerPlaceholder" /> }
                      @if (data.tournament.playerRegistrationMode !== 'Names') { <input type="number" min="0" [(ngModel)]="draft.shirtNumber" [attr.aria-label]="t().setup.shirtNumberPlaceholder" /> }
                      <button class="primary" (click)="workspace.roster.updatePlayer(draft)">{{ t().common.save }}</button>
                      <button class="neutral" (click)="workspace.roster.cancelPlayer(player.id)">{{ t().common.cancel }}</button>
                    } @else {
                    <span>@if (data.tournament.playerRegistrationMode !== 'Numbers' && player.shirtNumber !== null) {
                      {{ player.shirtNumber }}
                    }
                    {{ data.tournament.playerRegistrationMode === 'Numbers' ? '#' + player.shirtNumber : player.name }}</span>
                    <button class="outlined" (click)="workspace.roster.editPlayer(player)">{{ t().common.edit }}</button>
                    <button type="button" class="danger compact icon-button" [attr.aria-label]="t().common.remove + ' ' + player.name" (click)="workspace.roster.confirmRemovePlayer(player.id, player.name)">
                      &times;
                    </button>
                    }
                  </div>
                } @empty {
                  <span class="muted">{{ t().setup.noPlayers }}</span>
                }
              </div>
              <div class="add-player">
                @if (data.tournament.playerRegistrationMode !== 'Numbers') {
                  <input [(ngModel)]="workspace.roster.playerDrafts[team.id]" [placeholder]="t().setup.playerPlaceholder" [attr.aria-label]="t().setup.playerPlaceholder" />
                }
                @if (data.tournament.playerRegistrationMode !== 'Names') {
                  <input class="number-input" [(ngModel)]="workspace.roster.playerNumberDrafts[team.id]" [placeholder]="t().setup.shirtNumberPlaceholder" [attr.aria-label]="t().setup.shirtNumberPlaceholder" inputmode="numeric" />
                }
                <button class="outlined" type="button" (click)="workspace.roster.addPlayer(team.id)">{{ t().common.add }}</button>
              </div>
            </div>
      }
          }
        </div></section>
}
  `,
})
export class TeamsPage {
  protected query = '';
  protected readonly workspace = inject(AdminSetup);
  private readonly roster = this.workspace.roster;
  protected readonly entry = signal<'single'|'bulk'|null>(
    this.roster.newTeamName || this.roster.newTeamShort || this.roster.newTeamGroupId !== null ? 'single' : this.roster.bulkNames ? 'bulk' : null
  );
  protected readonly added = signal<number|null>(null);
  @ViewChild('teamName') set teamName(input: ElementRef<HTMLInputElement> | undefined) {
    input?.nativeElement.focus();
  }
  protected toggle(mode:'single'|'bulk') {
    this.added.set(null);
    this.entry.update(current => current === mode ? null : mode);
  }
  protected async saveTeam() {
    if (await this.roster.addTeam()) this.saved(1);
  }
  private saved(count:number) {
    this.entry.set(null);
    this.added.set(count);
    this.query = '';
    this.mobileDetail.set(false);
    this.preview = null;
  }
  preview:{names:string[];existing:number[];issues:string[];valid:boolean}|null=null;
  tr(da:string,en:string){return this.workspace.tr(da,en);}
  review(teams:Team[]){
    const names=this.workspace.roster.bulkNames.split(/\r?\n/).map(n=>n.trim()).filter(Boolean);
    const seen=new Set(teams.map(t=>t.name.trim().toLowerCase()));
    const issues=names.map(name=>{
      if(name.length>120 || /[\x00-\x1f\x7f]/.test(name))return this.tr('Ugyldigt navn · højst 120 tegn','Invalid name · maximum 120 characters');
      if(seen.has(name.toLowerCase()))return this.tr('Navnet findes allerede. Tilføj fx et nummer.','Name already in use. Add a number to distinguish teams.');
      seen.add(name.toLowerCase());return '';
    });
    this.preview={names,issues,existing:teams.map(team=>team.id),valid:names.length>0&&names.length<=100&&!issues.some(Boolean)};
  }
  async saveList(){
    if(!this.preview?.valid)return;
    const count = await this.roster.addList(this.preview.names,this.preview.existing);
    if (count !== null) this.saved(count);
  }
  protected readonly mobileDetail = signal(false);
  protected visible(teams: Team[]) {
    const term = this.query.trim().toLocaleLowerCase(this.i18n.locale());
    return teams.filter(team => [team.name, team.shortName].some(value => value?.toLocaleLowerCase(this.i18n.locale()).includes(term)));
  }
  protected select(team: Team) {
    this.workspace.roster.selectedTeamId.set(team.id);
    this.mobileDetail.set(true);
  }
  protected selected(teams: Team[]): Team | undefined { return teams.find(team => team.id === this.workspace.roster.selectedTeamId()) ?? teams[0]; }
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}

@Component({
  imports: [RouterLink, FormsModule, SelectField],
  styles: `.group-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,19rem),1fr));gap:.8rem;align-items:start;}
    .allocation {display:flex;flex-wrap:wrap;align-items:end;gap:.75rem 1.25rem;background:var(--surface-raised);border-radius:var(--radius);padding:1rem;}
    .allocation span {padding-block:.6rem;}
    .group-card {border:1px solid var(--surface-line);border-radius:var(--radius);padding:.8rem;min-width:0;}
    .group-team {display:grid;grid-template-columns:1fr minmax(0,1fr);gap:.5rem;align-items:center;border-top:1px solid var(--surface-line);padding-block:.3rem;}`,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack" data-guide-target="admin-structure">
        <div class="spread">
          <h3>{{ workspace.tr('Puljer og format','Groups and format') }}</h3>
          @if (!data.matches.length) {
            <a class="action primary" routerLink="../schedule">{{ t().setup.generate }} →</a>
          } @else {
            <a class="action secondary" routerLink="../schedule">{{ workspace.tr('Kampprogram','Schedule') }} →</a>
          }
        </div>
        <div class="form-grid">
          <label>{{ t().setup.format }}<app-select [label]="t().setup.format" [options]="workspace.formatOptions()" [ngModel]="workspace.settings.format" (ngModelChange)="workspace.changeFormat($event)" /></label>
          @if(workspace.settings.format!=='KnockoutOnly'){<label>{{ t().setup.groupRounds }}<input type="number" min="1" max="4" [(ngModel)]="workspace.settings.groupRounds"></label>}
          @if(workspace.settings.format==='GroupsThenKnockout'){<label>{{ t().setup.advancing }}<input type="number" min="1" [(ngModel)]="workspace.settings.teamsAdvancingPerGroup"></label>}
        </div>
        @if (!data.groups.length && !data.matches.length) {
          @if (groupFormat()) {
            <div class="allocation">
              <label>{{ workspace.tr('Antal puljer','Number of groups') }}<input type="number" step="1" min="1" [attr.max]="maxGroups(data.teams.length)" [(ngModel)]="count"/></label>
              @if(valid(data.teams.length)){<span>{{ sizes(data.teams.length) }} {{ workspace.tr('hold pr. pulje','teams per group') }}</span>}
              @else {<span>{{ workspace.tr('Vælg mindst to hold pr. pulje.','Allow at least two teams per group.') }}</span>}
              <button class="secondary" [disabled]="!valid(data.teams.length)" (click)="workspace.roster.allocate(count)">{{ workspace.tr('Opret puljer og fordel hold automatisk','Create groups and assign teams automatically') }}</button>
            </div>
          } @else {
            <p class="muted">{{ workspace.tr('Vælg et format med puljespil for at oprette puljer og fordele hold automatisk.','Choose a format with a group stage to create groups and assign teams automatically.') }}</p>
          }
        }
        @if(workspace.hasUnsavedSettingsChanges()){<div><button class="outlined" (click)="workspace.saveSettings()">{{ t().editing.saveSettings }}</button></div>}
        <h3>{{ t().workspace.groups }}</h3>
        <div class="group-grid">
          @for (group of workspace.roster.groupOptions(data.groups); track group.value) {
            @let teams = assigned(data.teams, group.value);
            @if (group.value !== null || teams.length) {
              <section class="group-card">
                <div class="spread"><h4>{{ group.label }} · {{ teams.length }}</h4>
                  @if (group.value !== null) {
                    <button type="button" class="danger" [attr.aria-label]="t().common.remove + ' ' + group.label"
                      (click)="workspace.roster.confirmRemoveGroup(group.value, group.label)">{{ t().common.remove }}</button>
                  }
                </div>
                @for (team of teams; track team.id) {
                  <div class="group-team"><strong>{{ team.name }}</strong>
                    <app-select [label]="team.name + ' · ' + t().workspace.groups" [options]="workspace.roster.groupOptions(data.groups)"
                      [ngModel]="team.groupId" (ngModelChange)="assignment.writeValue(team.groupId); workspace.roster.assignGroup(team.id, $event)" #assignment /></div>
                } @empty { <p class="muted">{{ t().workspace.emptyGroup }}</p> }
              </section>
            }
          }
        </div>
        <div class="add-player">
          <input [(ngModel)]="workspace.roster.newGroupName" [placeholder]="t().setup.groupPlaceholder" [attr.aria-label]="t().setup.groupPlaceholder" />
          <button class="outlined" type="button" (click)="workspace.roster.addGroup()">{{ t().setup.addGroup }}</button>
        </div>
        </section>
}
  `,
})
export class GroupsPage {
  count=1;
  maxGroups(n:number){return Math.floor(n/2);}
  groupFormat(){return this.workspace.settings.format.startsWith('Groups');}
  valid(n:number){return Number.isInteger(this.count)&&this.count>0&&this.count<=this.maxGroups(n);}
  sizes(n:number){return [...new Set([Math.floor(n/this.count),Math.ceil(n/this.count)])].join('–');}
  protected assigned(teams: Team[], group: number | null) { return teams.filter(team => team.groupId === group); }
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}
