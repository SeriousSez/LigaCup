import { destinations } from '../core/i18n/guides';
import { Component, DestroyRef, ElementRef, HostListener, afterNextRender, computed, effect, inject, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { NavigationEnd, NavigationStart, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faBookOpen, faBullhorn, faEye, faFutbol, faUsers } from '@fortawesome/free-solid-svg-icons';
import { Accounts } from '../core/accounts';
import { AuthService } from '../core/auth.service';
import { WorkspaceEvent } from '../core/admin.guard';
import { I18nService } from '../core/i18n/i18n.service';
import { Audience, Guide, GuideStep, guideCatalogue } from '../core/i18n/guides';
import { environment } from '../../environments/environment';
import { GuideLauncher } from './guide-button';
import { authorized, completion, destination, organizerLessons, progressKey, readProgress, recommended } from './guide-context';

const anchor = (target: string) => '[data-guide-target="' + target + '"]';
const views = ['tables', 'bracket', 'fixtures', 'pitches'];
const has = (target: string) => !!document.querySelector(anchor(target));
const audienceIcons = { organizer: faBullhorn, participant: faUsers, helper: faFutbol, spectator: faEye };

@Component({
  selector: 'app-admin-guide',
  imports: [FontAwesomeModule],
  templateUrl: './admin-guide.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './admin-guide.scss',
})
export class AdminGuide {
  readonly i = inject(I18nService);
  readonly t = computed(() => this.i.t().adminGuide);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly accounts = inject(Accounts);
  private readonly event = inject(WorkspaceEvent);
  private readonly launcher = inject(GuideLauncher);
  private readonly destroy = inject(DestroyRef);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly username = this.auth.user()?.username;
  private key: string | null = null;
  private readonly dutiesVerified = signal(false);
  private readonly path = signal(location.pathname);
  private readonly rendered = signal(0);
  private readonly verified = signal(false);
  private readonly mode = !environment.production ? 'local' :
    location.origin === 'https://staging.ligacupfodbold.dk' ? 'staging' : 'production';
  private readonly catalogue = computed(() => guideCatalogue(this.i.language(), this.mode, this.accounts.guestRecovery()));
  private readonly context = computed(() => {
    const current = this.event.current();
    const slug = this.path().match(/^\/admin\/(?:org\/plan|tournaments)\/([^/]+)/)?.[1];
    return current && slug === encodeURIComponent(current.slug) ? current : null;
  });
  private readonly access = computed(() => {
    this.rendered();
    const loggedIn = this.verified() && !!this.auth.user() && this.auth.user()?.username === this.username;
    return {
      role: loggedIn && !this.auth.contextFailed() ? this.auth.organization()?.role : undefined,
      create: loggedIn && !this.auth.contextFailed() && this.auth.canCreateTournament(),
      website: loggedIn && this.auth.canViewWebsiteUsers(),
      platform: loggedIn && this.auth.isAdmin() && !this.auth.contextFailed(),
      helper: loggedIn && this.dutiesVerified() && this.auth.matchDay(),
      participant: loggedIn && this.dutiesVerified() && this.accounts.enabled() && this.auth.participant(),
      invitation: this.path() === '/match-day/invitation' && has('invitation'),
      enquiries: environment.enquiriesEnabled
    };
  });

  readonly search = signal('');
  readonly completedGuides = signal<string[]>([]);
  readonly activeGuide = signal<string | null>(null);
  readonly step = signal(0);
  readonly guide = computed(() => this.catalogue().find(g => g.id === this.activeGuide()));
  readonly currentSteps = computed(() => (this.guide()?.steps ?? []).filter(s => this.included().includes(s.id)));
  readonly currentStep = computed(() => this.currentSteps()[this.step()]);
  readonly loading = signal(false);
  readonly missing = signal(false);
  readonly notice = computed(() => {
    const g = this.guide();
    return g?.id === 'squads' ? this.t().players : g?.id === 'venue' ? this.t().noPitch :
      g?.id === 'knockout' ? this.t().selectCategory : g?.access === 'helper' ? this.t().duty : this.t().missing;
  });
  readonly targetRect = signal<{top:number;left:number;width:number;height:number}|null>(null);
  readonly dialogPosition = signal<{top:number|null;left:number;room:number|null}|null>(null);
  private readonly included = signal<string[]>([]);
  private generation = 0;
  private startUrl = '';
  private sport?: string;
  private eventSlug?: string;
  private internalRoute: string | null = null;
  private organization?: number;
  private observer?: MutationObserver;
  private size?: ResizeObserver;
  private target?: HTMLElement;
  private timeout?: number;
  private frame = 0;
  private closed = false;

  readonly lessons = computed(() => this.path().startsWith('/admin')
    ? organizerLessons(this.catalogue(), this.access()) : []);
  readonly sequenceOpen = signal(false);
  readonly inSequence = computed(() => this.sequenceOpen() && !!this.lessons().length && !this.search().trim());
  readonly progress = computed(() => this.t().progress
    .replace('{done}', String(this.lessons().filter(g => this.isGuideCompleted(g)).length))
    .replace('{total}', String(this.lessons().length)));

  toggleSequence() {
    this.sequenceOpen.update(open => !open);
    this.dialog().nativeElement.querySelector('.guide-list')?.scrollTo(0, 0);
  }

  readonly groups = computed(() => {
    if (this.inSequence()) return [{label:this.t().sequence, icon:faBookOpen, cards:this.lessons()}];
    this.rendered();
    const query = this.search().trim().toLowerCase();
    const path = this.path();
    const view = this.router.parseUrl(this.router.url).queryParams['view'] ?? '';
    const ctx = this.context();
    const groups = new Map<string, {label:string; icon:typeof faEye; cards:Guide[]}>();
    const primary: Audience = path.startsWith('/admin') ? 'organizer' : path.startsWith('/match-day/') ? 'helper' :
      path === '/account' || path.startsWith('/checkout/') || path.endsWith('/registration') ? 'participant' : 'spectator';
    const order: (Audience|'recommended')[] = ['recommended',primary,'organizer','participant','helper','spectator'];
    for (const g of this.catalogue()) {
      if (!authorized(g, this.access()) || !this.relevant(g) ||
          ![g.title, g.text, this.t()[g.audience], ...g.steps.map(s => s.title)].join(' ').toLowerCase().includes(query)) continue;
      const group = recommended(g, path, view, ctx?.event.slug, ctx?.slug) ? 'recommended' : g.audience;
      if (!groups.has(group)) groups.set(group, {label:this.t()[group], icon: group === 'recommended' ? faBookOpen : audienceIcons[group], cards:[]});
      groups.get(group)!.cards.push(g);
    }
    return [...groups].sort(([a],[b]) => order.indexOf(a as Audience) - order.indexOf(b as Audience)).map(([,value]) => value);
  });

  private relevant(g: Guide) {
    const path = this.path();
    switch (g.id) {
      case 'discover': return ['/', '/staevner/oversigt', '/login','/about','/om-liga-cup'].includes(path) ||
        has('public-page') || has('match-scoreboard');
      case 'website-users': return path !== destinations.website || has('website-search');
      case 'signup': return path === '/signup' && this.accounts.enabled();
      case 'register': return path.endsWith('/registration') && !path.startsWith('/admin/') && has('entries');
      case 'reference': return path.endsWith('/registration') && has('receipt');
      case 'checkout': return /^\/(checkout|payment)\//.test(path) && has('checkout-status');
      case 'contact': return environment.enquiriesEnabled && has('topic');
      case 'entry-options': return has('categories') && !path.startsWith('/admin');
      case 'overview': case 'fixtures': case 'knockout': case 'connectivity': return has('tournament-header');
      case 'share': return has('share');
      case 'match': return has('match-scoreboard');
      case 'duties': return !has('match-id');
      case 'finish': return has('finish');
      case 'score': return has('match-id') && !this.finished();
      case 'my-entries': return !document.querySelector('[data-verified="false"]');
      default: return true;
    }
  }

  emptyMessage() {
    if (this.search().trim()) return this.t().empty;
    if (!this.verified()) return this.t().loading;
    return this.path() === '/match-day/matches' ? this.t().duty : this.t().unavailable;
  }

  finished() { return document.querySelector(anchor('match-id'))?.getAttribute('data-match-status') === 'Finished'; }
  private hasView(view: string) { return !!document.querySelector('[data-guide-tab="' + view + '"]'); }
  private stepsFor(g: Guide) {
    return g.steps.filter(s => {
      if (s.target === 'calendar') return this.path() === '/';
      if (s.target === 'event-name' && has('wizard')) return has(s.target);
      if (s.target === 'entry-teams') return has(s.target);
      if (s.target === 'match-events') return has(s.target);
      if (s.target === 'teams' || s.target === 'tournaments') return !document.querySelector('[data-verified="false"]');
      if (s.optional && views.includes(s.page)) return this.hasView(s.page);
      return true;
    });
  }
  reason(g: Guide): string {
    const t = this.t(), ctx = this.context(), path = this.path();
    const cup = ctx?.categories.find(c => c.slug === ctx.slug) ?? ctx?.event;
    if (g.access === 'helper' && path !== '/match-day/matches') return t.duty;
    if (g.id === 'duties' && !has('match-filter')) return t.duty;
    if (g.id === 'signup' && !has('signup')) return t.loading;
    if (document.querySelector('[data-guide-editing]') && g.steps.some(s =>
      s.page !== 'here' && destination(s.page,ctx?.event.slug,ctx?.slug) !== path)) return t.finishEditing;
    if (g.access === 'participant' && path !== '/account') return t.account;
    if (g.audience === 'organizer') {
      if (!path.startsWith('/admin')) return t.openAdmin;
      if (!destination(g.steps[0].page, ctx?.event.slug, ctx?.slug)) return t.selectCup;
      if (['helpers','events','live'].includes(g.id) && ['Archived','Completed'].includes(cup?.status ?? '')) return t.closed;
      if (['events','squads'].includes(g.id) && !cup?.trackPlayers) return t.players;
      if (['events','live'].includes(g.id) && !cup?.matchCount) return t.noMatches;
      if (g.id === 'qr' && (document.querySelector(anchor('readiness'))?.getAttribute('data-publication') ?? ctx?.event.publication) !== 'Published') return t.published;
    }
    if (['overview','fixtures','connectivity'].includes(g.id) && !this.hasView('fixtures')) return t.noMatches;
    if (!this.stepsFor(g).length) return t.selectCategory;
    return '';
  }

  constructor() {
    this.router.events.pipe(takeUntilDestroyed()).subscribe(event => {
      if (event instanceof NavigationStart && event.url !== this.internalRoute) this.close();
      if (event instanceof NavigationEnd) this.path.set(event.urlAfterRedirects.split(/[?#]/)[0]);
    });
    effect(() => {
      const guide = this.guide();
      if (this.username !== this.auth.user()?.username || (guide && (!authorized(guide, this.access()) ||
          (guide.audience === 'organizer' && this.organization !== this.auth.organization()?.id)))) this.close();
      this.i.language();
      this.refreshTarget();
    });
    afterNextRender(() => {
      const dialog = this.dialog().nativeElement;
      dialog.showModal();
      this.size = new ResizeObserver(() => this.refreshTarget());
      this.size.observe(dialog);
      this.observer = new MutationObserver(records => {
        if (records.every(r => dialog.contains(r.target))) return;
        this.rendered.update(n => n + 1);
        if (this.currentStep() && !this.internalRoute && !this.missing()) this.resolveTarget();
      });
      this.observer.observe(document.body, {subtree:true, childList:true, attributes:true,
        attributeFilter:['open','hidden','data-match-status','data-guide-target','data-publication']});
      void this.checkAccess();
    });
    const timer = window.setInterval(() => { if (!this.internalRoute) void this.checkAccess(); }, 30000);
    this.destroy.onDestroy(() => {
      clearInterval(timer);
      this.observer?.disconnect();
      this.size?.disconnect();
      this.resetTarget();
    });
  }

  private async checkAccess() {
    if (!this.verified()) {
      this.key = await progressKey(this.username);
      if (this.key) this.completedGuides.set(readProgress(localStorage, this.key));
    }
    if (this.username) {
      const [, duties] = await Promise.all([this.auth.loadOrganizations(true), this.auth.loadDuties()]);
      this.dutiesVerified.set(!!duties);
    }
    this.verified.set(true);
  }

  isGuideCompleted(g: Guide) { return this.completedGuides().includes(completion(g)); }
  private markGuideCompleted(g: Guide) {
    const existing = this.key ? readProgress(localStorage,this.key) : [];
    const saved = [...new Set([...existing, ...this.completedGuides(), completion(g)])];
    this.completedGuides.set(saved);
    try { if (this.key) localStorage.setItem(this.key, JSON.stringify(saved)); } catch { /* Optional local history. */ }
  }

  startGuide(g: Guide) {
    if (!authorized(g,this.access()) || !this.relevant(g) || this.reason(g)) return;
    this.organization = this.auth.organization()?.id;
    this.startUrl = this.router.url;
    this.eventSlug = this.context()?.event.slug;
    this.sport = this.context()?.slug;
    this.included.set(this.stepsFor(g).map(s => s.id));
    this.activeGuide.set(g.id);
    void this.goToStep(0);
  }
  openLibrary() {
    this.resetTarget();
    this.sequenceOpen.set(false);
    this.activeGuide.set(null);
    this.step.set(0);
    this.search.set('');
    this.focus('input');
  }
  close(continueHere = false) {
    if (this.closed) return;
    const target = continueHere ? this.target : undefined;
    this.closed = true;
    this.resetTarget();
    this.dialog().nativeElement.close();
    const launcher = this.launcher.trigger();
    this.launcher.trigger.set(null);
    // Hand back focus only on explicit request. Never activate a control or choose a child for the user.
    if (target?.isConnected && !target.matches(':disabled') && target.getClientRects().length) {
      const temporary = target.tabIndex < 0 && !target.hasAttribute('tabindex');
      if (temporary) target.setAttribute('tabindex', '-1');
      target.focus({preventScroll:true});
      if (temporary) target.removeAttribute('tabindex');
      if (document.activeElement === target) return;
    }
    (launcher?.isConnected ? launcher : document.querySelector<HTMLElement>('button[appGuide]'))?.focus({preventScroll:true});
  }
  private focus(selector: string) {
    requestAnimationFrame(() => {
      if (!this.closed) this.dialog().nativeElement.querySelector<HTMLElement>(selector)?.focus({preventScroll:true});
    });
  }
  previous() { if (this.step() > 0) void this.goToStep(this.step()-1); }
  next() {
    const g = this.guide();
    if (!g || this.loading() || !authorized(g,this.access()) || (!this.target?.isConnected && !this.currentStep()?.optional)) return;
    if (this.step()+1 < this.currentSteps().length) void this.goToStep(this.step()+1);
    else {
      if (this.target || this.currentSteps().some(s => !s.optional)) this.markGuideCompleted(g);
      this.close();
    }
  }
  private routeFor(step: GuideStep): string | null {
    if (step.page === 'here') return this.startUrl;
    if (step.page === 'create' && has('wizard')) return this.router.url;
    if (views.includes(step.page)) {
      if (!this.hasView(step.page)) return null;
      const tree = this.router.parseUrl(this.router.url);
      tree.queryParams['view'] = step.page;
      return this.router.serializeUrl(tree);
    }
    const path = destination(step.page, this.eventSlug, this.sport);
    if (path === this.startUrl.split(/[?#]/)[0]) return this.startUrl;
    if (!path || path === this.path()) return path ? this.router.url : null;
    // Never carry private checkout, invitation or account parameters to another page.
    return path;
  }

  private async goToStep(index: number) {
    this.resetTarget();
    const generation = this.generation;
    this.step.set(index);
    this.loading.set(true);
    const step = this.currentStep()!;
    const route = this.routeFor(step);
    const dialog = this.dialog().nativeElement;
    if (route && route !== this.router.url) {
      this.internalRoute = route;
      // Leave the native top layer free for the application's unsaved-changes dialog.
      dialog.close();
      let navigated = false;
      try { navigated = await this.router.navigateByUrl(route); } catch { /* Guard or lazy route failure. */ }
      this.internalRoute = null;
      if (this.closed || generation !== this.generation) return;
      if (!navigated || this.router.url !== route) { this.close(); return; }
      dialog.showModal();
    }
    this.focus('.guide-close');
    if (!route) { this.unavailable(); return; }
    this.timeout = window.setTimeout(() => this.unavailable(), 3200);
    requestAnimationFrame(() => { if (generation === this.generation) this.resolveTarget(); });
  }

  private resetTarget() {
    this.generation++;
    window.clearTimeout(this.timeout);
    cancelAnimationFrame(this.frame);
    if (this.target) this.size?.unobserve(this.target);
    this.target = undefined;
    this.targetRect.set(null);
    this.dialogPosition.set(null);
    this.loading.set(false);
    this.missing.set(false);
  }
  private unavailable() {
    this.resetTarget();
    this.missing.set(true);
  }

  private resolveTarget() {
    const step = this.currentStep();
    if (!step || this.closed || this.internalRoute || this.missing()) return;
    const elements = document.querySelectorAll<HTMLElement>(anchor(step.target));
    const element = elements.length === 1 ? elements[0] : null;
    if (element) {
      const panel = element.closest('details');
      if (panel && !panel.open) panel.open = true;
    }
    if (!element || !element.getClientRects().length || !element.offsetWidth || !element.offsetHeight) {
      if (this.target) this.unavailable();
      return;
    }
    if (element === this.target) { this.refreshTarget(); return; }
    clearTimeout(this.timeout);
    this.target = element;
    this.size?.observe(element);
    this.loading.set(false);
    element.scrollIntoView({block:element.offsetHeight > innerHeight / 2 ? 'start' : 'center',inline:'nearest',behavior:'instant'});
    // On short screens a centered label can disappear behind the footer. Make room
    // below it first, without scrolling a dialog or a nested workspace out of view.
    if (innerHeight <= 700 && element.offsetHeight < innerHeight / 3) {
      const header = document.querySelector('[data-guide-header]')?.getBoundingClientRect().bottom ?? 0;
      const shift = element.getBoundingClientRect().top - header - 24;
      if (shift > 0) window.scrollBy({top:shift,behavior:'instant'});
    }
    this.refreshTarget();
  }

  @HostListener('window:resize')
  @HostListener('document:scroll')
  refreshTarget() {
    cancelAnimationFrame(this.frame);
    if (!this.target || this.closed) return;
    this.frame = requestAnimationFrame(() => {
      const el = this.target;
      if (!el?.isConnected || this.closed) return;
      let rect = el.getBoundingClientRect();
      const dialog = this.dialog().nativeElement;
      const gap = 12, margin = 6, w = innerWidth, h = innerHeight;
      const header = document.querySelector('[data-guide-header]')?.getBoundingClientRect().bottom ?? 0;
      if (rect.bottom <= header || rect.top >= h || rect.left >= w || rect.right <= 0) {
        el.scrollIntoView({block:'center', inline:'nearest', behavior:'instant'});
        rect = el.getBoundingClientRect();
      }
      const top = Math.max(header + 2, rect.top - margin, 0);
      const left = Math.max(2, rect.left - margin);
      const right = Math.min(w - 2, rect.right + margin);
      const bottom = Math.min(h - 2, rect.bottom + margin);
      if (bottom <= top || right <= left) { this.unavailable(); return; }
      const dw = dialog.offsetWidth, dh = dialog.offsetHeight;
      const beside = right + dw + 2*gap <= w || left >= dw + 2*gap;
      const x = beside ? (right + dw + 2*gap <= w ? right+gap : left-gap-dw) :
        Math.max(gap, Math.min(w-gap-dw,(left+right-dw)/2));
      // Reserve a strip for the target on phones even when the panel is taller than the screen.
      // Pin the lower edge when placing below the target. Reflow can change the
      // height between measuring a resized dialog and applying the next frame.
      const below = !beside && (h-bottom >= top || h-bottom >= dh+2*gap);
      const y = beside ? Math.min(top,h-gap-dh) : gap;
      // A page at its scroll limit cannot always move the target. Cap the body
      // against the larger gap while keeping the heading and actions reachable.
      const room = !beside && bottom-top < h/3
        ? Math.min(h-2*gap, Math.max(232, Math.floor(Math.max(top,h-bottom)-2*gap))) : null;
      this.dialogPosition.set({top:below ? null : Math.max(gap,y),left:x,room});
      this.targetRect.set({top,left,width:right-left,height:bottom-top});
    });
  }
}
