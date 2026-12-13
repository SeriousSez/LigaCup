import type { Language } from './i18n/i18n.service';

export type EditorialPage = 'about' | 'contact';

export const editorialPaths = {
  da: { about: '/om-liga-cup', contact: '/kontakt' },
  en: { about: '/about', contact: '/contact' },
} satisfies Record<Language, Record<EditorialPage, string>>;
