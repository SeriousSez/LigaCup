import type { TournamentStatus } from './models';

export type Availability = 'Open' | 'Closed' | 'NotYetOpen' | 'Full';
export type Publication = 'Draft' | 'Published' | 'Unpublished';
export type Purpose = 'General' | 'Tournament' | 'Registration' | 'Payment' | 'Operational';
export interface Contact { email: string; label: string | null; primaryPublic: boolean; }
export interface Offering {
  id: number; name: string; age: string | null; level: string | null; playingFormat: string | null;
  feeMinor: number; currency: string; capacity: number | null; opensUtc: string | null; closesUtc: string | null;
}
export interface Listing {
  id: number; slug: string; title: string; status: TournamentStatus; summary: string | null; details: string | null; resultsOnly: boolean;
  tournamentDateUtc: string | null; endsUtc: string | null; venue: string | null; address: string | null;
  locationUrl: string | null; coverUrl: string | null; opensUtc: string | null; closesUtc: string | null;
  contacts: Contact[]; offerings: (Offering & { availability: Availability; competitionSlug: string | null })[];
}
export interface Editor {
  version: number; publication: Publication; resultsOnly: boolean; publicTitle: string | null;
  summary: string | null; details: string | null; venue: string | null; address: string | null;
  locationUrl: string | null; coverUrl: string | null; endsUtc: string | null; opensUtc: string | null; closesUtc: string | null;
  contactIds: number[]; contactOptions: (Contact & {id: number})[]; required: string[]; preview: Listing;
  offerings: (Offering & { active: boolean; manuallyClosed: boolean; competitionId: number | null; sortOrder: number })[];
}
export interface OrganizationContact extends Contact {
  id: number; revision?: string; verified: boolean; isPublic: boolean; purpose: Purpose; active: boolean;
}
export function price(offer: Offering, locale: string): string {
  const format = new Intl.NumberFormat(locale, { style: 'currency', currency: offer.currency });
  return format.format(offer.feeMinor / (10 ** (format.resolvedOptions().maximumFractionDigits ?? 2)));
}
