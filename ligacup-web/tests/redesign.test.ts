import '@angular/compiler';
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { danish, english } from '../src/app/core/i18n/strings';
import { price, type Offering } from '../src/app/core/commercial';
import type { TournamentSummary } from '../src/app/core/models';

globalThis.window = { location: { hostname: 'localhost' } } as Window;
const { upcomingTournaments } = await import('../src/app/pages/home/tournament-list');
const { routes } = await import('../src/app/app.routes');

test('upcoming calendar uses actual tournament dates and preserves the full directory order', () => {
  const cup = (id: number, date: string | null, status = 'Draft') =>
    ({ id, tournamentDateUtc: date, status }) as TournamentSummary;
  const list = [cup(1, null), cup(2, '2027-01-03'), cup(3, '2027-01-02'), cup(4, '2026-01-01'),
    cup(5, '2027-01-01', 'Archived'), cup(6, '2027-01-01', 'Completed'), cup(7, '2027-01-04'), cup(8, '2027-01-05')];
  assert.deepEqual(upcomingTournaments(list, new Date(2027, 0, 2, 15)).map(item => item.id), [3, 2, 7]);
  assert.deepEqual(list.map(item => item.id), [1, 2, 3, 4, 5, 6, 7, 8]);
});

test('category prices preserve minor units in each supported currency and language', () => {
  for (const currency of ['DKK', 'SEK', 'EUR']) {
    const offer = { feeMinor: 12345, currency } as Offering;
    for (const locale of ['da', 'en-GB']) {
      assert.equal(price(offer, locale), new Intl.NumberFormat(locale, { style:'currency', currency }).format(123.45));
    }
  }
});

test('both languages cover public navigation and editing messages, directory leaves single-segment slugs free', () => {
  for (const section of ['brand', 'editing', 'commercial'] as const) {
    assert.deepEqual(Object.keys(danish[section]).sort(), Object.keys(english[section]).sort());
    assert.ok(Object.values(danish[section]).every(value => value.trim().length));
  }
  assert.ok(routes.find(route => route.path === 'staevner/oversigt')?.loadComponent);
  assert.ok(routes.find(route => route.path === ':slug')?.loadComponent);
});
