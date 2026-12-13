import { ColourPicker } from '../../shared/colour-picker';
import { Team } from '../../core/models';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [FormsModule, SelectField, ColourPicker],
  styles: `
    .roster-layout { display:grid; grid-template-columns:minmax(12rem,1fr) minmax(0,2fr); align-items:start; }
    .roster-layout > h3 { grid-column:1/-1; } .team-detail,.team-directory,.team-choice { min-width:0; }
    .team-properties { display:grid;align-items:start; grid-template-columns:repeat(auto-fit,minmax(min(100%,12rem),1fr)); gap:.65rem; }
    .team-properties label { align-content:start; }
    .team-properties app-colour-picker { grid-column:1/-1;order:1; }
    .team-properties .tiny-input,.roster-layout .add-team .tiny-input { width:100%;max-width:none; }
    .team-choice { text-align:start; border:0; border-top:1px solid var(--surface-line); border-radius:0; background:white; }
    .team-choice small { display:block; color:var(--text-muted); } .team-choice[aria-pressed=true] { box-shadow:inset 3px 0 var(--forest); background:var(--surface); }
    .team-rows { max-height:55vh; overflow-y:auto; } .back-teams { display:none; }
    .roster-layout .team-row,.roster-layout .team-main,.roster-layout .add-team { display:grid; grid-template-columns:minmax(0,1fr); }
    .roster-layout .controls,.player-row { display:flex; flex-wrap:wrap; align-items:center; gap:.4rem; }
    .player-row { border-top:1px solid var(--surface-line); padding:.25rem 0; width:100%; } .player-row > span { flex:1; }
    @media(max-width:700px) { .roster-layout {grid-template-columns:minmax(0,1fr);} .team-detail,.mobile-detail .team-directory {display:none;}
      .mobile-detail .team-detail,.back-teams {display:block;} }
  `,
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack roster-layout" [class.mobile-detail]="mobileDetail()">
        <h3>{{ t().setup.teams }}</h3>
        <aside class="team-directory">
          <label>{{ t().workspace.searchTeams }}<input type="search" [(ngModel)]="query" /></label>
          <div class="team-rows">
            @for (team of visible(data.teams); track team.id) {
              <button type="button" class="team-choice" [attr.aria-pressed]="selected(data.teams)?.id === team.id" (click)="select(team)">
                <strong>{{ team.name }}</strong><small>{{ team.shortName }} {{ team.groupName || t().common.unassigned }}
                  @if (data.tournament.trackPlayers) { · {{ team.players.length }} {{ t().workspace.players }} }</small>
              </button>
            } @empty { <p>{{ t().workspace.noTeamsFound }}</p> }
          </div>
          <details class="create-team"><summary>{{ t().setup.addTeam }}</summary>
        <div class="add-team">
          <input [(ngModel)]="workspace.roster.newTeamName" [placeholder]="t().setup.teamPlaceholder" [attr.aria-label]="t().setup.teamPlaceholder" />
          <input
            class="tiny-input"
            [(ngModel)]="workspace.roster.newTeamShort"
            [placeholder]="t().setup.shortPlaceholder" [attr.aria-label]="t().setup.shortPlaceholder"
            maxlength="10"
          />
          <app-select [label]="t().workspace.groups" [options]="workspace.roster.groupOptions(data.groups)" [(ngModel)]="workspace.roster.newTeamGroupId" />
          <button class="outlined" type="button" (click)="workspace.roster.addTeam()">{{ t().setup.addTeam }}</button>
        </div>

          </details>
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
                    <label>{{ t().workspace.manager }}<input maxlength="120" [(ngModel)]="team.manager" /></label>
                    <app-colour-picker [(value)]="team.colorHex" />
                    <label>{{ t().workspace.teamLogo }}<input type="url" maxlength="500" [(ngModel)]="team.logoUrl" /></label>
                    <label>{{ t().workspace.adjustment }}<input type="number" step="1" [(ngModel)]="team.pointsAdjustment" /></label>
                  </div>
                } @else {
                  <strong>{{ team.name }}</strong>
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
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}

@Component({
  imports: [FormsModule, SelectField],
  styles: `.group-grid {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,19rem),1fr));gap:.8rem;align-items:start;}
    .group-card {border:1px solid var(--surface-line);border-radius:var(--radius);padding:.8rem;min-width:0;}
    .group-team {display:grid;grid-template-columns:1fr minmax(0,1fr);gap:.5rem;align-items:center;border-top:1px solid var(--surface-line);padding-block:.3rem;}`,
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack" data-guide-target="admin-structure">
        <h3>{{ t().workspace.groups }}</h3>
        <div class="group-grid">
          @for (group of workspace.roster.groupOptions(data.groups); track group.value) {
            @let teams = assigned(data.teams, group.value);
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
  protected assigned(teams: Team[], group: number | null) { return teams.filter(team => team.groupId === group); }
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}
