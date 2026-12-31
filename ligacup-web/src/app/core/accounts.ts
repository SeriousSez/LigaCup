import { DestroyRef, Injectable, computed, effect, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { I18nService } from './i18n/i18n.service';
import { AuthService } from './auth.service';
import type { Allocation, Fee } from './registration';

export interface Person {
  firstName:string; lastName:string; phone:string; email:string;
}
export interface Account extends Person { verifiedUtc:string|null; username:string }
export function displayName(account: Account | null, username: string, fallback: string) {
  const name = [account?.firstName,account?.lastName].filter(Boolean).join(' ').trim();
  return name || account?.email || (/^lc-[0-9a-f]{32}$/i.test(username) ? fallback : username || fallback);
}
export interface ClubLocation {
  displayName:string; locality:string|null; country:string;
  latitude:number|null; longitude:number|null; placeId:string|null;
}
export type TeamType = 'Youth'|'Senior';
export interface Profile {
  teamType:TeamType|null; ageGroup:string|null; location:ClubLocation|null;
  club:string; name:string; country:string; birthYear:number|null;
  squadSize:number|null; level:string|null; playingFormat:string|null;
}
export interface ManagedTeam extends Profile {
  id:number; version:number; archivedUtc:string|null; role:'Owner'|'Manager';
  members:{name:string; userId:number; role:'Owner'|'Manager'}[];
}
export interface Entry extends Fee {
  waitingPosition:number|null;
  paymentEnabled?: boolean;
  payment?:import('./payment').EntryPayment;
  id:number; tournamentId:number; managedTeamId:number; name:string; category:string; title:string; reference:string;
  createdUtc:string; tournamentDateUtc:string|null; endsUtc:string|null; expiresUtc:string|null;
  slug:string|null; competition:string|null; schedule:string|null; status:Allocation; canCancel:boolean; canDecide:boolean;
}
export const newProfile = ():Profile => ({club:'',name:'',country:'DK',birthYear:null,teamType:null,ageGroup:null,location:null,squadSize:null,level:'',playingFormat:''});
export function classification(team:Profile,da:boolean) {
  if(team.teamType==='Youth')return (da?'Ungdom':'Youth')+' · '+team.ageGroup;
  if(team.teamType==='Senior')return 'Senior';
  return team.birthYear ? (da?'Årgang ':'Birth year ')+team.birthYear : (da?'Ikke angivet':'Not specified');
}
export const teamTypes=(da:boolean)=>[{value:'Youth',label:da?'Ungdom':'Youth'},{value:'Senior',label:'Senior'}];
export const validEmail = (s:string) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(s.trim());

@Injectable({providedIn:'root'})
export class Accounts {
  readonly profileRevision = signal(0);
  readonly i=inject(I18nService);
  readonly da=computed(()=>this.i.language()==='da');
  private readonly http=inject(HttpClient);
  private readonly url=environment.apiBaseUrl+'/api/account';
  readonly availability=signal<'loading'|'enabled'|'disabled'|'error'>('loading');
  readonly enabled=computed(()=>this.availability()==='enabled');
  readonly staging=signal(false);
  readonly guestRecovery=signal(false);
  readonly unavailable=computed(()=>this.da()?'Kontooplysninger er ikke tilgængelige lige nu.':'Account information is unavailable right now.');
  private pending=this.checkAvailability();
  get ready(){return this.pending;}
  retry(){
    if(this.availability()!=='loading')this.pending=this.checkAvailability();
    return this.pending;
  }
  private async checkAvailability(){
    this.availability.set('loading');
    this.guestRecovery.set(false);
    try {
      const result=await this.get<{enabled:boolean;staging?:boolean;guestRecovery?:boolean}>('/availability');
      if(typeof result?.enabled!=='boolean')throw new Error();
      this.staging.set(result.enabled && !!result.staging);
      this.guestRecovery.set(result.enabled && !result.staging && result.guestRecovery===true);
      this.availability.set(result.enabled?'enabled':'disabled');
    }catch{
      this.staging.set(false);
      this.availability.set('error');
    }
  }
  // Component-scoped checks keep private data out of an expired or switched session.
  watchSession(onVerified?:()=>void) {
    const auth=inject(AuthService);
    const destroy=inject(DestroyRef);
    const check=()=>{
      if(this.enabled() && auth.isLoggedIn()) void this.get<Account>('').then(profile=>{
        if(profile.verifiedUtc && profile.username===auth.user()?.username) onVerified?.();
      }).catch(()=>{
        // The interceptor handles revoked sessions. A failed profile probe cannot disable accounts.
      });
    };
    const updated=(event:StorageEvent)=>{if(event.key==='ligacup.auth')check();};
    window.addEventListener('focus',check);
    window.addEventListener('storage',updated);
    destroy.onDestroy(()=>{
      window.removeEventListener('focus',check);
      window.removeEventListener('storage',updated);
    });
    effect(cleanup=>{
      const session=auth.user();
      if(!session || !this.enabled())return;
      const timer=setTimeout(check,Math.max(1000,Date.parse(session.expiresUtc)-Date.now()));
      cleanup(()=>clearTimeout(timer));
    });
  }
  get<T>(path:string){ return firstValueFrom(this.http.get<T>(this.url+path)); }
  post<T=void>(path:string,body:unknown,operation?:string){
    return firstValueFrom(this.http.post<T>(this.url+path, body,operation ? {headers:{'Idempotency-Key':operation}} : {}));
  }
  put(path:string,body:unknown){return firstValueFrom(this.http.put<void>(this.url+path,body));}
  create(team:Profile,key:string){return this.post<{id:number}>('/teams',team,key);}
  failure(e:unknown){
    const da=this.da();
    if(e instanceof HttpErrorResponse){
      if(e.status===429)return da?'Vent et øjeblik, og prøv igen.':'Please wait and try again.';
      if(e.status===409)return da?'Oplysningerne er ændret. Genindlæs siden.':'Details have changed. Reload the page.';
      if(e.error?.errors?.token)return da?'Linket er udløbet eller ugyldigt. Bed om et nyt link.':'Invalid or expired link. Request a new one.';
      if(e.error?.errors?.currentPassword)return da?'Kontrollér din nuværende adgangskode.':'Check your current password.';
      if(e.status===400)return da?'Kontrollér de indtastede oplysninger.':'Check the details you entered.';
    }
    return da?'Det lykkedes ikke. Prøv igen.':'Something went wrong. Please try again.';
  }
}
