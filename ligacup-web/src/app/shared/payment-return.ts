import { toSignal } from '@angular/core/rxjs-interop';
import { ConfirmDialog } from './confirm-dialog';
import { Confirmation } from './confirmation';
import { Component, computed, inject, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../core/i18n/i18n.service';
import { guestAccess } from '../core/checkout-access';
import { Accounts } from '../core/accounts';
import { PaymentPanel } from './payment-panel';

@Component({
  imports:[PaymentPanel],
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`@for (item of checkout(); track item.reference) {
    <app-payment-panel [expanded]="true" [reference]="item.reference" [access]="item.access" />
  }`,
})
export class Checkout {
  private readonly params = toSignal(inject(ActivatedRoute).paramMap, {requireSync:true});
  readonly checkout = computed(()=>{
    const reference = this.params().get('reference') ?? '';
    return [{reference, access:guestAccess(reference)}];
  });
}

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
  imports: [PaymentPanel, RouterLink, ConfirmDialog],
  template: `<section>

    @if (saved; as s) {

      <app-payment-panel [expanded]="true" [reference]="s.reference" [access]="s.access"
        [manual]="s.manual" [slug]="s.slug" [returning]="handle" [cancelled]="outcome==='cancel'"/>
    } @else {
      <h1>{{da()?'Betalingsstatus':'Payment status'}}</h1>
      @if(accounts.guestRecovery()){
        <a routerLink="/checkout/recover">{{da()?'Find din gæstetilmelding':'Find your guest registration'}}</a>
      }
      <p role="alert">{{ da() ? 'Åbn betalingen i den oprindelige fane eller fra din konto. Kontakt arrangøren, før du betaler igen.'
        : 'Open the payment in the original tab or from your account. Contact the organizer before paying again.' }}</p>
    <a routerLink="/">{{ da() ? 'Til forsiden' : 'Back to home' }}</a>
    }
  </section>
  <app-confirm-dialog [open]="!!confirm.pending()" [destructive]="true" [title]="da()?'Bekræft':'Confirm'"
    [message]="confirm.pending()?.message||''" [confirmLabel]="da()?'Ja':'Yes'" [cancelLabel]="da()?'Tilbage':'Back'"
    (confirmed)="confirm.finish(true)" (cancelled)="confirm.finish(false)"/>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `section:not(:has(app-payment-panel)){max-width:38rem;margin:clamp(1rem,5vw,4rem) auto;padding:1rem}
    h1{font-size:clamp(1.7rem,5vw,2.4rem);line-height:1.15;color:var(--forest)} p{line-height:1.5}`,
})
export class PaymentReturn {
  readonly accounts = inject(Accounts);
  readonly confirm = inject(Confirmation);
  private readonly i = inject(I18nService);
  private readonly params = inject(ActivatedRoute).snapshot.paramMap;
  readonly handle = this.params.get('handle') ?? '';
  readonly outcome = this.params.get('outcome') ?? '';
  readonly saved = returnContext(this.handle, this.outcome);
  da() { return this.i.language() === 'da'; }
}
