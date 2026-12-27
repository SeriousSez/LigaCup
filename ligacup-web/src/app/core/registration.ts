import type { Listing } from './commercial';

export interface Adult { name: string; email: string; phone: string }
export interface TeamEntry { managedTeamId?:number; profileVersion?:number; name: string; offeringId: number; playerCount?:number|null; contact: Adult | null }
export interface Fee { pricingModel?:import('./commercial').PricingModel; unitPriceMinor?:number; playerCount?:number|null; feeMinor: number; currency: string }
export interface RegistrationEvent extends Pick<Listing,'title'|'venue'|'address'|'tournamentDateUtc'|'endsUtc'|'rules'> {
  conditions: string | null; contacts: string[];
}
export type Allocation = 'Submitted'|'Accepted'|'Waiting'|'Offered'|'CheckoutReserved'|'Cancelled'|'Declined'|'Expired';
export interface Review {
  checkoutEligible: boolean;
  event: RegistrationEvent;
  lines: (Fee & { offeringId: number; allocation: Allocation; category: string; closesUtc: string | null })[];
  totals: Fee[]; reviewToken: string;
}
export interface Receipt {
  paymentEnabled?: boolean;
  reference: string; status: RegistrationStatus; event: RegistrationEvent;
  teams: (Fee & { name: string; allocation: Allocation; category: string })[]; totals: Fee[];
}
export type RegistrationStatus = 'Submitted'|'Accepted'|'Cancelled'|'Declined';
export const blankAdult = (): Adult => ({name:'',email:'',phone:''});
export function validPhone(phone: string) {
  return /^[\d+(). /-]+$/.test(phone.trim()) && phone.replace(/\D/g,'').length >= 4;
}
export function adultIssue(value: Adult) {
  if (!value.name.trim()) return 'enterName';
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.email.trim())) return 'enterEmail';
  if (!validPhone(value.phone)) return 'enterPhone';
  return null;
}
export function validAdult(value: Adult) { return adultIssue(value) === null; }
