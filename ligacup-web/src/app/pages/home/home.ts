import { HttpClient } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, of } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Contact } from '../../core/commercial';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentList } from './tournament-list';

@Component({
  selector: 'app-home',
  imports: [RouterLink, TournamentList],
  template: `
    <section class="hero">
      <div class="copy">
        <h1 [attr.lang]="i18n.language()"><span>{{ t().brand.sloganLead }}</span>
          <em>@for (line of finishLines(); track line) { <span>{{ line }} </span> }</em></h1>
        <p>{{ t().commercial.choose }}</p>
        <a class="action primary" routerLink="/staevner/oversigt" [queryParams]="{view:'upcoming'}">{{ t().brand.browse }} <span aria-hidden="true">→</span></a>
      </div>
      <div class="pitch-poster">
        <div class="field"><div class="pitch-art"></div><i class="player p1"></i><i class="player p2"></i><i class="player p3"></i></div>
        <div class="poster-mark"></div>
        @if (files().includes('hero.mp4') && !staticOnly() && !failed()) {
          <video #hero class="hero-video" [src]="media + 'hero.mp4'" [poster]="poster('hero')" autoplay [muted]="true" loop playsinline crossorigin="use-credentials"
            aria-hidden="true" (error)="failed.set(true)" (play)="paused.set(false)" (pause)="paused.set(true)"></video>
          <button class="play-toggle" type="button" (click)="hero.paused ? hero.play() : hero.pause()">{{ paused() ? t().commercial.play : t().commercial.pause }}</button>
        }
      </div>
    </section>
    <section class="calendar">
      <div class="section-title"><h2>{{ t().brand.upcoming }}</h2>
        <a routerLink="/staevner/oversigt">{{ t().brand.all }} <span aria-hidden="true">→</span></a>
      </div>
      <app-tournament-list [upcoming]="true" />
    </section>
    <section class="editorial" id="about">
      <div><h2>{{ t().brand.about }}</h2><h3>{{ t().brand.aboutHeading }}</h3><p>{{ t().brand.aboutCopy }}</p></div>
      <div class="experience"><h2>{{ t().commercial.experience }}</h2><p>{{ t().commercial.experienceCopy }}</p>
        <dl><div><dt>{{ t().brand.schedule }}</dt><dd>{{ t().brand.fixturesCopy }}</dd></div>
        <div><dt>{{ t().brand.standings }}</dt><dd>{{ t().brand.standingsCopy }}</dd></div></dl>
      </div>
    </section>
    @if (files().includes('june.mp4') || files().includes('august.mp4')) {
      <section class="recordings">@for (clip of clips; track clip) { @if(files().includes(clip + '.mp4')) {
        <figure><figcaption>LigaCup · {{ t().commercial[clip] }}</figcaption>
        @if(playing().includes(clip)) { <video controls playsinline autoplay crossorigin="use-credentials" [src]="media + clip + '.mp4'" [attr.aria-label]="t().commercial[clip]"></video> }
        @else { <button type="button" (click)="playClip(clip)">
          @if(poster(clip)){<img [src]="poster(clip)" alt="" loading="lazy">}<span>{{ t().commercial.play }} · {{ t().commercial[clip] }}</span></button> }</figure> } }</section>
    }
    <section id="contact" class="contact"><div><h2>{{ t().commercial.contactHeading }}</h2><p>{{ t().brand.contact }}</p></div>
      <div>@for(c of contacts(); track c.email){ <a [href]="'mailto:'+c.email">{{ c.label || c.email }} @if(c.label){ · {{ c.email }} }</a> }
      @empty { <p>{{ t().commercial.noContacts }}</p> }</div></section>
  `,
  styleUrl: './home.scss',
})
export class Home {
  private readonly http = inject(HttpClient);
  readonly media = environment.apiBaseUrl + '/api/review-media/';
  readonly files = toSignal((!environment.production || environment.apiBaseUrl === 'https://staging.api.ligacupfodbold.dk')
    ? this.http.get<string[]>(environment.apiBaseUrl + '/api/review-media', {withCredentials:true}).pipe(catchError(() => of<string[]>([])))
    : of<string[]>([]), {initialValue: [] as string[]});
  readonly contacts = toSignal(this.http.get<Contact[]>(environment.apiBaseUrl + '/api/contact').pipe(catchError(() => of([]))), {initialValue: [] as Contact[]});
  readonly clips = ['june','august'] as const;
  readonly playing = signal<string[]>([]);
  readonly failed = signal(false);
  readonly paused = signal(false);
  readonly staticOnly = signal(true);
  playClip(clip: string) { this.playing.update(items => [...items, clip]); }
  poster(key:string) { return this.files().includes(key+'.jpg') ? this.media+key+'.jpg' : ''; }
  constructor() {
    const preference = matchMedia('(prefers-reduced-motion: reduce), (max-width: 700px)');
    const network = (navigator as Navigator & {connection?: {saveData?:boolean; effectiveType?:string}}).connection;
    const update = () => this.staticOnly.set(preference.matches || !!network?.saveData || /2g/.test(network?.effectiveType || ''));
    update(); preference.addEventListener('change', update);
    inject(DestroyRef).onDestroy(() => preference.removeEventListener('change',update));
  }
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected finishLines() { return this.i18n.language() === 'da' ? this.t().brand.sloganFinish.split(' ') : [this.t().brand.sloganFinish]; }
}
