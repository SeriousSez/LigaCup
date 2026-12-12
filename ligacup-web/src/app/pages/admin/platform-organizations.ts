import { I18nService } from '../../core/i18n/i18n.service';
import { HttpClient } from '@angular/common/http';
import { Component, Input, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { User } from '../../core/models';

interface Organization { id: number; slug: string; name: string; isActive: boolean }

@Component({
  selector: 'app-platform-organizations',
  imports: [FormsModule],
  template: `
    <details class="card" (toggle)="opened($event)"><summary>{{ t().organization.platform }}</summary>
      <fieldset [disabled]="busy()" class="stack">
        @for (org of organizations(); track org.id) {
          <div class="row"><strong>{{ org.name }}</strong><span>{{ org.slug }}</span>
            <button type="button" (click)="activate(org)">{{ org.isActive ? t().organization.deactivate : t().organization.activate }}</button>
          </div>
        }
        <h3>{{ t().organization.createOrganization }}</h3>
        <label>{{ t().common.name }} <input [(ngModel)]="name" maxlength="120" /></label>
        <label>{{ t().organization.slug }} <input [(ngModel)]="slug" maxlength="120" /></label>
        <label>{{ t().organization.initialOwner }}
          <select [(ngModel)]="ownerId"><option [ngValue]="0" disabled>{{ t().organization.selectAccount }}</option>
            @for (account of accounts; track account.id) {
              @if (account.isActive) { <option [ngValue]="account.id">{{ account.username }}</option> }
            }
          </select>
        </label>
        <button type="button" [disabled]="!ownerId || !name.trim() || !slug.trim()" (click)="create()">{{ t().organization.create }}</button>
        @if (error()) { <p role="alert">{{ error() }}</p> }
      </fieldset>
    </details>`,
})
export class PlatformOrganizations {
  @Input({ required: true }) accounts: User[] = [];
  protected readonly t = inject(I18nService).t;
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/api/admin/platform/organizations';
  protected readonly organizations = signal<Organization[]>([]);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected name = '';
  protected slug = '';
  protected ownerId = 0;

  protected async opened(event: Event): Promise<void> {
    if ((event.target as HTMLDetailsElement).open) await this.refresh();
  }
  private async refresh(): Promise<void> {
    try { this.organizations.set(await firstValueFrom(this.http.get<Organization[]>(this.url))); }
    catch { this.error.set(this.t().organization.organizationsFailed); }
  }
  protected async activate(org: Organization): Promise<void> {
    if (org.isActive && !window.confirm(this.t().organization.confirmDeactivate + ' ' + org.name + '?')) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.put(this.url + '/' + org.id + '/active/' + !org.isActive, null));
      await this.refresh();
    } catch { this.error.set(this.t().organization.statusFailed); }
    finally { this.busy.set(false); }
  }
  protected async create(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.post(this.url, { name: this.name, slug: this.slug, ownerUserId: this.ownerId }));
      this.name = this.slug = '';
      this.ownerId = 0;
      await this.refresh();
    } catch { this.error.set(this.t().organization.checkOrganization); }
    finally { this.busy.set(false); }
  }
}
