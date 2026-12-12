import { Component, inject } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'button[appLanguage]',
  host: { type:'button', '[attr.aria-label]':'i18n.t().nav.languageLabel', '(click)':'i18n.toggle()' },
  template: `<span lang="da" [class.current]="i18n.language() === 'da'">DA</span> /
    <span lang="en" [class.current]="i18n.language() === 'en'">EN</span>`,
  styles: `.current { text-decoration:underline; text-underline-offset:.25em; font-weight:700; }`,
})
export class LanguageButton {
  protected readonly i18n = inject(I18nService);
}
