import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, OnInit, OnDestroy, computed, effect, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { price } from '../core/commercial';
import { I18nService } from '../core/i18n/i18n.service';
import type { Allocation } from '../core/registration';
import { AuthService } from '../core/auth.service';

import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faCircleCheck, faClock, faCreditCard, faLock, faCalendarDays } from '@fortawesome/free-solid-svg-icons';
import { RouterLink } from '@angular/router';
import { RegistrationStatus } from './registration-status';
import { Balance, Choice, Method, PaymentState, Provider, choices, mobileBrand, paymentLabel, timeLeft } from '../core/payment';
import { Accounts } from '../core/accounts';
import { ConditionalFee } from './conditional-fee';
import { Confirmation } from './confirmation';

interface ReceiptDocument {
  reference:string; registration:string; title:string; atUtc:string; refund:boolean; simulation:boolean;
  method:Method|null; currency:string; amountMinor:number; netMinor:number; dueMinor:number; original:string|null;
  additional:boolean; contacts:string[];
  lines:{name:string;category:string;status:Allocation;feeMinor:number;appliedMinor:number}[];
}

interface Summary {
  revision: string; state: PaymentState; checkout: string | null; expiresUtc: string | null;
  title:string; tournamentDateUtc:string|null; slug:string|null; guest:boolean; recoveryEnabled:boolean;
  method:Method|null; serverUtc:string;
  history:{document:ReceiptDocument|null;atUtc:string;refund:boolean;method:Method|null;currency:string;amountMinor:number;simulation:boolean}[];
  testMode: boolean; provider: string; canAct: boolean; checkoutCurrency: string | null;
  detail: string | null; redirect: string | null; refundFailed: boolean;
  lines: (Balance & { name: string; category: string; availability:string|null; allocation: Allocation; quantity: number;
    conditionalFeeMinor: number | null; unitPriceMinor: number; pricingModel: string; entryId: number | null; creditMinor: number })[];
  totals: (Balance & { providers:Provider[] })[];
  receipts: { checkout: string; provider: string; currency: string; refundableMinor: number;
    lines: { entryId: number; refundableMinor: number }[] }[] | null;
}

@Component({
  selector: 'app-payment-panel', imports: [DatePipe,RouterLink,RegistrationStatus,ConditionalFee,FontAwesomeModule],
  templateUrl: './payment-panel.html', changeDetection: ChangeDetectionStrategy.Eager,
 styleUrl: './payment-panel.scss',
})
export class PaymentPanel implements OnInit, OnDestroy {
  readonly reference = input.required<string>();
  readonly slug = input('');
  readonly manual = input(false);
  readonly access = input('');
  readonly expanded = input(false);
  readonly orderOpen = signal(false);
  readonly accounts = inject(Accounts);
  readonly returning = input('');
  readonly cancelled = input(false);
  readonly i = inject(I18nService);
  private readonly http = inject(HttpClient);
  readonly receipt=signal<ReceiptDocument|null>(null);
  printReceipt(){window.print();}
  readonly data = signal<Summary | null>(null);
  readonly busy = signal(false);
  readonly updated = output<void>();
  readonly icons = { faCircleCheck,faClock,faCreditCard,faLock,faCalendarDays };
  readonly brand = mobileBrand;
  readonly redirecting = signal(false);
  readonly selected = signal('');
  readonly methods = computed(()=>choices(this.data()?.totals ?? []));
  readonly current = computed(()=>this.methods().find(m=>m.id===this.selected()) ?? this.methods()[0]);
  readonly hasSubmitted = computed(()=>this.data()?.lines.some(l=>l.allocation==='Submitted'));
  readonly provisional = computed(()=>!this.manual() && this.data()?.lines.some(l=>l.allocation==='Submitted' && l.dueMinor && !l.capturedMinor));
  readonly heldExpiry = computed(()=>this.data()?.lines.some(l=>l.allocation==='Expired'));
  readonly multipleCurrencies = computed(()=>(this.data()?.totals.filter(t=>t.dueMinor).length ?? 0)>1);
  readonly hasDue = computed(()=>this.data()?.totals.some(t=>t.dueMinor));
  readonly hasCaptured = computed(()=>this.data()?.totals.some(t=>t.capturedMinor));
  checkoutAmount(){
    const data=this.data();
    const total=data?.totals.find(t=>t.currency===data.checkoutCurrency);
    return total?this.money(total.dueMinor,total.currency):'';
  }
  readonly held = computed(()=>this.data()?.lines.some(l=>l.allocation==='CheckoutReserved'));
  readonly waiting = computed(()=>this.data()?.lines.some(l=>['Waiting','Offered'].includes(l.allocation)));
  readonly confirmed = computed(()=>this.data()?.lines.every(l=>l.allocation==='Accepted'));
  readonly remaining = signal<number|null>(null);
  readonly timeLeft = timeLeft;
  private refreshTimer?:ReturnType<typeof setTimeout>;
  private countdown?:ReturnType<typeof setInterval>;
  private checks = 0;
  private destroyed = false;
  private readonly confirm = inject(Confirmation);
  readonly problem = signal(false);
  readonly unavailable = signal(false);
  readonly scenarios = [
    ['Authorize','Reservér beløbet','Authorize only'], ['Pending','Afvent svar','Keep pending'],
    ['Fail','Afvis betaling','Fail payment'], ['Expire','Lad tiden udløbe','Expire checkout'],
    ['Uncertain','Afbryd svar','Interrupt response'],
  ];

  ngOnDestroy() { this.stop(); }
  private stop() {
    this.destroyed = true;
    clearTimeout(this.refreshTimer);
    clearInterval(this.countdown);
  }
  private timers(p:Summary) {
    clearInterval(this.countdown);
    this.remaining.set(null);
    if(p.checkout && p.expiresUtc && p.serverUtc){
      const seconds=(Date.parse(p.expiresUtc)-Date.parse(p.serverUtc))/1000;
      const start=performance.now();
      const tick=()=>{
        const left=Math.max(0,Math.ceil(seconds-(performance.now()-start)/1000));
        this.remaining.set(left);
        if(!left){
          clearInterval(this.countdown);
          if(!this.busy() && !this.destroyed) void this.send();
        }
      };
      this.countdown=setInterval(tick,1000);
      tick();
    }
    const check = ['ReconciliationRequired','RefundPending'].includes(p.state) ||
      (!!p.checkout && p.provider!=='simulation' && !p.redirect);
    if(check && this.checks<3 && !this.slug()){
      this.refreshTimer=setTimeout(()=>void this.send(),[5000,10000,20000][this.checks++]);
    }
  }
  methodLabel(method:Method|null){
    return method==='mobilepay'?this.brand.name:method==='card'?this.text('Betalingskort','Debit or credit card'):this.text('Testbetaling','Test payment');
  }
  start(m:Choice) {
    void this.send('Checkout',{provider:m.provider, currency:m.currency,
      ...(m.provider==='simulation'?{simulationMethod:m.method}:{})});
  }
  async refund(checkout:string, entryId?:number, refundMinor?:number) {
    if(await this.confirm.ask(this.text('Bekræft refundering. Holdets plads ændres ikke.','Confirm refund. The team’s place will stay unchanged.')))
      await this.send('Refund',{checkout,entryId,refundMinor});
  }
  private readonly auth = inject(AuthService);
  private readonly identity = this.auth.user()?.username;
  constructor(){
    effect(()=>{
      if(!this.access() && this.identity && this.identity!==this.auth.user()?.username){
        this.stop();
        this.data.set(null);
        this.unavailable.set(true);
      }
    });
  }
  ngOnInit() { if (this.expanded()) void this.send(); }
  text(da: string, en: string) { return this.i.language() === 'da' ? da : en; }
  state(s: Summary) { return paymentLabel(s.state,this.i.language()); }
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
      this.redirecting.set(true);
      location.assign(target.href);
    } catch { this.redirecting.set(false); this.problem.set(true); }
  }

  async send(action?: string, extra: Record<string, unknown> = {}) {
    if (this.busy() || this.destroyed) return;
    clearTimeout(this.refreshTimer);
    if(action) this.checks=0;
    this.busy.set(true);
    this.unavailable.set(false);
    this.redirecting.set(action === 'Checkout' && extra['provider'] !== 'simulation');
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
      if(this.destroyed) return;
      this.data.set(response);
      this.timers(response);
      if(this.slug() && (action || before && before.revision!==response.revision)) this.updated.emit();
      this.redirecting.set(false);
      if (action === 'Checkout' && extra['provider'] === response.provider && response.redirect) this.resume(response);

    } catch (error) {
      if(this.destroyed) return;
      this.redirecting.set(false);
      clearInterval(this.countdown);
      this.data.set(null);
      if (error instanceof HttpErrorResponse && error.status === 404) this.unavailable.set(true);
      else this.problem.set(true);
    } finally { this.busy.set(false); }
  }
}
