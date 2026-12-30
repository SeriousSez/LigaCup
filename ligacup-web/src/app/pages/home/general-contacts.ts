import { HttpClient } from '@angular/common/http';
import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, startWith, Subject, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { Contact } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
  selector: 'app-general-contacts',
  template: `
    @if (result(); as result) {
      @if (result.error) {
        <p role="status">{{ t().editorial.unavailable }}</p>
        <button type="button" class="outlined" (click)="reload.next()">{{ t().brand.retry }}</button>
      } @else {
        @for (c of result.contacts; track c.email) {
          <a [href]="'mailto:' + c.email">@if (c.label) { <span>{{ c.label }}</span> } {{ c.email }}</a>
        } @empty { <p>{{ t().commercial.noContacts }}</p> }
      }
    } @else { <p role="status">{{ t().common.loading }}</p> }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `:host { display: grid; justify-items: start; gap: .45rem; }
    a { display: grid; align-content: center; min-height: var(--tap); overflow-wrap: anywhere; font-weight: 700; }
    a span { color: var(--text-muted); font-weight: 500; font-size: .9rem; }
    p { margin: 0; color: var(--text-muted); }`,
})
export class GeneralContacts {
  private readonly http = inject(HttpClient);
  protected readonly t = inject(I18nService).t;
  protected readonly reload = new Subject<void>();
  protected readonly result = toSignal(this.reload.pipe(startWith(undefined), switchMap(() =>
    this.http.get<Contact[]>(environment.apiBaseUrl + '/api/contact').pipe(
      map(contacts => ({ contacts, error: false })),
      catchError(() => of({ contacts: [], error: true })),
      startWith(null),
    ))));
}
