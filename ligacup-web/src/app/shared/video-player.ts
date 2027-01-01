import { Component, computed, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faPause, faPlay } from '@fortawesome/free-solid-svg-icons';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'app-video-player',
  imports: [FontAwesomeModule],
  host: { '[class.montage]': 'montage()' },
  template: `
    <video #video [id]="videoId()" [class.hero-video]="montage()" [attr.src]="montage() ? src() : null"
      [attr.poster]="poster() || null" [autoplay]="montage()" [muted]="montage()" [loop]="montage()"
      [controls]="!montage() && started()" preload="none" playsinline crossorigin="use-credentials"
      [attr.aria-hidden]="montage() ? 'true' : null" [attr.aria-label]="title() || null"
      (play)="started.set(true); sync(video)" (pause)="sync(video)" (ended)="sync(video)"
      (emptied)="sync(video)" (error)="sync(video); mediaError.emit()"></video>
    <button class="toggle" type="button" [attr.aria-label]="actionLabel()" [attr.aria-controls]="videoId()"
      (click)="toggle(video)">
      <fa-icon [icon]="playing() ? pauseIcon : playIcon" aria-hidden="true" />
    </button>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host { display: block; position: relative; aspect-ratio: 16/9; background: var(--masthead); }
    :host(.montage) { position: absolute; inset: 0; aspect-ratio: auto; background: transparent; }
    video { display: block; width: 100%; height: 100%; object-fit: cover; }
    .toggle {
      position: absolute; inset: 0; margin: auto; width: 3rem; height: 3rem; padding: 0;
      display: grid; place-items: center; border: 0; border-radius: 50%; color: var(--on-forest);
      background: var(--media-control); backdrop-filter: blur(4px);
      font-size: 1.15rem; line-height: 1; transition: opacity 140ms ease;
    }
    :host(.montage) .toggle { inset: auto 1rem 1rem auto; }
    .toggle:active:not(:disabled) { transform: none; }
    .toggle:focus-visible { outline: 3px solid var(--on-forest); outline-offset: 2px; box-shadow: 0 0 0 6px var(--on-highlight); }
    @media (hover: hover) and (pointer: fine) and (not (any-pointer: coarse)) {
      .toggle { opacity: 0; }
      :host(:hover) .toggle, .toggle:focus-visible { opacity: 1; }
    }
    @media (prefers-reduced-motion: reduce) { .toggle { transition: none; } }
  `,
})
export class VideoPlayer {
  readonly src = input.required<string>();
  readonly videoId = input.required<string>();
  readonly poster = input('');
  readonly title = input('');
  readonly montage = input(false);
  readonly mediaError = output<void>();

  protected readonly playIcon = faPlay;
  protected readonly pauseIcon = faPause;
  protected readonly playing = signal(false);
  protected readonly started = signal(false);
  private readonly t = inject(I18nService).t;
  protected readonly actionLabel = computed(() => {
    const action = this.playing() ? this.t().commercial.pause : this.t().commercial.play;
    return this.title() ? action + ' · ' + this.title() : action;
  });

  protected sync(video: HTMLVideoElement) {
    this.playing.set(!video.paused && !video.ended && !video.error);
  }

  protected toggle(video: HTMLVideoElement) {
    if (!video.paused && !video.ended && !video.error) {
      video.pause();
      return;
    }
    // Dated recordings request their first bytes only after a playback gesture.
    if (!video.hasAttribute('src') || video.error) video.src = this.src();
    void video.play().catch(() => this.sync(video));
  }
}
