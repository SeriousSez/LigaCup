import type { TournamentStatus, TournamentFormat } from './models';

export type Availability = 'Open' | 'Closed' | 'NotYetOpen' | 'Full' | 'Unavailable';
export type Publication = 'Draft' | 'Published' | 'Unpublished';
export type Purpose = 'General' | 'Tournament' | 'Registration' | 'Payment' | 'Operational';
export interface Contact { email: string; label: string | null; primaryPublic: boolean; }
export interface Offering {
  id: number; name: string; age: string | null; level: string | null; playingFormat: string | null;
  feeMinor: number; currency: string; capacity: number | null; opensUtc: string | null; closesUtc: string | null;
}
export interface Listing {
  registrationEnabled?: boolean;
  id: number; slug: string; title: string; format: TournamentFormat; teamCount: number | null; status: TournamentStatus; summary: string | null; details: string | null; resultsOnly: boolean;
  tournamentDateUtc: string | null; endsUtc: string | null; venue: string | null; address: string | null;
  showVenueMap?:boolean; locationUrl: string | null; coverUrl: string | null; opensUtc: string | null; closesUtc: string | null;
  mapLocation?:import('../shared/google-location').MapLocation|null;
  parking?:string|null; parkingMap?:string|null; practical?:string|null; rules?:string|null;
  contacts: Contact[]; offerings: (Offering & { availability: Availability; canWait?: boolean; occupied?: number; reserved?: number; remaining?: number | null; availableToNewTeams?: number | null; competitionSlug: string | null })[];
}
export interface Editor {
  version: number; publication: Publication; resultsOnly: boolean; publicTitle: string | null;
  summary: string | null; details: string | null; venue: string | null; address: string | null;
  showVenueMap?:boolean; locationUrl: string | null; coverUrl: string | null; endsUtc: string | null; opensUtc: string | null; closesUtc: string | null;
  contactIds: number[]; contactOptions: {id: number; email: string; label: string | null; tournamentDefault: boolean}[]; required: string[]; preview: Listing;
  offerings: (Offering & { inheritFee?:boolean; inheritCapacity?:boolean; active: boolean; manuallyClosed: boolean; competitionId: number | null; sortOrder: number })[];
}
export interface OrganizationContact extends Contact {
  id: number; revision?: string; verified: boolean; isPublic: boolean; purpose: Purpose; active: boolean; tournamentEligible: boolean; tournamentDefault: boolean;
}
export function selectedContacts(editor: Pick<Editor, 'contactOptions' | 'contactIds'>) {
  return editor.contactOptions.filter(c => editor.contactIds.length ? editor.contactIds.includes(c.id) : c.tournamentDefault);
}

export function price(offer: Pick<Offering, 'feeMinor'|'currency'>, locale: string): string {
  const formatter = new Intl.NumberFormat(locale, { style: 'currency', currency: offer.currency,
    minimumFractionDigits: offer.feeMinor % 100 ? 2 : 0, maximumFractionDigits: 2 });
  return formatter.format(offer.feeMinor / 100);
}

export function dateRange(event: Pick<Listing,'tournamentDateUtc' | 'endsUtc'>, locale: string): string {
  if (!event.tournamentDateUtc) return '';
  const format = new Intl.DateTimeFormat(locale, { day:'numeric', month:'short', year:'numeric' });
  const first = new Date(event.tournamentDateUtc), last = event.endsUtc && new Date(event.endsUtc);
  return last && last >= first ? format.formatRange(first,last) : format.format(first);
}

export function offeringSummary(offers: Listing['offerings'], locale: string, labels: {feeFrom:string; categoryPrices:string}) {
  const priority: Availability[] = ['Open','NotYetOpen','Full','Unavailable','Closed'];
  const state = priority.find(value => offers.some(o => o.availability === value)) ?? 'Closed';
  const eligible = offers.filter(o => o.availability === state);
  if (!['Open','NotYetOpen'].includes(state) || !eligible.length) return {state,price:''};
  if (new Set(eligible.map(o => o.currency)).size > 1) return {state,price:labels.categoryPrices};
  const lowest = eligible.reduce((a,b) => a.feeMinor <= b.feeMinor ? a : b);
  const from = eligible.some(o => o.feeMinor !== lowest.feeMinor) ? labels.feeFrom + ' ' : '';
  return {state,price:from + price(lowest,locale)};
}
