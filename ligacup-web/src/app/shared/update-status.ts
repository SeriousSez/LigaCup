import { DatePipe } from '@angular/common';
import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';
import { TournamentStore } from '../core/tournament.store';

@Component({
  selector: 'app-update-status',
  imports: [DatePipe],
  template: `
    @let labels = i.t().updates;
    <span role="status" aria-atomic="true" class="fresh" [class.pending]="store.pending()">{{ labels[store.updateStatus()] }}</span>
    @if (store.pending() && store.lastUpdated(); as at) {
      <span>{{ labels.last }} {{ at | date:'d MMM HH:mm:ss':undefined:i.locale() }}</span>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host {display:flex;flex-wrap:wrap;gap:.2rem .7rem;align-items:center;color:var(--text-muted);font-size:.81rem}
    .fresh {color:var(--success);font-weight:650}
    .fresh::before {content:'';display:inline-block;width:.5rem;height:.5rem;border-radius:50%;background:currentColor;margin-right:.35rem}
    .pending {color:var(--warning)}
  `
})
export class UpdateStatus {
  protected readonly i = inject(I18nService);
  protected readonly store = inject(TournamentStore);
}
