import type { Listing } from './commercial';

export interface Adult { name: string; email: string; phone: string }
export interface TeamEntry { name: string; offeringId: number; contact: Adult | null }
export interface Fee { feeMinor: number; currency: string }
export interface RegistrationEvent extends Pick<Listing,'title'|'venue'|'address'|'tournamentDateUtc'|'endsUtc'|'rules'> {
  conditions: string | null; contacts: string[];
}
export interface Review {
  event: RegistrationEvent;
  lines: (Fee & { offeringId: number; category: string; closesUtc: string | null })[];
  totals: Fee[]; reviewToken: string;
}
export interface Receipt {
  reference: string; status: RegistrationStatus; event: RegistrationEvent;
  teams: (Fee & { name: string; category: string })[]; totals: Fee[];
}
export type RegistrationStatus = 'Submitted'|'Accepted'|'Cancelled'|'Declined';
export const blankAdult = (): Adult => ({name:'',email:'',phone:''});
export function adultIssue(value: Adult) {
  if (!value.name.trim()) return 'enterName';
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.email.trim())) return 'enterEmail';
  if (!/^[\d+(). /-]+$/.test(value.phone.trim()) || value.phone.replace(/\D/g, '').length < 4) return 'enterPhone';
  return null;
}
export function validAdult(value: Adult) { return adultIssue(value) === null; }
