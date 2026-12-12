import { Component, inject } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentList } from './tournament-list';

@Component({
  selector: 'app-directory',
  imports: [TournamentList],
  template: `
    <header class="page-heading"><h1>{{ t().brand.directory }}</h1><p>{{ t().brand.directoryIntro }}</p></header>
    <app-tournament-list />
  `,
})
export class Directory {
  protected readonly t = inject(I18nService).t;
}
