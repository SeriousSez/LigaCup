import { Component, ElementRef, HostListener, effect, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { AuthService } from './core/auth.service';
import type { Strings } from './core/i18n/strings';
import { I18nService } from './core/i18n/i18n.service';
import { AdminGuide } from './shared/admin-guide';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, AdminGuide],
  template: `
    <a class="skip" href="#content" (click)="skip($event)">{{ t().brand.skip }}</a>
    @if (!workspace()) {
    <header class="site-header" #header (focusout)="leaveHeader($event)">
      <div class="container bar">
        <a routerLink="/" class="brand" aria-label="LigaCup">
          <img src="assets/liga-cup-logo.png" width="44" height="44" alt="" />
          <span class="wordmark">Liga<i>Cup</i><small>{{ t().brand.football }}</small></span>
        </a>
        <button class="lang" type="button" [attr.aria-label]="t().nav.languageLabel" (click)="i18n.toggle()">
          <span [class.current]="i18n.language() === 'da'" lang="da">DA</span> / <span [class.current]="i18n.language() === 'en'" lang="en">EN</span>
        </button>
        <button #toggle class="menu" type="button" aria-controls="site-nav" [attr.aria-expanded]="open()" (click)="open.set(!open())">
          <span aria-hidden="true">{{ open() ? '×' : '☰' }}</span> {{ t().brand.menu }}
        </button>
        <nav id="site-nav" [class.open]="open()" [attr.aria-label]="t().brand.navigation">
          <a routerLink="/staevner/oversigt" routerLinkActive="active" ariaCurrentWhenActive="page" (click)="open.set(false)">{{ t().nav.tournaments }}</a>
          <a routerLink="/" fragment="about" (click)="open.set(false)">{{ t().brand.about }}</a>
          <a routerLink="/" fragment="contact" (click)="open.set(false)">{{ t().brand.contact }}</a>
          @if (auth.isLoggedIn()) {
            <a routerLink="/admin" routerLinkActive="active">{{ t().nav.admin }}</a>
            <button type="button" (click)="open.set(false); auth.logout()">{{ t().nav.signOut }}</button>
          } @else {
            <a class="login-link" routerLink="/login" routerLinkActive="active">{{ t().nav.signIn }} <span aria-hidden="true">↗</span></a>
          }
        </nav>
      </div>
    </header>
    }
    <main [attr.id]="workspace() ? null : 'content'" [attr.role]="workspace() ? 'presentation' : null" [class.public-main]="!workspace()" [class.container]="!workspace()" tabindex="-1"><router-outlet /></main>
    @if (!workspace()) {
    <footer><div class="container footer-inner">
      <a routerLink="/" class="wordmark">Liga<i>Cup</i></a>
      <span>{{ t().brand.slogan }}</span>
      <a routerLink="/staevner/oversigt">{{ t().nav.tournaments }}</a>
      <a routerLink="/" fragment="contact">{{ t().brand.contact }}</a>
    </div></footer>
    }
    @if (showGuide()) { @defer (on immediate) { <app-admin-guide [workspace]="workspace()" /> } }
  `,
  styleUrl: './app.scss',
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly open = signal(false);
  protected readonly workspace = signal(false);
  protected readonly showGuide = signal(false);
  private readonly header = viewChild.required<ElementRef<HTMLElement>>('header');
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');

  private readonly routeLabel = signal<((s: Strings) => string) | undefined>(undefined);

  constructor() {
    effect(() => {
      const label = this.routeLabel()?.(this.t());
      document.title = label ? label + ' | LigaCup' : 'LigaCup';
    });
    const router = inject(Router);
    router.events.pipe(filter(event => event instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(event => {
        let leaf = router.routerState.snapshot.root;
        while (leaf.firstChild) leaf = leaf.firstChild;
        this.routeLabel.set(leaf.data['titleLabel']);
        this.open.set(false);
        const path = event.urlAfterRedirects.split(/[?#]/)[0];
        this.workspace.set(path === '/admin' || path.startsWith('/admin/'));
        this.showGuide.set(!['/', '/staevner/oversigt', '/login'].includes(path));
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
