import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../../core/i18n/i18n.service';
import { TournamentList } from './tournament-list';

@Component({
  selector: 'app-directory',
  imports: [TournamentList],
  styles: `
    .page-heading { padding:clamp(1.15rem, 3vw, 2.35rem); margin-bottom:1.5rem; }
    .page-heading p { color:var(--muted-on-forest); }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <header class="page-heading event-banner"><h1>{{ t().brand.directory }}</h1><p>{{ t().commercial.choose }}</p></header>
    <app-tournament-list />
  `,
})
export class Directory {
  protected readonly t = inject(I18nService).t;
}
