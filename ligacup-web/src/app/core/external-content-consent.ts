import { DestroyRef, Injectable, inject, signal } from '@angular/core';

type Provider = 'googleMaps';
type Preferences = Partial<Record<Provider, boolean>>;
const preferenceKey = 'ligacup.externalContent.v1';

@Injectable({providedIn:'root'})
export class ExternalContentConsent {
  private readonly preferences = signal<Preferences>(this.read());

  constructor(){
    const refresh = (event:StorageEvent) => {
      if(event.key === preferenceKey || event.key === null)this.preferences.set(this.read());
    };
    const restore = (event:PageTransitionEvent) => {
      if(event.persisted)this.preferences.set(this.read());
    };
    window.addEventListener('storage',refresh);
    window.addEventListener('pageshow',restore);
    inject(DestroyRef).onDestroy(()=>{
      window.removeEventListener('storage',refresh);
      window.removeEventListener('pageshow',restore);
    });
  }

  allows(provider:Provider){return this.preferences()[provider] === true;}

  setAllowed(provider:Provider, allowed:boolean){
    const preferences = {...this.preferences(), [provider]:allowed};
    this.preferences.set(preferences);
    try {
      if(Object.values(preferences).some(Boolean)){
        localStorage.setItem(preferenceKey,JSON.stringify(preferences));
      }else{
        localStorage.removeItem(preferenceKey);
      }
    }
    catch { /* The choice still applies while this page is open. */ }
  }

  private read():Preferences {
    try {
      const value=JSON.parse(localStorage.getItem(preferenceKey) ?? '{}');
      return {googleMaps:value?.googleMaps === true};
    } catch {return {};}
  }
}
