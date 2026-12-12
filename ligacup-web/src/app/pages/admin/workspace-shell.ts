import { WorkspaceEvent } from '../../core/admin.guard';
import { ActionMenu } from '../../shared/action-menu';
import { LanguageButton } from '../../shared/language-button';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { Confirmation } from '../../shared/confirmation';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { Component, ElementRef, HostListener, ViewEncapsulation, computed, inject, signal, viewChild } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faBars, faBuilding, faCalendarDays, faChartSimple, faGear, faUsers, faUserShield, faCircleUser, faXmark } from '@fortawesome/free-solid-svg-icons';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
  selector: 'app-workspace-shell', imports: [ActionMenu, LanguageButton, ConfirmDialog, FormsModule, SelectField, RouterLink, RouterLinkActive, RouterOutlet, NgTemplateOutlet, FontAwesomeModule],
  encapsulation: ViewEncapsulation.None, styleUrl: './workspace.scss',
  template: `
    <div class="workspace-layout">
      <header class="workbar">
        <button class="menu-toggle" type="button" aria-controls="work-menu" [attr.aria-label]="t().brand.menu" [attr.aria-expanded]="drawerOpen()" (click)="drawer.showModal(); drawerOpen.set(true)"><fa-icon [icon]="icons.menu" /></button>
        <a routerLink="/admin" class="work-brand" aria-label="LigaCup"><img src="assets/liga-cup-logo.png" width="36" height="36" alt=""><b>Liga<i>Cup</i></b></a>
        <span class="work-label">{{ t().workspace.workspace }}</span>
        <button appLanguage class="language"></button>
        <app-action-menu #account class="work-account" [label]="t().workspace.account"><fa-icon menuTrigger [icon]="icons.account" /><span menuTrigger class="account-name">{{ auth.user()?.username }}</span>
          <div class="stack"><strong>{{ auth.user()?.username }}</strong><a routerLink="/">{{ t().workspace.publicSite }}</a><button type="button" (click)="logout()">{{ t().nav.signOut }}</button></div>
        </app-action-menu>
      </header>
      <aside class="work-side"><ng-container *ngTemplateOutlet="navigation" /></aside>
      <dialog #drawer id="work-menu" (close)="drawerOpen.set(false)" [attr.aria-label]="t().brand.menu" (click)="$event.target === drawer && drawer.close()">
        <div class="drawer-panel"><button type="button" class="drawer-close" autofocus (click)="drawer.close()" [attr.aria-label]="t().workspace.close"><fa-icon [icon]="icons.close" /></button>
          <ng-container *ngTemplateOutlet="navigation" /></div>
      </dialog>
      <ng-template #navigation>
        <div class="work-context">
          <small>{{ t().organization.organization }}</small>
          @if (auth.organizations().length > 1) {
            <app-select #switcher [label]="t().organization.select" [placeholder]="t().organization.select" [options]="orgOptions()"
              [ngModel]="auth.organization()?.id" (ngModelChange)="switchOrganization($event,switcher)" />
          } @else if (auth.organization(); as org) { <strong>{{ org.name }}</strong> }
          @if (auth.organization(); as org) { <span>{{ t().organization[org.role] }}</span> }
        </div>
        <nav class="work-nav" [attr.aria-label]="t().organization.organization">
          <a routerLink="/admin" routerLinkActive="current" ariaCurrentWhenActive="page" [routerLinkActiveOptions]="{exact:true}"><fa-icon [icon]="icons.overview" />{{ t().workspace.overview }}</a>
          @if (auth.organization()) {
            <a routerLink="/admin/org/tournaments" [class.current]="inTournaments()" [attr.aria-current]="inTournaments() ? 'location' : null"><fa-icon [icon]="icons.cups" />{{ t().workspace.tournaments }}</a>
          }
          @if(auth.canEdit()){<a routerLink="/admin/org/venues" routerLinkActive="current"><fa-icon [icon]="icons.org" />{{ i18n.language()==='da'?'Spillesteder':'Venues' }}</a>}
          @if (auth.canManageMembers()) { <a routerLink="/admin/org/members" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.members" />{{ t().organization.members }}</a> }
          @if (auth.organization()?.role === 'Owner') { <a routerLink="/admin/org/contacts" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.org" />{{ t().commercial.contactOrg }}</a><a routerLink="/admin/org/settings" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.settings" />{{ t().organization.settings }}</a> }
        </nav>
        @if(contextSlug();as slug){<nav class="work-nav" [attr.aria-label]="t().editing.sections">
          <small>{{ t().workspace.workspace }}</small><a [routerLink]="['/admin/tournaments',slug]">{{ t().workspace.overview }}</a>
          <small>{{ i18n.language()==='da'?'Planlægning':'Planning' }}</small>
          @for(link of planningLinks();track link.step){<a [routerLink]="['/admin/org/plan',context.eventFor(slug)]" [queryParams]="{step:link.step}">{{ link.label }}</a>}
          <small>{{ t().commercial.sports }}</small>
          @for(path of competitionLinks;track path){<a [routerLink]="['/admin/tournaments',slug,path]" routerLinkActive="current">{{ t().workspace[path] }}</a>}
          <small>{{ t().setup.publicPage }}</small><a [routerLink]="['/preview',context.eventFor(slug)]">{{ t().commercial.preview }}</a>
          <a [routerLink]="['/admin/org/plan',context.eventFor(slug)]" [queryParams]="{step:5}">{{ t().commercial.publication }}</a>
          <details><summary>{{ t().workspace.settings }}</summary>@for(link of advancedLinks();track link.path){<a [routerLink]="['/admin/tournaments',slug,link.path]">{{ link.label }}</a>}</details>
        </nav>}
        @if (auth.isAdmin()) {
          <nav class="work-nav platform-nav" [attr.aria-label]="t().workspace.platform"><small>{{ t().workspace.platform }}</small>
            <a routerLink="/admin/platform/organizations" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.org" />{{ t().workspace.organizations }}</a>
            <a routerLink="/admin/platform/accounts" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.accounts" />{{ t().workspace.accounts }}</a>
          </nav>
        }
        <a class="work-exit" routerLink="/">{{ t().workspace.publicSite }} ↗</a>
      </ng-template>
      <div id="content" class="work-content" role="main" tabindex="-1"><router-outlet />
      <app-confirm-dialog [open]="confirmation.pending() !== null" [title]="t().workspace.confirmTitle"
        [message]="confirmation.pending()?.message ?? ''" [confirmLabel]="t().workspace.confirmAction" [cancelLabel]="t().common.cancel"
        (confirmed)="confirmation.finish(true)" (cancelled)="confirmation.finish(false)" />
      </div>
    </div>`,
})
export class WorkspaceShell {
  readonly context=inject(WorkspaceEvent);
  protected readonly confirmation = inject(Confirmation);
  protected readonly drawerOpen = signal(false);
  protected readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly orgOptions = computed(() => this.auth.organizations().map(org => ({value:org.id, label:org.name})));
  protected readonly icons = { menu: faBars, close: faXmark, overview: faChartSimple, cups: faCalendarDays, members: faUsers, settings: faGear, org: faBuilding, accounts: faUserShield, account: faCircleUser };
  private readonly drawer = viewChild<ElementRef<HTMLDialogElement>>('drawer');
  private readonly account = viewChild<ActionMenu>('account');
  constructor() {
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => {
      if (this.drawer()?.nativeElement.open) { this.drawer()!.nativeElement.close(); document.getElementById('content')?.focus(); }
      this.account()?.close();
    });
  }
  @HostListener('window:resize')
  resize(): void { if (window.innerWidth > 800 && this.drawer()!.nativeElement.open) this.drawer()!.nativeElement.close(); }
  protected contextSlug(){const segments=this.router.parseUrl(this.router.url).root.children['primary']?.segments.map(s=>s.path)??[];
    return segments[1]==='tournaments'?segments[2]:segments[2]==='plan'?segments[3]:null;}
  protected readonly competitionLinks=['teams','groups','schedule','live'] as const;
  protected planningLinks(){return [{step:1,label:this.i18n.language()==='da'?'Stævneoplysninger':'Tournament information'},{step:2,label:this.t().commercial.offerings},
    {step:3,label:this.t().commercial.registration},{step:4,label:this.i18n.language()==='da'?'Praktisk information':'Practical information'}];}
  protected advancedLinks(){return [{path:'settings',label:this.t().workspace.settings},{path:'rules',label:this.t().setup.rules},
    {path:'parking',label:this.t().setup.parking},{path:'commercial',label:this.t().commercial.presentation}];}
  protected inTournaments(): boolean {
    return ['/admin/org/tournaments', '/admin/tournaments/', '/admin/org/create'].some(path => this.router.url.startsWith(path));
  }
  protected async switchOrganization(id: number, select: SelectField<number>): Promise<void> {
    select.writeValue(this.auth.organization()?.id ?? null);
    this.drawer()!.nativeElement.close();
    if (this.router.url !== '/admin' && !await this.router.navigateByUrl('/admin')) return;
    this.auth.selectOrganization(id);
    select.writeValue(this.auth.organization()?.id ?? null);
  }
  protected async logout(): Promise<void> {
    if (await this.router.navigateByUrl('/')) await this.auth.logout();
  }
}
