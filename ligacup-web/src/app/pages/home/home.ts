import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentList } from './tournament-list';

@Component({
  selector: 'app-home',
  imports: [RouterLink, TournamentList],
  template: `
    <section class="hero">
      <div class="copy">
        <h1>{{ t().brand.sloganLead }} <em>{{ t().brand.sloganFinish }}</em></h1>
        <p>{{ t().brand.intro }}</p>
        <a class="action primary" routerLink="/staevner/oversigt">{{ t().brand.browse }} <span aria-hidden="true">→</span></a>
      </div>
      <div class="pitch-poster" aria-hidden="true">
        <div class="field"><div class="pitch-art"></div><i class="player p1"></i><i class="player p2"></i><i class="player p3"></i></div>
        <div class="poster-mark"></div>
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
      <div class="experience"><h2>{{ t().brand.experience }}</h2><p>{{ t().brand.experienceCopy }}</p>
        <dl><div><dt>{{ t().brand.schedule }}</dt><dd>{{ t().brand.fixturesCopy }}</dd></div>
        <div><dt>{{ t().brand.standings }}</dt><dd>{{ t().brand.standingsCopy }}</dd></div></dl>
      </div>
    </section>
    <section id="contact" class="contact"><h2>{{ t().brand.contact }}</h2><p>{{ t().brand.contactCopy }}</p></section>
  `,
  styleUrl: './home.scss',
})
export class Home {
  protected readonly t = inject(I18nService).t;
}
