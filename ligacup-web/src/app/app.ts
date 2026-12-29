import { editorialPaths, type EditorialPage } from './core/editorial-pages';
import { ExternalContentConsent } from './core/external-content-consent';
import { PublicPage } from './core/public-page';
import { environment } from '../environments/environment';
import { Meta } from '@angular/platform-browser';
import { LanguageButton } from './shared/language-button';
import { Component, ElementRef, HostListener, effect, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { Accounts } from './core/accounts';
import { AuthService } from './core/auth.service';
import type { Strings } from './core/i18n/strings';
import { I18nService } from './core/i18n/i18n.service';
import { AdminGuide } from './shared/admin-guide';

@Component({
  selector: 'app-root',
  imports: [LanguageButton, RouterOutlet, RouterLink, RouterLinkActive, AdminGuide],
  template: `
    <a class="skip" href="#content" (click)="skip($event)">{{ t().brand.skip }}</a>
    @if (!workspace()) {
    <header class="site-header" #header (focusout)="leaveHeader($event)">
      <div class="container bar">
        <a routerLink="/" class="brand" aria-label="LIGA CUP">
          <img src="assets/liga-cup-logo.png" width="44" height="44" alt="" />
          <span class="wordmark">LIGA <i>CUP</i><small>{{ t().brand.football }}</small></span>
        </a>
        <button appLanguage class="lang"></button>
        <button #toggle class="menu" type="button" aria-controls="site-nav" [attr.aria-expanded]="open()" (click)="open.set(!open())">
          <span aria-hidden="true">{{ open() ? '×' : '☰' }}</span> {{ t().brand.menu }}
        </button>
        <nav id="site-nav" [class.open]="open()" [attr.aria-label]="t().brand.navigation">
          <a routerLink="/staevner/oversigt" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().nav.tournaments }}</a>
          <a [routerLink]="paths[i18n.language()].about" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().brand.about }}</a>
          <a [routerLink]="paths[i18n.language()].contact" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().brand.contact }}</a>
          @if (auth.isLoggedIn()) {
            @if(accounts.availability()!=='disabled'){<a routerLink="/account" routerLinkActive="active" (click)="open.set(false)">{{accounts.da()?'Min konto':'My account'}}</a>}
            @if(auth.matchDay()){<a routerLink="/match-day/matches" routerLinkActive="active">{{accounts.da()?'Mine kampe':'My matches'}}</a>}
            @if(auth.canAdminister()){<a routerLink="/admin" routerLinkActive="active" (click)="open.set(false)">{{ t().nav.admin }}</a>}
            <button type="button" (click)="open.set(false); auth.logout()">{{ t().nav.signOut }}</button>
          } @else {
            <a class="action secondary login-link" routerLink="/login" [queryParams]="registrationReturn()" routerLinkActive="active">{{ t().nav.signIn }} <span aria-hidden="true">↗</span></a>
            @if(accounts.enabled()){<a class="action primary" routerLink="/signup">{{accounts.da()?'Opret konto':'Create account'}}</a>}
          }
        </nav>
      </div>
    </header>
    }
    <main [attr.id]="workspace() ? null : 'content'" [attr.role]="workspace() ? 'presentation' : null" [class.public-main]="!workspace()" [class.container]="!workspace()" tabindex="-1"><router-outlet /></main>
    @if (!workspace()) {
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
    @if (showGuide()) { @defer (on immediate) { <app-admin-guide [spectator]="spectator()" [workspace]="workspace()" /> } }
  `,
  styleUrl: './app.scss',
})
export class App {
  protected readonly paths = editorialPaths;
  private readonly editorialPage = signal<EditorialPage | undefined>(undefined);
  protected readonly consent = inject(ExternalContentConsent);
  protected readonly accounts = inject(Accounts);
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly open = signal(false);
  protected readonly registrationReturn = signal<{returnUrl:string}|null>(null);
  protected readonly spectator = signal(false);
  protected readonly workspace = signal(false);
  protected readonly showGuide = signal(false);
  private readonly header = viewChild.required<ElementRef<HTMLElement>>('header');
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');

  private readonly routePath = signal(window.location.pathname);
  private readonly routeLabel = signal<((s: Strings) => string) | undefined>(undefined);

  constructor() {
    if(this.auth.isLoggedIn() && !location.pathname.startsWith('/admin')) void this.auth.loadOrganizations();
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
        this.spectator.set([':slug', 't/:publicId', ':slug/matches/:matchId'].includes(leaf.routeConfig?.path ?? ''));
        this.workspace.set(path.startsWith('/match-day/') || path === '/admin' || path.startsWith('/admin/'));
        this.showGuide.set(!path.startsWith('/match-day/') && !page && !path.startsWith('/account') && !path.startsWith('/checkout/') && !path.startsWith('/payment') && path!=='/signup' && !['/', '/staevner/oversigt', '/login'].includes(path));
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
