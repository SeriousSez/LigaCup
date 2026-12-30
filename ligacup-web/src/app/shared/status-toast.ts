import { Component, inject, input, output, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'app-status-toast',
  template: `
    <div class="toast">
      <span role="status">{{ message() }}</span>
      <button class="neutral icon-button" type="button" [attr.aria-label]="t().editing.dismissNotice" (click)="dismissed.emit()">×</button>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    .toast { position: fixed; z-index: 18; right: var(--gutter); top: calc(var(--header-h) + .75rem); max-width: min(28rem, calc(100% - 2 * var(--gutter))); display: flex; align-items: center; gap: .75rem; background: var(--surface); color: var(--success); border: 1px solid var(--surface-line); border-inline-start: 4px solid var(--success); box-shadow: var(--shadow); border-radius: var(--control-radius); padding-left: 1rem; }
    button { font-size: 1.2rem; }
  `,
})
export class StatusToast {
  readonly message = input.required<string>();
  readonly dismissed = output<void>();
  protected readonly t = inject(I18nService).t;
}
