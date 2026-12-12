import { I18nService } from '../../core/i18n/i18n.service';
import { HttpClient } from '@angular/common/http';
import { Component, HostListener, Input, OnChanges, SimpleChanges, inject, signal, viewChild } from '@angular/core';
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
    <header class="page-head"><h1>{{ t().organization.members }}</h1></header>
    <section class="panel">
      <fieldset [disabled]="busy()" class="stack">
        @for (member of members(); track member.username) {
          <div class="work-row"><strong>{{ member.username }}</strong>
            @if (editable(member)) {
              <select [attr.aria-label]="t().organization.role" [(ngModel)]="member.role">
                @for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }
              </select>
              <label class="checkbox"><input type="checkbox" [(ngModel)]="member.isActive" /> {{ t().organization.active }}</label>
              <button type="button" (click)="save(member)">{{ t().organization.saveMember }}</button>
            } @else { <span>{{ t().organization[member.role] }} · {{ member.isActive ? t().organization.active : t().organization.inactive }}</span> }
          </div>
        }
        </fieldset></section>
        <section class="panel"><fieldset [disabled]="busy()" class="stack"><h2>{{ t().organization.addExisting }}</h2>
        <div class="row">
          <label>{{ t().users.username }} <input [(ngModel)]="addition.username" /></label>
          <label>{{ t().organization.role }} <select [(ngModel)]="addition.role">
            @for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }
          </select></label>
          <button type="button" [disabled]="!addition.username.trim()" (click)="save(addition)">{{ t().organization.addMember }}</button>
        </div>
        </fieldset></section><section class="panel"><fieldset [disabled]="busy()" class="stack"><details><summary>{{ t().organization.createStaff }}</summary>
          <label>{{ t().organization.newUsername }} <input [(ngModel)]="staffName" autocomplete="off" /></label>
          <label>{{ t().organization.initialPassword }} <input type="password" [(ngModel)]="staffPassword" autocomplete="new-password" /></label>
          <label>{{ t().organization.role }} <select [(ngModel)]="staffRole">@for (role of roles(); track role) { <option [ngValue]="role">{{ t().organization[role] }}</option> }</select></label>
          <button type="button" (click)="createStaff()">{{ t().organization.createAccount }}</button>
        </details>
        @if (message()) { <p role="status">{{ message() }}</p> }
        @if (error()) { <p role="alert">{{ error() }}</p><button type="button" (click)="reload()">{{ t().editing.reload }}</button> }
      </fieldset>
    </section>`,
})
export class OrganizationPanel implements OnChanges {
  @Input({ required: true }) organization!: OrganizationContext;
  protected readonly message = signal('');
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
  protected addition: Member = this.newMember();

  private newMember(): Member { return { username: '', role: 'Viewer', isActive: true, revision: null }; }
  protected roles(): OrganizationRole[] {
    return this.organization.role === 'Owner' ? ['Viewer', 'TournamentManager', 'Administrator', 'Owner'] : ['Viewer', 'TournamentManager'];
  }
  protected editable(member: Member): boolean { return this.roles().includes(member.role); }

  private baseline = new Map<string, Member>();
  private edited(row: Member): boolean {
    const saved = this.baseline.get(row.username);
    return !!saved && (row.role !== saved.role || row.isActive !== saved.isActive);
  }
  dirty(): boolean {
    return !!(this.staffName || this.staffPassword || this.addition.username || this.staffRole !== 'Viewer' || this.addition.role !== 'Viewer' || this.members().some(row => this.edited(row)));
  }
  canDeactivate(): boolean { return !this.busy() && (!this.dirty() || window.confirm(this.t().editing.discardUsers)); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void { if (this.dirty()) { event.preventDefault(); event.returnValue = ''; } }
  ngOnChanges(changes: SimpleChanges = {}): void {
    const previous = changes['organization']?.previousValue as OrganizationContext | undefined;
    if (previous?.id === this.organization.id && previous.role === this.organization.role) return;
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
    if (this.members().some(row => this.edited(row)) && !window.confirm(this.t().workspace.discard)) return;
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
    if (this.busy() || !this.staffName.trim() || !this.staffPassword) return;
    if (!window.confirm([this.t().organization.createStaff, this.staffName, this.t().organization[this.staffRole]].join(' · '))) return;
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
    if (!window.confirm([prompt, member.username, this.t().organization[member.role], member.isActive ? this.t().organization.active : this.t().organization.inactive].join(' · '))) return;
    const username = member.username.trim();
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(''); this.message.set('');
    try {
      await firstValueFrom(this.http.put(this.base + '/members', { ...member, username }));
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
  template: `@if (auth.canManageMembers() && auth.organization(); as org) { <app-organization-panel [organization]="org" /> }`,
})
export class MembersPage {
  protected readonly auth = inject(AuthService);
  private readonly panel = viewChild(OrganizationPanel);
  canDeactivate(): boolean { return this.panel()?.canDeactivate() ?? true; }
}
