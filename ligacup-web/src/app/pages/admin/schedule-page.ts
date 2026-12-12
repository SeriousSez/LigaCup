import { CommonModule } from '@angular/common';
import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faFloppyDisk, faTrashCan } from '@fortawesome/free-solid-svg-icons';
import { SelectField } from '../../shared/select-field';
import { DateTimePicker } from '../../shared/date-time-picker';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [CommonModule, FormsModule, SelectField, DateTimePicker, FontAwesomeModule],
  styles: `@use './schedule-page';`,
  template: `
@if (workspace.detail(); as data) {
        <section class="card stack">
          <h3>{{ t().setup.fixtureDisplay }}</h3>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.showMatchTimesOnly" />
            {{ t().setup.showMatchTimesOnly }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.hideMatchAddresses" />
            {{ t().setup.hideMatchAddresses }}
          </label>
          <div class="row">
            <button type="button" (click)="workspace.saveSettings()" [disabled]="workspace.busy() || !workspace.hasUnsavedSettingsChanges()">
              {{ t().editing.saveSettings }}
            </button>
          </div>
        </section>
        <section class="card stack" data-guide-target="admin-fixtures">
        <h3>{{ t().setup.fixtures }}</h3>
        <p class="muted">{{ t().setup.fixturesHelp }}</p>
        <div class="row fixture-generator" data-guide-target="admin-fixture-generator">
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.schedule.generateGroups" />
            {{ t().setup.groupStage }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.schedule.generateKnockout" />
            {{ t().setup.knockoutBracket }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.schedule.replaceExisting" />
            {{ t().setup.replaceExisting }}
          </label>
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
        <div class="row">
          <button class="primary" type="button" (click)="workspace.schedule.generate()" [disabled]="workspace.busy() || (workspace.schedule.generateGroups && data.teams.length >= 2 && !workspace.schedule.validSitOutCount(data.teams.length))">
            {{ t().setup.generate }}
          </button>
          <button type="button" (click)="workspace.schedule.addMatch()" [disabled]="workspace.busy()">
            {{ t().setup.addMatchday }}
          </button>
          <button type="button" (click)="workspace.schedule.seedKnockout()" [disabled]="workspace.busy()">
            {{ t().setup.seedKnockout }}
          </button>
        </div>
        @if (workspace.schedule.fixtureMessage()) {
          <p class="feedback" role="status">{{ workspace.schedule.fixtureMessage() }}</p>
        }
        @if (data.matches.length) {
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

          @if (workspace.schedule.fixtureView() === 'rounds') {
            <div class="schedule-list" data-guide-target="admin-schedule-list">
              @for (round of workspace.schedule.scheduleRounds(data.matches); track round.key) {
                <section class="round-schedule">
                  <div class="schedule-heading">
                    <h4>{{ t().tournament.matchday }} {{ round.round }}</h4>
                    @if (round.isGroupRound) {
                      <div class="schedule-heading-actions">
                        @if (workspace.schedule.selectedSitOutCount(data.teams.length) === 1 && workspace.schedule.byeRounds(data).includes(round.round)) {
                          <label>
                            {{ t().setup.byeTeamForRound }}
                            <app-select [label]="t().setup.byeTeamForRound"
                              [options]="workspace.schedule.byeTeamOptions(data.teams, round.matches)"
                              [(ngModel)]="workspace.schedule.byeTeamIds[round.round - 1]"
                            />
                          </label>
                        }
                        <button type="button" (click)="workspace.schedule.addMatch(round.round)" [disabled]="workspace.busy()">
                          {{ t().setup.addMatch }}
                        </button>
                        <button type="button" (click)="workspace.schedule.copyRound(round.round)" [disabled]="workspace.busy()">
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
            @for (match of workspace.schedule.scheduleMatches(data.matches); track match.id) {
              <ng-container [ngTemplateOutlet]="scheduleEditor" [ngTemplateOutletContext]="{ $implicit: match, teams: data.teams }" />
            }
          </div>
          }
        }
        </section>
      <ng-template #scheduleEditor let-match let-teams="teams">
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
            <input type="number" min="1" [(ngModel)]="match.pitchNumber" />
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
              class="icon-button"
              [disabled]="!workspace.schedule.canMoveMatchOrder(match, -1)"
              [attr.aria-label]="t().setup.moveUp"
              [title]="t().setup.moveUp"
              (click)="workspace.schedule.moveMatchOrder(match, -1)"
            >
              ↑
            </button>
            <button
              type="button"
              class="icon-button"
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
              class="icon-button"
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
      </ng-template>
}
  `,
})
export class SchedulePage {
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
  protected readonly faFloppyDisk = faFloppyDisk;
  protected readonly faTrashCan = faTrashCan;
}
