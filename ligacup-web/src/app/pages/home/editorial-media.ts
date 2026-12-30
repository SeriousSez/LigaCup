import { Component, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { I18nService, type Language } from '../../core/i18n/i18n.service';
import { VideoPlayer } from '../../shared/video-player';

type Photo = { kind: 'photo'; src: string; label: Record<Language, string> };
type Film = { kind: 'video'; src: string; label: Record<Language, string>; poster?: string };

// Add individual assets here only after editorial and rights approval.
export const approvedMedia: { home?: Photo | Film; about?: Photo | Film; portrait?: Photo } = {};

@Component({
  selector: 'app-editorial-media',
  imports: [VideoPlayer],
  template: `
    @let asset = media();
    @if (asset.kind === 'photo') {
      <img [src]="asset.src" [alt]="asset.label[language()]" />
    } @else {
      <app-video-player [videoId]="videoId()" [src]="asset.src" [title]="asset.label[language()]" [poster]="asset.poster || ''" />
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: ':host, img { display: block; } img { width: 100%; height: auto; }',
})
export class EditorialMedia {
  readonly media = input.required<Photo | Film>();
  readonly videoId = input('tournament-film');
  protected readonly language = inject(I18nService).language;
}
