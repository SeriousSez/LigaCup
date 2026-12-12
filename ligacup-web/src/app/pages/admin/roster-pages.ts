import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [FormsModule, SelectField],
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack">
        <h3>{{ t().setup.teams }}</h3>
        <div class="team-rows">
          @for (team of data.teams; track team.id) {
            <div class="team-row">
              <div class="team-main">
                @if (workspace.roster.editingTeamId() === team.id) {
                  <input [(ngModel)]="team.name" [placeholder]="t().setup.teamPlaceholder" [attr.aria-label]="t().setup.teamPlaceholder" />
                  <div class="team-meta">
                    <input
                      class="tiny-input"
                      [(ngModel)]="team.shortName"
                      [placeholder]="t().setup.shortPlaceholder" [attr.aria-label]="t().setup.shortPlaceholder"
                      maxlength="10"
                    />
                    @if (team.pointsAdjustment !== 0) {
                      &middot; {{ team.pointsAdjustment > 0 ? '+' : '' }}{{ team.pointsAdjustment }}
                      {{ t().setup.pointsSuffix }}
                    }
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
                  (ngModelChange)="workspace.roster.assignGroup(team.id, $event)"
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
                    class="icon-button"
                    type="button"
                    [attr.aria-label]="t().common.cancel"
                    [title]="t().common.cancel"
                    (click)="workspace.roster.cancelTeamEdit()"
                  >
                    &times;
                  </button>
                } @else {
                  <button
                    class="icon-button"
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
          } @empty {
            <p class="muted">{{ t().setup.teams }}: 0</p>
          }
        </div>

        <div class="add-team">
          <input [(ngModel)]="workspace.roster.newTeamName" [placeholder]="t().setup.teamPlaceholder" [attr.aria-label]="t().setup.teamPlaceholder" />
          <input
            class="tiny-input"
            [(ngModel)]="workspace.roster.newTeamShort"
            [placeholder]="t().setup.shortPlaceholder" [attr.aria-label]="t().setup.shortPlaceholder"
            maxlength="10"
          />
          <app-select [label]="t().workspace.groups" [options]="workspace.roster.groupOptions(data.groups)" [(ngModel)]="workspace.roster.newTeamGroupId" />
          <button type="button" (click)="workspace.roster.addTeam()">{{ t().setup.addTeam }}</button>
        </div>
        </section>
      @if (data.tournament.trackPlayers) {
        <section class="card stack">
          <h3>{{ t().setup.squads }}</h3>
          @for (team of data.teams; track team.id) {
            <div class="squad" data-guide-target="admin-squads">
              <strong>{{ team.name }}</strong>
              <div class="row players">
                @for (player of team.players; track player.id) {
                  <span class="badge">
                    @if (player.shirtNumber !== null) {
                      {{ player.shirtNumber }}
                    }
                    {{ player.name }}
                    <button type="button" class="danger tiny" [attr.aria-label]="t().common.remove + ' ' + player.name" (click)="workspace.roster.confirmRemovePlayer(player.id, player.name)">
                      &times;
                    </button>
                  </span>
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
                <button type="button" (click)="workspace.roster.addPlayer(team.id)">{{ t().common.add }}</button>
              </div>
            </div>
          }
        </section>
      }
}
  `,
})
export class TeamsPage {
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}

@Component({
  imports: [FormsModule],
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack" data-guide-target="admin-structure">
        <h3>{{ t().workspace.groups }}</h3>
        <div class="row">
          @for (group of data.groups; track group.id) {
            <span class="badge">
              {{ group.name }}
              <button type="button" class="danger tiny" [attr.aria-label]="t().common.remove + ' ' + group.name" (click)="workspace.roster.confirmRemoveGroup(group.id, group.name)">&times;</button>
            </span>
          } @empty {
            <span class="muted">{{ t().setup.noGroups }}</span>
          }
        </div>
        <div class="add-player">
          <input [(ngModel)]="workspace.roster.newGroupName" [placeholder]="t().setup.groupPlaceholder" [attr.aria-label]="t().setup.groupPlaceholder" />
          <button type="button" (click)="workspace.roster.addGroup()">{{ t().setup.addGroup }}</button>
        </div>
        </section>
}
  `,
})
export class GroupsPage {
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}
