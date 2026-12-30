import { Confirmation } from '../../shared/confirmation';
import { Component, HostListener, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { environment } from '../../../environments/environment';

@Component({
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `<header class="page-head"><h1>{{ t().organization.settings }}</h1></header>
    @if (auth.organization(); as org) {
      <form class="panel" (ngSubmit)="save()"><fieldset class="stack" [disabled]="busy()">
        <p>{{ org.name }} · {{ t().organization[org.role] }}</p>
        <label>{{ t().common.name }}<input required name="name" maxlength="120" [(ngModel)]="draft.name"></label>
        <label>{{ t().organization.description }}<textarea name="description" rows="4" maxlength="2000" [(ngModel)]="draft.description"></textarea></label>
        <label>{{ t().organization.email }}<input type="email" name="email" maxlength="200" [(ngModel)]="draft.contactEmail" aria-describedby="private-contact"></label>
        <small id="private-contact">{{ t().workspace.privateEmail }}</small>
        <div><button class="primary" [attr.aria-busy]="busy()" [disabled]="!dirty() || !draft.name.trim()">{{ t().organization.saveSettings }}</button></div>
        @if (busy()) { <span class="sr-only" role="status">{{ t().workspace.saving }}</span> }
        @if (error()) { <p role="alert">{{ error() }} <button class="outlined" type="button" (click)="reload()">{{ t().editing.reload }}</button></p> }
        @if (saved()) { <p role="status">{{ t().common.saved }}</p> }
      </fieldset></form>
    }`,
})
export class OrganizationSettings {
  private readonly confirmation = inject(Confirmation);
  protected readonly auth = inject(AuthService);
  private readonly http = inject(HttpClient);
  protected readonly t = inject(I18nService).t;
  private baseline = this.values();
  protected draft = { ...this.baseline };
  private revision = this.auth.organization()?.revision;
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly saved = signal(false);
  private values() {
    const org = this.auth.organization();
    return { name: org?.name ?? '', description: org?.description ?? '', contactEmail: org?.contactEmail ?? '' };
  }
  dirty(): boolean { return JSON.stringify(this.draft) !== JSON.stringify(this.baseline); }
  canDeactivate(): boolean | Promise<boolean> { return !this.busy() && (!this.dirty() || this.confirmation.ask(this.t().workspace.discard)); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void { if (this.dirty()) { event.preventDefault(); event.returnValue = ''; } }
  protected async reload(): Promise<void> {
    if (!await this.canDeactivate() || !await this.auth.loadOrganizations()) return;
    this.baseline = this.values(); this.draft = { ...this.baseline }; this.revision = this.auth.organization()?.revision;
    this.error.set('');
  }
  async save(): Promise<void> {
    if (this.busy() || !this.dirty()) return;
    this.busy.set(true); this.saved.set(false); this.error.set('');
    try {
      await firstValueFrom(this.http.put(environment.apiBaseUrl + '/api/admin/organization/settings', { ...this.draft, revision: this.revision }));
      if (!await this.auth.loadOrganizations()) throw new Error();
      this.baseline = this.values(); this.draft = { ...this.baseline }; this.revision = this.auth.organization()?.revision;
      this.saved.set(true);
    } catch { this.error.set(this.t().organization.changeFailed); }
    finally { this.busy.set(false); }
  }
}
