import { Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../core/i18n/i18n.service';
import { PaymentPanel } from './payment-panel';

interface ReturnContext { reference: string; access: string; slug: string; manual: boolean }

export function returnContext(handle: string, outcome: string): ReturnContext | null {
  if (!/^[0-9a-f]{32}$/.test(handle) || !['return', 'cancel'].includes(outcome)) return null;
  try {
    const saved = JSON.parse(sessionStorage.getItem('ligacup.return.' + handle) ?? 'null');
    if (!saved || !/^LC-[A-Z2-9]{4}-[A-Z2-9]{4}$/.test(saved.reference) ||
        typeof saved.access !== 'string' || (saved.access && !/^[0-9a-f]{64}$/i.test(saved.access)) ||
        typeof saved.manual !== 'boolean' || typeof saved.slug !== 'string' ||
        (saved.manual ? !/^[a-z0-9-]+$/.test(saved.slug) || saved.access : saved.slug)) return null;
    return saved;
  } catch { return null; }
}

@Component({
  imports: [PaymentPanel, RouterLink],
  template: `<section>
    <h1>{{ da() ? 'Betalingsstatus' : 'Payment status' }}</h1>
    @if (saved; as s) {
      <p>{{ da() ? 'Tilmelding' : 'Registration' }} · {{ s.reference }}</p>
      <app-payment-panel [expanded]="true" [reference]="s.reference" [access]="s.access"
        [manual]="s.manual" [slug]="s.slug" [returning]="handle" [cancelled]="outcome==='cancel'"/>
    } @else {
      <p role="alert">{{ da() ? 'Åbn betalingen i den oprindelige fane eller fra din konto. Kontakt arrangøren, før du betaler igen.'
        : 'Open the payment in the original tab or from your account. Contact the organizer before paying again.' }}</p>
    }
    <a routerLink="/">{{ da() ? 'Til forsiden' : 'Back to home' }}</a>
  </section>`,
  styles: `section{max-width:38rem;margin:clamp(1rem,5vw,4rem) auto;padding:1rem}
    h1{font-size:clamp(1.7rem,5vw,2.4rem);line-height:1.15;color:var(--forest)} p{line-height:1.5}`,
})
export class PaymentReturn {
  private readonly i = inject(I18nService);
  private readonly params = inject(ActivatedRoute).snapshot.paramMap;
  readonly handle = this.params.get('handle') ?? '';
  readonly outcome = this.params.get('outcome') ?? '';
  readonly saved = returnContext(this.handle, this.outcome);
  da() { return this.i.language() === 'da'; }
}
