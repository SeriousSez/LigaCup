import { Component, ElementRef, computed, effect, inject, input, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faBookOpen, faChevronDown, faCircleUser, faFutbol, faGlobe, faPalette, faRightFromBracket, faTableColumns } from '@fortawesome/free-solid-svg-icons';
import { Account, Accounts, displayName } from '../core/accounts';
import { AuthService } from '../core/auth.service';
import { ActionMenu } from './action-menu';
import { Appearance } from '../core/appearance';
import { AppearanceControls } from './appearance-controls';
import { GuideLauncher } from './guide-button';

export function identity(profile: Account | null, username: string, fallback: string) {
  const account = profile?.username === username ? profile : null;
  const name = displayName(account, username, fallback);
  const initial = (value?: string) => Array.from(value?.trim() || '')[0] ?? '';
  // Only personal fields can supply two initials. Never split a login into guessed names.
  const letters = initial(account?.firstName) + initial(account?.lastName);
  return { name, initials: (letters || initial(name)).toUpperCase(),
    email: account?.email !== name ? account?.email : undefined };
}

@Component({
  selector: 'app-account-menu',
  imports: [ActionMenu, AppearanceControls, FontAwesomeModule, RouterLink, RouterLinkActive],
  templateUrl: './account-menu.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './account-menu.scss'
})
export class AccountMenu {
  readonly admin = input(false);
  protected readonly accounts = inject(Accounts);
  protected readonly auth = inject(AuthService);
  protected readonly t = this.accounts.i.t;
  protected readonly da = this.accounts.da;
  protected readonly icons = {
    appearance: faPalette,
    account: faCircleUser, matches: faFutbol, admin: faTableColumns, public: faGlobe,
    help: faBookOpen, logout: faRightFromBracket, expand: faChevronDown
  };
  private readonly menu = viewChild.required(ActionMenu);
  private readonly appearance = inject(Appearance);
  private readonly host = inject(ElementRef<HTMLElement>);
  private readonly guides = inject(GuideLauncher);
  private readonly router = inject(Router);
  private readonly path = signal(this.router.url);
  private readonly username = computed(() => this.auth.user()?.username ?? '');
  private readonly profile = signal<Account | null>(null);
  protected readonly person = computed(() => identity(this.profile(), this.username(), this.t().workspace.account));
  protected readonly role = computed(() => {
    const path = this.path().split(/[?#]/)[0];
    if (this.admin()) {
      if (path.startsWith('/admin/platform/') && this.auth.isAdmin())
        return this.da() ? 'Platformadministrator' : 'Platform administrator';
      const role = this.auth.organization()?.role;
      if (role === 'Owner') return this.da() ? 'Organisationsejer' : 'Organization owner';
      if (role) return this.t().organization[role];
      if (this.auth.isAdmin() && !this.auth.organizations().length)
        return this.da() ? 'Platformadministrator' : 'Platform administrator';
    } else if (this.auth.assigned() && (path === '/match-day/matches' || !this.auth.participant() && !this.auth.canAdminister())) {
      return this.da() ? 'Stævnehjælper' : 'Tournament helper';
    } else if (this.auth.participant() && (path === '/account' || !this.auth.canAdminister())) {
      return this.da() ? 'Deltager' : 'Participant';
    }
    return '';
  });

  constructor() {
    effect(cleanup => {
      const username = this.username();
      this.accounts.profileRevision();
      this.profile.set(null);
      if (!username || !this.accounts.enabled()) return;
      let active = true;
      cleanup(() => { active = false; });
      void this.accounts.get<Account>('').then(account => {
        if (active && account.username === username) this.profile.set(account);
      }).catch(() => { /* Keep the same username fallback during a profile outage. */ });
    });
    this.router.events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationEnd) {
        this.path.set(event.urlAfterRedirects);
        this.menu().close();
      }
    });
  }

  protected openAppearance() {
    this.menu().close(true);
    this.appearance.opener.set(this.host.nativeElement.querySelector('summary'));
  }

  protected help() {
    const trigger = this.host.nativeElement.querySelector('summary')!;
    this.menu().close(true);
    this.guides.trigger.set(trigger);
  }

  protected async logout() {
    // Preserve the administration draft guard before clearing the session.
    if (!this.admin() || await this.router.navigateByUrl('/')) await this.auth.logout();
  }
}
