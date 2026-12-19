import { Injectable, computed, effect, inject, linkedSignal } from '@angular/core';
import type { ClubLocation, ManagedTeam } from '../../core/accounts';
import { AuthService } from '../../core/auth.service';
import { ExternalContentConsent } from '../../core/external-content-consent';
import { ageGroups } from '../../core/organizer';
import { validLocation } from '../../shared/club-location';
import type { Point } from '../../shared/google-location';

export const periods = ['upcoming','live','past','all'] as const;
export type Period = typeof periods[number];
export const radii = [10,25,50,100,150,250,500];

export function preferences(team?:ManagedTeam){
  return {teamType:team?.teamType??'',age:team?.ageGroup??'',level:team?.level??'',playingFormat:team?.playingFormat??'',availability:''};
}

export interface Search extends ReturnType<typeof preferences> {
  team:number;
  location:ClubLocation|null;
  google:Point|null;
  country:string;
  nearest:boolean;
  radius:number;
  environment:string;
  from:string;
  period:Period;
  query:string;
  page:number;
}

export function defaults():Search {
  return {...preferences(), team:0, location:null, country:'DK', google:null, nearest:false,
    radius:0, environment:'', from:'', period:'upcoming', query:'', page:1};
}

export function origin(s:Search) {
  const p=s.location;
  if(!p || !validLocation(p,s.country))return null;
  if(p.placeId)return s.google;
  return p.latitude===null?null:{lat:p.latitude,lng:p.longitude!};
}

export function locate(s:Search, location:ClubLocation|null, google:Point|null=null):Search {
  const next={...s,location,google,radius:0,page:1};
  return {...next,nearest:!!origin(next)};
}

export function selectTeam(s:Search, team?:ManagedTeam):Search {
  const {teamType,age,level,playingFormat}=preferences(team);
  return locate({...s,teamType,age,level,playingFormat,team:team?.id??0,country:team?.country??'DK'}, team?.location??null);
}

export function customized(s:Search, team:ManagedTeam) {
  const base=selectTeam(s,team);
  return (['age','teamType','level','playingFormat','country'] as const).some(k=>base[k]!==s[k]) ||
    (s.location?.placeId ? s.location.placeId!==base.location?.placeId :
      s.location?.displayName!==base.location?.displayName || s.location?.latitude!==base.location?.latitude ||
        s.location?.longitude!==base.location?.longitude);
}

export function classify(s:Search, age:string):Search {
  if(age==='*youth')return {...s,age:'',teamType:'Youth'};
  if(age==='Senior')return {...s,age:'',teamType:'Senior'};
  return {...s,age,teamType:ageGroups.includes(age)?'Youth':''};
}

export function requestBody(s:Search, size:number) {
  const point=origin(s);
  // Whitelist the public search contract. Never spread a private profile into a request.
  return {
    teamType:s.teamType, age:s.age, level:s.level, playingFormat:s.playingFormat,
    availability:s.availability, environment:s.environment, query:s.query.trim(), period:s.period,
    from:s.from?new Date(s.from+'T00:00').toISOString():null,
    today:new Date(new Date().setHours(0,0,0,0)).toISOString(),
    latitude:point?.lat, longitude:point?.lng, radius:point && s.radius || null, nearest:!!point && s.nearest,
    page:s.page,size
  };
}

export type ChipKey='team'|'location'|'radius'|'age'|'level'|'playingFormat'|'from'|'environment'|'availability'|'query'|'period';
export function removeFilter(s:Search,key:ChipKey):Search {
  const first={...s,page:1};
  if(key==='location')return locate(first,null);
  if(key==='team')return selectTeam(first);
  if(key==='age')return classify(first,'');
  return {...first,[key]:defaults()[key]};
}

/** One browsing session in memory. Identity changes invalidate even an unmounted directory. */
@Injectable({providedIn:'root'})
export class DiscoveryState {
  private readonly auth=inject(AuthService);
  private readonly consent=inject(ExternalContentConsent);
  readonly identity=computed(()=>this.auth.user()?.username);
  readonly applied=linkedSignal(()=>{this.identity();return defaults();});
  constructor(){
    effect(()=>{
      const s=this.applied();
      if(s.google && !this.consent.allows('googleMaps'))this.applied.set(locate(s,null));
    });
  }
}
