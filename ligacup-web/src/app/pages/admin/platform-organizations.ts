import { Confirmation } from '../../shared/confirmation';
import { SelectField } from '../../shared/select-field';
import { I18nService } from '../../core/i18n/i18n.service';
import { HttpClient } from '@angular/common/http';
import { Component, HostListener, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/auth.service';
import { ApiService } from '../../core/api.service';
import { User } from '../../core/models';

interface Organization { id: number; slug: string; name: string; isActive: boolean }

@Component({
  selector: 'app-platform-organizations',
  imports: [FormsModule, SelectField],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <header class="page-head"><h1>{{ t().workspace.organizations }}</h1></header>
    <section class="panel">
      <fieldset [disabled]="busy()" class="stack">
        @for (org of organizations(); track org.id) {
          <div class="work-row"><strong>{{ org.name }}</strong><span>{{ org.isActive ? t().organization.active : t().organization.inactive }}</span>
            <button class="outlined" [class.danger]="org.isActive" type="button" (click)="activate(org)">{{ org.isActive ? t().organization.deactivate : t().organization.activate }}</button>
          </div>
        }
      </fieldset></section><section class="panel"><fieldset class="stack" [disabled]="busy()"><h2>{{ t().organization.createOrganization }}</h2>
        <label>{{ t().common.name }} <input [(ngModel)]="name" maxlength="120" /></label>
        <label>{{ t().organization.slug }} <input [(ngModel)]="slug" maxlength="120" /></label>
        <label>{{ t().organization.initialOwner }}
          <app-select [label]="t().organization.initialOwner" [options]="ownerOptions()" [placeholder]="t().organization.selectAccount" [(ngModel)]="ownerId" />
        </label>
        <button class="primary" type="button" [disabled]="!ownerId || !name.trim() || !slug.trim()" (click)="create()">{{ t().organization.create }}</button>
        @if (error()) { <p role="alert">{{ error() }}</p> }
      </fieldset>
    </section>`,
})
export class PlatformOrganizations {
  private readonly confirmation = inject(Confirmation);
  protected readonly accounts = signal<User[]>([]);
  protected readonly ownerOptions = computed(() => this.accounts().filter(account => account.isActive).map(account => ({value:account.id,label:account.username})));
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  protected readonly t = inject(I18nService).t;
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/api/admin/platform/organizations';
  protected readonly organizations = signal<Organization[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected name = '';
  protected slug = '';
  protected ownerId = 0;

  canDeactivate(): boolean | Promise<boolean> { return !this.busy() && (!(this.name || this.slug || this.ownerId) || this.confirmation.ask(this.t().workspace.discard)); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void {
    if (this.name || this.slug || this.ownerId) { event.preventDefault(); event.returnValue = ''; }
  }

  async ngOnInit(): Promise<void> {
    await this.refresh();
    try { this.accounts.set(await firstValueFrom(this.api.getUsers())); }
    catch { this.error.set(this.t().organization.organizationsFailed); }
  }
  private async refresh(): Promise<void> {
    try { this.organizations.set(await firstValueFrom(this.http.get<Organization[]>(this.url))); }
    catch { this.error.set(this.t().organization.organizationsFailed); }
  }
  protected async activate(org: Organization): Promise<void> {
    if (this.busy()) return;
    if (org.isActive && !await this.confirmation.ask(this.t().organization.confirmDeactivate + ' ' + org.name + '?')) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.put(this.url + '/' + org.id + '/active/' + !org.isActive, null));
      await this.refresh();
      await this.auth.loadOrganizations();
    } catch { this.error.set(this.t().organization.statusFailed); }
    finally { this.busy.set(false); }
  }
  protected async create(): Promise<void> {
    if (this.busy() || !this.name.trim() || !this.slug.trim() || !this.ownerId) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.post(this.url, { name: this.name, slug: this.slug, ownerUserId: this.ownerId }));
      this.name = this.slug = '';
      this.ownerId = 0;
      await this.refresh();
      await this.auth.loadOrganizations();
    } catch { this.error.set(this.t().organization.checkOrganization); }
    finally { this.busy.set(false); }
  }
}
