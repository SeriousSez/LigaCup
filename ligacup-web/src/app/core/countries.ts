import codes from './iso-3166-alpha2.json';

export function countryOptions(locale: string) {
  const names = new Intl.DisplayNames(locale, { type: 'region' });
  const sort = new Intl.Collator(locale);
  return codes.map(value => ({ value, label: names.of(value)! }))
    .sort((a, b) => sort.compare(a.label, b.label));
}

// Historical registrations can contain a country entered as free text.
export function countryName(value: string, locale: string) {
  return codes.includes(value) ? new Intl.DisplayNames(locale, { type: 'region' }).of(value) : value;
}
