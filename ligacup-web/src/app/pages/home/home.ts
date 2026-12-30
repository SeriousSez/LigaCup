import { enquiries } from '../../core/enquiries';
import { environment } from '../../../environments/environment';
import { Component, computed, inject, ChangeDetectionStrategy } from '@angular/core';
import { editorialPaths } from '../../core/editorial-pages';
import { approvedMedia, EditorialMedia } from './editorial-media';
import { GeneralContacts } from './general-contacts';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentList } from './tournament-list';

@Component({
  selector: 'app-home',
  imports: [RouterLink, TournamentList, EditorialMedia, GeneralContacts],
  template: `
    <section class="hero">
      <div class="container hero-inner">
        <div class="copy">
          <h1 [attr.lang]="i18n.language()"><span>{{ t().brand.sloganLead }}</span>
            <em>@for (line of finishLines(); track line) { <span>{{ line }} </span> }</em></h1>
          <p>{{ t().commercial.choose }}</p>
          <a class="action primary" routerLink="/staevner/oversigt" [queryParams]="{view:'upcoming'}">{{ t().brand.browse }} <span aria-hidden="true">→</span></a>
        </div>
        <div class="pitch-poster">
          <div class="field"><div class="pitch-art"></div><i class="player p1"></i><i class="player p2"></i><i class="player p3"></i></div>
          <div class="poster-mark"></div>
          @if (media.home; as asset) { <app-editorial-media [media]="asset" /> }
        </div>
      </div>
    </section>
    <div class="container">
      <section class="calendar">
        <div data-guide-target="calendar" class="section-title"><h2>{{ t().brand.upcoming }}</h2>
          <a routerLink="/staevner/oversigt">{{ t().brand.all }} <span aria-hidden="true">→</span></a>
        </div>
        <app-tournament-list [upcoming]="true" />
      </section>
      <section class="editorial" id="about">
        <div><h2>{{ t().brand.about }}</h2><h3>{{ t().brand.aboutHeading }}</h3><p>{{ t().brand.aboutCopy }}</p>
          <a class="detail-link" [routerLink]="paths[i18n.language()].about">{{ t().editorial.readAbout }} <span aria-hidden="true">→</span></a>
        </div>
        <div class="experience"><h2>{{ t().commercial.experience }}</h2><p>{{ t().commercial.experienceCopy }}</p>
          <dl><div><dt>{{ t().brand.schedule }}</dt><dd>{{ t().brand.fixturesCopy }}</dd></div>
          <div><dt>{{ t().brand.standings }}</dt><dd>{{ t().brand.standingsCopy }}</dd></div></dl>
        </div>
      </section>
      <section id="contact" class="contact">
        <div><h2>{{ enabled ? club().invitation : t().commercial.contactHeading }}</h2>
          <p>{{ enabled ? club().invitationCopy : t().editorial.homeContact }}</p>
          <a [class]="enabled ? 'action primary' : 'detail-link'" [routerLink]="paths[i18n.language()].contact">{{ enabled ? club().action : t().editorial.contactUs }} <span aria-hidden="true">→</span></a>
        </div>
        <app-general-contacts />
      </section>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './home.scss',
})
export class Home {
  protected readonly media = approvedMedia;
  protected readonly enabled = environment.enquiriesEnabled;
  protected readonly paths = editorialPaths;
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly club = computed(() => enquiries[this.i18n.language()]);
  protected finishLines() { return this.i18n.language() === 'da' ? this.t().brand.sloganFinish.split(' ') : [this.t().brand.sloganFinish]; }
}
