import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { editorialPaths } from '../../core/editorial-pages';
import { I18nService } from '../../core/i18n/i18n.service';
import { approvedMedia, EditorialMedia } from './editorial-media';

@Component({
  selector: 'app-about',
  imports: [RouterLink, EditorialMedia],
  template: `
    @let words = t().editorial;
    <header class="about-intro">
      <div class="intro-copy">
        <p class="eyebrow">{{ t().brand.about }}</p>
        <h1>{{ t().brand.aboutHeading }}</h1>
        <p class="lead">{{ words.aboutIntro }}</p>
      </div>
      <div class="illustration">
        @if (media.about; as asset) { <app-editorial-media [media]="asset" /> }
        @else { <div class="pitch-art" aria-hidden="true"></div><img class="crest" src="/assets/liga-cup-logo.png" alt=""> }
      </div>
    </header>
    <section class="story" [class.with-portrait]="media.portrait">
      <div><h2>{{ words.organizerHeading }}</h2>
        <p>{{ words.organizerIntro }}</p><p>{{ words.organizerAim }}</p>
        <a class="text-link" [routerLink]="paths[language()].contact">{{ words.contactUs }} <span aria-hidden="true">→</span></a>
      </div>
      @if (media.portrait; as portrait) { <app-editorial-media [media]="portrait" /> }
    </section>
    <section class="matchday">
      <h2>{{ words.matchday }}</h2>
      <div class="groups">
        <section><h3>{{ words.players }}</h3><p>{{ words.playersCopy }}</p></section>
        <section><h3>{{ words.coaches }}</h3><p>{{ words.coachesCopy }}</p></section>
        <section><h3>{{ words.families }}</h3><p>{{ words.familiesCopy }}</p></section>
      </div>
      <a class="action primary" routerLink="/staevner/oversigt" [queryParams]="{view:'upcoming'}">{{ t().brand.upcoming }} <span aria-hidden="true">→</span></a>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './editorial.scss',
})
export class About {
  private readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly language = this.i18n.language;
  protected readonly paths = editorialPaths;
  protected readonly media = approvedMedia;
}
