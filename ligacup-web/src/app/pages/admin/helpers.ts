import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, effect, inject, signal, untracked, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { TournamentStore } from '../../core/tournament.store';
import { I18nService } from '../../core/i18n/i18n.service';
import { Match, MatchEventType } from '../../core/models';
import { Accounts } from '../../core/accounts';
import { privateTestmail } from '../../core/account-mail';

interface Duty {id:number; version:number; email:string; name:string|null; entire:boolean; language:string;
  pitches:string[]; matches:number[]; status:string; expiresUtc:string;}
interface Entry {matchId:number; operation:string; name:string; atUtc:string; before:string; after:string}
interface Oversight {duties:Duty[]; recent:Entry[]}
const labels:Record<string,[string,string]>={
  Pending:['Afventer svar','Pending'],Accepted:['Accepteret','Accepted'],Expired:['Udløbet','Expired'],Revoked:['Tilbagekaldt','Revoked'],
  start:['Kampstart','Kickoff'],pause:['Pause','Pause'],resume:['Genoptaget','Resumed'],interval:['Periode slut','End of period'],
  correct:['Stilling rettet','Score adjusted'],finish:['Slutresultat','Final result'],undo:['Hændelse fjernet','Event removed'],
  event:['Kamphændelse','Match event'],status:['Kampstatus','Match status'],stoppage:['Tillægstid','Added time']
};
const blank=():Duty=>({id:0,version:0,email:'',name:null,entire:true,pitches:[],matches:[],status:'',expiresUtc:'',language:'da'});

@Component({
  selector:'app-helpers',imports:[DatePipe,FormsModule,RouterLink],
  templateUrl:'./helpers.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:`
    :host {display:block;min-width:0;overflow-wrap:anywhere}
    .bar,.person,.fixture,.actions {display:flex;align-items:center;gap:.55rem;flex-wrap:wrap;justify-content:space-between}
    .actions {justify-content:flex-start}
    section,.editor {background:var(--surface);border:1px solid var(--surface-line);border-radius:10px;padding:clamp(.65rem,2vw,1.3rem);margin-block:1rem}
    .editor {max-width:48rem;border-top:4px solid var(--accent)}
    h2,h3,p {margin:.4rem 0}
    .person,.fixture,.entry {border-top:1px solid var(--surface-line);padding:.8rem 0}
    .person>div,.fixture>a {min-width:0;flex:1 1 16rem}
    .person .actions {flex:0 1 auto}
    .person small,.fixture small {display:block;color:var(--text-muted);font-size:.9rem}
    .scope {font-weight:650;margin-top:.4rem}
    label {display:grid;gap:.3rem;min-width:0}
    input,select {min-width:0;max-width:100%;min-height:44px}
    .check {display:flex;align-items:center;gap:.65rem;min-height:44px;cursor:pointer}
    .check input {flex:none;width:1.3rem;min-height:1.3rem;height:1.3rem;accent-color:var(--accent)}
    .choices {display:flex;flex-wrap:wrap;gap:0 1.2rem}
    .pool {max-height:17rem;overflow:auto;border-block:1px solid var(--surface-line)}
    .fields {display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr));gap:1rem;margin:1rem 0}
    .editor .actions {margin-top:1rem}
    .fixture a {padding:.55rem 0}
    button,.action {min-height:44px;white-space:normal}
    .warning {color:var(--danger)}
    .pill {display:inline-block;background:var(--surface-raised);padding:.25rem .55rem;border-radius:6px}
    .Accepted {background:var(--success-fill);color:var(--success)}
    summary {cursor:pointer;font-size:1.12rem;font-weight:700;min-height:44px;padding:.55rem 0}
    :focus-visible {outline:3px solid var(--focus-ring);outline-offset:2px}
  `
})
export class Helpers {
  readonly store=inject(TournamentStore);
  readonly i=inject(I18nService);
  readonly t=this.i.t;
  private readonly http=inject(HttpClient);
  readonly cup=computed(()=>this.store.detail()!.tournament);
  readonly closed=computed(()=>['Completed','Archived'].includes(this.cup().status));
  readonly games=computed(()=>[...this.store.detail()!.matches].sort((a,b)=>
    (a.kickoffUtc??'z').localeCompare(b.kickoffUtc??'z')||a.id-b.id));
  readonly pitches=computed(()=>[...new Set([...this.games().map(m=>this.pitch(m)).filter(Boolean),...this.draft()?.pitches??[]])].sort());
  readonly roster=signal<Oversight>({duties:[],recent:[]});
  readonly busy=signal(false);
  readonly message=signal('');
  readonly error=signal('');
  readonly draft=signal<Duty|null>(null);
  readonly removing=signal<Duty|null>(null);
  readonly unassigned=signal(false);
  readonly staging=inject(Accounts).staging;
  readonly testMail=signal<{id:number;version:number;subject:string}|null>(null);
  private invitationLink='';
  private seq=0;
  constructor(){
    const timer=setInterval(()=>{if(!document.hidden&&!this.busy())void this.load();},15000);
    inject(DestroyRef).onDestroy(()=>clearInterval(timer));
    effect(()=>{
      this.store.detail();
      untracked(()=>void this.load());
    });
  }
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  label(key:string){return labels[key]?.[this.i.language()==='da'?0:1]??this.t().eventType[key as MatchEventType];}
  pitch(m:Match){return m.pitchLabel?'L:'+m.pitchLabel:m.pitchNumber?'N:'+m.pitchNumber:'';}
  team(m:Match){return this.i.teamName(m.homeTeamName,m.homeTeamId)+' – '+this.i.teamName(m.awayTeamName,m.awayTeamId);}
  score(snapshot:string){
    const s=JSON.parse(snapshot);
    return s.home+'–'+s.away+(s.HomePenalties==null?'':' ('+s.HomePenalties+'–'+s.AwayPenalties+')');
  }
  assigned(m:Match){return this.roster().duties.filter(d=>d.status==='Accepted' &&
    (d.entire||d.matches.includes(m.id)||d.pitches.includes(this.pitch(m)))).map(d=>d.name||d.email).join(', ');}
  open(d?:Duty){
    this.message.set('');this.error.set('');this.removing.set(null);
    this.draft.set(d?structuredClone(d):{...blank(),language:this.i.language()});
    setTimeout(()=>document.querySelector<HTMLElement>('.editor h3')?.focus());
  }
  toggle<T>(values:T[],v:T){if(values.includes(v))values.splice(values.indexOf(v),1);else values.push(v);}
  private url(){return environment.apiBaseUrl+'/api/admin/helpers/'+this.cup().id;}
  canPickUp(d:Duty){return d.status==='Pending' && privateTestmail(this.staging(),d.email);}
  private clearMail(){
    this.testMail.set(null);
    this.invitationLink='';
  }
  async pickup(d:Duty){
    if(this.busy()||!this.canPickUp(d))return;
    this.clearMail();this.error.set('');this.message.set('');this.busy.set(true);
    try{
      const mail=await firstValueFrom(this.http.post<{subject:string;to:string;body:string}>(this.url()+'/staging-mail',
        {dutyId:d.id,version:d.version,address:d.email}));
      const link=mail.body.split('\n').find(line=>line.startsWith(location.origin+'/match-day/invitation#'));
      if(mail.to!==d.email || !link || !/^#[A-F0-9]{64}\.(da|en)$/.test(link.slice((location.origin+'/match-day/invitation').length)))throw Error();
      this.invitationLink=link;
      this.testMail.set({id:d.id,version:d.version,subject:mail.subject});
    }catch{
      this.error.set(this.tr('Ingen ny testmail i denne session. Brug Send igen og åbn mailen her.',
        'No new test email in this session. Use Resend and open the email here.'));
    }finally{this.busy.set(false);}
  }
  async copyInvitation(){
    if(!this.invitationLink)return;
    try{
      await navigator.clipboard.writeText(this.invitationLink);
      this.message.set(this.tr('Kopieret. Åbn linket i hjælperens separate browser.','Copied. Open the link in the helper’s separate browser.'));
      this.clearMail();
    }catch{this.error.set(this.tr('Tillad kopiering og prøv igen.','Allow clipboard access and retry.'));}
  }
  async load(){
    const seq=++this.seq;
    try{
      const data=await firstValueFrom(this.http.get<Oversight>(this.url()));
      if(seq===this.seq){
        this.roster.set(data);
        const mail=this.testMail();
        if(mail&&!data.duties.some(d=>d.id===mail.id&&d.version===mail.version&&this.canPickUp(d)))this.clearMail();
      }
    }catch{this.error.set(this.tr('Kunne ikke hente opgaver.','Could not load assignments.'));}
  }
  async save(action:string,d:Duty){
    if(this.busy())return;
    this.clearMail();
    this.error.set('');this.message.set('');this.busy.set(true);
    try{
      await firstValueFrom(this.http.post(this.url(),{action,id:d.id,email:d.email,language:d.language,version:d.version,
        entire:d.entire,pitches:d.entire?[]:d.pitches,matches:d.entire?[]:d.matches}));
      this.draft.set(null);this.removing.set(null);
      this.message.set(action==='invite'||action==='resend'||action==='edit'&&d.status!=='Accepted'?
        this.staging()?this.tr('Åbn testmailen her inden for 10 minutter. Der sendes ingen e-mail.',
          'Open the test email here within 10 minutes. No email will be sent.'):
          this.tr('Invitation lagt i mailkøen.','Invitation queued.'):this.tr('Gemt','Saved'));
    }catch(e){
      this.error.set(e instanceof HttpErrorResponse && e.status===409?this.tr('Opgaven findes allerede eller er ændret. Tjek listen igen.',
        'Assignment already exists or changed. Check the list again.'):this.tr('Kunne ikke gemme. Tjek adgang, testadresse og valg.',
        'Could not save. Check permissions, test address and selections.'));
    }finally{await this.load();this.busy.set(false);}
  }
}
