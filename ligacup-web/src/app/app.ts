import { editorialPaths, type EditorialPage } from './core/editorial-pages';
import { ExternalContentConsent } from './core/external-content-consent';
import { PublicPage } from './core/public-page';
import { environment } from '../environments/environment';
import { Meta } from '@angular/platform-browser';
import { AccountMenu } from './shared/account-menu';
import { AppearanceControls } from './shared/appearance-controls';
import { Appearance } from './core/appearance';
import { Drawer } from './shared/drawer';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faPalette } from '@fortawesome/free-solid-svg-icons';
import { LanguageButton } from './shared/language-button';
import { Component, ElementRef, HostListener, computed, effect, inject, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { Accounts } from './core/accounts';
import { AuthService } from './core/auth.service';
import type { Strings } from './core/i18n/strings';
import { I18nService } from './core/i18n/i18n.service';
import { GuideButton, GuideLauncher } from './shared/guide-button';
import { AdminGuide } from './shared/admin-guide';

@Component({
  selector: 'app-root',
  imports: [AccountMenu, AppearanceControls, Drawer, FontAwesomeModule, GuideButton, LanguageButton, RouterOutlet, RouterLink, RouterLinkActive, AdminGuide],
  template: `
    <a class="skip" href="#content" (click)="skip($event)">{{ t().brand.skip }}</a>
    @if (!workspace()) {
    <header data-guide-header class="site-header brand-bar" #header (focusout)="leaveHeader($event)">
      <div class="container bar">
        <a routerLink="/" class="brand" aria-label="LIGA CUP">
          <img src="assets/liga-cup-logo.png" width="44" height="44" alt="" />
          <span class="wordmark">LIGA <i>CUP</i><small>{{ t().brand.football }}</small></span>
        </a>
        <button appGuide (click)="open.set(false)"></button>
        <button appLanguage class="lang"></button>
        <button #toggle class="menu" type="button" [attr.aria-label]="t().brand.menu" aria-controls="site-nav" [attr.aria-expanded]="open()" (click)="open.set(!open())">
          <span aria-hidden="true">{{ open() ? '×' : '☰' }}</span> <span class="menu-text">{{ t().brand.menu }}</span>
        </button>
        <nav id="site-nav" [class.open]="open()" [attr.aria-label]="t().brand.navigation">
          <a routerLink="/staevner/oversigt" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().nav.tournaments }}</a>
          <a [routerLink]="paths[i18n.language()].about" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().brand.about }}</a>
          <a [routerLink]="paths[i18n.language()].contact" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().brand.contact }}</a>
          @if (!auth.isLoggedIn()) {
            <button type="button" #preferences class="appearance" aria-haspopup="dialog"
              [title]="appearanceTitle()" [attr.aria-label]="appearanceTitle()"
              (click)="appearance.opener.set(open() ? toggle : preferences); open.set(false)">
              <fa-icon [icon]="palette" aria-hidden="true" /><span>{{appearanceTitle()}}</span>
            </button>
            <a class="action secondary login-link" routerLink="/login" [queryParams]="registrationReturn()" routerLinkActive="active">{{ t().nav.signIn }} <span aria-hidden="true">↗</span></a>
            @if(accounts.enabled()){<a class="action primary" routerLink="/signup" [queryParams]="registrationReturn()">{{accounts.da()?'Opret konto':'Create account'}}</a>}
          }
        </nav>
        @if (auth.isLoggedIn()) { <app-account-menu (click)="open.set(false)" /> }
      </div>
    </header>
    }
    <main [attr.id]="workspace() ? null : 'content'" [attr.role]="workspace() ? 'presentation' : null" [class.public-main]="!workspace()" [class.container]="!workspace()" tabindex="-1"><router-outlet /></main>
    @if (!workspace() && routePath() !== '/match-day/matches') {
    <footer><div class="container footer-inner">
      <a routerLink="/" class="wordmark">LIGA <i>CUP</i></a>
      <span>{{ t().brand.slogan }}</span>
      <a routerLink="/staevner/oversigt">{{ t().nav.tournaments }}</a>
      <a [routerLink]="paths[i18n.language()].about">{{ t().brand.about }}</a>
      <a [routerLink]="paths[i18n.language()].contact">{{ t().brand.contact }}</a>
      @if(consent.allows('googleMaps')){
        <button type="button" class="footer-consent" (click)="consent.setAllowed('googleMaps',false)">
          {{ i18n.language()==='da'?'Træk samtykke til Google Maps tilbage':'Withdraw Google Maps consent' }}</button>}
    </div></footer>
    }
    @if (guides.trigger()) { @defer (on immediate) { <app-admin-guide /> } }
    @if (appearance.opener()) {
      <app-drawer #preferencesDrawer width="36rem" [title]="appearanceTitle()" [closeLabel]="accounts.da() ? 'Luk' : 'Close'"
        [primaryLabel]="accounts.da() ? 'Færdig' : 'Done'" (primary)="preferencesDrawer.dismiss()"
        (dismissed)="appearance.opener.set(null)">
        <app-appearance-controls />
      </app-drawer>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './app.scss',
})
export class App {
  protected readonly paths = editorialPaths;
  private readonly editorialPage = signal<EditorialPage | undefined>(undefined);
  protected readonly consent = inject(ExternalContentConsent);
  protected readonly accounts = inject(Accounts);
  protected readonly palette = faPalette;
  protected readonly appearance = inject(Appearance);
  protected readonly appearanceTitle = computed(() => this.accounts.da() ? 'Udseende' : 'Appearance');
  private readonly preferencesDrawer = viewChild<Drawer>('preferencesDrawer');
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly open = signal(false);
  protected readonly registrationReturn = signal<{returnUrl:string}|null>(null);

  protected readonly guides = inject(GuideLauncher);
  private readonly header = viewChild.required<ElementRef<HTMLElement>>('header');
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');

  protected readonly routePath = signal(window.location.pathname);
  protected readonly workspace = computed(() => /^\/(?:match-day\/invitation|admin(?:\/|$))/.test(this.routePath()));
  private readonly routeLabel = signal<((s: Strings) => string) | undefined>(undefined);

  constructor() {
    effect(() => {
      const opener = this.appearance.opener();
      if (opener) this.preferencesDrawer()?.open(opener);
    });
    if(this.auth.isLoggedIn() && !/^\/(admin|preview)(\/|$)/.test(location.pathname)) void this.auth.loadOrganizations();
    if(this.auth.isLoggedIn()) void this.auth.loadDuties();
    const metadata = inject(Meta);
    const publicPage = inject(PublicPage);
    effect(() => {
      const path = this.routePath();
      const listing = publicPage.listing();
      const current = listing && (path === '/' + encodeURIComponent(listing.slug) || path === '/t/' + listing.id) ? listing : null;
      const label = current?.title ?? this.routeLabel()?.(this.t());
      const page = this.editorialPage();
      const description = page === 'about' ? this.t().editorial.aboutIntro
        : page === 'contact' ? this.t().editorial.contactIntro : current?.summary || this.t().commercial.choose;
      document.title = label && page !== 'about' ? label + ' | LIGA CUP' : label || 'LIGA CUP';
      metadata.updateTag({name:'description', content:description});
      document.head.querySelector('link[rel="canonical"]')?.remove();
      for(const field of ['title','description','image','url','type','locale']) metadata.removeTag("property='og:"+field+"'");
      if(path !== '/' && path !== '/staevner/oversigt' && !current && !page) return;
      const url = window.location.origin + path;
      const canonical = document.createElement('link');
      canonical.rel='canonical';canonical.href=url;document.head.append(canonical);
      for(const [key,value] of Object.entries({title:document.title, description, url, type:'website',
        locale:this.i18n.language()==='da'?'da_DK':'en_GB',image:current?.coverUrl ? environment.apiBaseUrl+current.coverUrl : window.location.origin+'/assets/liga-cup-logo.png'}))
        metadata.updateTag({property:'og:'+key,content:value});
    });
    const router = inject(Router);
    router.events.pipe(filter(event => event instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(event => {
        let leaf = router.routerState.snapshot.root;
        while (leaf.firstChild) leaf = leaf.firstChild;
        const page = leaf.data['page'] as EditorialPage | undefined;
        this.editorialPage.set(page);
        if (page) this.i18n.setLanguage(leaf.data['language']);
        this.routeLabel.set(leaf.data['titleLabel']);
        this.open.set(false);
        const path = event.urlAfterRedirects.split(/[?#]/)[0];
        this.registrationReturn.set(leaf.routeConfig?.path===':slug/registration' ? {returnUrl:event.urlAfterRedirects} : null);
        this.routePath.set(path);
      });
  }
  protected skip(event: Event): void {
    event.preventDefault();
    document.getElementById('content')?.focus();
  }
  protected leaveHeader(event: FocusEvent): void {
    if (!this.header().nativeElement.contains(event.relatedTarget as Node | null)) this.open.set(false);
  }
  @HostListener('document:click', ['$event'])
  protected outside(event: Event): void {
    if (this.open() && !this.header().nativeElement.contains(event.target as Node)) this.open.set(false);
  }
  @HostListener('document:keydown.escape')
  protected escape(): void {
    if (this.open()) { this.open.set(false); this.toggle().nativeElement.focus(); }
  }
}
