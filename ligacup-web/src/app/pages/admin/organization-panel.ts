import { validNewPassword } from '../../core/password-policy';
import { Confirmation } from '../../shared/confirmation';
import { SelectField } from '../../shared/select-field';
import { PasswordControl, PasswordInput } from '../../shared/password-input';
import { I18nService } from '../../core/i18n/i18n.service';
import { HttpClient } from '@angular/common/http';
import { Component, HostListener, Input, OnChanges, SimpleChanges, inject, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService, OrganizationContext, OrganizationRole } from '../../core/auth.service';

interface Member {
  username: string;
  firstName?: string;
  lastName?: string;
  email?: string;
  accountActive?: boolean;
  role: OrganizationRole;
  isActive: boolean;
  revision: string | null;
}

@Component({
  selector: 'app-organization-panel',
  imports: [FormsModule, SelectField, PasswordInput, PasswordControl],
  styles: `
    :host {display:block; overflow-wrap:anywhere}
    fieldset, .work-row > * {min-width:0; max-width:100%}
    .staff {display:grid; grid-template-columns:minmax(0,1.35fr) minmax(0,1fr) auto; gap:.75rem}
    .staff small {display:block; color:var(--text-muted)}
    .access-edit {grid-column:1/-1; display:flex; flex-wrap:wrap; gap:1rem; align-items:center}
    .access-edit app-select {max-width:100%}
    .access-edit label {min-height:44px}
    .access-edit input[type=checkbox] {width:24px; height:24px}
    @media(max-width:720px) {.staff {grid-template-columns:1fr; justify-items:start}}
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <header class="page-head"><h1>{{ t().organization.members }}</h1></header>
    <p class="muted">{{ da() ? 'Her styrer du medarbejdernes adgang til organisationen.' : 'Manage staff access to the organization here.' }}</p>
    <section class="panel">
      <fieldset [disabled]="busy()" class="stack">
        @for (member of members(); track member.username) {
          <div class="work-row staff">
            <div><strong>{{ name(member) || member.username }}</strong>
              @if (name(member)) { <small>{{ member.username }}</small> }
              @if (organization.isWebsite) { <small>{{ member.email || (da() ? 'Ingen e-mail' : 'No email') }}</small> }
            </div>
            <div>{{ t().organization[member.role] }}
              <small>{{ da() ? 'Adgang' : 'Access' }} · {{ member.isActive ? t().organization.active : t().organization.inactive }}</small>
              <small>{{ t().workspace.account }} · {{ member.accountActive ? t().organization.active : t().organization.inactive }}</small>
            </div>
            @if (edited(member)) { <small>{{ t().workspace.unsaved }}</small> }
            @if (editable(member)) {
              <button class="outlined" type="button" [attr.aria-label]="t().common.edit + ' · ' + (name(member) || member.username)" [attr.aria-expanded]="editing() === member.username" (click)="editing.set(editing() === member.username ? null : member.username)">{{ t().common.edit }}</button>
            }
            @if (editable(member) && editing() === member.username) {
              <div class="access-edit">
              <app-select [label]="t().organization.role" [options]="roleOptions()" [(ngModel)]="member.role" />
              <label class="checkbox"><input type="checkbox" [(ngModel)]="member.isActive" /> {{ t().organization.active }}</label>
              <button class="primary" type="button" (click)="save(member)">{{ t().organization.saveMember }}</button></div>
            }
          </div>
        }
        </fieldset></section>
        <section class="panel"><fieldset [disabled]="busy()" class="stack"><details><summary>{{ t().organization.addExisting }}</summary>
        <div class="row">
          <label>{{ t().users.username }} <input [(ngModel)]="addition.username" /></label>
          <label>{{ t().organization.role }} <app-select [label]="t().organization.role" [options]="roleOptions()" [(ngModel)]="addition.role" /></label>
          <button class="primary" type="button" [disabled]="!addition.username.trim()" (click)="save(addition)">{{ t().organization.addMember }}</button>
        </div></details>
        </fieldset></section><section class="panel"><fieldset [disabled]="busy()" class="stack"><details><summary>{{ t().organization.createStaff }}</summary>
          <label>{{ t().organization.newUsername }} <input [(ngModel)]="staffName" autocomplete="off" /></label>
          <div class="stack"><label for="staff-password">{{ t().organization.initialPassword }}</label>
            <app-password-input><input id="staff-password" appPassword type="password" [(ngModel)]="staffPassword" autocomplete="new-password" /></app-password-input>
            <small>{{ t().users.passwordHint }}</small></div>
          <label>{{ t().organization.role }} <app-select [label]="t().organization.role" [options]="roleOptions()" [(ngModel)]="staffRole" /></label>
          <button class="primary" type="button" (click)="createStaff()">{{ t().organization.createAccount }}</button>
        </details>
        @if (message()) { <p role="status">{{ message() }}</p> }
        @if (error()) { <p role="alert">{{ error() }}</p><button class="outlined" type="button" (click)="reload()">{{ t().editing.reload }}</button> }
      </fieldset>
    </section>`,
})
export class OrganizationPanel implements OnChanges {
  private readonly confirmation = inject(Confirmation);
  @Input({ required: true }) organization!: OrganizationContext;
  protected readonly message = signal('');
  private readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected da() { return this.i18n.language() === 'da'; }
  protected name(member: Member) { return [member.firstName, member.lastName].filter(Boolean).join(' '); }
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly base = environment.apiBaseUrl + '/api/admin/organization';
  protected readonly editing = signal<string | null>(null);
  protected roleOptions() { return this.roles().map(value => ({value, label:this.t().organization[value]})); }
  protected readonly members = signal<Member[]>([]);
  protected readonly error = signal('');
  protected readonly busy = signal(false);
  protected staffName = '';
  protected staffPassword = '';
  protected staffRole: OrganizationRole = 'Viewer';
  protected addition: Member = this.newMember();

  private newMember(): Member { return { username: '', role: 'Viewer', isActive: true, revision: null }; }
  protected roles(): OrganizationRole[] {
    return this.organization.role === 'Owner' ? ['Viewer', 'TournamentManager', 'Administrator', 'Owner'] : ['Viewer', 'TournamentManager'];
  }
  protected editable(member: Member): boolean { return member.accountActive !== false && this.roles().includes(member.role); }

  private baseline = new Map<string, Member>();
  protected edited(row: Member): boolean {
    const saved = this.baseline.get(row.username);
    return !!saved && (row.role !== saved.role || row.isActive !== saved.isActive);
  }
  dirty(): boolean {
    return !!(this.staffName || this.staffPassword || this.addition.username || this.staffRole !== 'Viewer' || this.addition.role !== 'Viewer' || this.members().some(row => this.edited(row)));
  }
  canDeactivate(): boolean | Promise<boolean> { return !this.busy() && (!this.dirty() || this.confirmation.ask(this.t().editing.discardUsers)); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void { if (this.dirty()) { event.preventDefault(); event.returnValue = ''; } }
  ngOnChanges(changes: SimpleChanges = {}): void {
    const previous = changes['organization']?.previousValue as OrganizationContext | undefined;
    if (previous?.id === this.organization.id && previous.role === this.organization.role) return;
    this.editing.set(null);
    this.baseline.clear();
    this.staffName = '';
    this.staffPassword = '';
    this.staffRole = 'Viewer';
    this.addition = this.newMember();
    this.members.set([]);
    this.message.set('');
    this.error.set('');
    void this.load();
  }

  protected async reload(): Promise<void> {
    if (this.members().some(row => this.edited(row)) && !await this.confirmation.ask(this.t().workspace.discard)) return;
    if (await this.load(undefined, true)) this.error.set('');
  }
  private async load(acknowledged?: string, discard = false): Promise<boolean> {
    const id = this.organization.id;
    try {
      const rows = await firstValueFrom(this.http.get<Member[]>(this.base + '/members'));
      if (this.auth.organization()?.id !== id) return false;
      const local = new Map(this.members().map(row => [row.username, row]));
      const next = new Map<string, Member>();
      this.members.set(rows.map(row => {
        const draft = local.get(row.username);
        if (!discard && draft && this.edited(draft) && draft.username !== acknowledged && this.editable(row)) {
          next.set(row.username, this.baseline.get(row.username)!);
          return draft;
        }
        next.set(row.username, { ...row });
        return row;
      }));
      this.baseline = next;
      return true;
    } catch {
      if (this.organization.id === id) this.error.set(this.t().organization.membersFailed);
      return false;
    }
  }

  protected async createStaff(): Promise<void> {
    if (this.busy() || !this.staffName.trim()) return;
    if (!validNewPassword(this.staffPassword)) return this.error.set(this.t().users.passwordHint);
    if (!await this.confirmation.ask([this.t().organization.createStaff, this.staffName, this.t().organization[this.staffRole]].join(' · '), false)) return;
    this.busy.set(true);
    this.error.set(''); this.message.set('');
    try {
      await firstValueFrom(this.http.post(this.base + '/staff', {
        username: this.staffName, password: this.staffPassword, role: this.staffRole,
      }));
      this.staffName = this.staffPassword = '';
      this.staffRole = 'Viewer';
      if (await this.load()) this.message.set(this.t().workspace.savedMember);
    } catch { this.error.set(this.t().organization.createFailed); }
    finally { this.busy.set(false); }
  }
  protected async save(member: Member): Promise<void> {
    const prompt = member.role === 'Owner' ? this.t().organization.confirmOwner : this.t().workspace.confirmMember;
    if (!await this.confirmation.ask([prompt, member.username, this.t().organization[member.role], member.isActive ? this.t().organization.active : this.t().organization.inactive].join(' · '), !member.isActive)) return;
    const username = member.username.trim();
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(''); this.message.set('');
    try {
      await firstValueFrom(this.http.put(this.base + '/members', { username, role: member.role, isActive: member.isActive, revision: member.revision }));
      await this.auth.loadOrganizations();
      if (member === this.addition) this.addition = this.newMember();
      if (await this.load(username)) this.message.set(this.t().workspace.savedMember);
    } catch {
      this.error.set(this.t().organization.changeFailed);
    } finally { this.busy.set(false); }
  }
}

@Component({
  imports: [OrganizationPanel],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `@if (auth.canManageMembers() && auth.organization(); as org) { <app-organization-panel [organization]="org" /> }`,
})
export class MembersPage {
  protected readonly auth = inject(AuthService);
  private readonly panel = viewChild(OrganizationPanel);
  canDeactivate(): boolean | Promise<boolean> { return this.panel()?.canDeactivate() ?? true; }
}
