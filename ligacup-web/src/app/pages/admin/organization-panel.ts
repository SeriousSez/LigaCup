import { I18nService } from '../../core/i18n/i18n.service';
import { HttpClient } from '@angular/common/http';
import { Component, Input, OnChanges, inject, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService, OrganizationContext, OrganizationRole } from '../../core/auth.service';

interface Member {
  username: string;
  role: OrganizationRole;
  isActive: boolean;
  revision: string | null;
}

@Component({
  selector: 'app-organization-panel',
  imports: [FormsModule],
  template: `
    <details class="card"><summary>{{ t().organization.administration }}</summary>
      <fieldset [disabled]="busy()" class="stack">
        @if (organization.role === 'Owner') {
          <h3>{{ t().organization.settings }}</h3>
          <label>{{ t().common.name }} <input [(ngModel)]="name" maxlength="120" /></label>
          <label>{{ t().organization.email }} <input type="email" [(ngModel)]="email" maxlength="200" /></label>
          <label>{{ t().organization.description }} <textarea [(ngModel)]="description" maxlength="2000"></textarea></label>
          <button type="button" (click)="settings()">{{ t().organization.saveSettings }}</button>
        }
        <h3>{{ t().organization.members }}</h3>
        @for (member of members(); track member.username) {
          <div class="row"><strong>{{ member.username }}</strong>
            @if (editable(member)) {
              <select [attr.aria-label]="t().organization.role" [(ngModel)]="member.role">
                @for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }
              </select>
              <label class="checkbox"><input type="checkbox" [(ngModel)]="member.isActive" /> {{ t().organization.active }}</label>
              <button type="button" (click)="save(member)">{{ t().organization.saveMember }}</button>
            } @else { <span>{{ t().organization[member.role] }} · {{ member.isActive ? t().organization.active : t().organization.inactive }}</span> }
          </div>
        }
        <h3>{{ t().organization.addExisting }}</h3>
        <div class="row">
          <label>{{ t().users.username }} <input [(ngModel)]="addition.username" /></label>
          <label>{{ t().organization.role }} <select [(ngModel)]="addition.role">
            @for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }
          </select></label>
          <button type="button" [disabled]="!addition.username.trim()" (click)="save(addition)">{{ t().organization.addMember }}</button>
        </div>
        <details><summary>{{ t().organization.createStaff }}</summary>
          <label>{{ t().organization.newUsername }} <input [(ngModel)]="staffName" autocomplete="off" /></label>
          <label>{{ t().organization.initialPassword }} <input type="password" [(ngModel)]="staffPassword" autocomplete="new-password" /></label>
          <label>{{ t().organization.role }} <select [(ngModel)]="staffRole">@for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }</select></label>
          <button type="button" (click)="createStaff()">{{ t().organization.createAccount }}</button>
        </details>
        @if (error()) { <p role="alert">{{ error() }}</p> }
      </fieldset>
    </details>`,
})
export class OrganizationPanel implements OnChanges {
  @Input({ required: true }) organization!: OrganizationContext;
  readonly membershipChanged = output<void>();
  protected readonly t = inject(I18nService).t;
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly base = environment.apiBaseUrl + '/api/admin/organization';
  protected readonly members = signal<Member[]>([]);
  protected readonly error = signal('');
  protected readonly busy = signal(false);
  protected staffName = '';
  protected staffPassword = '';
  protected staffRole: OrganizationRole = 'Viewer';
  protected name = '';
  protected email = '';
  protected description = '';
  protected addition: Member = this.newMember();

  private newMember(): Member { return { username: '', role: 'Viewer', isActive: true, revision: null }; }
  protected roles(): OrganizationRole[] {
    return this.organization.role === 'Owner' ? ['Viewer', 'TournamentManager', 'Administrator', 'Owner'] : ['Viewer', 'TournamentManager'];
  }
  protected editable(member: Member): boolean { return this.roles().includes(member.role); }

  ngOnChanges(): void {
    this.staffName = '';
    this.staffPassword = '';
    this.staffRole = 'Viewer';
    this.name = this.organization.name;
    this.email = this.organization.contactEmail ?? '';
    this.description = this.organization.description ?? '';
    this.addition = this.newMember();
    this.members.set([]);
    this.error.set('');
    void this.load();
  }

  private async load(): Promise<void> {
    const id = this.organization.id;
    try {
      const rows = await firstValueFrom(this.http.get<Member[]>(this.base + '/members'));
      if (this.organization.id === id) this.members.set(rows);
    } catch { if (this.organization.id === id) this.error.set(this.t().organization.membersFailed); }
  }

  protected async createStaff(): Promise<void> {
    this.busy.set(true);
    try {
      await firstValueFrom(this.http.post(this.base + '/staff', {
        username: this.staffName, password: this.staffPassword, role: this.staffRole,
      }));
      this.staffName = this.staffPassword = '';
      await this.load();
    } catch { this.error.set(this.t().organization.createFailed); }
    finally { this.busy.set(false); }
  }
  protected async settings(): Promise<void> {
    await this.change('settings', { name: this.name, description: this.description, contactEmail: this.email, revision: this.organization.revision });
  }
  protected async save(member: Member): Promise<void> {
    if (member.role === 'Owner' && !window.confirm(this.t().organization.confirmOwner + ' ' + member.username + '?')) return;
    await this.change('members', { ...member, username: member.username.trim() });
  }
  private async change(path: string, value: unknown): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.put(this.base + '/' + path, value));
      await this.auth.loadOrganizations();
      this.membershipChanged.emit();
    } catch {
      this.error.set(this.t().organization.changeFailed);
      await this.load();
    } finally { this.busy.set(false); }
  }
}
