import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { price } from '../core/commercial';
import { capacityText } from '../core/i18n/capacity';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'app-conditional-fee',
  template: `
    @if (showCurrent()) { <strong>{{ text().noDue }}</strong> }
    @if (amount(); as fee) { <small>{{ text().potential }}: {{ fee }}</small> }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `:host{display:block;min-width:0;line-height:1.45;overflow-wrap:anywhere}
    small{display:block;color:var(--text-muted);font-size:.9rem}`,
})
export class ConditionalFee {
  private readonly i = inject(I18nService);
  readonly text = computed(() => capacityText[this.i.language()]);
  readonly showCurrent = input(true);
  readonly currency = input.required<string>();
  readonly feeMinor = input.required<number | null>();
  readonly amount = computed(() => {
    const feeMinor = this.feeMinor();
    const currency = this.currency();
    return feeMinor && Number.isSafeInteger(feeMinor) && feeMinor > 0 && ['DKK','EUR','SEK'].includes(currency)
      ? price({feeMinor, currency}, this.i.locale()) : null;
  });
}
