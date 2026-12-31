import { AccountManagement } from './account-management';
import { validNewPassword } from '../../core/password-policy';
import { requestError } from '../../core/request-error';
import { Confirmation } from '../../shared/confirmation';
import { EditDrafts } from '../../core/edit-drafts';
import { DatePipe } from '@angular/common';
import { Component, HostListener, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { StatusToast } from '../../shared/status-toast';
import { PasswordControl, PasswordInput } from '../../shared/password-input';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { CreateUserRequest, User, UserRole } from '../../core/models';
import { CardListSkeleton } from '../../shared/loading-skeletons';
import { SelectField, SelectOption } from '../../shared/select-field';
import { ConfirmDialog } from '../../shared/confirm-dialog';

@Component({
  selector: 'app-admin-users',
  imports: [ AccountManagement, FormsModule, StatusToast, DatePipe, PasswordControl, PasswordInput, CardListSkeleton, SelectField, ConfirmDialog],
  template: `
    <fieldset [disabled]="busy()" style="border:0;padding:0;margin:0;min-width:0">
    <div class="users-page">
    @if (dirty()) { <p role="status">{{ t().editing.dirtyUsers }}</p> }
    @for (conflict of rowDrafts.conflicts(); track conflict.id) {
      <p>{{ i18n.format(t().editing.accountChanged, { id: conflict.id }) }}</p>
      <details><summary>{{ t().editing.compare }}</summary><pre>{{ values(conflict.local) }}</pre><pre>{{ values(conflict.server) }}</pre></details>
      @if (conflict.server) { <button class="outlined" (click)="resolve(conflict.id, true)">{{ t().editing.keep }}</button> }
      <button class="danger" (click)="resolve(conflict.id, false)">{{ t().editing.discard }}</button>
    }
    <section class="spread heading">
      <div>
        <h1>{{ t().users.title }}</h1>
        <p class="muted">{{ t().users.subtitle }}</p>
      </div>
      <button class="outlined" (click)="refresh()">{{ t().editing.reloadUsers }}</button>
    </section>

    <details class="card stack create-card" data-guide-target="admin-user-create">
      <summary>{{ t().users.newUser }}</summary>
      <p class="muted">{{ t().users.passwordHint }}</p>
      <div class="form-grid create-grid">
        <label>
          {{ t().users.username }}
          <input [(ngModel)]="draft.username" autocomplete="off" />
        </label>
        <label>
          {{ t().users.email }}
          <input type="email" [(ngModel)]="draft.email" autocomplete="off" />
        </label>
        <div class="field">
          <label for="new-user-password">{{ t().users.password }}</label>
          <app-password-input>
            <input id="new-user-password" appPassword type="password" [(ngModel)]="draft.password" autocomplete="new-password" />
          </app-password-input>
        </div>
        <label>
          {{ t().users.role }}
          <app-select [label]="t().users.role" [options]="roleOptions()" [(ngModel)]="draft.role" />
        </label>
      </div>
      <p class="muted hint">{{ t().users.roleHelp }}</p>
      <div class="row">
        <button class="primary" type="button" [disabled]="busy()" (click)="create()">
          {{ t().users.create }}
        </button>
      </div>
    </details>
    @if (message(); as status) { <app-status-toast [message]="status" (dismissed)="message.set(null)" /> }
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    @if (loading()) {
      <p class="sr-only" role="status">{{ t().common.loading }}</p>
      <app-card-list-skeleton [count]="2" />
    } @else {
      <div class="stack user-list" data-guide-target="admin-user-list">
        @for (user of users(); track user.id) {
          <section class="card stack user">
            <div class="spread">
              <div class="identity">
                <strong>{{ user.username }}</strong>
                <span class="muted">{{ user.email ?? '-' }}</span>
              </div>
              @if (user.username === auth.user()?.username) {
                <span class="badge connected">{{ t().users.you }}</span>
              }
            </div>

            <div class="spread"><span>{{ t().userRole[user.role] }} · {{ user.isActive && !user.restricted ? t().organization.active : t().organization.inactive }}</span>
              <button class="outlined" type="button" [attr.aria-expanded]="editing() === user.id" (click)="editing.set(editing() === user.id ? null : user.id)">{{ t().common.edit }}</button></div>
            @if (editing() === user.id) {
            <app-account-management [id]="user.id" [name]="user.username" [platform]="true" (changed)="refresh()" />
            @if (!user.restricted) {
            <div class="form-grid">
              <label>
                {{ t().users.email }}
                <input type="email" [(ngModel)]="user.email" />
              </label>
              <label>
                {{ t().users.role }}
                <app-select [label]="t().users.role" [options]="roleOptions()" [(ngModel)]="user.role" />
              </label>
              <label class="checkbox active-toggle">
                <input type="checkbox" [(ngModel)]="user.isActive" />
                {{ t().users.active }}
              </label>
            </div>

            <p class="muted meta">
              {{ t().users.lastLogin }}:
              {{ user.lastLoginUtc ? (user.lastLoginUtc | date: 'd MMM y HH:mm' : undefined : locale()) : t().users.never }}
            </p>

            <div class="row user-actions">
              <button class="primary" type="button" (click)="save(user)" [disabled]="busy()">{{ t().users.save }}</button>
              <button class="outlined" type="button" (click)="startReset(user.id)" [disabled]="busy()">
                {{ t().users.resetPassword }}
              </button>
              <button type="button" class="danger" (click)="askRemove(user)" [disabled]="busy()">
                {{ t().users.deleteUser }}
              </button>
            </div>

            @if (resettingId() === user.id) {
              <div class="reset">
                <div class="field"><label for="reset-password">{{ t().users.newPassword }}</label>
                  <app-password-input><input id="reset-password" appPassword type="password" [(ngModel)]="newPassword" autocomplete="new-password" /></app-password-input>
                  <small>{{ t().users.passwordHint }}</small>
                </div>
                <div class="align-end">
                  <button class="primary" type="button" (click)="confirmReset(user.id)">
                    {{ t().users.save }}
                  </button>
                </div>
              </div>
            }
            }
            }
          </section>
        } @empty {
          <p class="muted">{{ t().users.empty }}</p>
        }
      </div>
    }
    </div>

    <app-confirm-dialog
      [open]="pendingDelete() !== null"
      [title]="t().users.deleteUser"
      [message]="pendingDelete() ? t().users.confirmDelete + '\n\n' + pendingDelete()!.username : ''"
      [confirmLabel]="t().users.deleteUser"
      [cancelLabel]="t().common.cancel"
      (confirmed)="confirmRemove()"
      (cancelled)="pendingDelete.set(null)"
    />
    </fieldset>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    .users-page {
      max-width: 980px;
      margin-inline: auto;
    }

    .heading {
      margin-bottom: 1.25rem;
    }

    .heading p {
      margin: 0;
      font-size: 0.9rem;
    }

    section.card {
      margin-bottom: 1rem;
    }

    .section-heading {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      gap: 1rem;
    }

    .section-heading h2 {
      margin-bottom: 0.15rem;
    }

    .section-heading p {
      margin: 0;
      font-size: 0.85rem;
    }

    .create-grid {
      align-items: end;
    }

    .identity {
      display: grid;
      gap: 0.1rem;
      min-width: 0;
    }

    .identity span {
      font-size: 0.85rem;
    }

    .user-list {
      gap: 0.85rem;
    }

    .user {
      gap: 0.85rem;
    }

    .user-actions {
      padding-top: 0.1rem;
    }

    .hint,
    .meta {
      margin: 0;
      font-size: 0.85rem;
    }

    .active-toggle {
      align-self: end;
    }

    .field {
      display: grid;
      gap: 0.3rem;
    }

    .field label {
      font-size: 0.85rem;
      color: var(--text-muted);
    }

    .reset {
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 0.5rem;
      align-items: end;
      border-top: 1px solid var(--surface-line);
      padding-top: 0.75rem;
    }

    @media (min-width: 700px) {
      .create-grid {
        grid-template-columns: repeat(2, minmax(0, 1fr));
      }

      .user .form-grid {
        grid-template-columns: minmax(0, 1.2fr) 220px auto;
        align-items: end;
      }

      .user-actions {
        padding-top: 0.25rem;
      }
    }
  `,
})
export class AdminUsers {
  private readonly confirmation = inject(Confirmation);
  private readonly api = inject(ApiService);
  protected readonly i18n = inject(I18nService);
  protected readonly auth = inject(AuthService);
  protected readonly t = this.i18n.t;
  protected readonly locale = this.i18n.locale;

  protected readonly rowDrafts = new EditDrafts<User>(['email', 'role', 'isActive']);
  protected readonly users = signal<User[]>([]);
  protected dirty(): boolean { return this.rowDrafts.dirty() || !!(this.draft.username || this.draft.email || this.draft.password || this.newPassword || this.draft.role !== 'Viewer'); }
  canDeactivate(): boolean | Promise<boolean> { return !this.dirty() || this.confirmation.ask(this.t().editing.discardUsers); }
  @HostListener('window:beforeunload', ['$event'])
  warn(event: BeforeUnloadEvent): void { if (this.dirty()) { event.preventDefault(); event.returnValue = ''; } }
  resolve(id: number, keep: boolean): void { this.rowDrafts.resolve(id, keep); this.users.set([...this.users()]); }
  values(value: unknown): string { return JSON.stringify(value, null, 2); }
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly editing = signal<number | null>(null);
  protected readonly resettingId = signal<number | null>(null);
  protected readonly pendingDelete = signal<User | null>(null);
  protected newPassword = '';

  protected readonly roleOptions = computed<SelectOption<UserRole>[]>(() => {
    const labels = this.t().userRole;
    return [
      { value: 'Viewer', label: labels.Viewer },
      { value: 'Editor', label: labels.Editor },
      { value: 'Admin', label: labels.Admin },
    ];
  });

  protected draft: CreateUserRequest = {
    username: '',
    email: null,
    password: '',
    role: 'Viewer' as UserRole,
  };

  constructor() {
    void this.refresh();
  }

  async refresh(): Promise<void> {
    try {
      this.users.set(this.rowDrafts.reconcile(await firstValueFrom(this.api.getUsers())));
    } catch (failure) {
      this.error.set(this.describe(failure));
    } finally {
      this.loading.set(false);
    }
  }

  async create(): Promise<void> {
    if (!validNewPassword(this.draft.password)) return this.error.set(this.t().users.passwordHint);
    this.busy.set(true);
    this.message.set(null);
    this.error.set(null);

    try {
      await firstValueFrom(
        this.api.createUser({
          ...this.draft,
          username: this.draft.username.trim(),
          email: this.draft.email?.trim() || null,
        }),
      );

      this.draft = { username: '', email: null, password: '', role: 'Viewer' as UserRole };
      this.message.set(this.t().users.created);
      await this.refresh();
    } catch (failure) {
      this.error.set(this.describe(failure));
    } finally {
      this.busy.set(false);
    }
  }

  async save(user: User): Promise<void> {
    if (!user.isActive && !await this.confirmation.ask(this.i18n.language()==='da' ?
      'Gem kontoen som deaktiveret og luk sessionerne?' : 'Save as deactivated and end all sessions?')) return;
    if (this.rowDrafts.conflicts().some(c => c.id === user.id)) { this.error.set(this.t().editing.accountConflict); return; }
    this.busy.set(true);
    this.message.set(null);
    this.error.set(null);

    try {
      const submitted = structuredClone(user);
      const saved = await firstValueFrom(
        this.api.updateUser(user.id, {
          revision: user.revision,
          email: user.email?.trim() || null,
          role: user.role,
          isActive: user.isActive,
        }),
      );
      this.rowDrafts.saved(user.id, submitted, saved);
      this.message.set(this.t().users.saved);
      await this.refresh();
    } catch (failure) {
      this.error.set(this.describe(failure));
      await this.refresh();
    } finally {
      this.busy.set(false);
    }
  }

  async startReset(userId: number): Promise<void> {
    if (this.newPassword && !await this.confirmation.ask(this.t().editing.discardPassword)) return;
    this.newPassword = '';
    this.resettingId.set(this.resettingId() === userId ? null : userId);
  }

  async confirmReset(userId: number): Promise<void> {
    if (!validNewPassword(this.newPassword)) return this.error.set(this.t().users.passwordHint);
    this.busy.set(true);
    this.message.set(null);
    this.error.set(null);

    try {
      await firstValueFrom(this.api.resetUserPassword(userId, this.newPassword));
      this.resettingId.set(null);
      this.newPassword = '';
      this.message.set(this.t().users.passwordReset);
      await this.refresh();
    } catch (failure) {
      this.error.set(this.describe(failure));
    } finally {
      this.busy.set(false);
    }
  }

  askRemove(user: User): void {
    this.pendingDelete.set(user);
  }

  async confirmRemove(): Promise<void> {
    const user = this.pendingDelete();
    this.pendingDelete.set(null);
    if (!user) {
      return;
    }

    this.busy.set(true);
    this.message.set(null);
    this.error.set(null);

    try {
      await firstValueFrom(this.api.deleteUser(user.id));
      await this.refresh();
    } catch (failure) {
      this.error.set(this.describe(failure));
    } finally {
      this.busy.set(false);
    }
  }

  /** Surfaces the server's reason, which explains guards like the last-administrator rule. */
  private describe(failure: unknown): string {
    return requestError(failure, this.t(), this.t().common.somethingWentWrong);
  }
}
