import type { Adult, Allocation, Fee } from './registration';
export interface ManagedEntry extends Fee {
  source:'Manual'|'Online';
  id:number; name:string; category:string; offeringId:number|null; allocation:Allocation; sportingTeamId:number|null;
  reference:string; club:string; country:string; createdUtc:string;
}
export interface EntryDetail extends ManagedEntry {
  originalFeeMinor:number; totals:Fee[];originalTotals:Fee[];
  revision:string; clubIdentifier:string|null; notes:string|null; contact:Adult; teamContact:Adult|null;
  reservedUtc:string|null; expiresUtc:string|null; position:number;
  sporting:{id:number;name:string;competition:string;slug:string;blocked:string|null}|null;
  siblings:Pick<ManagedEntry,'id'|'name'|'category'|'allocation'>[];
  history:{action:string|null;status:Allocation;atUtc:string;detail:string|null;actorId:number|null}[];
}
export interface Policy {
  capacity:number|null; inheritCapacity:boolean; waitingList:boolean|null; waitingLimit:number|null;
  inheritWaitingLimit:boolean; offerMinutes:number|null;
}
export interface Category extends Policy {
  id:number; name:string; limit:number|null; occupied:number; reserved:number; waiting:number;
  remaining:number|null; over:number; activeOffers:number;
}
export interface CapacityBoard {
  confirmation:{version:number;afterPayment:boolean};
  offersEnabled:boolean;
  version:number; defaultCapacity:number|null; defaultWaitingList:boolean; defaultWaitingLimit:number|null;
  defaultOfferMinutes:number; categories:Category[];
  metrics:{registered:number;available:number|null;waiting:number;offered:number;occupied:number;reserved:number;cancelled:number};
}
export interface EntryPage {payments:Record<number,import('./payment').EntryPayment>|null;rows:ManagedEntry[];count:number;positions:Record<number,number>}
export interface TransferPreview {token:string;preview:{from:string;to:string;remaining:number|null;availability:string;
  result:Allocation;feeMinor:number;currency:string;originalFeeMinor:number;originalCurrency:string;blocked:string|null}}
export interface ConversionPreview {token:string;preview:{competition:string;create:boolean;category:string;
  lines:{id:number;name:string;sportingTeamId:number|null;blocked:string|null}[]}}
