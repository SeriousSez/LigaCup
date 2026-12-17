import type { Editor } from './commercial';
import { defaultConditions, PlayingEnvironment, Surface } from './playing-conditions';

import playingOptions from './playing-options.json';

export const { playingFormats, playingLevels, ageGroups } = playingOptions;
export interface Pitch { identifier: string; name: string; description: string; format: string; active: boolean;
  environment: Exclude<PlayingEnvironment,'Mixed'>; surface: Surface | 'Unspecified' }
export interface VenueDetails {
  environment: PlayingEnvironment;
  name: string; street: string; postalCode: string; city: string; country: string; placeId: string;
  latitude: number|null; longitude: number|null; directions: string; parking: string; parkingMap: string;
  practical: string; pitches: Pitch[];
}
export function venueLabel(v: VenueDetails | null) {
  return v?.name?.trim() || (v ? [v.street,[v.postalCode,v.city].filter(Boolean).join(' '),v.country].filter(Boolean).join(', ') : '');
}
export interface Venue {
  id: number; version: number; versionId: number; archived: boolean; details: VenueDetails;
  tournaments?: {name:string;slug:string}[];
}
export function emptyVenue(): Venue {
  return {id:0,version:0,versionId:0,archived:false,details:{environment:'Unspecified',name:'',street:'',postalCode:'',city:'',country:'Danmark',
    placeId:'',latitude:null,longitude:null,directions:'',parking:'',parkingMap:'',practical:'',pitches:[]}};
}

export interface Planning {
  name:string; tournamentDateUtc:string|null; revision:string|null; location:string|null; rules:string|null; parking:string|null;
  wizardStep:number; venueVersionId:number|null; venueId:number|null; venueSnapshot:VenueDetails|null; pitches:string[];
}
export interface PlanEditor extends Editor {
  defaultPricingModel:import('./commercial').PricingModel; defaultSquadLimit:number|null;
  preparation?:{registered:number;unconverted:number;groups:number;matches:number;teams:number;available:number|null;warnings:string[];manual:boolean;online:boolean};
  planning:Planning; defaultFeeMinor:number; defaultCurrency:string; defaultCapacity:number|null;
}
export function emptyCategory(): Editor['offerings'][number] {
  return {conditions:defaultConditions(true),id:0,name:'',age:'U9',level:'A',playingFormat:'5v5',competitionId:null,feeMinor:0,currency:'DKK',capacity:null,
    pricingModel:'Free',squadLimit:null,inheritSquadLimit:true,inheritFee:true,inheritCapacity:true,opensUtc:null,closesUtc:null,active:true,manuallyClosed:false,sortOrder:0};
}
export function emptyPlan(): PlanEditor {
  return {conditions:defaultConditions(),version:0,publication:'Draft',resultsOnly:false,publicTitle:null,summary:null,details:null,venue:null,address:null,
    showVenueMap:false,locationUrl:null,coverUrl:null,endsUtc:null,opensUtc:null,closesUtc:null,contactIds:[],contactOptions:[],required:[],
    defaultPricingModel:'Free',defaultSquadLimit:null,preview:null!,offerings:[],defaultFeeMinor:0,defaultCurrency:'DKK',defaultCapacity:null,
    planning:{name:'',tournamentDateUtc:null,revision:null,location:null,rules:null,parking:null,wizardStep:1,
      venueVersionId:null,venueId:null,venueSnapshot:null,pitches:[]}};
}

export function minorUnits(value:string, currency:string):number|null {
  const precision = new Intl.NumberFormat('en',{style:'currency',currency}).resolvedOptions().maximumFractionDigits ?? 2;
  const match = /^(\d+)(?:[.,](\d+))?$/.exec(value.trim());
  if (!match || (match[2]?.length ?? 0) > precision) return null;
  const digits = match[1] + (match[2] ?? '').padEnd(precision,'0');
  const amount = BigInt(digits);
  return amount <= 2147483647n ? Number(amount) : null;
}
export function moneyText(minor:number, currency:string, danish:boolean):string {
  const precision = new Intl.NumberFormat('en',{style:'currency',currency}).resolvedOptions().maximumFractionDigits ?? 2;
  const digits = String(minor).padStart(precision + 1,'0');
  if (!precision) return digits;
  const fraction = digits.slice(-precision);
  return digits.slice(0,-precision) + (Number(fraction) ? (danish ? ',' : '.') + fraction : '');
}
