import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, OnInit, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { price } from '../core/commercial';
import { I18nService } from '../core/i18n/i18n.service';
import type { Allocation } from '../core/registration';
import { capacityText } from '../core/i18n/capacity';

const states = {
  Outstanding: ['Afventer betaling', 'Awaiting payment'],
  Pending: ['Betaling i gang', 'Payment pending'],
  Authorized: ['Beløb reserveret', 'Payment authorized'],
  Paid: ['Betalt', 'Paid'],
  PartiallyPaid: ['Delvist betalt', 'Partially paid'],
  Cancelled: ['Annulleret', 'Cancelled'],
  Expired: ['Reservation udløbet', 'Reservation expired'],
  Failed: ['Betaling mislykkedes', 'Payment failed'],
  Refunded: ['Refunderet', 'Refunded'],
  RefundPending: ['Afventer refundering', 'Refund pending'],
  PartiallyRefunded: ['Delvist refunderet', 'Partially refunded'],
  Free: ['Gratis deltagelse', 'Free participation'],
  NothingDue: ['Intet at betale nu', 'Nothing due now'],
  ReconciliationRequired: ['Skal kontrolleres', 'Needs review'],
};

interface Balance {
  currency: string; amountMinor: number; dueMinor: number; capturedMinor: number; refundedMinor: number;
}
interface Summary {
  revision: string; state: keyof typeof states; checkout: string | null; expiresUtc: string | null;
  testMode: boolean; provider: string; canAct: boolean; checkoutCurrency: string | null;
  detail: string | null; redirect: string | null; refundFailed: boolean;
  lines: (Balance & { name: string; category: string; allocation: Allocation; quantity: number;
    unitPriceMinor: number; pricingModel: string; entryId: number | null; creditMinor: number })[];
  totals: (Balance & { mobilePayLimited?: boolean; providers: {provider: string; reservationMinutes: number}[] })[];
  receipts: { checkout: string; provider: string; currency: string; refundableMinor: number;
    lines: { entryId: number; refundableMinor: number }[] }[] | null;
}

@Component({
  selector: 'app-payment-panel', imports: [DatePipe],
  templateUrl: './payment-panel.html', styleUrl: './payment-panel.scss',
})
export class PaymentPanel implements OnInit {
  readonly reference = input.required<string>();
  readonly slug = input('');
  readonly manual = input(false);
  readonly access = input('');
  readonly expanded = input(false);
  readonly returning = input('');
  readonly cancelled = input(false);
  readonly i = inject(I18nService);
  private readonly http = inject(HttpClient);
  readonly data = signal<Summary | null>(null);
  readonly busy = signal(false);
  readonly openingMobilePay = signal(false);
  readonly problem = signal(false);
  readonly unavailable = signal(false);
  readonly outcome = signal('Succeed');
  readonly scenarios = [
    ['Succeed','Gennemfør betaling','Complete payment'], ['Authorize','Reservér beløbet','Authorize only'],
    ['Pending','Afvent svar','Keep pending'], ['Fail','Afvis betaling','Fail payment'],
    ['Expire','Lad tiden udløbe','Expire checkout'], ['Uncertain','Afbryd svar','Interrupt response'],
  ];

  ngOnInit() { if (this.expanded()) void this.send(); }
  text(da: string, en: string) { return this.i.language() === 'da' ? da : en; }
  state(s: Summary) { return states[s.state][this.i.language() === 'da' ? 0 : 1]; }
  allocation(status: Allocation) { return capacityText[this.i.language()][status]; }
  money(feeMinor: number, currency: string) { return price({feeMinor, currency}, this.i.locale()); }
  team(id: number) { return this.data()?.lines.find(l => l.entryId === id)?.name; }

  resume(p: Summary) {
    try {
      if (!p.checkout || !p.redirect || !p.testMode || !p.canAct || p.state !== 'Pending') throw new Error();
      const target = new URL(p.redirect);
      if (target.username || target.password) throw new Error();
      if (p.provider === 'vipps') {
        if (!/^https:\/\/pay-mt\.(mobilepay\.dk|mobilepay\.fi|vipps\.no)(?:[/?][^\s\\#]*)?$/.test(p.redirect) ||
            target.port || target.hash || /\s/.test(p.redirect)) throw new Error();
      } else if (p.provider !== 'stripe' || target.origin !== 'https://checkout.stripe.com' ||
          !/^https:\/\/checkout\.stripe\.com(?::443)?\/[cg]\/pay\/cs_test_[a-zA-Z0-9]+(?:[?#]|$)/.test(p.redirect) ||
          !/^\/[cg]\/pay\/cs_test_[a-zA-Z0-9]+$/.test(target.pathname)) throw new Error();
      // Only an opaque handle travels back. Authority stays in this tab.
      sessionStorage.setItem('ligacup.return.' + p.checkout, JSON.stringify({
        reference: this.reference(), access: this.access(), slug: this.slug(), manual: this.manual(),
      }));
      this.openingMobilePay.set(p.provider === 'vipps');
      location.assign(target.href);
    } catch { this.openingMobilePay.set(false); this.problem.set(true); }
  }

  async send(action?: string, extra: Record<string, unknown> = {}) {
    if (this.busy()) return;
    this.busy.set(true);
    this.openingMobilePay.set(action === 'Checkout' && extra['provider'] === 'vipps');
    this.problem.set(false);
    const base = this.slug() ? '/api/admin/payments/' + encodeURIComponent(this.slug()) : '/api/payments';
    const url = environment.apiBaseUrl + base + '/' + encodeURIComponent(this.reference());
    const headers: Record<string,string> = {};
    if (this.access()) headers['X-Checkout-Access'] = this.access();
    const before = this.data();
    if (action) headers['Idempotency-Key'] = crypto.randomUUID();
    try {
      const body = action ? {action, checkout: before?.checkout, revision: before?.revision, ...extra} : {};
      const response = await firstValueFrom(this.http.post<Summary>(url + (action ? '/command' : '/status'), body, {headers}));
      if (!response.testMode) throw new Error();
      this.data.set(response);
      this.openingMobilePay.set(false);
      if (action === 'Checkout' && extra['provider'] === response.provider && response.redirect) this.resume(response);
      this.outcome.set('Succeed');
    } catch (error) {
      this.openingMobilePay.set(false);
      this.data.set(null);
      if (error instanceof HttpErrorResponse && error.status === 404) this.unavailable.set(true);
      else this.problem.set(true);
    } finally { this.busy.set(false); }
  }
}
