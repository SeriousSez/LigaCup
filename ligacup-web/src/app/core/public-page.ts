import { Injectable, signal } from '@angular/core';
import type { Listing } from './commercial';

@Injectable({providedIn:'root'})
export class PublicPage {
  readonly listing = signal<Listing | null>(null);
}
