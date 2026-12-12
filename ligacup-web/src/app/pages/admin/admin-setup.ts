import { EditDrafts, scheduleFields, teamFields } from '../../core/edit-drafts';
import { CommonModule } from '@angular/common';
import { Component, ElementRef, HostListener, OnInit, ViewChild, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faFloppyDisk, faLink, faTrashCan, faUpload } from '@fortawesome/free-solid-svg-icons';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { defaultTournamentRulesWithoutDate } from '../../core/default-rules';
import { sanitizeRichHtml } from '../../core/rich-html';
import { TournamentStore } from '../../core/tournament.store';
import { localDateTime, utcDateTime } from '../../core/date-time';
import { FormSkeleton, HeadingSkeleton } from '../../shared/loading-skeletons';
import { SelectField, SelectOption } from '../../shared/select-field';
import { DateTimePicker } from '../../shared/date-time-picker';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { Group, Match, SaveTournamentRequest, Team, TiebreakerRule, TournamentDetail, TournamentFormat, TournamentStatus } from '../../core/models';

type RichTextEditor = 'rules' | 'parking';
type FixtureView = 'rounds' | 'all';
type RichTextImageSize = 'small' | 'medium' | 'large' | 'full';

@Component({
  selector: 'app-admin-setup',
  imports: [CommonModule, FormsModule, RouterLink, FontAwesomeModule, HeadingSkeleton, FormSkeleton, SelectField, DateTimePicker, ConfirmDialog],
  template: `
    <fieldset [disabled]="busy()" style="border:0;padding:0;margin:0;min-width:0">
    <section class="card stack" aria-live="polite">
      <p>Save scopes: tournament settings include rules, parking and display. Match saves include schedules only. Teams save individually. Live scoring and add/remove/copy actions apply immediately; copying uses the saved round. Generation options apply only when you generate fixtures.</p>
      @if (hasUnsavedChanges()) { <strong>Unsaved edits � save each affected form before leaving.</strong> }
      <button type="button" [disabled]="busy()" (click)="store.reload()">Reload server values (preserve drafts)</button>
      @if (settingsConflict()) {
        <p>Server tournament settings changed. Your settings draft is preserved.</p>
        <details><summary>Server settings</summary><pre>{{ conflictValues(store.detail()?.tournament) }}</pre></details>
        <button (click)="resolveSettings(true)">Keep my settings draft for review</button>
        <button (click)="resolveSettings(false)">Discard settings draft and use server</button>
      }
      @for (conflict of matchDrafts.conflicts(); track conflict.id) {
        <p>Match {{ conflict.id }} conflict: {{ conflict.fields.join(', ') }}</p>
        <details><summary>Compare draft and server</summary><pre>{{ conflictValues(conflict.local) }}</pre><pre>{{ conflictValues(conflict.server) }}</pre></details>
        @if (conflict.server) { <button (click)="resolveDraft('matches', conflict.id, true)">Keep my match draft for review</button> }
        <button (click)="resolveDraft('matches', conflict.id, false)">Discard match draft and use server</button>
      }
      @for (conflict of teamDrafts.conflicts(); track conflict.id) {
        <p>Team {{ conflict.id }} conflict: {{ conflict.fields.join(', ') }}</p>
        <details><summary>Compare draft and server</summary><pre>{{ conflictValues(conflict.local) }}</pre><pre>{{ conflictValues(conflict.server) }}</pre></details>
        @if (conflict.server) { <button (click)="resolveDraft('teams', conflict.id, true)">Keep my team draft for review</button> }
        <button (click)="resolveDraft('teams', conflict.id, false)">Discard team draft and use server</button>
      }
    </section>

    @if (settingsLoaded() ? detail() : null; as data) {
      <section class="spread heading">
        <div>
          <h1>{{ data.tournament.name }}</h1>
          <p class="muted">{{ t().setup.subtitle }}</p>
        </div>
        <div class="row">
          <a [routerLink]="['/admin', data.tournament.slug, 'live']">
            <button class="primary" type="button">{{ t().tournament.liveConsole }}</button>
          </a>
          <a [routerLink]="['/', data.tournament.slug]">
            <button class="ghost" type="button">{{ t().setup.publicPage }}</button>
          </a>
        </div>
      </section>

      <nav class="admin-tabs" role="tablist" aria-label="Admin setup sections">
        <button
          type="button"
          role="tab"
          data-guide-tab="rules"
          [class.active]="activeTab() === 'rules'"
          [attr.aria-selected]="activeTab() === 'rules'"
          (click)="activeTab.set('rules')"
        >
          {{ t().setup.rules }}
        </button>
        <button
          type="button"
          role="tab"
          data-guide-tab="parking"
          [class.active]="activeTab() === 'parking'"
          [attr.aria-selected]="activeTab() === 'parking'"
          (click)="activeTab.set('parking')"
        >
          {{ t().setup.parking }}
        </button>
        <button
          type="button"
          role="tab"
          data-guide-tab="structure"
          [class.active]="activeTab() === 'structure'"
          [attr.aria-selected]="activeTab() === 'structure'"
          (click)="activeTab.set('structure')"
        >
          {{ t().setup.groups }} &amp; {{ t().setup.teams }}
        </button>
        @if (data.tournament.trackPlayers) {
          <button
            type="button"
            role="tab"
            data-guide-tab="squads"
            [class.active]="activeTab() === 'squads'"
            [attr.aria-selected]="activeTab() === 'squads'"
            (click)="activeTab.set('squads')"
          >
            {{ t().setup.squads }}
          </button>
        }
        <button
          type="button"
          role="tab"
          data-guide-tab="fixtures"
          [class.active]="activeTab() === 'fixtures'"
          [attr.aria-selected]="activeTab() === 'fixtures'"
          (click)="activeTab.set('fixtures')"
        >
          {{ t().setup.fixtures }}
        </button>
      </nav>

      @if (fixturesNeedReview()) {
        <aside class="fixture-warning" role="status">
          <div>
            <strong>{{ t().setup.fixturesNeedReviewTitle }}</strong>
            <p>{{ t().setup.fixturesNeedReviewMessage }}</p>
          </div>
          <button type="button" (click)="activeTab.set('fixtures')">{{ t().setup.reviewFixtures }}</button>
        </aside>
      }

      @if (activeTab() === 'rules') {
        <section class="card stack rules-section" data-guide-target="admin-rules">
        <div class="rules-header">
          <h3>{{ t().setup.rules }}</h3>
          <div class="rules-actions">
            @if (message()) {
              <span class="muted">{{ message() }}</span>
            }
            <button class="primary" type="button" (click)="saveSettings()" [disabled]="busy() || !hasUnsavedSettingsChanges()">
              Save all tournament settings
            </button>
          </div>
        </div>
        <details class="collapsible default-settings" data-guide-target="admin-rule-settings" open>
        <summary class="section-summary">{{ t().setup.defaultSettings }}</summary>
        <div class="form-grid">
          <label>
            {{ t().common.name }}
            <input [(ngModel)]="settings.name" />
          </label>
          <label>
            {{ t().common.tournamentDateTime }}
            <app-date-time-picker [(ngModel)]="settings.tournamentDateUtc" />
          </label>
          <label>
            {{ t().setup.location }}
            <input
              [(ngModel)]="settings.location"
              [placeholder]="t().setup.locationPlaceholder"
              maxlength="160"
            />
          </label>
          <label>
            {{ t().setup.status }}
            <app-select [options]="statusOptions()" [(ngModel)]="settings.status" />
          </label>
          <label>
            {{ t().setup.format }}
            <app-select [options]="formatOptions()" [(ngModel)]="settings.format" />
          </label>
          <label>
            {{ t().setup.pointsWin }}
            <input type="number" inputmode="numeric" [(ngModel)]="settings.pointsForWin" />
          </label>
          <label>
            {{ t().setup.pointsDraw }}
            <input type="number" inputmode="numeric" [(ngModel)]="settings.pointsForDraw" />
          </label>
          <label>
            {{ t().setup.pointsLoss }}
            <input type="number" inputmode="numeric" [(ngModel)]="settings.pointsForLoss" />
          </label>
          <label>
            {{ t().setup.groupRounds }}
            <input type="number" inputmode="numeric" min="1" max="4" [(ngModel)]="settings.groupRounds" />
          </label>
          <label>
            {{ t().setup.advancing }}
            <input
              type="number"
              inputmode="numeric"
              min="0"
              [(ngModel)]="settings.teamsAdvancingPerGroup"
            />
          </label>
        </div>

        <div class="row toggles">
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="settings.trackPlayers" />
            {{ t().setup.trackPlayers }}
          </label>
          @if (settings.trackPlayers) {
            <label>
              {{ t().setup.playerRegistration }}
              <app-select [options]="playerRegistrationOptions()" [(ngModel)]="settings.playerRegistrationMode" />
            </label>
          }
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="settings.trackCards" />
            {{ t().setup.trackCards }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="settings.hasThirdPlacePlayOff" />
            {{ t().setup.thirdPlace }}
          </label>
        </div>
        <div class="stack rules-content-panel">
          <h4>{{ t().setup.rulesContent }}</h4>
          <div class="rules-editor">
            <div class="rules-toolbar" role="toolbar" [attr.aria-label]="t().setup.rulesContent" (mousedown)="$event.preventDefault()">
              <button type="button" [title]="t().setup.rulesBold" [attr.aria-label]="t().setup.rulesBold" (click)="formatRules('bold')"><strong>B</strong></button>
              <button type="button" [title]="t().setup.rulesItalic" [attr.aria-label]="t().setup.rulesItalic" (click)="formatRules('italic')"><em>I</em></button>
              <button type="button" [title]="t().setup.rulesList" [attr.aria-label]="t().setup.rulesList" (click)="formatRules('insertUnorderedList')">&#8226;</button>
              <button type="button" [title]="t().setup.rulesNumberedList" [attr.aria-label]="t().setup.rulesNumberedList" (click)="formatRules('insertOrderedList')">&#35;</button>
              <button type="button" [title]="t().setup.rulesHeading" [attr.aria-label]="t().setup.rulesHeading" (click)="formatRules('formatBlock', 'h3')">H</button>
              <button type="button" [title]="t().setup.rulesUnderline" [attr.aria-label]="t().setup.rulesUnderline" (click)="formatRules('underline')"><u>U</u></button>
              <button type="button" [title]="t().setup.rulesQuote" [attr.aria-label]="t().setup.rulesQuote" (click)="formatRules('formatBlock', 'blockquote')">&ldquo;</button>
              <button type="button" [title]="t().setup.rulesImageUrl" [attr.aria-label]="t().setup.rulesImageUrl" (click)="insertRulesImageFromUrl()"><fa-icon [icon]="faLink" aria-hidden="true" /></button>
              <button type="button" [title]="t().setup.rulesImageUpload" [attr.aria-label]="t().setup.rulesImageUpload" [disabled]="uploadingRuleImage()" (click)="rulesImageInput.click()"><fa-icon [icon]="faUpload" aria-hidden="true" /></button>
              <span class="image-size-controls" role="group">
                <button type="button" [title]="t().setup.rulesImageSmall" [attr.aria-label]="t().setup.rulesImageSmall" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'small')">S</button>
                <button type="button" [title]="t().setup.rulesImageMedium" [attr.aria-label]="t().setup.rulesImageMedium" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'medium')">M</button>
                <button type="button" [title]="t().setup.rulesImageLarge" [attr.aria-label]="t().setup.rulesImageLarge" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'large')">L</button>
                <button type="button" [title]="t().setup.rulesImageFull" [attr.aria-label]="t().setup.rulesImageFull" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'full')">100%</button>
              </span>
              <button type="button" [title]="t().setup.rulesUndo" [attr.aria-label]="t().setup.rulesUndo" (click)="formatRules('undo')">&larr;</button>
              <button type="button" [title]="t().setup.rulesRedo" [attr.aria-label]="t().setup.rulesRedo" (click)="formatRules('redo')">&rarr;</button>
              <button type="button" [title]="t().setup.rulesClear" [attr.aria-label]="t().setup.rulesClear" (click)="formatRules('removeFormat')">&times;</button>
            </div>
            <input #rulesImageInput class="sr-only" type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="uploadRulesImage($event)" />
            <div #rulesContent class="rules-content" contenteditable="true" (click)="selectEditorImage($event, 'rules')" (mouseup)="saveRulesSelection()" (keyup)="saveRulesSelection()" (paste)="pasteRulesImage($event)" (drop)="dropRichContent($event, 'rules')" (input)="updateRules($event)"></div>
          </div>
          <span class="muted">{{ t().setup.rulesContentHelp }}</span>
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
                [(ngModel)]="settings.periodCount"
              />
            </label>
            <label>
              {{ t().setup.periodDuration }}
              <input
                type="number"
                inputmode="numeric"
                min="1"
                max="90"
                [(ngModel)]="settings.periodDurationMinutes"
              />
            </label>
            <label>
              {{ t().setup.breakDuration }}
              <input
                type="number"
                inputmode="numeric"
                min="0"
                max="60"
                [(ngModel)]="settings.breakDurationMinutes"
              />
            </label>
            <label>
              {{ t().setup.matchInterval }}
              <input
                type="number"
                inputmode="numeric"
                min="0"
                max="180"
                [(ngModel)]="settings.matchIntervalMinutes"
              />
            </label>
            <label>
              {{ t().setup.matchesPerTimeSlot }}
              <input type="number" inputmode="numeric" min="1" max="16" [(ngModel)]="settings.matchesPerTimeSlot" />
            </label>
          </div>
          <p class="muted interval-help">{{ t().setup.matchIntervalHelp }}</p>
          <div class="row toggles">
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="settings.trackMatchClock" />
              {{ t().setup.trackMatchClock }}
            </label>
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="settings.useStoppageTime" />
              {{ t().setup.useStoppageTime }}
            </label>
            <label class="checkbox">
              <input type="checkbox" [(ngModel)]="settings.allowTimeouts" />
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
            @for (rule of tiebreakers(); track rule; let index = $index) {
              <div class="rule">
                <span>{{ index + 1 }}. {{ t().tiebreaker[rule] }}</span>
                <button
                  type="button"
                  class="ghost"
                  [attr.aria-label]="t().setup.moveUp"
                  (click)="moveRule(index, -1)"
                  [disabled]="index === 0"
                >
                  &uarr;
                </button>
                <button
                  type="button"
                  class="ghost"
                  [attr.aria-label]="t().setup.moveDown"
                  (click)="moveRule(index, 1)"
                  [disabled]="index === tiebreakers().length - 1"
                >
                  &darr;
                </button>
                <button type="button" class="danger" (click)="confirmRemoveRule(index, t().tiebreaker[rule])">
                  {{ t().common.remove }}
                </button>
              </div>
            }
          </div>
          <div class="add-rule">
            <app-select
              [options]="availableRuleOptions()"
              [ngModel]="ruleToAdd ?? availableRules()[0]"
              (ngModelChange)="ruleToAdd = $event"
            />
            <button type="button" (click)="addRule()" [disabled]="!availableRules().length">
              {{ t().common.add }}
            </button>
          </div>
          </div>
        </details>

        </section>
      }

      @if (activeTab() === 'parking') {
        <section class="card stack rules-section">
          <div class="rules-header">
            <h3>{{ t().setup.parking }}</h3>
            <div class="rules-actions">
              @if (message()) {
                <span class="muted">{{ message() }}</span>
              }
              <button class="primary" type="button" (click)="saveSettings()" [disabled]="busy() || !hasUnsavedSettingsChanges()">
                Save all tournament settings
              </button>
            </div>
          </div>
          <div class="stack rules-content-panel">
            <h4>{{ t().setup.parkingContent }}</h4>
            <div class="rules-editor">
              <div class="rules-toolbar" role="toolbar" [attr.aria-label]="t().setup.parkingContent" (mousedown)="$event.preventDefault()">
                <button type="button" [title]="t().setup.rulesBold" [attr.aria-label]="t().setup.rulesBold" (click)="formatParking('bold')"><strong>B</strong></button>
                <button type="button" [title]="t().setup.rulesItalic" [attr.aria-label]="t().setup.rulesItalic" (click)="formatParking('italic')"><em>I</em></button>
                <button type="button" [title]="t().setup.rulesList" [attr.aria-label]="t().setup.rulesList" (click)="formatParking('insertUnorderedList')">&#8226;</button>
                <button type="button" [title]="t().setup.rulesNumberedList" [attr.aria-label]="t().setup.rulesNumberedList" (click)="formatParking('insertOrderedList')">&#35;</button>
                <button type="button" [title]="t().setup.rulesHeading" [attr.aria-label]="t().setup.rulesHeading" (click)="formatParking('formatBlock', 'h3')">H</button>
                <button type="button" [title]="t().setup.rulesUnderline" [attr.aria-label]="t().setup.rulesUnderline" (click)="formatParking('underline')"><u>U</u></button>
                <button type="button" [title]="t().setup.rulesQuote" [attr.aria-label]="t().setup.rulesQuote" (click)="formatParking('formatBlock', 'blockquote')">&ldquo;</button>
                <button type="button" [title]="t().setup.rulesImageUrl" [attr.aria-label]="t().setup.rulesImageUrl" (click)="insertParkingImageFromUrl()"><fa-icon [icon]="faLink" aria-hidden="true" /></button>
                <button type="button" [title]="t().setup.rulesImageUpload" [attr.aria-label]="t().setup.rulesImageUpload" [disabled]="uploadingRuleImage()" (click)="parkingImageInput.click()"><fa-icon [icon]="faUpload" aria-hidden="true" /></button>
                <span class="image-size-controls" role="group">
                  <button type="button" [title]="t().setup.rulesImageSmall" [attr.aria-label]="t().setup.rulesImageSmall" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'small')">S</button>
                  <button type="button" [title]="t().setup.rulesImageMedium" [attr.aria-label]="t().setup.rulesImageMedium" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'medium')">M</button>
                  <button type="button" [title]="t().setup.rulesImageLarge" [attr.aria-label]="t().setup.rulesImageLarge" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'large')">L</button>
                  <button type="button" [title]="t().setup.rulesImageFull" [attr.aria-label]="t().setup.rulesImageFull" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'full')">100%</button>
                </span>
                <button type="button" [title]="t().setup.rulesUndo" [attr.aria-label]="t().setup.rulesUndo" (click)="formatParking('undo')">&larr;</button>
                <button type="button" [title]="t().setup.rulesRedo" [attr.aria-label]="t().setup.rulesRedo" (click)="formatParking('redo')">&rarr;</button>
                <button type="button" [title]="t().setup.rulesClear" [attr.aria-label]="t().setup.rulesClear" (click)="formatParking('removeFormat')">&times;</button>
              </div>
              <input #parkingImageInput class="sr-only" type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="uploadParkingImage($event)" />
              <div #parkingContent class="rules-content" contenteditable="true" (click)="selectEditorImage($event, 'parking')" (mouseup)="saveParkingSelection()" (keyup)="saveParkingSelection()" (paste)="pasteParkingImage($event)" (drop)="dropRichContent($event, 'parking')" (input)="updateParking($event)"></div>
            </div>
            <span class="muted">{{ t().setup.parkingContentHelp }}</span>
          </div>
        </section>
      }

      @if (activeTab() === 'structure') {
        <section class="card stack" data-guide-target="admin-structure">
        <h3>{{ t().setup.groups }}</h3>
        <div class="row">
          @for (group of data.groups; track group.id) {
            <span class="badge">
              {{ group.name }}
              <button type="button" class="danger tiny" (click)="confirmRemoveGroup(group.id, group.name)">&times;</button>
            </span>
          } @empty {
            <span class="muted">{{ t().setup.noGroups }}</span>
          }
        </div>
        <div class="add-player">
          <input [(ngModel)]="newGroupName" [placeholder]="t().setup.groupPlaceholder" />
          <button type="button" (click)="addGroup()">{{ t().setup.addGroup }}</button>
        </div>
        </section>

        <section class="card stack">
        <h3>{{ t().setup.teams }}</h3>
        <div class="team-rows">
          @for (team of data.teams; track team.id) {
            <div class="team-row">
              <div class="team-main">
                @if (editingTeamId() === team.id) {
                  <input [(ngModel)]="team.name" [placeholder]="t().setup.teamPlaceholder" />
                  <div class="team-meta">
                    <input
                      class="tiny-input"
                      [(ngModel)]="team.shortName"
                      [placeholder]="t().setup.shortPlaceholder"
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
                <app-select
                  [options]="groupOptions(data.groups)"
                  [ngModel]="team.groupId"
                  (ngModelChange)="assignGroup(team.id, $event)"
                />
                @if (editingTeamId() === team.id) {
                  <button
                    class="primary icon-button"
                    type="button"
                    [attr.aria-label]="t().common.save"
                    [title]="t().common.save"
                    (click)="saveTeam(team)"
                  >
                    &#10003;
                  </button>
                  <button
                    class="icon-button"
                    type="button"
                    [attr.aria-label]="t().common.cancel"
                    [title]="t().common.cancel"
                    (click)="cancelTeamEdit()"
                  >
                    &times;
                  </button>
                } @else {
                  <button
                    class="icon-button"
                    type="button"
                    [attr.aria-label]="t().common.edit"
                    [title]="t().common.edit"
                    (click)="editTeam(team.id)"
                  >
                    &#9998;
                  </button>
                  <button
                    type="button"
                    class="danger icon-button"
                    [attr.aria-label]="t().common.remove"
                    [title]="t().common.remove"
                    (click)="confirmRemoveTeam(team.id, team.name)"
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
          <input [(ngModel)]="newTeamName" [placeholder]="t().setup.teamPlaceholder" />
          <input
            class="tiny-input"
            [(ngModel)]="newTeamShort"
            [placeholder]="t().setup.shortPlaceholder"
            maxlength="10"
          />
          <app-select [options]="groupOptions(data.groups)" [(ngModel)]="newTeamGroupId" />
          <button type="button" (click)="addTeam()">{{ t().setup.addTeam }}</button>
        </div>
        </section>
      }

      @if (data.tournament.trackPlayers && activeTab() === 'squads') {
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
                    <button type="button" class="danger tiny" (click)="confirmRemovePlayer(player.id, player.name)">
                      &times;
                    </button>
                  </span>
                } @empty {
                  <span class="muted">{{ t().setup.noPlayers }}</span>
                }
              </div>
              <div class="add-player">
                @if (data.tournament.playerRegistrationMode !== 'Numbers') {
                  <input [(ngModel)]="playerDrafts[team.id]" [placeholder]="t().setup.playerPlaceholder" />
                }
                @if (data.tournament.playerRegistrationMode !== 'Names') {
                  <input class="number-input" [(ngModel)]="playerNumberDrafts[team.id]" [placeholder]="t().setup.shirtNumberPlaceholder" inputmode="numeric" />
                }
                <button type="button" (click)="addPlayer(team.id)">{{ t().common.add }}</button>
              </div>
            </div>
          }
        </section>
      }

      @if (activeTab() === 'fixtures') {
        <section class="card stack">
          <h3>{{ t().setup.fixtureDisplay }}</h3>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="settings.showMatchTimesOnly" />
            {{ t().setup.showMatchTimesOnly }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="settings.hideMatchAddresses" />
            {{ t().setup.hideMatchAddresses }}
          </label>
          <div class="row">
            <button type="button" (click)="saveSettings()" [disabled]="busy() || !hasUnsavedSettingsChanges()">
              Save all tournament settings
            </button>
            @if (message()) { <span class="muted" role="status">{{ message() }}</span> }
          </div>
        </section>
        <section class="card stack" data-guide-target="admin-fixtures">
        <h3>{{ t().setup.fixtures }}</h3>
        <p class="muted">{{ t().setup.fixturesHelp }}</p>
        <div class="row fixture-generator" data-guide-target="admin-fixture-generator">
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="generateGroups" />
            {{ t().setup.groupStage }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="generateKnockout" />
            {{ t().setup.knockoutBracket }}
          </label>
          <label class="checkbox">
            <input type="checkbox" [(ngModel)]="replaceExisting" />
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
                  [ngModel]="selectedSitOutCount(data.teams.length)"
                  (ngModelChange)="teamsSittingOut = $event"
                />
              </label>
            }
            <label class="first-home-control">
              <span>{{ t().setup.firstHomeTeam }}</span>
              <app-select
                [options]="firstHomeTeamOptions(data.teams)"
                [(ngModel)]="firstHomeTeamId"
              />
            </label>
          }
        </div>
        @if ((data.tournament.format === 'League' || data.groups.length === 0) && data.teams.length >= 2) {
          <p class="muted fixture-bye-help">
            @if (!validSitOutCount(data.teams.length)) {
              {{ t().setup.invalidTeamsSittingOut }}
            } @else if ((data.teams.length - selectedSitOutCount(data.teams.length)) % 2 !== 0) {
              {{ t().setup.extraTeamSittingOut }}
            }
          </p>
        }
        <div class="row">
          <button class="primary" type="button" (click)="generate()" [disabled]="busy() || (generateGroups && data.teams.length >= 2 && !validSitOutCount(data.teams.length))">
            {{ t().setup.generate }}
          </button>
          <button type="button" (click)="addMatch()" [disabled]="busy()">
            {{ t().setup.addMatchday }}
          </button>
          <button type="button" (click)="seedKnockout()" [disabled]="busy()">
            {{ t().setup.seedKnockout }}
          </button>
        </div>
        @if (fixtureMessage()) {
          <p class="muted">{{ fixtureMessage() }}</p>
        }
        @if (data.matches.length) {
          <div class="schedule-toolbar">
            <div class="fixture-view" role="group" [attr.aria-label]="t().tournament.fixtureViewLabel">
              <button
                type="button"
                [class.active]="fixtureView() === 'rounds'"
                [attr.aria-pressed]="fixtureView() === 'rounds'"
                (click)="fixtureView.set('rounds')"
              >
                {{ t().tournament.byRounds }}
              </button>
              <button
                type="button"
                [class.active]="fixtureView() === 'all'"
                [attr.aria-pressed]="fixtureView() === 'all'"
                (click)="fixtureView.set('all')"
              >
                {{ t().tournament.allMatches }}
              </button>
            </div>
            <button
              type="button"
              class="primary save-all-schedules"
              [disabled]="busy() || !hasUnsavedScheduleChanges()"
              (click)="saveAllSchedules()"
            >
              <fa-icon [icon]="faFloppyDisk" aria-hidden="true" />
              {{ t().setup.saveAllSchedule }}
            </button>
          </div>

          @if (fixtureView() === 'rounds') {
            <div class="schedule-list" data-guide-target="admin-schedule-list">
              @for (round of scheduleRounds(data.matches); track round.key) {
                <section class="round-schedule">
                  <div class="schedule-heading">
                    <h4>{{ t().tournament.matchday }} {{ round.round }}</h4>
                    @if (round.isGroupRound) {
                      <div class="schedule-heading-actions">
                        @if (selectedSitOutCount(data.teams.length) === 1 && byeRounds(data).includes(round.round)) {
                          <label>
                            {{ t().setup.byeTeamForRound }}
                            <app-select
                              [options]="byeTeamOptions(data.teams, round.matches)"
                              [(ngModel)]="byeTeamIds[round.round - 1]"
                            />
                          </label>
                        }
                        <button type="button" (click)="addMatch(round.round)" [disabled]="busy()">
                          {{ t().setup.addMatch }}
                        </button>
                        <button type="button" (click)="copyRound(round.round)" [disabled]="busy()">
                          {{ t().setup.copyRound }}
                        </button>
                      </div>
                    }
                  </div>
                  @for (match of roundScheduleMatches(round.matches, round.round); track match.id) {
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
            @for (match of scheduleMatches(data.matches); track match.id) {
              <ng-container [ngTemplateOutlet]="scheduleEditor" [ngTemplateOutletContext]="{ $implicit: match, teams: data.teams }" />
            }
          </div>
          }
        }
        </section>
      }

      <ng-template #scheduleEditor let-match let-teams="teams">
        <div class="schedule-row" [class.no-venue]="settings.hideMatchAddresses" [class.knockout]="match.stage !== 'Group'">
          @if (match.stage === 'Group') {
            <label>
              {{ t().setup.homeTeam }}
              <app-select
                [options]="teamOptions(teams, match.awayTeamId)"
                [(ngModel)]="match.homeTeamId"
              />
            </label>
            <label>
              {{ t().setup.awayTeam }}
              <app-select [options]="teamOptions(teams, match.homeTeamId)" [(ngModel)]="match.awayTeamId" />
            </label>
          } @else {
            <strong>{{ match.homeTeamName }} - {{ match.awayTeamName }}</strong>
          }
          <label>
            {{ t().setup.kickoff }}
            @if (settings.showMatchTimesOnly) {
              <input type="time" [ngModel]="matchTime(match)" (ngModelChange)="setMatchTime(match, $event)" />
            } @else {
              <app-date-time-picker [(ngModel)]="match.kickoffUtc" />
            }
          </label>
          <label>
            {{ t().setup.pitchNumber }}
            <input type="number" min="1" [(ngModel)]="match.pitchNumber" />
          </label>
          @if (!settings.hideMatchAddresses) {
            <label>
              {{ t().setup.location }}
              <input
                [(ngModel)]="match.venue"
                [placeholder]="t().setup.locationOverridePlaceholder"
                maxlength="160"
              />
            </label>
          }
          <div class="schedule-order-controls" aria-label="Reorder matches">
            <button
              type="button"
              class="icon-button"
              [disabled]="!canMoveMatchOrder(match, -1)"
              [attr.aria-label]="t().setup.moveUp"
              [title]="t().setup.moveUp"
              (click)="moveMatchOrder(match, -1)"
            >
              ↑
            </button>
            <button
              type="button"
              class="icon-button"
              [disabled]="!canMoveMatchOrder(match, 1)"
              [attr.aria-label]="t().setup.moveDown"
              [title]="t().setup.moveDown"
              (click)="moveMatchOrder(match, 1)"
            >
              ↓
            </button>
          </div>
          <div class="schedule-actions">
            <button
              type="button"
              class="icon-button"
              [disabled]="busy() || !hasScheduleChanges(match)"
              [attr.aria-label]="t().setup.saveSchedule"
              [title]="t().setup.saveSchedule"
              (click)="saveSchedule(match)"
            >
              <fa-icon [icon]="faFloppyDisk" aria-hidden="true" />
            </button>
            <button
              type="button"
              class="danger icon-button"
              [attr.aria-label]="t().common.remove"
              [title]="t().common.remove"
              (click)="confirmDeleteSchedule(match)"
            >
              <fa-icon [icon]="faTrashCan" aria-hidden="true" />
            </button>
          </div>
        </div>
      </ng-template>

      <app-confirm-dialog
        [open]="replaceFixturesConfirmation()"
        [title]="t().setup.replaceExisting"
        [message]="t().setup.replaceFixturesWarning"
        [confirmLabel]="t().setup.replaceExisting"
        [cancelLabel]="t().common.cancel"
        (confirmed)="generate(true)"
        (cancelled)="replaceFixturesConfirmation.set(false)"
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
        [alternateLabel]="'Save tournament settings and match schedules'"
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
    } @else {
      <p class="sr-only" role="status">{{ t().common.loading }}</p>
      <app-heading-skeleton />
      <app-form-skeleton [sections]="2" [fields]="4" />
    }
    </fieldset>
  `,
  styles: `
    .heading {
      margin-bottom: 1.25rem;
    }

    .heading p {
      margin: 0;
    }

    .admin-tabs {
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      gap: 0.4rem;
      margin-bottom: 1rem;
      padding: 0.3rem;
      background: var(--surface-raised);
      border: 1px solid var(--surface-line);
      border-radius: 12px;
    }

    .admin-tabs button {
      min-height: var(--tap);
      padding: 0.55rem 0.65rem;
      border: 0;
      border-radius: 8px;
      background: transparent;
      color: var(--text-muted);
      font-weight: 600;
    }

    .admin-tabs button.active {
      background: var(--pitch-800);
      color: var(--text);
      box-shadow: 0 1px 3px rgb(0 0 0 / 16%);
    }

    section.card {
      margin-bottom: 1rem;
    }

    .fixture-warning {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
      margin-bottom: 1rem;
      padding: 0.8rem 1rem;
      border: 1px solid var(--warning);
      border-radius: 10px;
      background: color-mix(in srgb, var(--warning) 8%, var(--surface-raised));
    }

    .fixture-warning p {
      margin: 0.2rem 0 0;
      color: var(--text-muted);
      font-size: 0.85rem;
    }

    .fixture-warning button { flex: none; }

    .toggles {
      gap: 0.5rem;
      display: grid;
    }

    .narrow {
      width: 100%;
    }

    .add-team {
      display: grid;
      grid-template-columns: 1fr 90px;
      gap: 0.5rem;
    }

    .add-team button,
    .add-team select {
      grid-column: 1 / -1;
    }

    .add-player {
      display: grid;
      grid-template-columns: minmax(0, 1fr) auto auto;
      gap: 0.5rem;
    }

    .number-input {
      max-width: 5rem;
    }

    .team-rows {
      display: grid;
    }

    .team-row {
      display: grid;
      gap: 0.5rem;
      padding-block: 0.7rem;
      border-bottom: 1px solid var(--surface-line);
    }

    .team-main {
      display: grid;
      gap: 0.5rem;
      min-width: 0;
    }

    .team-main strong {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }

    .team-main span {
      font-size: 0.8rem;
    }

    .controls {
      display: grid;
      grid-template-columns: 1fr auto auto auto;
      gap: 0.5rem;
    }

    .icon-button {
      width: var(--tap);
      padding-inline: 0;
      display: grid;
      place-items: center;
      font-size: 1.1rem;
      line-height: 1;
    }

    .tiny-input {
      max-width: 100%;
    }

    .team-meta {
      display: flex;
      align-items: center;
      gap: 0.35rem;
      min-width: 0;
      margin-left: 0.35rem;
    }

    .team-meta .tiny-input {
      width: 100%;
    }

    .rules-editor {
      border: 1px solid var(--surface-line);
      border-radius: 10px;
      overflow: hidden;
      background: var(--pitch-800);
    }

    .rules-content-panel {
      margin-top: 0.5rem;
    }

    .rules-header,
    .rules-actions {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }

    .rules-header {
      justify-content: space-between;
      flex-wrap: wrap;
    }

    .rules-header h3 { margin: 0; }

    .rules-actions {
      justify-content: flex-end;
      margin-left: auto;
    }

    .rules-toolbar {
      display: flex;
      flex-wrap: wrap;
      gap: 0.25rem;
      padding: 0.35rem;
      border-bottom: 1px solid var(--surface-line);
      background: var(--surface-raised);
    }

    .rules-toolbar button {
      width: 2.25rem;
      min-height: 2.25rem;
      padding: 0;
    }

    .rules-toolbar .image-size-controls {
      display: inline-flex;
      gap: 0.25rem;
    }

    .rules-toolbar .image-size-controls button:last-child {
      width: auto;
      padding-inline: 0.45rem;
    }

    .rules-content {
      min-height: 220px;
      padding: 0.7rem;
      outline: none;
    }

    .rules-content:focus {
      box-shadow: inset 0 0 0 2px var(--accent);
    }

    .collapsible {
      border-top: 1px solid var(--surface-line);
      padding-top: 0.75rem;
    }

    .collapsible summary {
      cursor: pointer;
      color: var(--text);
      font-weight: 700;
      list-style-position: inside;
    }

    .rules-section > .section-summary {
      cursor: pointer;
      color: var(--text);
      font-size: 1.25rem;
      font-weight: 700;
      list-style-position: inside;
    }

    .collapsible-content {
      margin-top: 0.75rem;
    }

    .default-settings > .form-grid {
      margin-top: 0.75rem;
    }

    .interval-help {
      margin: -0.45rem 0 0;
      font-size: 0.8rem;
    }

    .schedule-list {
      display: grid;
      gap: 0.6rem;
    }

    .schedule-toolbar {
      position: sticky;
      top: var(--header-h);
      z-index: 10;
      display: flex;
      align-items: center;
      justify-content: space-between;
      flex-wrap: wrap;
      gap: 0.75rem;
      padding: 0.75rem;
      border: 1px solid var(--surface-line);
      border-radius: 10px;
      background: var(--surface-raised);
    }

    .save-all-schedules {
      display: inline-flex;
      align-items: center;
      justify-content: center;
      gap: 0.45rem;
    }

    .fixture-view {
      display: inline-flex;
      width: fit-content;
      padding: 0.2rem;
      border: 1px solid var(--surface-line);
      border-radius: 8px;
      background: var(--surface);
    }

    .fixture-view button {
      min-height: 2.25rem;
      padding: 0.4rem 0.75rem;
      border-color: transparent;
      background: transparent;
      color: var(--text-muted);
    }

    .fixture-view button.active {
      background: var(--surface-raised);
      color: var(--text);
      border-color: var(--accent);
    }

    .round-schedule {
      display: grid;
      gap: 0.6rem;
    }

    .first-home-control {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }

    .first-home-control app-select {
      width: auto;
      min-width: 9rem;
    }

    .first-home-control input[type='number'] {
      width: 5rem;
    }

    .fixture-bye-help {
      min-height: 2.5rem;
      margin: 0;
      font-size: 0.8rem;
    }

    .schedule-heading {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
    }

    .schedule-heading h4 { margin: 0; }

    .schedule-heading-actions {
      display: flex;
      align-items: flex-end;
      justify-content: flex-end;
      flex-wrap: wrap;
      gap: 0.75rem;
    }

    .schedule-heading button {
      display: inline-flex;
      align-items: center;
      gap: 0.45rem;
    }

    .schedule-row {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: 0.65rem;
      align-items: center;
      padding: 0.75rem;
      border: 1px solid var(--surface-line);
      border-radius: 10px;
      background: var(--surface-raised);
    }

    .schedule-row input {
      width: 100%;
    }

    .schedule-row label {
      font-size: 0.75rem;
    }

    .schedule-order-controls,
    .schedule-actions {
      display: flex;
      align-items: center;
      gap: 0.35rem;
      justify-content: flex-end;
      flex-wrap: wrap;
    }

    .schedule-order-controls {
      display: inline-flex;
      flex-direction: column;
      align-items: stretch;
      gap: 0.25rem;
      padding: 0.2rem;
      border: 1px solid var(--surface-line);
      border-radius: 10px;
      background: rgba(9, 29, 25, 0.9);
      width: fit-content;
      margin-left: auto;
      box-shadow: inset 0 1px 0 rgba(255,255,255,0.03);
    }

    .schedule-order-controls .icon-button,
    .schedule-actions .icon-button {
      width: 2rem;
      height: 2rem;
      min-width: 2rem;
      padding: 0;
      border-radius: 8px;
      background: rgba(255,255,255,0.02);
    }

    .schedule-order-controls .icon-button {
      color: var(--text);
      border: 1px solid transparent;
      background: rgba(255,255,255,0.015);
      font-size: 1rem;
      font-weight: 700;
    }

    .schedule-order-controls .icon-button:hover,
    .schedule-actions .icon-button:hover {
      border-color: var(--surface-line);
      background: rgba(255,255,255,0.04);
    }

    .schedule-actions {
      margin-left: 0.15rem;
    }

    .schedule-actions button {
      white-space: nowrap;
    }

    @media (min-width: 1000px) {
      .schedule-row {
        grid-template-columns: minmax(8rem, 1fr) minmax(8rem, 1fr) 13rem 6rem minmax(12rem, 1fr) auto auto;
      }

      .schedule-row.no-venue {
        grid-template-columns: minmax(8rem, 1fr) minmax(8rem, 1fr) 13rem 6rem auto auto;
      }

      .schedule-row > strong {
        grid-column: 1 / -1;
      }

      .schedule-row.no-venue.knockout > strong {
        grid-column: 1 / span 2;
      }

      .schedule-order-controls {
        margin-left: 0;
      }
    }

    .tiny {
      padding: 0 0.35rem;
      min-height: 0;
      border: none;
      background: transparent;
      line-height: 1;
    }

    .tiebreakers {
      display: grid;
      gap: 0.4rem;
    }

    .rule {
      display: flex;
      align-items: center;
      gap: 0.35rem;
      background: var(--surface-raised);
      border-radius: 10px;
      padding: 0.35rem 0.5rem;
    }

    .rule span {
      flex: 1;
      font-size: 0.9rem;
    }

    .rule button {
      min-height: 38px;
      padding-inline: 0.6rem;
    }

    .add-rule {
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 0.5rem;
    }

    .squad {
      border-top: 1px solid var(--surface-line);
      padding-top: 0.75rem;
      display: grid;
      gap: 0.5rem;
    }

    .players {
      gap: 0.4rem;
    }

    h4 {
      margin: 0;
    }

    @media (min-width: 700px) {
      .admin-tabs {
        grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
      }

      section.card {
        margin-bottom: 1.25rem;
      }

      .toggles {
        display: flex;
        gap: 1.25rem;
      }

      .narrow {
        max-width: 220px;
      }

      .add-team {
        display: flex;
        flex-wrap: wrap;
      }

      .add-team input,
      .add-team select {
        max-width: 220px;
      }

      .add-team .tiny-input {
        max-width: 90px;
      }

      .add-team button,
      .add-team select {
        grid-column: auto;
      }

      .add-player {
        max-width: 420px;
      }

      .add-rule {
        max-width: 420px;
      }

      .team-row {
        grid-template-columns: minmax(0, 1fr) 200px auto auto auto;
        align-items: center;
        gap: 1rem;
      }

      .team-main {
        grid-template-columns: minmax(0, 1fr) 90px;
        align-items: center;
      }

      .team-meta {
        grid-column: 2;
        grid-row: 1;
      }

      /* display: contents lets the select and button join the parent grid on wide screens. */
      .controls {
        display: contents;
      }
    }
  `,
})
export class AdminSetup implements OnInit {
  protected readonly faFloppyDisk = faFloppyDisk;
  protected readonly faLink = faLink;
  protected readonly faTrashCan = faTrashCan;
  protected readonly faUpload = faUpload;
  readonly slug = input.required<string>();

  private readonly api = inject(ApiService);
  private readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly store = inject(TournamentStore);
  protected readonly matchDrafts = new EditDrafts<Match>(scheduleFields);
  protected readonly teamDrafts = new EditDrafts<Team>(teamFields);
  private readonly draftRefresh = signal(0);
  protected readonly detail = computed(() => {
    this.draftRefresh();
    const server = this.store.detail();
    return server ? { ...server, matches: this.matchDrafts.reconcile(server.matches), teams: this.teamDrafts.reconcile(server.teams) } : null;
  });
  protected resolveDraft(scope: 'matches' | 'teams', id: number, keep: boolean): void {
    (scope === 'matches' ? this.matchDrafts : this.teamDrafts).resolve(id, keep);
    this.draftRefresh.update(v => v + 1);
  }
  protected settingsConflict(): boolean {
    return this.settingsLoaded() && !!this.settings.revision && this.settings.revision !== this.store.detail()?.tournament.revision;
  }
  protected resolveSettings(keep: boolean): void {
    const server = this.store.detail()?.tournament;
    if (!server) return;
    if (!keep) {
      for (const key of Object.keys(this.settings)) if (key in server) (this.settings as any)[key] = structuredClone((server as any)[key]);
      this.tiebreakers.set([...server.tiebreakers]);
      this.settingsSnapshot = this.settingsState();
      if (this.rulesContent) this.rulesContent.nativeElement.innerHTML = sanitizeRichHtml(this.settings.rules);
      if (this.parkingContent) this.parkingContent.nativeElement.innerHTML = sanitizeRichHtml(this.settings.parking);
    }
    this.settings.revision = server.revision;
    if (!keep) this.settingsSnapshot = this.settingsState();
  }
  protected conflictValues(value: unknown): string { return JSON.stringify(value, null, 2); }
  protected async saveFailure(failure: unknown): Promise<void> {
    this.message.set((failure as any)?.error?.message ?? this.t().setup.saveFailed);
    if ((failure as any)?.status === 409) { try { await this.store.reload(); } catch { /* Draft stays available. */ } }
  }
  protected readonly activeTab = signal<'rules' | 'parking' | 'structure' | 'squads' | 'fixtures'>('rules');

  protected readonly busy = signal(false);
  protected readonly uploadingRuleImage = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly fixtureMessage = signal<string | null>(null);
  protected readonly replaceFixturesConfirmation = signal(false);
  protected readonly pendingConfirmation = signal<{ message: string; action: () => Promise<void> | void } | null>(null);
  protected readonly leaveConfirmation = signal<{ resolve: (canLeave: boolean) => void } | null>(null);
  protected readonly fixtureReviewConfirmation = signal<{ resolve: (canLeave: boolean) => void } | null>(null);
  private readonly structuralFixtureChange = signal(false);
  protected readonly tiebreakers = signal<TiebreakerRule[]>([]);
  private rulesContent?: ElementRef<HTMLElement>;
  private parkingContent?: ElementRef<HTMLElement>;

  @ViewChild('rulesContent') private set rulesEditor(element: ElementRef<HTMLElement> | undefined) {
    this.rulesContent = element;
    if (element) {
      element.nativeElement.innerHTML = sanitizeRichHtml(this.settings.rules);
      this.rulesSelection = null;
      this.selectedRulesImage.set(null);
    }
  }

  @ViewChild('parkingContent') private set parkingEditor(element: ElementRef<HTMLElement> | undefined) {
    this.parkingContent = element;
    if (element) {
      element.nativeElement.innerHTML = sanitizeRichHtml(this.settings.parking);
      this.parkingSelection = null;
      this.selectedParkingImage.set(null);
    }
  }
  private rulesSelection: Range | null = null;
  private parkingSelection: Range | null = null;
  protected readonly selectedRulesImage = signal<HTMLImageElement | null>(null);
  protected readonly selectedParkingImage = signal<HTMLImageElement | null>(null);
  private settingsSnapshot: string | null = null;
  private generatorSnapshot: string | null = null;
  private generationState(): string { return JSON.stringify([this.generateGroups, this.generateKnockout, this.replaceExisting, this.byeTeamIds, this.teamsSittingOut, this.firstHomeTeamId]); }
  protected readonly editingTeamId = signal<number | null>(null);

  protected readonly allRules: TiebreakerRule[] = [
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

  protected readonly availableRules = computed(() =>
    this.allRules.filter((rule) => !this.tiebreakers().includes(rule)),
  );

  protected readonly availableRuleOptions = computed<SelectOption<TiebreakerRule>[]>(() =>
    this.availableRules().map((rule) => ({ value: rule, label: this.t().tiebreaker[rule] })),
  );

  protected readonly statusOptions = computed<SelectOption<TournamentStatus>[]>(() => {
    const labels = this.t().tournamentStatus;
    return [
      { value: 'Draft', label: labels.Draft },
      { value: 'InProgress', label: labels.InProgress },
      { value: 'Completed', label: labels.Completed },
      { value: 'Archived', label: labels.Archived },
    ];
  });

  protected readonly formatOptions = computed<SelectOption<TournamentFormat>[]>(() => {
    const labels = this.t().format;
    return [
      { value: 'League', label: labels.League },
      { value: 'GroupsThenKnockout', label: labels.GroupsThenKnockout },
      { value: 'GroupsOnly', label: labels.GroupsOnly },
      { value: 'KnockoutOnly', label: labels.KnockoutOnly },
    ];
  });

  groupOptions(groups: Group[]): SelectOption<number | null>[] {
    return [
      { value: null, label: this.t().common.unassigned },
      ...groups.map((group) => ({ value: group.id as number | null, label: group.name })),
    ];
  }

  protected readonly playerRegistrationOptions = computed<SelectOption<'Names' | 'Numbers' | 'NamesAndNumbers'>[]>(() => [
    { value: 'Names', label: this.t().setup.playerRegistrationNames },
    { value: 'Numbers', label: this.t().setup.playerRegistrationNumbers },
    { value: 'NamesAndNumbers', label: this.t().setup.playerRegistrationBoth },
  ]);

  protected ruleToAdd: TiebreakerRule | null = null;
  private pendingCopy = new Map<number, number>();
  private pendingGroup: { name: string; sortOrder: number } | null = null;
  private pendingMatch: { round: number | undefined; body: Parameters<ApiService['saveMatch']>[2] } | null = null;
  protected newGroupName = '';
  protected newTeamName = '';
  protected newTeamShort = '';
  protected newTeamGroupId: number | null = null;
  protected playerDrafts: Record<number, string> = {};
  protected playerNumberDrafts: Record<number, string> = {};
  protected generateGroups = true;
  protected generateKnockout = true;
  protected replaceExisting = false;
  protected byeTeamIds: (number | null)[] = [];
  protected teamsSittingOut: number | null = null;
  protected firstHomeTeamId: number | null = null;
  protected readonly fixtureView = signal<FixtureView>('rounds');

  protected settings: SaveTournamentRequest = {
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

  protected readonly settingsLoaded = signal(false);

  async ngOnInit(): Promise<void> {
    this.settingsLoaded.set(false);
    await this.store.load(this.slug(), true);
    const data = this.detail();
    if (!data) {
      return;
    }

    this.byeTeamIds = this.byeRounds(data).map(() => null);
    this.firstHomeTeamId = data.tournament.firstHomeTeamId;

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
    this.generatorSnapshot = this.generationState();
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
    if (this.settingsConflict()) { this.message.set('Resolve the tournament settings conflict before saving.'); return; }
    const data = this.detail();
    if (!data) {
      return;
    }

    this.busy.set(true);
    this.message.set(null);

    try {
      await this.saveSettingsRequest(data.tournament.id);
      try { await this.store.reload(); }
      catch { this.message.set('Tournament settings were saved. Reload failed; your drafts are preserved. Reload before saving settings again.'); return; }
      this.message.set(this.t().common.saved);
    } catch (failure) {
      await this.saveFailure(failure);
    } finally {
      this.busy.set(false);
    }
  }

  formatRules(command: string, value?: string): void {
    this.formatEditor('rules', command, value);
  }

  formatParking(command: string, value?: string): void {
    this.formatEditor('parking', command, value);
  }

  private formatEditor(kind: RichTextEditor, command: string, value?: string): void {
    const selection = window.getSelection();
    const savedSelection = this.editorSelection(kind);
    if (savedSelection && selection) {
      selection.removeAllRanges();
      selection.addRange(savedSelection);
    }
    this.editor(kind)?.focus();
    document.execCommand(command, false, value);
    this.saveEditorSelection(kind);
    this.updateEditor(kind);
  }

  insertRulesImageFromUrl(): void {
    this.insertImageFromUrl('rules');
  }

  insertParkingImageFromUrl(): void {
    this.insertImageFromUrl('parking');
  }

  private insertImageFromUrl(kind: RichTextEditor): void {
    const value = window.prompt(this.t().setup.rulesImageUrlPrompt)?.trim();
    if (!value) {
      return;
    }

    try {
      const url = new URL(value);
      if (url.protocol !== 'https:') {
        throw new Error('Invalid image protocol');
      }

      const alt = window.prompt(this.t().setup.rulesImageAltPrompt);
      if (alt !== null) {
        this.insertImage(kind, url.href, alt.trim());
      }
    } catch {
      this.message.set(this.t().setup.rulesImageInvalidUrl);
    }
  }

  async uploadRulesImage(event: Event): Promise<void> {
    await this.uploadEditorImage(event, 'rules');
  }

  async uploadParkingImage(event: Event): Promise<void> {
    await this.uploadEditorImage(event, 'parking');
  }

  private async uploadEditorImage(event: Event, kind: RichTextEditor): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) {
      return;
    }

    await this.uploadImageFile(file, kind, true);
    input.value = '';
  }

  async pasteRulesImage(event: ClipboardEvent): Promise<void> {
    await this.pasteEditorImage(event, 'rules');
  }

  async pasteParkingImage(event: ClipboardEvent): Promise<void> {
    await this.pasteEditorImage(event, 'parking');
  }

  private async pasteEditorImage(event: ClipboardEvent, kind: RichTextEditor): Promise<void> {
    const clipboard = event.clipboardData;
    const imageItem = Array.from(clipboard?.items ?? [])
      .find((item) => item.kind === 'file' && item.type.startsWith('image/'));
    const file = imageItem?.getAsFile()
      ?? Array.from(clipboard?.files ?? []).find((candidate) => candidate.type.startsWith('image/'));
    if (!file) {
      const html = clipboard?.getData('text/html');
      if (html) {
        event.preventDefault();
        document.execCommand('insertHTML', false, sanitizeRichHtml(html));
        this.updateEditor(kind);
      }
      return;
    }

    event.preventDefault();
    this.saveEditorSelection(kind);
    await this.uploadImageFile(file, kind, false);
  }

  private async uploadImageFile(file: File, kind: RichTextEditor, promptForAlt: boolean): Promise<void> {
    this.uploadingRuleImage.set(true);
    this.message.set(null);
    try {
      const result = await firstValueFrom(this.api.uploadRulesImage(file));
      const defaultAlt = file.name.replace(/\.[^.]+$/, '')
        || (kind === 'parking' ? this.t().setup.parking : this.t().setup.rulesContent);
      const alt = promptForAlt
        ? window.prompt(this.t().setup.rulesImageAltPrompt, defaultAlt)
        : defaultAlt;
      if (alt !== null && !this.insertImage(kind, result.url, alt.trim())) {
        this.message.set(this.t().setup.rulesImageUploadFailed);
      }
    } catch {
      this.message.set(this.t().setup.rulesImageUploadFailed);
    } finally {
      this.uploadingRuleImage.set(false);
    }
  }

  async dropRichContent(event: DragEvent, kind: RichTextEditor): Promise<void> {
    event.preventDefault();
    const transfer = event.dataTransfer;
    if (!transfer) return;
    const image = Array.from(transfer.files).find((file) => file.type.startsWith('image/'));
    if (image) {
      this.saveEditorSelection(kind);
      await this.uploadImageFile(image, kind, false);
      return;
    }
    this.editor(kind)?.focus();
    const html = transfer.getData('text/html');
    document.execCommand(html ? 'insertHTML' : 'insertText', false,
      html ? sanitizeRichHtml(html) : transfer.getData('text/plain'));
    this.updateEditor(kind);
  }

  private insertImage(kind: RichTextEditor, source: string, alt: string): boolean {
    const editor = this.editor(kind);
    const selection = window.getSelection();
    if (!editor || !selection) {
      return false;
    }

    const savedSelection = this.editorSelection(kind);
    if (savedSelection && editor.contains(savedSelection.commonAncestorContainer)) {
      selection.removeAllRanges();
      selection.addRange(savedSelection);
    } else {
      const end = document.createRange();
      end.selectNodeContents(editor);
      end.collapse(false);
      selection.removeAllRanges();
      selection.addRange(end);
    }

    editor.focus();
    const inserted = document.execCommand('insertImage', false, source);
    if (!inserted) {
      const image = document.createElement('img');
      image.src = source;
      editor.append(image);
    }

    const image = [...editor.querySelectorAll('img')]
      .reverse()
      .find((candidate) => candidate.src === source);
    if (image) {
      image.alt = alt;
      image.loading = 'lazy';
      this.setSelectedImage(kind, image);
    }

    this.saveEditorSelection(kind);
    this.updateEditor(kind);
    return true;
  }

  selectEditorImage(event: MouseEvent, kind: RichTextEditor): void {
    const image = event.target instanceof HTMLImageElement ? event.target : null;
    this.setSelectedImage(kind, image);
  }

  resizeSelectedImage(kind: RichTextEditor, size: RichTextImageSize): void {
    const editor = this.editor(kind);
    const image = this.selectedImage(kind);
    if (!editor || !image || !editor.contains(image)) {
      this.setSelectedImage(kind, null);
      return;
    }

    image.classList.remove('rte-image-small', 'rte-image-medium', 'rte-image-large', 'rte-image-full');
    image.classList.add(`rte-image-${size}`);
    this.updateEditor(kind);
  }

  saveRulesSelection(): void {
    this.saveEditorSelection('rules');
  }

  saveParkingSelection(): void {
    this.saveEditorSelection('parking');
  }

  private saveEditorSelection(kind: RichTextEditor): void {
    const selection = window.getSelection();
    const editor = this.editor(kind);
    if (!selection || !editor || selection.rangeCount === 0) {
      return;
    }

    const range = selection.getRangeAt(0);
    if (editor.contains(range.commonAncestorContainer)) {
      this.setEditorSelection(kind, range.cloneRange());
    }
  }

  updateRules(event: Event): void {
    this.settings.rules = this.serializedEditorHtml(event.target as HTMLElement);
  }

  updateParking(event: Event): void {
    this.settings.parking = this.serializedEditorHtml(event.target as HTMLElement);
  }

  private editor(kind: RichTextEditor): HTMLElement | undefined {
    return kind === 'rules' ? this.rulesContent?.nativeElement : this.parkingContent?.nativeElement;
  }

  private editorSelection(kind: RichTextEditor): Range | null {
    return kind === 'rules' ? this.rulesSelection : this.parkingSelection;
  }

  private selectedImage(kind: RichTextEditor): HTMLImageElement | null {
    return kind === 'rules' ? this.selectedRulesImage() : this.selectedParkingImage();
  }

  private setSelectedImage(kind: RichTextEditor, image: HTMLImageElement | null): void {
    const current = this.selectedImage(kind);
    if (current !== image) {
      current?.classList.remove('is-selected');
    }
    image?.classList.add('is-selected');

    if (kind === 'rules') {
      this.selectedRulesImage.set(image);
    } else {
      this.selectedParkingImage.set(image);
    }
  }

  private setEditorSelection(kind: RichTextEditor, selection: Range | null): void {
    if (kind === 'rules') {
      this.rulesSelection = selection;
    } else {
      this.parkingSelection = selection;
    }
  }

  private updateEditor(kind: RichTextEditor): void {
    const editor = this.editor(kind);
    if (editor) {
      if (kind === 'rules') {
        this.settings.rules = this.serializedEditorHtml(editor);
      } else {
        this.settings.parking = this.serializedEditorHtml(editor);
      }
    }
  }

  private serializedEditorHtml(editor: HTMLElement): string {
    const copy = editor.cloneNode(true) as HTMLElement;
    copy.querySelectorAll('.is-selected').forEach((element) => element.classList.remove('is-selected'));
    return sanitizeRichHtml(copy.innerHTML);
  }

  matchTime(match: Match): string {
    return localDateTime(match.kickoffUtc).slice(11, 16);
  }

  teamOptions(teams: Team[], excludedTeamId: number | null): SelectOption<number | null>[] {
    return teams
      .filter((team) => team.id !== excludedTeamId)
      .map((team) => ({ value: team.id, label: team.name }));
  }

  setMatchTime(match: Match, time: string): void {
    if (!time) {
      match.kickoffUtc = null;
      return;
    }

    const date = localDateTime(match.kickoffUtc || this.settings.tournamentDateUtc || new Date().toISOString()).slice(0, 10);
    match.kickoffUtc = utcDateTime(`${date}T${time}`);
  }

  protected hasScheduleChanges(match: Match): boolean {
    return this.matchDrafts.dirty(match.id);
  }

  protected hasUnsavedSettingsChanges(): boolean {
    return this.settingsSnapshot !== null && this.settingsSnapshot !== this.settingsState();
  }

  protected hasUnsavedChanges(): boolean {
    this.detail(); // Reconcile before rendering dirty/conflict indicators, even when settings are dirty.
    return this.hasUnsavedSettingsChanges() || this.hasUnsavedScheduleChanges() || this.teamDrafts.dirty()
      || (this.generatorSnapshot !== null && this.generatorSnapshot !== this.generationState())
      || !!(this.newGroupName || this.newTeamName || this.newTeamShort || this.newTeamGroupId !== null || Object.values(this.playerDrafts).some(Boolean) || Object.values(this.playerNumberDrafts).some(Boolean));
  }

  protected fixturesNeedReview(): boolean {
    if (this.structuralFixtureChange()) return true;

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

  protected moveMatchOrder(match: Match, offset: number): void {
    if (this.isFirstHomeMatch(match)) {
      return;
    }

    const ordered = this.orderedRoundMatches(match);
    const index = ordered.findIndex((candidate) => candidate.id === match.id);
    const nextIndex = Math.min(Math.max(index + offset, 0), ordered.length - 1);
    if (index === -1 || index === nextIndex || this.isCrossingFirstHomeMatch(ordered, index, nextIndex)) {
      return;
    }

    const [moved] = ordered.splice(index, 1);
    ordered.splice(nextIndex, 0, moved);
    ordered.forEach((candidate, position) => {
      candidate.sortOrder = position;
    });
  }

  protected canMoveMatchOrder(match: Match, offset: number): boolean {
    if (this.isFirstHomeMatch(match)) {
      return false;
    }

    const ordered = this.orderedRoundMatches(match);
    const index = ordered.findIndex((candidate) => candidate.id === match.id);
    const nextIndex = index + offset;
    return index !== -1
      && nextIndex >= 0
      && nextIndex < ordered.length
      && !this.isCrossingFirstHomeMatch(ordered, index, nextIndex);
  }

  private isFirstHomeMatch(match: Match): boolean {
    return this.firstHomeTeamId !== null
      && match.stage === 'Group'
      && match.round === 1
      && match.homeTeamId === this.firstHomeTeamId;
  }

  private isCrossingFirstHomeMatch(ordered: Match[], currentIndex: number, nextIndex: number): boolean {
    return ordered.slice(Math.min(currentIndex, nextIndex), Math.max(currentIndex, nextIndex) + 1)
      .some((candidate) => candidate !== ordered[currentIndex] && this.isFirstHomeMatch(candidate));
  }

  private orderedRoundMatches(match: Match): Match[] {
    const data = this.detail();
    if (!data) {
      return [];
    }

    const roundMatches = data.matches.filter((candidate) => candidate.stage === match.stage && candidate.round === match.round && candidate.groupId === match.groupId);
    return [...roundMatches].sort((left, right) => {
      const leftOrder = left.sortOrder ?? 0;
      const rightOrder = right.sortOrder ?? 0;
      return leftOrder - rightOrder || left.id - right.id;
    });
  }

  protected hasUnsavedScheduleChanges(): boolean {
    return this.detail()?.matches.some((match) => this.hasScheduleChanges(match)) ?? false;
  }

  async saveSchedule(match: Match): Promise<void> {
    if (this.matchDrafts.conflicts().some(c => c.id === match.id)) { this.message.set('Resolve this match conflict before saving.'); return; }
    const data = this.detail();
    if (!data) {
      return;
    }

    this.busy.set(true);
    try {
      const submitted = structuredClone(match);
      const saved = await this.saveScheduleRequest(data.tournament.id, submitted);
      this.matchDrafts.saved(saved.id, submitted, saved);
      this.store.patchMatch(saved);
      this.structuralFixtureChange.set(false);
      this.message.set(this.t().common.saved);
    } catch (failure) {
      await this.saveFailure(failure);
    } finally {
      this.busy.set(false);
    }
  }

  protected async saveAllSchedules(): Promise<boolean> {
    if (this.matchDrafts.conflicts().length) { this.message.set("Resolve match conflicts before saving."); return false; }
    const data = this.detail();
    if (!data) return false;

    const changedMatches = data.matches.filter((match) => this.hasScheduleChanges(match));
    if (!changedMatches.length) return true;

    this.busy.set(true);
    try {
      const submitted = structuredClone(changedMatches);
      const savedMatches = await firstValueFrom(this.api.saveMatches(data.tournament.id, submitted));
      for (const saved of savedMatches) {
        this.matchDrafts.saved(saved.id, submitted.find(m => m.id === saved.id)!, saved);
        this.store.patchMatch(saved);
      }
      this.structuralFixtureChange.set(false);
      this.message.set(this.t().common.saved);
      return true;
    } catch (failure) {
      await this.saveFailure(failure);
      return false;
    } finally {
      this.busy.set(false);
    }
  }

  private saveScheduleRequest(tournamentId: number, match: Match) {
    return firstValueFrom(this.api.saveMatch(tournamentId, match.id, {
      revision: match.revision,
      groupId: match.groupId,
      stage: match.stage,
      round: match.round,
      sortOrder: match.sortOrder,
      homeTeamId: match.homeTeamId,
      awayTeamId: match.awayTeamId,
      homePlaceholder: match.homeTeamId === null ? match.homeTeamName : null,
      awayPlaceholder: match.awayTeamId === null ? match.awayTeamName : null,
      kickoffUtc: match.kickoffUtc,
      pitchNumber: match.pitchNumber,
      venue: match.venue,
    }));
  }

  private async saveSettingsRequest(tournamentId: number) {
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
    if (this.hasUnsavedChanges()) {
      return new Promise<boolean>((resolve) => this.leaveConfirmation.set({ resolve }));
    }
    if (this.fixturesNeedReview()) {
      return new Promise<boolean>((resolve) => this.fixtureReviewConfirmation.set({ resolve }));
    }
    return true;
  }

  protected resolveFixtureReview(canLeave: boolean): void {
    const confirmation = this.fixtureReviewConfirmation();
    this.fixtureReviewConfirmation.set(null);
    confirmation?.resolve(canLeave);
  }

  protected reviewFixturesBeforeLeaving(): void {
    this.activeTab.set('fixtures');
    this.resolveFixtureReview(false);
  }

  protected resolveLeave(canLeave: boolean): void {
    const confirmation = this.leaveConfirmation();
    this.leaveConfirmation.set(null);
    confirmation?.resolve(canLeave);
  }

  protected async saveAllAndLeave(): Promise<void> {
    if (await this.saveAllChanges()) this.resolveLeave(true);
  }

  private async saveAllChanges(): Promise<boolean> {
    // Navigation never implies a universal save of creation, roster or account drafts.
    if (this.hasUnsavedSettingsChanges()) await this.saveSettings();
    if (this.hasUnsavedSettingsChanges()) return false;
    if (!(await this.saveAllSchedules())) return false;
    return !this.hasUnsavedChanges();
  }

  @HostListener('window:beforeunload', ['$event'])
  protected warnAboutUnsavedChanges(event: BeforeUnloadEvent): void {
    if (!this.hasUnsavedChanges() && !this.fixturesNeedReview()) return;
    event.preventDefault();
    event.returnValue = '';
  }

  private async structuralCommand(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true); this.message.set(null);
    try { await action(); }
    catch (failure) { await this.saveFailure(failure); }
    finally { this.busy.set(false); }
  }

  async addGroup(): Promise<void> {
    await this.structuralCommand(async () => {
      const data = this.detail();
      if (!data || !this.newGroupName.trim()) {
        return;
      }

      const name = this.newGroupName.trim();
      if (this.pendingGroup?.name !== name) this.pendingGroup = { name, sortOrder: data.groups.length };
      await firstValueFrom(this.api.createGroup(data.tournament.id, name, this.pendingGroup!.sortOrder));
      this.pendingGroup = null;
      this.newGroupName = '';
      await this.store.reload();


    });
  }

  async removeGroup(groupId: number): Promise<void> {
    await this.structuralCommand(async () => {
      const data = this.detail();
      if (!data) {
        return;
      }

      await firstValueFrom(this.api.deleteGroup(data.tournament.id, groupId));
      await this.store.reload();


    });
  }

  confirmRemoveGroup(groupId: number, groupName: string): void {
    this.requestConfirmation(groupName, () => this.removeGroup(groupId));
  }

  async addTeam(): Promise<void> {
    await this.structuralCommand(async () => {
      const data = this.detail();
      if (!data || !this.newTeamName.trim()) {
        return;
      }

      await firstValueFrom(
        this.api.saveTeam(data.tournament.id, null, {
          name: this.newTeamName.trim(),
          shortName: this.newTeamShort.trim() || null,
          groupId: this.newTeamGroupId,
        }),
      );

      this.newTeamName = '';
      this.newTeamShort = '';
    this.newTeamGroupId = null;
      this.structuralFixtureChange.set(true);
      await this.store.reload();


    });
  }

  async assignGroup(
    teamId: number,
    groupId: number | null,
  ): Promise<void> {
    await this.structuralCommand(async () => {
      const data = this.detail();
      if (!data) {
        return;
      }

      await firstValueFrom(this.api.assignTeamGroup(data.tournament.id, teamId, groupId));
      this.structuralFixtureChange.set(true);
      await this.store.reload();


    });
  }

  editTeam(teamId: number): void {
    this.editingTeamId.set(teamId);
  }

  async cancelTeamEdit(): Promise<void> {
    const id = this.editingTeamId();
    if (id !== null) this.teamDrafts.resolve(id, false);
    this.editingTeamId.set(null);
    this.draftRefresh.update(v => v + 1);
  }

  async saveTeam(team: Team): Promise<void> {
    if (this.teamDrafts.conflicts().some(c => c.id === team.id)) { this.message.set('Resolve this team conflict before saving.'); return; }
    const data = this.detail();
    const name = team.name.trim();
    if (!data || !name) {
      return;
    }

    team.name = name;
    team.shortName = team.shortName?.trim() || null;

    try {
      const submitted = structuredClone(team);
      const saved = await firstValueFrom(this.api.saveTeam(data.tournament.id, team.id, submitted));
      this.teamDrafts.saved(team.id, submitted, { ...team, ...saved });
      await this.store.reload();
      this.editingTeamId.set(null);
      this.message.set(this.t().common.saved);
    } catch (failure) {
      await this.saveFailure(failure);
    }
  }

  async removeTeam(teamId: number): Promise<void> {
    await this.structuralCommand(async () => {
      const data = this.detail();
      if (!data) {
        return;
      }

      try {
        await firstValueFrom(this.api.deleteTeam(data.tournament.id, teamId));
        this.structuralFixtureChange.set(true);
        await this.store.reload();
      } catch (failure) {
        const serverMessage = (failure as { error?: { message?: string } })?.error?.message;
        this.message.set(serverMessage ?? this.t().setup.removeTeamBlocked);
      }


    });
  }

  confirmRemoveTeam(teamId: number, teamName: string): void {
    this.requestConfirmation(teamName, () => this.removeTeam(teamId));
  }

  async addPlayer(teamId: number): Promise<void> {
    await this.structuralCommand(async () => {
      const mode = this.detail()?.tournament.playerRegistrationMode ?? 'NamesAndNumbers';
      const name = (this.playerDrafts[teamId] ?? '').trim();
      const numberText = (this.playerNumberDrafts[teamId] ?? '').trim();
      const shirtNumber = numberText ? Number(numberText) : null;
      if ((mode !== 'Numbers' && !name) || (mode !== 'Names' && (!Number.isInteger(shirtNumber) || shirtNumber! < 0))) {
        return;
      }

      await firstValueFrom(this.api.savePlayer(null, {
        teamId,
        name: mode === 'Numbers' ? '' : name,
        shirtNumber: mode === 'Names' ? null : shirtNumber,
      }));
      this.playerDrafts[teamId] = '';
      this.playerNumberDrafts[teamId] = '';
      await this.store.reload();


    });
  }

  async removePlayer(playerId: number): Promise<void> {
    await this.structuralCommand(async () => {
      await firstValueFrom(this.api.deletePlayer(playerId));
      await this.store.reload();


    });
  }

  confirmRemovePlayer(playerId: number, playerName: string): void {
    this.requestConfirmation(playerName, () => this.removePlayer(playerId));
  }

  async generate(replacementConfirmed = false): Promise<void> {
    this.replaceFixturesConfirmation.set(false);
    const data = this.detail();
    if (!data) {
      return;
    }

    if (this.hasUnsavedScheduleChanges()) {
      this.fixtureMessage.set(this.t().setup.saveBeforeGenerate);
      return;
    }
    if (this.generateGroups && data.teams.length >= 2 && !this.validSitOutCount(data.teams.length)) {
      this.fixtureMessage.set(this.t().setup.invalidTeamsSittingOut);
      return;
    }
    if (this.replaceExisting && data.matches.length && !replacementConfirmed) {
      this.replaceFixturesConfirmation.set(true);
      return;
    }

    this.busy.set(true);
    this.fixtureMessage.set(null);

    try {
      if (this.hasUnsavedSettingsChanges()) {
        await this.saveSettingsRequest(data.tournament.id);
      }
      const result = await firstValueFrom(
        this.api.generateFixtures(
          data.tournament.id,
          this.generateGroups,
          this.generateKnockout,
          this.replaceExisting,
          this.selectedSitOutCount(data.teams.length) === 1 && this.byeRounds(data).length ? this.byeTeamIds : null,
          this.firstHomeTeamId,
          this.selectedSitOutCount(data.teams.length),
        ),
      );
      await this.store.reload();
      this.structuralFixtureChange.set(false);
      this.replaceExisting = false;
      this.generatorSnapshot = this.generationState();
      this.fixtureMessage.set(
        this.i18n.format(this.t().setup.generated, { count: result.generated }),
      );
    } catch (failure) {
      const serverMessage = (failure as { error?: { message?: string } })?.error?.message;
      this.fixtureMessage.set(serverMessage ?? this.t().setup.generateBlocked);
    } finally {
      this.busy.set(false);
    }
  }

  byeRounds(data: TournamentDetail): number[] {
    if (data.tournament.format === 'League' || data.groups.length === 0) {
      return data.teams.length % 2 === 1 ? Array.from({ length: data.teams.length }, (_, index) => index + 1) : [];
    }

    return [];
  }

  selectedSitOutCount(teamCount: number): number {
    const natural = teamCount % 2;
    return this.teamsSittingOut !== null && this.validSitOutCount(teamCount)
      ? this.teamsSittingOut
      : natural;
  }

  validSitOutCount(teamCount: number): boolean {
    return this.teamsSittingOut === null ||
      (Number.isInteger(this.teamsSittingOut) && this.teamsSittingOut >= 0 && this.teamsSittingOut <= teamCount - 2);
  }

  byeTeamOptions(teams: Team[], roundMatches: Match[]): SelectOption<number | null>[] {
    const playingTeamIds = new Set(
      roundMatches.flatMap((match) => [match.homeTeamId, match.awayTeamId].filter((teamId): teamId is number => teamId !== null)),
    );

    return [
      { value: null, label: this.t().setup.autoBye },
      ...teams
        .filter((team) => !playingTeamIds.has(team.id))
        .map((team) => ({ value: team.id, label: team.name })),
    ];
  }

  firstHomeTeamOptions(teams: Team[]): SelectOption<number | null>[] {
    return [
      { value: null, label: this.t().setup.autoBye },
      ...teams.map((team) => ({ value: team.id, label: team.name })),
    ];
  }

  async addMatch(round?: number): Promise<void> {
    const data = this.detail();
    if (!data) {
      return;
    }

    if (this.busy()) return;
    if (this.pendingMatch && this.pendingMatch.round !== round) { this.message.set('Retry the pending add-match action before adding a different match.'); return; }
    this.busy.set(true);
    try {
      const groupRounds = data.matches
        .filter((match) => match.stage === 'Group')
        .map((match) => match.round);
      const targetRound = round ?? (groupRounds.length ? Math.max(...groupRounds) + 1 : 1);
      const roundMatches = data.matches.filter((match) => match.stage === 'Group' && match.round === targetRound);
      this.pendingMatch ??= { round, body: {
        groupId: null,
        stage: 'Group',
        round: targetRound,
        sortOrder: roundMatches.length,
        homeTeamId: null,
        awayTeamId: null,
        homePlaceholder: null,
        awayPlaceholder: null,
        kickoffUtc: null,
        pitchNumber: null,
        venue: null,
      } };
      await firstValueFrom(this.api.saveMatch(data.tournament.id, null, this.pendingMatch.body));
      this.pendingMatch = null;
      try { await this.store.reload(); }
      catch { this.message.set('Match added successfully. Reload failed; reload to see it.'); }
    } catch (failure) {
      if ((failure as any)?.status >= 400 && (failure as any)?.status < 500) this.pendingMatch = null;
      await this.saveFailure(failure);
    } finally {
      this.busy.set(false);
    }
  }

  async copyRound(round: number): Promise<void> {
    if (this.busy()) return;
    const data = this.detail();
    if (!data) {
      return;
    }

    const sourceMatches = data.matches
      .filter((match) => match.stage === 'Group' && match.round === round)
      .sort((left, right) => left.sortOrder - right.sortOrder || left.id - right.id);
    if (!sourceMatches.length) {
      return;
    }

    const groupRounds = data.matches
      .filter((match) => match.stage === 'Group')
      .map((match) => match.round);
    const targetRound = this.pendingCopy.get(round) ?? Math.max(...groupRounds) + 1;
    this.pendingCopy.set(round, targetRound);

    this.busy.set(true);
    this.fixtureMessage.set(null);
    try {
      await firstValueFrom(this.api.copyRound(data.tournament.id, round, targetRound));
      this.pendingCopy.delete(round);
      try { await this.store.reload(); }
      catch { this.fixtureMessage.set('Round copied successfully. Reload failed; reload to see the saved round.'); return; }
      this.fixtureMessage.set(this.i18n.format(this.t().setup.roundCopied, { round: targetRound }));
    } catch (failure) {
      if ((failure as any)?.status >= 400 && (failure as any)?.status < 500) this.pendingCopy.delete(round);
      this.fixtureMessage.set((failure as any)?.error?.message ?? this.t().common.somethingWentWrong);
    } finally {
      this.busy.set(false);
    }
  }

  scheduleMatches(matches: Match[]): Match[] {
    return [...matches].sort((left, right) => {
      const leftRoundMatch = left.stage === right.stage && left.round === right.round && left.groupId === right.groupId;
      if (leftRoundMatch) {
        return (left.sortOrder ?? 0) - (right.sortOrder ?? 0) || left.id - right.id;
      }

      if (!left.kickoffUtc && right.kickoffUtc) {
        return -1;
      }

      if (left.kickoffUtc && !right.kickoffUtc) {
        return 1;
      }

      if (!left.kickoffUtc && !right.kickoffUtc) {
        return right.id - left.id;
      }

      return left.kickoffUtc!.localeCompare(right.kickoffUtc!);
    });
  }

  roundScheduleMatches(matches: Match[], round: number): Match[] {
    const ordered = this.scheduleMatches(matches);
    if (round !== 1 || this.firstHomeTeamId === null) {
      return ordered;
    }

    return ordered.sort((left, right) => {
      const leftIsFirstHome = left.homeTeamId === this.firstHomeTeamId;
      const rightIsFirstHome = right.homeTeamId === this.firstHomeTeamId;
      return Number(rightIsFirstHome) - Number(leftIsFirstHome);
    });
  }

  scheduleRounds(matches: Match[]): Array<{ key: string; round: number; isGroupRound: boolean; matches: Match[] }> {
    const rounds = new Map<number, Match[]>();
    for (const match of matches) {
      const roundMatches = rounds.get(match.round) ?? [];
      roundMatches.push(match);
      rounds.set(match.round, roundMatches);
    }

    return [...rounds.entries()]
      .sort(([left], [right]) => left - right)
      .map(([round, roundMatches]) => ({
        key: String(round),
        round,
        isGroupRound: roundMatches.some((match) => match.stage === 'Group'),
        matches: roundMatches,
      }));
  }

  async deleteSchedule(match: Match): Promise<void> {
    const data = this.detail();
    if (!data) {
      return;
    }

    this.busy.set(true);
    try {
      await firstValueFrom(this.api.deleteMatch(data.tournament.id, match.id));
      await this.store.reload();
    } finally {
      this.busy.set(false);
    }
  }

  confirmDeleteSchedule(match: Match): void {
    this.requestConfirmation(`${match.homeTeamName} - ${match.awayTeamName}`, () => this.deleteSchedule(match));
  }

  async confirmPendingAction(): Promise<void> {
    const pending = this.pendingConfirmation();
    this.pendingConfirmation.set(null);
    if (pending) {
      await pending.action();
    }
  }

  private requestConfirmation(name: string, action: () => Promise<void> | void): void {
    this.pendingConfirmation.set({
      message: `${this.t().common.confirmDelete}\n\n${name}`,
      action,
    });
  }

  async seedKnockout(): Promise<void> {
    const data = this.detail();
    if (!data) {
      return;
    }

    this.busy.set(true);

    try {
      const result = await firstValueFrom(this.api.seedKnockout(data.tournament.id));
      await this.store.reload();
      this.fixtureMessage.set(this.i18n.format(this.t().setup.seeded, { count: result.seeded }));
    } catch {
      this.fixtureMessage.set(this.t().setup.seedFailed);
    } finally {
      this.busy.set(false);
    }
  }
}
