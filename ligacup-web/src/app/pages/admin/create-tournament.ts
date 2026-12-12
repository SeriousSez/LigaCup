import { Confirmation } from '../../shared/confirmation';
import { Component, HostListener, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { localDateTime } from '../../core/date-time';
import { defaultTournamentParking, defaultTournamentRulesWithoutDate } from '../../core/default-rules';
import { SaveTournamentRequest, TournamentFormat } from '../../core/models';
import { SelectField } from '../../shared/select-field';
import { DateTimePicker } from '../../shared/date-time-picker';

@Component({
  imports: [FormsModule, RouterLink, SelectField, DateTimePicker],
  template: `<header class="page-head"><h1>{{ t().workspace.create }}</h1></header>
    <fieldset [disabled]="busy()"><section class="panel stack create" data-guide-target="admin-create">
      <div class="form-grid">
        <label>
          {{ t().common.name }}
          <input [(ngModel)]="draft.name" required maxlength="160" />
        </label>
        <label>
          {{ t().common.tournamentDateTime }}
          <app-date-time-picker [(ngModel)]="draft.tournamentDateUtc" />
        </label>
        <label>
          {{ t().setup.format }}
          <app-select [label]="t().setup.format" data-guide-target="admin-create-format" [options]="formatOptions()" [(ngModel)]="draft.format" />
        </label>
      </div>
      <label>{{ t().setup.location }}<input [(ngModel)]="draft.location" maxlength="160" /></label>
      <label class="checkbox">
        <input type="checkbox" [(ngModel)]="draft.trackPlayers" />
        {{ t().adminHome.trackPlayers }}
      </label>
      <div class="row">
        <button class="primary" data-guide-target="admin-create-submit" type="button" [disabled]="busy()" (click)="create()">
          {{ busy() ? t().workspace.saving : t().workspace.create }}
        </button>
        <a class="work-action" routerLink="/admin/org/tournaments">{{ t().common.cancel }}</a>
      </div>
      @if (dirty()) { <p role="status">{{ t().editing.dirtyCup }}</p> }
      @if (error()) { <p role="alert">{{ error() }}</p> }
    </section></fieldset>`,
})
export class CreateTournament {
  private readonly confirmation = inject(Confirmation);
  protected readonly t = inject(I18nService).t;
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly formatOptions = computed(() => Object.entries(this.t().format).map(([value,label]) => ({ value, label })));
  protected readonly draft = { name: '', location: '', tournamentDateUtc: localDateTime(new Date().toISOString()), format: 'League' as TournamentFormat, trackPlayers: false };
  private initialDraft = JSON.stringify(this.draft);
  protected dirty(): boolean { return this.initialDraft !== JSON.stringify(this.draft); }
  canDeactivate(): boolean | Promise<boolean> { return !this.busy() && (!this.dirty() || this.confirmation.ask(this.t().editing.discardCup)); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void { if (this.dirty()) { event.preventDefault(); event.returnValue = ''; } }
  async create(): Promise<void> {
    if (this.busy()) return;
    if (!this.draft.name.trim()) { this.error.set(this.t().adminHome.nameRequired); return; }
    if (!Number.isFinite(Date.parse(this.draft.tournamentDateUtc))) { this.error.set(this.t().workspace.dateRequired); return; }
    this.busy.set(true);
    this.error.set('');
    const request: SaveTournamentRequest = {
      name: this.draft.name.trim(),
      slug: null,
      description: null,
      rules: defaultTournamentRulesWithoutDate,
      parking: defaultTournamentParking,
      location: this.draft.location,
      season: new Date(this.draft.tournamentDateUtc).getFullYear(),
      tournamentDateUtc: this.draft.tournamentDateUtc,
      format: this.draft.format,
      status: 'Draft',
      pointsForWin: 3,
      pointsForDraw: 1,
      pointsForLoss: 0,
      groupRounds: 1,
      teamsAdvancingPerGroup: 2,
      includeBestThirdPlaced: false,
      hasThirdPlacePlayOff: false,
      trackPlayers: this.draft.trackPlayers,
      playerRegistrationMode: 'NamesAndNumbers',
      trackCards: false,
      periodCount: 1,
      periodDurationMinutes: 10,
      breakDurationMinutes: 0,
      matchIntervalMinutes: 5,
      matchesPerTimeSlot: 4,
      showMatchTimesOnly: true,
      hideMatchAddresses: false,
      trackMatchClock: true,
      allowTimeouts: false,
      useStoppageTime: true,
      tiebreakers: null,
    };

    try {
      const slug = await firstValueFrom(this.api.createTournament(request));
      this.initialDraft = JSON.stringify(this.draft);
      this.busy.set(false);
      await this.router.navigate(['/admin/tournaments', slug]);
    } catch { this.error.set(this.t().adminHome.createFailed); }
    finally { this.busy.set(false); }
  }
}
