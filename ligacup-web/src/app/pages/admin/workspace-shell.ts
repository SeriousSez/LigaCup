import { faInbox } from '@fortawesome/free-solid-svg-icons';
import { enquiries } from '../../core/enquiries';
import { environment } from '../../../environments/environment';
import { WorkspaceEvent } from '../../core/admin.guard';
import { ActionMenu } from '../../shared/action-menu';
import { GuideButton } from '../../shared/guide-button';
import { LanguageButton } from '../../shared/language-button';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { Confirmation } from '../../shared/confirmation';
import { FormsModule } from '@angular/forms';
import { SelectField } from '../../shared/select-field';
import { Component, ElementRef, HostListener, ViewEncapsulation, computed, inject, signal, viewChild } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faChevronDown, faArrowUpRightFromSquare, faCircleInfo, faLayerGroup, faLocationDot, faClipboardList, faAddressBook, faSliders, faTableCells, faStopwatch, faEye, faGlobe, faBars, faBuilding, faCalendarDays, faChartSimple, faGear, faUsers, faUserShield, faCircleUser, faXmark } from '@fortawesome/free-solid-svg-icons';
import { Account, Accounts, displayName } from '../../core/accounts';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
  selector: 'app-workspace-shell', imports: [GuideButton, DatePipe,ActionMenu, LanguageButton, ConfirmDialog, FormsModule, SelectField, RouterLink, RouterLinkActive, RouterOutlet, NgTemplateOutlet, FontAwesomeModule],
  encapsulation: ViewEncapsulation.None, styleUrl: './workspace.scss',
  template: `
    <div class="workspace-layout">
      <header data-guide-header class="workbar">
        <button class="menu-toggle" type="button" aria-controls="work-menu" [attr.aria-label]="t().brand.menu" [attr.aria-expanded]="drawerOpen()" (click)="drawer.showModal(); drawerOpen.set(true)"><fa-icon [icon]="icons.menu" /></button>
        <a routerLink="/admin" class="work-brand" aria-label="LIGA CUP"><img src="assets/liga-cup-logo.png" width="36" height="36" alt=""><b>LIGA <i>CUP</i></b></a>
        <span class="work-label">{{ t().workspace.workspace }}</span>
        <button appGuide></button>
        <button appLanguage class="language"></button>
        <app-action-menu #account class="work-account" [label]="t().workspace.account"><fa-icon menuTrigger [icon]="icons.account" /><span menuTrigger class="account-name">{{ name() }}</span>
          <div class="stack"><strong>{{ name() }}</strong>
            @if(accounts.availability()!=='disabled'){<a routerLink="/account">{{accounts.da()?'Min konto':'My account'}}</a>}
            @if(auth.matchDay()){<a routerLink="/match-day/matches">{{tr('Mine kampe','My matches')}}</a>}
            <a routerLink="/">{{ t().workspace.publicSite }}</a><button type="button" (click)="logout()">{{ t().nav.signOut }}</button></div>
        </app-action-menu>
      </header>
      <aside class="work-side"><ng-container *ngTemplateOutlet="navigation" /></aside>
      <dialog #drawer id="work-menu" (close)="drawerOpen.set(false)" [attr.aria-label]="t().brand.menu" (click)="$event.target === drawer && drawer.close()">
        <div class="drawer-panel"><button type="button" class="drawer-close" autofocus (click)="drawer.close()" [attr.aria-label]="t().workspace.close"><fa-icon [icon]="icons.close" /></button>
          <ng-container *ngTemplateOutlet="navigation" /></div>
      </dialog>
      <ng-template #navigation>
        @if(tournamentContext();as ctx){
          <nav class="work-nav event-nav" [attr.aria-label]="ctx.event.name">
            <a class="back-link" routerLink="/admin/org/tournaments">← {{ t().workspace.all }}</a>
            <div class="event-context"><strong>{{ ctx.event.name }}</strong>
              <time>{{ ctx.event.tournamentDateUtc|date:'mediumDate':undefined:i18n.locale() }} · {{ t().commercial[ctx.event.publication || 'Draft'] }}</time></div>
            <a [routerLink]="['/admin/tournaments',ctx.event.slug]" [class.current]="active()==='overview'" [attr.aria-current]="active()==='overview'?'page':null"><fa-icon [icon]="icons.overview"/>{{ t().workspace.overview }}</a>
            @for(group of sections();track group.key){
              <section [class.active-group]="containsActive(group)">
                <button class="section-toggle" type="button" [attr.aria-expanded]="expanded(group)" (click)="toggle(group.key)">
                  {{ group.title }}<fa-icon [icon]="icons.expand" /></button>
                @if(expanded(group)){
                  @for(link of group.links;track link.key){
                    <a [routerLink]="link.path" [class.current]="active()===link.key" [attr.aria-current]="active()===link.key?'page':null">
                      <fa-icon [icon]="link.icon"/>{{ link.label }}</a>
                  }
                }
              </section>
            }
            @if(ctx.event.publication==='Published'){<a class="public-link" [routerLink]="['/',ctx.event.slug]"><fa-icon [icon]="icons.external"/>{{ tr('Offentlig stævneside','Public tournament page') }}</a>}
          </nav>
        } @else{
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
          @if (auth.organization()?.role === 'Owner') {
            @if (enquiriesEnabled) {
              <a routerLink="/admin/org/enquiries" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.inbox" />{{ enquiries[i18n.language()].inbox }}</a>
            }
            <a routerLink="/admin/org/contacts" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.org" />{{ t().commercial.contactOrg }}</a><a routerLink="/admin/org/settings" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.settings" />{{ t().organization.settings }}</a> }
        </nav>
        @if (auth.isAdmin()) {
          <nav class="work-nav platform-nav" [attr.aria-label]="t().workspace.platform"><small>{{ t().workspace.platform }}</small>
            <a routerLink="/admin/platform/organizations" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.org" />{{ t().workspace.organizations }}</a>
            <a routerLink="/admin/platform/accounts" routerLinkActive="current" ariaCurrentWhenActive="page"><fa-icon [icon]="icons.accounts" />{{ t().workspace.accounts }}</a>
          </nav>
        }
        }
        <a class="work-exit" routerLink="/">{{ t().workspace.publicSite }} ↗</a>
      </ng-template>
      <div id="content" class="work-content" role="main" tabindex="-1"><router-outlet />
      <app-confirm-dialog [open]="confirmation.pending() !== null" [title]="t().workspace.confirmTitle"
        [destructive]="confirmation.pending()?.destructive ?? true" [message]="confirmation.pending()?.message ?? ''" [confirmLabel]="t().workspace.confirmAction" [cancelLabel]="t().common.cancel"
        (confirmed)="confirmation.finish(true)" (cancelled)="confirmation.finish(false)" />
      </div>
    </div>`,
})
export class WorkspaceShell {
  readonly accounts=inject(Accounts);
  readonly context=inject(WorkspaceEvent);
  protected readonly confirmation = inject(Confirmation);
  protected readonly drawerOpen = signal(false);
  protected readonly router = inject(Router);
  protected readonly auth = inject(AuthService);
  private readonly profile = signal<Account|null>(null);
  protected readonly name = computed(() => {
    const username = this.auth.user()?.username ?? '';
    const account = this.profile();
    return displayName(account?.username === username ? account : null, username, this.t().workspace.account);
  });
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly orgOptions = computed(() => this.auth.organizations().map(org => ({value:org.id, label:org.name})));
  protected readonly enquiries = enquiries;
  protected readonly enquiriesEnabled = environment.enquiriesEnabled;
  protected readonly icons = { inbox:faInbox, expand:faChevronDown, external:faArrowUpRightFromSquare, menu: faBars, close: faXmark, overview: faChartSimple, cups: faCalendarDays, members: faUsers, settings: faGear, org: faBuilding, accounts: faUserShield, account: faCircleUser };
  private readonly drawer = viewChild<ElementRef<HTMLDialogElement>>('drawer');
  private readonly account = viewChild<ActionMenu>('account');
  constructor() {
    void this.accounts.ready.then(async () => {
      if (this.accounts.enabled()) this.profile.set(await this.accounts.get<Account>(''));
    }).catch(() => { /* Keep the fallback label when the profile is unavailable. */ });
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => {
      if (this.drawer()?.nativeElement.open) { this.drawer()!.nativeElement.close(); document.getElementById('content')?.focus(); }
      this.foldedHere.set(null);
      this.account()?.close();
    });
  }
  @HostListener('window:resize')
  resize(): void { if (window.innerWidth > 800 && this.drawer()!.nativeElement.open) this.drawer()!.nativeElement.close(); }
  tr(da:string,en:string){return this.i18n.language()==='da'?da:en;}
  protected tournamentContext(){
    const url=this.router.parseUrl(this.router.url),segments=url.root.children['primary']?.segments??[];
    const slug=segments[1]?.path==='tournaments'?segments[2]?.path:
      segments[2]?.path==='plan'?segments[3]?.path:null;
    const ctx=this.context.current();
    return ctx && ctx.slug===slug && this.auth.canEdit()?ctx:null;
  }
  private readonly preferences='ligacup.workspace.sections.'+this.auth.user()?.username;
  private readCollapsed():string[]{
    try{const keys=JSON.parse(localStorage.getItem(this.preferences)??'[]');return Array.isArray(keys)?keys:[];}
    catch{return [];}
  }
  readonly collapsed=signal(this.readCollapsed());
  readonly foldedHere=signal<string|null>(null);
  toggle(key:string){
    this.collapsed.update(keys=>keys.includes(key)?keys.filter(k=>k!==key):[...keys,key]);
    this.foldedHere.set(this.collapsed().includes(key)?key:null);
    try{localStorage.setItem(this.preferences,JSON.stringify(this.collapsed()));}catch{}
  }
  active(){
    const url=this.router.parseUrl(this.router.url),s=url.root.children['primary']?.segments??[];
    if(s[2]?.path==='plan')return s[4]?.path??['','info','categories','registration','practical','publication'][+url.queryParams['step']||1];
    if(['rules','parking'].includes(s[3]?.path))return 'practical';
    return s[3]?.path??'overview';
  }
  containsActive(group:{links:{key:string}[]}){return group.links.some(link=>link.key===this.active());}
  expanded(group:{key:string;links:{key:string}[]}){
    return this.containsActive(group)?this.foldedHere()!==group.key:!this.collapsed().includes(group.key);
  }
  sections(){
    const ctx=this.tournamentContext()!,event=ctx.event.slug, sport=ctx.parent?ctx.slug:event;
    const plan=(key:string,label:string,icon:typeof faGear)=>({key,label,icon,path:['/admin/org/plan',event,key]});
    const page=(key:string,label:string,icon:typeof faGear,slug=sport)=>({key,label,icon,path:['/admin/tournaments',slug,key]});
    const tr=(da:string,en:string)=>this.tr(da,en);
    return [
      {key:'event',title:tr('Stævne','Event'),links:[
        plan('info',tr('Stævneoplysninger','Tournament details'),faCircleInfo),
        plan('categories',tr('Rækker','Categories'),faLayerGroup),
        plan('venue',tr('Spillested og baner','Venue and pitches'),faLocationDot),
        plan('practical',tr('Praktisk information','Practical information'),faClipboardList)]},
      {key:'people',title:tr('Deltagere','Participants'),links:[
        page('teams',tr('Hold','Teams'),faUsers),
        page('registrations',tr('Holdtilmeldinger','Team registrations'),faAddressBook,event),
        plan('registration',tr('Tilmeldingsindstillinger','Registration settings'),faSliders)]},
      {key:'sport',title:tr('Turnering','Competition'),links:[
        page('groups',tr('Puljer og format','Groups and format'),faTableCells),
        page('schedule',tr('Kampprogram','Schedule'),faCalendarDays),
        page('helpers',tr('Dommere og hjælpere','Referees and helpers'),faUsers),
        page('live',tr('Live-resultater','Live results'),faStopwatch),
        page('settings',tr('Kampindstillinger','Match settings'),faGear)]},
      {key:'publish',title:tr('Udgivelse','Publication'),links:[
        {key:'preview',label:this.t().commercial.preview,icon:faEye,path:['/preview',event]},
        plan('publication',tr('Offentliggørelse','Publication'),faGlobe),
        ...(ctx.event.hasParticipationCategories?[]:[page('commercial',this.t().commercial.presentation,faCircleInfo,event)])]}
    ];
  }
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
