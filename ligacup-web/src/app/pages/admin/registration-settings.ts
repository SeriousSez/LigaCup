import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, OnInit, inject, input, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Accounts } from '../../core/accounts';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { Confirmation } from '../../shared/confirmation';

interface Policy { version: number; afterPayment: boolean }
interface Configuration { active: boolean; version: number; reservationMinutes: number; currencies: string[] }
type Provider = 'simulation' | 'stripe' | 'vipps';

@Component({
  selector: 'app-registration-settings',
  imports: [FormsModule],
  templateUrl: './registration-settings.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './registration-settings.scss',
})
export class RegistrationSettings implements OnInit {
  readonly slug = input.required<string>();
  private readonly auth = inject(AuthService);
  private readonly accounts = inject(Accounts);
  private readonly http = inject(HttpClient);
  private readonly confirm = inject(Confirmation);
  private readonly destroy = inject(DestroyRef);
  private readonly i = inject(I18nService);
  readonly organization = this.auth.organization()!;
  readonly policy = signal<Policy | null>(null);
  readonly configs = signal<{provider: Provider; config: Configuration}[]>([]);
  readonly busy = signal(false);
  readonly failed = signal(false);
  readonly saved = signal(false);
  afterPayment = false;

  tr(da: string, en: string) { return this.i.language()==='da' ? da : en; }
  private get policyUrl() {
    return environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(this.slug())+'/confirmation';
  }
  private configUrl(provider: Provider) {
    return environment.apiBaseUrl+'/api/admin/payments/configuration'+(provider==='simulation' ? '' : '/'+provider);
  }
  private current() {
    const org = this.auth.organization();
    return !this.destroy.destroyed && org?.role==='Owner' && org.id===this.organization.id;
  }
  private async read<T>(url: string): Promise<T | null> {
    try { return await firstValueFrom(this.http.get<T>(url)); }
    catch (error) {
      // Disabled environments and unconfigured local sandboxes have no route.
      if (!(error instanceof HttpErrorResponse && error.status===404)) this.failed.set(true);
      return null;
    }
  }
  ngOnInit() { void this.load(); }
  async load() {
    if (!this.current() || this.busy()) return;
    this.busy.set(true);
    this.failed.set(false);
    this.saved.set(false);
    const [policy] = await Promise.all([this.read<Policy>(this.policyUrl), this.loadProviders()]);
    if (!this.current()) return;
    this.policy.set(policy);
    this.afterPayment = policy?.afterPayment ?? false;
    this.busy.set(false);
  }
  private async loadProviders() {
    const config = await this.read<Configuration>(this.configUrl('simulation'));
    if (!config || !this.current()) return this.configs.set([]);
    const rows: {provider: Provider; config: Configuration}[] = [{provider:'simulation',config}];
    await this.accounts.ready;
    if (!this.accounts.staging() && this.current()) {
      const external = await Promise.all((['stripe','vipps'] as const).map(async provider =>
        ({provider, config:await this.read<Configuration>(this.configUrl(provider))})));
      for (const item of external) if (item.config) rows.push({provider:item.provider,config:item.config});
    }
    if (this.current()) this.configs.set(rows);
  }
  async saveConfirmation(policy: Policy) {
    if (!this.current() || this.busy() || this.afterPayment===policy.afterPayment) return;
    this.busy.set(true);
    this.saved.set(false);
    try {
      const result = await firstValueFrom(this.http.post<Policy>(this.policyUrl,
        {version:policy.version, afterPayment:this.afterPayment}));
      if (!this.current()) return;
      this.policy.set(result);
      this.saved.set(true);
    } catch { this.failed.set(true); }
    finally { this.busy.set(false); }
  }
  action(provider: Provider, active: boolean) {
    if (provider==='vipps') return active ? this.tr('Slå MobilePay-test fra','Disable MobilePay test') : this.tr('Aktivér MobilePay-test','Enable MobilePay test');
    if (provider==='stripe') return active ? this.tr('Slå Stripe-test fra','Disable Stripe test') : this.tr('Aktivér Stripe-test','Enable Stripe test');
    return active ? this.tr('Slå simulering fra','Disable simulation') : this.tr('Aktivér simulering','Enable simulation');
  }
  async toggle(provider: Provider, config: Configuration) {
    if (!this.current() || this.busy()) return;
    const message = this.action(provider,config.active)+' · '+this.organization.name+'?';
    if (!await this.confirm.ask(message,false) || !this.current() || this.busy()) return;
    this.busy.set(true);
    try {
      const currencies = config.currencies.length ? config.currencies : ['DKK','EUR','SEK'];
      await firstValueFrom(this.http.post(this.configUrl(provider),{...config,currencies,active:!config.active}));
    } catch { this.failed.set(true); }
    finally {
      if (this.current()) await this.loadProviders();
      this.busy.set(false);
    }
  }
}
