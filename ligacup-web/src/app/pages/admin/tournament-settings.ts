import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { DateTimePicker } from '../../shared/date-time-picker';
import { AdminSetup } from './admin-setup';

@Component({
  imports: [FormsModule, DateTimePicker, SelectField],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
        <section class="card stack rules-section" data-guide-target="admin-rules">
        <div class="rules-header">
          <h3>{{ t().workspace.settings }}</h3>
          <div class="rules-actions">
            <button class="primary" type="button" (click)="workspace.saveSettings()" [disabled]="workspace.busy() || !workspace.hasUnsavedSettingsChanges()">
              {{ t().editing.saveSettings }}
            </button>
          </div>
        </div>
        <details class="collapsible default-settings" data-guide-target="admin-rule-settings" open>
        <summary class="section-summary">{{ t().workspace.general }}</summary>
        <div class="form-grid">
          <label>
            {{ t().common.name }}
            <input [(ngModel)]="workspace.settings.name" />
          </label>
          <label>
            {{ t().common.tournamentDateTime }}
            <app-date-time-picker [(ngModel)]="workspace.settings.tournamentDateUtc" />
          </label>
          <label>
            {{ t().setup.location }}
            <input
              [(ngModel)]="workspace.settings.location"
              [placeholder]="t().setup.locationPlaceholder" [attr.aria-label]="t().setup.locationPlaceholder"
              maxlength="160"
            />
          </label>
          <label>
            {{ t().setup.status }}
            <app-select [label]="t().setup.status" [options]="workspace.statusOptions()" [(ngModel)]="workspace.settings.status" />
          </label>
        </div><h4>{{ t().setup.format }}</h4><div class="form-grid">
          <label>
            {{ t().setup.format }}
            <app-select [label]="t().setup.format" [options]="workspace.formatOptions()" [ngModel]="workspace.settings.format" (ngModelChange)="workspace.changeFormat($event)" />
          </label>
        </div><h4>{{ t().workspace.scoring }}</h4><div class="form-grid">
          <label>
            {{ t().setup.pointsWin }}
            <input type="number" inputmode="numeric" [(ngModel)]="workspace.settings.pointsForWin" />
          </label>
          <label>
            {{ t().setup.pointsDraw }}
            <input type="number" inputmode="numeric" [(ngModel)]="workspace.settings.pointsForDraw" />
          </label>
          <label>
            {{ t().setup.pointsLoss }}
            <input type="number" inputmode="numeric" [(ngModel)]="workspace.settings.pointsForLoss" />
          </label>
          <label>
            {{ t().setup.groupRounds }}
            <input type="number" inputmode="numeric" min="1" max="4" [(ngModel)]="workspace.settings.groupRounds" />
          </label>
          <label>
            {{ t().setup.advancing }}
            <input
              type="number"
              inputmode="numeric"
              min="0"
              [(ngModel)]="workspace.settings.teamsAdvancingPerGroup"
            />
          </label>
        </div>

        <h4>{{ t().setup.playerRegistration }}</h4><div class="row toggles">
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.trackPlayers" />
            {{ t().setup.trackPlayers }}
          </label>
          @if (workspace.settings.trackPlayers) {
            <label>
              {{ t().setup.playerRegistration }}
              <app-select [label]="t().setup.playerRegistration" [options]="workspace.playerRegistrationOptions()" [(ngModel)]="workspace.settings.playerRegistrationMode" />
            </label>
          }
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.trackCards" />
            {{ t().setup.trackCards }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="workspace.settings.hasThirdPlacePlayOff" />
            {{ t().setup.thirdPlace }}
          </label>
        </div>
        </details>

        <details class="collapsible" data-guide-target="admin-clock-settings">
          <summary>{{ t().setup.clockSection }}</summary>
          <div class="stack collapsible-content">
          <p class="muted">{{ t().setup.clockHelp }}</p>
          <div class="form-grid">
            <label>
              {{ t().setup.periodCount }}
              <input
                type="number"
                inputmode="numeric"
                min="1"
                max="4"
                [(ngModel)]="workspace.settings.periodCount"
              />
            </label>
            <label>
              {{ t().setup.periodDuration }}
              <input
                type="number"
                inputmode="numeric"
                min="1"
                max="90"
                [(ngModel)]="workspace.settings.periodDurationMinutes"
              />
            </label>
            <label>
              {{ t().setup.breakDuration }}
              <input
                type="number"
                inputmode="numeric"
                min="0"
                max="60"
                [(ngModel)]="workspace.settings.breakDurationMinutes"
              />
            </label>
            <label>
              {{ t().setup.matchInterval }}
              <input
                type="number"
                inputmode="numeric"
                min="0"
                max="180"
                [(ngModel)]="workspace.settings.matchIntervalMinutes"
              />
            </label>
            <label>
              {{ t().setup.matchesPerTimeSlot }}
              <input type="number" inputmode="numeric" min="1" max="16" [(ngModel)]="workspace.settings.matchesPerTimeSlot" />
            </label>
          </div>
          <p class="muted interval-help">{{ t().setup.matchIntervalHelp }}</p>
          <div class="row toggles">
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="workspace.settings.trackMatchClock" />
              {{ t().setup.trackMatchClock }}
            </label>
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="workspace.settings.useStoppageTime" />
              {{ t().setup.useStoppageTime }}
            </label>
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="workspace.settings.allowTimeouts" />
              {{ t().setup.allowTimeouts }}
            </label>
          </div>
          </div>
        </details>

        <details class="collapsible" data-guide-target="admin-tiebreakers">
          <summary>{{ t().setup.tiebreakersTitle }}</summary>
          <div class="stack collapsible-content">
          <p class="muted">{{ t().setup.tiebreakersHelp }}</p>
          <div class="tiebreakers">
            @for (rule of workspace.tiebreakers(); track rule; let index = $index) {
              <div class="rule">
                <span>{{ index + 1 }}. {{ t().tiebreaker[rule] }}</span>
                <button
                  type="button"
                  class="outlined icon-button"
                  [attr.aria-label]="t().setup.moveUp"
                  (click)="workspace.moveRule(index, -1)"
                  [disabled]="index === 0"
                >
                  &uarr;
                </button>
                <button
                  type="button"
                  class="outlined icon-button"
                  [attr.aria-label]="t().setup.moveDown"
                  (click)="workspace.moveRule(index, 1)"
                  [disabled]="index === workspace.tiebreakers().length - 1"
                >
                  &darr;
                </button>
                <button type="button" class="danger" (click)="workspace.confirmRemoveRule(index, t().tiebreaker[rule])">
                  {{ t().common.remove }}
                </button>
              </div>
            }
          </div>
          <div class="add-rule">
            <app-select [label]="t().setup.tiebreakersTitle"
              [options]="workspace.availableRuleOptions()"
              [ngModel]="workspace.ruleToAdd ?? workspace.availableRules()[0]"
              (ngModelChange)="workspace.ruleToAdd = $event"
            />
            <button class="outlined" type="button" (click)="workspace.addRule()" [disabled]="!workspace.availableRules().length">
              {{ t().common.add }}
            </button>
          </div>
          </div>
        </details>

        </section>
  `,
})
export class TournamentSettings {
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
}
