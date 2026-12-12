import { Injectable, InjectionToken, signal } from '@angular/core';
import type { Listing } from './commercial';

export const PRIVATE_PREVIEW=new InjectionToken<boolean>('Private tournament preview');

@Injectable({providedIn:'root'})
export class PublicPage {
  readonly listing = signal<Listing | null>(null);
}
