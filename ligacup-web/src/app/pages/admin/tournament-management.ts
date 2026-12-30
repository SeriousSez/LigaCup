import { ActionMenu } from '../../shared/action-menu';
import { SelectField } from '../../shared/select-field';
import { HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentStatus, TournamentSummary } from '../../core/models';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { OrganizationTournaments } from './organization-tournaments';

@Component({
  imports: [DatePipe, FormsModule, RouterLink, ConfirmDialog, SelectField, ActionMenu], providers: [OrganizationTournaments],
  template: `
    <header class="page-head"><h1>{{ t().workspace.tournaments }}</h1>
      @if (auth.canCreateTournament()) { <a class="action primary" routerLink="/admin/org/create">+ {{ t().workspace.create }}</a> }</header>
    <section class="panel">
      <div data-guide-target="workspace-cups" class="filters">
        <label>{{ t().workspace.search }}<input type="search" [(ngModel)]="query"></label>
        <label>{{ t().setup.status }}<app-select [label]="t().setup.status" [options]="stateOptions()" [(ngModel)]="status" /></label>
        <label>{{ t().workspace.sort }}<app-select [label]="t().workspace.sort" [options]="sortOptions()" [(ngModel)]="sort" /></label>
      </div>
      @if (error()) { <p role="alert">{{ error() }}</p> }
      @if (source.result(); as result) {
        @if (result.failed) { <p role="alert">{{ t().organization.listFailed }} <button class="outlined" (click)="source.refresh.next()">{{ t().brand.retry }}</button></p> }
        @else {
          <ul class="cup-list">
            @for (cup of visible(); track cup.id) {
              <li><div><span class="badge">{{ t().tournamentStatus[cup.status] }}</span>
                <h2><a [routerLink]="auth.canEdit() ? ['/admin/tournaments',cup.slug] : ['/admin/org/preview',cup.slug]">{{ cup.name }}</a></h2>
                <div class="cup-meta"><time>{{ cup.tournamentDateUtc | date:'d MMM y, HH:mm':undefined:i18n.locale() }}</time> <span>{{ cup.location }}</span></div>
              </div><div class="numbers">{{ cup.teamCount }} {{ t().common.teams }} · {{ cup.matchCount }} {{ t().common.matches }}</div>
              <div class="actions">@if (auth.canEdit()) { <a class="action secondary" [routerLink]="['/admin/tournaments',cup.slug]">{{ t().workspace.workspace }}</a> }
              <app-action-menu [label]="t().workspace.actions">
              @if(cup.publication === 'Published'){<a [routerLink]="['/',cup.slug]">{{ t().setup.publicPage }} ↗</a>}
              @else{<a [routerLink]="['/admin/org/preview',cup.slug]">{{ t().commercial.preview }}</a>}
                @if (auth.canEdit()) {
                  <a [routerLink]="['/admin/tournaments',cup.slug,'live']">{{ t().workspace.live }}</a>
                  <button class="danger" [disabled]="busy()" (click)="pending.set(cup)">{{ t().adminHome.delete }}</button>
                }
              </app-action-menu></div></li>
            } @empty { <li>{{ result.cups.length ? t().workspace.noResults : t().adminHome.empty }}</li> }
          </ul>
        }
      } @else { <p role="status">{{ t().common.loading }}</p> }
    </section>
    <app-confirm-dialog [open]="!!pending()" [title]="t().adminHome.delete" [message]="t().adminHome.deleteConfirm + ' ' + (pending()?.name ?? '')" [confirmLabel]="t().adminHome.delete" [cancelLabel]="t().common.cancel" (confirmed)="remove()" (cancelled)="pending.set(null)" />
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `.filters { display:grid; grid-template-columns: minmax(0,2fr) repeat(2,minmax(0,1fr)); gap:.8rem; }
    .cup-list { list-style:none; padding:0; margin-bottom:0; } li { display:grid; align-items:center; grid-template-columns:minmax(0,2fr) minmax(5rem,1fr) auto; gap:1rem; border-top:1px solid var(--surface-line); padding:1rem 0; }
    li h2 { margin:.4rem 0; } .numbers,li span { color:var(--text-muted); } .actions { display:flex; flex-wrap:wrap; align-items:center; gap:.3rem .85rem; } .actions a { display:inline-grid; align-items:center; min-height:44px; }
    .cup-meta {display:flex;flex-wrap:wrap;gap:.25rem .8rem;} .actions {justify-content:flex-end;}
    @media(max-width:1150px) {li {grid-template-columns:1fr auto;} .actions {grid-column:1/-1;} }
    @media(max-width:620px) {.filters,li {grid-template-columns:minmax(0,1fr);} }`,
})
export class TournamentManagement {
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly source = inject(OrganizationTournaments);
  private readonly api = inject(ApiService);
  protected readonly query = signal('');
  protected readonly states: TournamentStatus[] = ['Draft','InProgress','Completed','Archived'];
  protected readonly status = signal<TournamentStatus | ''>('');
  protected readonly sorts = ['dateAsc','dateDesc','nameAsc','nameDesc'] as const;
  protected readonly sort = signal<typeof this.sorts[number]>('dateAsc');
  protected readonly stateOptions = computed(() => [{value: '', label:this.t().workspace.allStates},
    ...this.states.map(value => ({value, label:this.t().tournamentStatus[value]}))]);
  protected readonly sortOptions = computed(() => this.sorts.map(value => ({value, label:this.t().workspace[value]})));
  protected readonly pending = signal<TournamentSummary | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly visible = computed(() => {
    const order = this.sort(), locale = this.i18n.locale();
    const query = this.query().trim().toLocaleLowerCase(locale);
    return (this.source.result()?.cups ?? []).filter(c => (!this.status() || c.status === this.status()) && c.name.toLocaleLowerCase(locale).includes(query))
      .sort((a,b) => {
        if (order.startsWith('date')) {
          if (!a.tournamentDateUtc !== !b.tournamentDateUtc) return a.tournamentDateUtc ? -1 : 1;
          const diff = Date.parse(a.tournamentDateUtc ?? '') - Date.parse(b.tournamentDateUtc ?? '');
          if (diff) return order === 'dateAsc' ? diff : -diff;
        }
        return a.name.localeCompare(b.name, locale) * (order === 'nameDesc' ? -1 : 1);
      });
  });
  async remove(): Promise<void> {
    const cup = this.pending(); this.pending.set(null);
    if (!cup || this.busy()) return;
    this.busy.set(true); this.error.set('');
    try { await firstValueFrom(this.api.deleteTournament(cup.id)); this.source.refresh.next(); }
    catch (error) {
      this.error.set(error instanceof HttpErrorResponse && error.error?.message === 'registrationHistory'
        ? (this.i18n.language() === 'da' ? 'Stævnet har holdtilmeldinger. Afpublicér stævnet for at bevare historikken.'
          : 'This tournament has team registrations. Unpublish it to preserve the registration history.')
        : this.t().adminHome.deleteFailed);
    }
    finally { this.busy.set(false); }
  }
}
