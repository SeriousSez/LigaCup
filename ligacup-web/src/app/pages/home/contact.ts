import { Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { GeneralContacts } from './general-contacts';

@Component({
  selector: 'app-contact',
  imports: [RouterLink, GeneralContacts],
  template: `
    @let words = t().editorial;
    <article class="contact-sheet">
      <header><h1>{{ t().brand.contact }}</h1><p class="lead">{{ words.contactIntro }}</p></header>
      <section class="mail"><h2>{{ words.generalEmail }}</h2><app-general-contacts /></section>
      <div class="contact-topics">
        <section><h2>{{ words.participation }}</h2><p>{{ words.participationCopy }}</p>
          <a class="action outlined" routerLink="/staevner/oversigt">{{ t().brand.directory }} <span aria-hidden="true">→</span></a>
        </section>
        <section><h2>{{ words.collaborations }}</h2><p>{{ words.collaborationsCopy }}</p></section>
      </div>
    </article>
  `,
  styleUrl: './editorial.scss',
})
export class ContactPage {
  protected readonly t = inject(I18nService).t;
}
