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
  simulated: boolean; canAct: boolean; reservationMinutes: number | null; checkoutCurrency: string | null;
  lines: (Balance & { name: string; category: string; allocation: Allocation; quantity: number;
    unitPriceMinor: number; pricingModel: string; entryId: number | null; creditMinor: number })[];
  totals: (Balance & { supported: boolean })[];
  receipts: { checkout: string; currency: string; refundableMinor: number;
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
  readonly i = inject(I18nService);
  private readonly http = inject(HttpClient);
  readonly data = signal<Summary | null>(null);
  readonly busy = signal(false);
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

  async send(action?: string, extra: Record<string, unknown> = {}) {
    if (this.busy()) return;
    this.busy.set(true);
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
      if (!response.simulated) throw new Error();
      this.data.set(response);
      this.outcome.set('Succeed');
    } catch (error) {
      this.data.set(null);
      if (error instanceof HttpErrorResponse && error.status === 404) this.unavailable.set(true);
      else this.problem.set(true);
    } finally { this.busy.set(false); }
  }
}
