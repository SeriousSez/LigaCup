import type { TournamentStatus, TournamentFormat } from './models';
import type { Conditions, PlayingEnvironment } from './playing-conditions';

export type PricingModel = 'Free'|'PerTeam'|'PerPlayer';
export type Availability = 'Open' | 'Closed' | 'NotYetOpen' | 'Full' | 'Unavailable';
export type Publication = 'Draft' | 'Published' | 'Unpublished';
export type Purpose = 'General' | 'Tournament' | 'Registration' | 'Payment' | 'Operational';
export interface Contact { email: string; label: string | null; primaryPublic: boolean; }
export interface Offering {
  conditions?: Conditions;
  id: number; name: string; age: string | null; level: string | null; playingFormat: string | null;
  pricingModel?:PricingModel; squadLimit?:number|null; inheritSquadLimit?:boolean;
  feeMinor: number; currency: string; capacity: number | null; opensUtc: string | null; closesUtc: string | null;
}
export interface PublicPitch {
  number: number; label: string; name: string | null;
  environment: PlayingEnvironment | null; surface: import('./playing-conditions').Surface | 'Unspecified' | null;
}
export interface Listing {
  pitches?: PublicPitch[];
  environment?: PlayingEnvironment;
  registrationEnabled?: boolean;
  id: number; slug: string; title: string; format: TournamentFormat; teamCount: number | null; status: TournamentStatus; summary: string | null; details: string | null; resultsOnly: boolean;
  tournamentDateUtc: string | null; endsUtc: string | null; venue: string | null; address: string | null;
  showVenueMap?:boolean; locationUrl: string | null; coverUrl: string | null; opensUtc: string | null; closesUtc: string | null;
  mapLocation?:import('../shared/google-location').MapLocation|null;
  parking?:string|null; parkingMap?:string|null; practical?:string|null; rules?:string|null;
  contacts: Contact[]; offerings: (Offering & { availability: Availability; canWait?: boolean; occupied?: number; reserved?: number; remaining?: number | null; availableToNewTeams?: number | null; competitionId?: number | null; competitionSlug: string | null })[];
}
export interface Editor {
  conditions: Conditions;
  version: number; publication: Publication; resultsOnly: boolean; publicTitle: string | null;
  summary: string | null; details: string | null; venue: string | null; address: string | null;
  showVenueMap?:boolean; locationUrl: string | null; coverUrl: string | null; endsUtc: string | null; opensUtc: string | null; closesUtc: string | null;
  contactIds: number[]; contactOptions: {id: number; email: string; label: string | null; tournamentDefault: boolean}[]; required: string[]; preview: Listing;
  offerings: (Offering & { conditions:Conditions; inheritFee?:boolean; inheritCapacity?:boolean; active: boolean; manuallyClosed: boolean; competitionId: number | null; sortOrder: number })[];
}
export interface OrganizationContact extends Contact {
  id: number; revision?: string; verified: boolean; isPublic: boolean; purpose: Purpose; active: boolean; tournamentEligible: boolean; tournamentDefault: boolean;
}
export function selectedContacts(editor: Pick<Editor, 'contactOptions' | 'contactIds'>) {
  return editor.contactOptions.filter(c => editor.contactIds.length ? editor.contactIds.includes(c.id) : c.tournamentDefault);
}

export function price(offer: Pick<Offering, 'feeMinor'|'currency'>, locale: string): string {
  const minor = BigInt(offer.feeMinor);
  const fraction = String((minor < 0n ? -minor : minor) % 100n).padStart(2,'0');
  const formatter = new Intl.NumberFormat(locale, { style: 'currency', currency: offer.currency,
    minimumFractionDigits: minor % 100n ? 2 : 0, maximumFractionDigits: 2 });
  const whole = minor / 100n;
  return formatter.formatToParts(whole === 0n && minor < 0n ? -0 : whole)
    .map(p => p.type === 'fraction' ? fraction : p.value).join('');
}

export function unitPriceParts(o:Pick<Offering,'feeMinor'|'currency'|'pricingModel'>,locale:string){
  const da=locale.startsWith('da');
  if(o.pricingModel==='Free')return {amount:da?'Gratis':'Free',unit:''};
  const unit=o.pricingModel==='PerPlayer'?(da?' pr. spiller':' per player'):o.pricingModel==='PerTeam'?(da?' pr. hold':' per team'):'';
  return {amount:price(o,locale),unit};
}

export function unitPrice(o:Pick<Offering,'feeMinor'|'currency'|'pricingModel'>,locale:string){
  const {amount,unit}=unitPriceParts(o,locale);
  return amount+unit;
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
  if (!eligible.length || !['Open','NotYetOpen'].includes(state) && !eligible[0].pricingModel) return {state,price:''};
  if (new Set(eligible.map(o => o.pricingModel==='Free'?'Free':o.currency+o.pricingModel)).size > 1) return {state,price:labels.categoryPrices};
  const lowest = eligible.reduce((a,b) => a.feeMinor <= b.feeMinor ? a : b);
  const from = eligible.some(o => o.feeMinor !== lowest.feeMinor) ? labels.feeFrom + ' ' : '';
  return {state,price:from + unitPrice(lowest,locale)};
}
