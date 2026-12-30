import { Component, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { Contact } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
  selector: 'section[tournamentContacts]',
  template: `
    <h2>{{ t().commercial.contacts }}</h2>
    @for (contact of tournamentContacts(); track contact.email) {
      <a [href]="'mailto:' + contact.email">{{ contact.label || contact.email }} @if(contact.label){ · {{ contact.email }} }</a>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `:host{display:block;padding-block:1rem;border-block:1px solid var(--surface-line);margin-bottom:2rem}
    a{display:block;min-height:44px;overflow-wrap:anywhere}`
})
export class TournamentContacts {
  readonly tournamentContacts = input.required<Contact[]>();
  readonly t = inject(I18nService).t;
}
