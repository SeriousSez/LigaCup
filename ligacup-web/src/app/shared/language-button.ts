import { Router } from '@angular/router';
import { editorialPaths, type EditorialPage } from '../core/editorial-pages';
import { Component, inject, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'button[appLanguage]',
  host: { type:'button', '[disabled]':'router.currentNavigation() !== null', '[attr.aria-label]':'i18n.t().nav.languageLabel', '(click)':'switchLanguage()' },
  template: `<span lang="da" [class.current]="i18n.language() === 'da'">DA</span> /
    <span lang="en" [class.current]="i18n.language() === 'en'">EN</span>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `.current { text-decoration:underline; text-underline-offset:.25em; font-weight:700; }`,
})
export class LanguageButton {
  protected readonly router = inject(Router);
  protected switchLanguage(): void {
    const page = this.router.routerState.snapshot.root.firstChild?.data['page'] as EditorialPage | undefined;
    if (page) {
      const language = this.i18n.language() === 'da' ? 'en' : 'da';
      void this.router.navigate([editorialPaths[language][page]], { queryParamsHandling: 'preserve', preserveFragment: true });
    } else {
      this.i18n.toggle();
    }
  }

  protected readonly i18n = inject(I18nService);
}
