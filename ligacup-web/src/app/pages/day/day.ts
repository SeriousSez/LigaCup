import { DatePipe, formatDate } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, ElementRef, HostListener, ViewChild, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { LiveService } from '../../core/live.service';
import { MatchEventType, MatchStage, MatchStatus } from '../../core/models';
import { SelectField } from '../../shared/select-field';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faFutbol, faCalendarDays, faChevronRight, faClock, faCircleCheck, faLocationDot } from '@fortawesome/free-solid-svg-icons';

interface Game {
  id:number; home:string|null; away:string|null; homeScore:number; awayScore:number;
  homePenalties:number|null; awayPenalties:number|null; revision:string; pitch:string|null;
  kickoffUtc:string|null; finishedUtc:string|null; stage:MatchStage; status:MatchStatus;
  clock:{period:number; elapsedSeconds:number; isRunning:boolean};
  events:{id:number;home:boolean;type:MatchEventType;minute:number}[];
}
interface Cup {id:number; name:string; tournamentDateUtc:string|null; assigned:boolean;}
interface Sheet {
  id:number; name:string; category:string; periodDurationMinutes:number; periodCount:number;
  trackMatchClock:boolean; trackCards:boolean; allowTimeouts:boolean; matches:Game[]; pitches:string[]|null;
}
interface Position {cup:number; match:number; pitch:string; filter:number}
interface Pending {key:string; cup:number; match:number; body:{action:string;revision:string;event?:MatchEventType;home?:boolean}}
type Problem = 'conflict'|'locked'|'failed'|'changed'|'revoked'|'check';
interface Accepted {revision:string; goalHome?:boolean}
const active = (m:Game)=>['Live','Paused','HalfTime'].includes(m.status);
const rank = (m:Game)=>active(m)?0:m.status==='Scheduled'?1:m.status==='Finished'?2:3;
const order = (m:Game)=>m.finishedUtc ? -Date.parse(m.finishedUtc) : m.kickoffUtc? Date.parse(m.kickoffUtc) : Number.MAX_SAFE_INTEGER;
const empty:Position={cup:0,match:0,pitch:'',filter:0};
const repeatGuardMs=450;

@Component({
  selector:'app-day', imports:[SelectField,FontAwesomeModule,FormsModule,DatePipe,RouterLink],providers:[LiveService],
  templateUrl:'./day.html', changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls:['./day.scss','./fixtures.scss']
})
export class Day {
  readonly i=inject(I18nService);
  readonly t=this.i.t;
  readonly auth=inject(AuthService);
  readonly live=inject(LiveService);
  private readonly http=inject(HttpClient);
  private readonly route=inject(ActivatedRoute);
  private readonly router=inject(Router);
  private readonly url=environment.apiBaseUrl+'/api/match-day';
  private readonly storage='ligacup.day.'+this.auth.user()?.username;
  private generation=0;
  private firstRoute=true;
  private disposed=false;
  private lastTap=-Infinity;
  private sampled=0;
  private savedTimer?:number;
  private finishTimer?:number;
  private readonly reviewingFinish=signal(false);
  private readonly accepted=signal<Accepted|null>(null);
  private receipt?:Accepted;
  readonly cups=signal<Cup[]>([]);
  readonly sheet=signal<Sheet|null>(null);
  readonly pos=signal<Position>(empty);
  readonly current=computed(()=>this.sheet()?.matches.find(m=>m.id===this.pos().match));
  readonly active=active;
  readonly list=computed(()=>this.sheet()?.matches.filter(m=>!this.pos().pitch || m.pitch===this.pos().pitch)
    .sort((a,b)=>rank(a)-rank(b)||order(a)-order(b)||a.id-b.id)??[]);
  readonly icons={ball:faFutbol,calendar:faCalendarDays,arrow:faChevronRight,pitch:faLocationDot};
  readonly filters=computed(()=>{
    const all=this.list();
    return [
      {id:0,label:this.tr('Alle','All'),icon:faFutbol,games:all},
      {id:1,label:this.tr('I gang','In progress'),icon:faClock,games:all.filter(active)},
      {id:3,label:this.tr('Kommende','Upcoming'),icon:faCalendarDays,games:all.filter(m=>m.status==='Scheduled')},
      {id:2,label:this.tr('Afsluttede','Completed'),icon:faCircleCheck,games:all.filter(m=>m.status==='Finished')},
    ];
  });
  readonly visible=computed(()=>this.filters().find(f=>f.id===this.pos().filter)?.games??this.list());
  readonly tournaments=computed(()=>this.cups().map(c=>({
    value:c.id,label:c.name+(c.tournamentDateUtc?' · '+formatDate(c.tournamentDateUtc,'d MMM y',this.i.locale()):'')
  })));
  readonly pitchOptions=computed(()=>[{value:'',label:this.tr('Alle baner','All pitches')},
    ...this.pitches().map(p=>({value:p,label:this.pitch(p)}))]);
  readonly next=computed(()=>this.list().find(m=>m.id!==this.current()?.id && (active(m)||m.status==='Scheduled')&&m.home&&m.away));
  readonly pitches=computed(()=>[...new Set([...(this.sheet()?.pitches??[]),...this.sheet()?.matches.map(m=>m.pitch)??[]])]
    .filter((p):p is string=>!!p).sort((a,b)=>a.localeCompare(b,undefined,{numeric:true})));
  readonly online=signal(navigator.onLine);
  readonly stale=signal(true);
  readonly loaded=signal(false);
  readonly busy=signal(false);
  readonly pending=signal<Pending|null>(null);
  readonly problem=signal<Problem|null>(null);
  readonly problemText=computed(()=>{
    switch(this.problem()){
      case 'conflict': return this.tr('En anden har opdateret kampen. Kontrollér stillingen, før du prøver igen.',
        'Someone else updated the match. Check the score before trying again.');
      case 'locked': return this.tr('Resultatet påvirker andre kampe. Kontakt arrangøren.',
        'This result affects other matches. Contact the organizer.');
      case 'failed': return this.tr('Kontrollér kampen og stillingen, før du prøver igen.',
        'Check the match and score before trying again.');
      case 'changed': return this.tr('Din opgave er ændret. Tjek dine kampe igen.',
        'Your assignment changed. Check your matches again.');
      case 'revoked': return this.tr('Du har ikke længere adgang til stævnet. Kontakt arrangøren, hvis det er en fejl.',
        'You no longer have access to this tournament. Contact the organizer if this is a mistake.');
      case 'check': return this.tr('Din adgang er ændret. Bed arrangøren om at kontrollere din seneste handling.',
        'Your access changed. Ask the organizer to check your last action.');
      default: return '';
    }
  });
  readonly tick=signal(0);
  readonly disconnected=computed(()=>!this.online() || this.live.state()==='disconnected');
  readonly unavailable=computed(()=>this.stale() || !this.online() || this.live.state()!=='connected');
  readonly blocked=computed(()=>this.unavailable()||this.busy()||!!this.pending());
  readonly failed=computed(()=>['failed','conflict','locked'].includes(this.problem()??''));
  readonly unconfirmed=computed(()=>!!this.pending() && (!this.busy() || this.disconnected()));
  readonly saved=computed(()=>{
    const receipt=this.accepted();
    return !this.blocked() && !this.problem() && receipt?.revision===this.current()?.revision ? receipt : null;
  });
  readonly connection=computed(()=>this.disconnected()?this.tr('Afventer forbindelse','Waiting for connection')
    :this.tr('Forbinder igen','Reconnecting'));
  readonly sync=computed(()=>{
    if(this.unconfirmed())return this.tr('Ikke bekræftet','Unconfirmed');
    if(this.disconnected())return this.connection();
    if(this.busy())return this.tr('Gemmer…','Saving…');
    if(this.unavailable())return this.connection();
    if(this.failed())return this.tr('Kunne ikke gemme','Could not save');
    return this.saved()?this.tr('Gemt','Saved'):this.tr('Opdateret','Up to date');
  });
  readonly elapsed=computed(()=>{
    const clock=this.current()?.clock;
    if(!clock)return 0;
    return clock.elapsedSeconds+(clock.isRunning && !this.stale()?Math.max(0,Math.floor((this.tick()-this.sampled)/1000)):0);
  });
  readonly clock=computed(()=>Math.floor(this.elapsed()/60).toString().padStart(2,'0')+':'+(this.elapsed()%60).toString().padStart(2,'0'));
  readonly tying=computed(()=>this.current()?.stage!=='Group' && this.current()?.homeScore===this.current()?.awayScore);
  readonly mode=signal<'correct'|'finish'|''>('');
  @ViewChild('confirmation') set confirmation(panel:ElementRef<HTMLElement>|undefined){
    if(panel){
      panel.nativeElement.focus({preventScroll:true});
      panel.nativeElement.scrollIntoView({block:'nearest'});
    }
  }
  @ViewChild('attention') set attention(message:ElementRef<HTMLElement>|undefined){
    // A failed action in the event list can leave the recovery instructions above the viewport.
    if(message && window.scrollY>0)window.scrollTo({top:0,behavior:'instant'});
  }
  scoreA:number|null=null;
  scoreB:number|null=null;
  event:MatchEventType='PenaltyGoal';
  private draftRevision='';
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  statusLabel(status:MatchStatus){return status==='Paused'?this.tr('Tid stoppet','Paused'):this.t().matchStatus[status];}
  eventLabel(type:MatchEventType){
    if(type==='PenaltyGoal')return this.tr('Mål på straffespark','Penalty scored');
    if(type==='PenaltyMissed')return this.tr('Brændt straffespark','Penalty missed');
    return this.t().eventType[type];
  }
  pitch(p:string|null){return p?this.tr('Bane ','Pitch ')+p.slice(2):this.tr('Bane afventer','Pitch to follow');}
  private remember(key:string,data:unknown){
    try { if(data)localStorage.setItem(this.storage+key,JSON.stringify(data));else localStorage.removeItem(this.storage+key); }
    catch { /* in-memory recovery remains available */ }
  }
  private restore(key:string){
    try{return JSON.parse(localStorage.getItem(this.storage+key)??'null');}catch{return null;}
  }

  constructor(){
    const destroy=inject(DestroyRef);
    const ticker=window.setInterval(()=>this.tick.set(performance.now()),500);
    const poll=window.setInterval(()=>{if(!document.hidden && !this.busy())void this.refresh(true);},15000);
    destroy.onDestroy(()=>{
      this.disposed=true;this.generation++;
      clearInterval(ticker);clearInterval(poll);clearTimeout(this.savedTimer);clearTimeout(this.finishTimer);
    });
    this.pending.set(this.restore('.command'));
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q=>{
      const previous=this.pos();
      const p:Position=q.has('cup') ? {cup:Number(q.get('cup')), match:Number(q.get('match')), pitch:q.get('pitch')??'', filter:Number(q.get('filter'))}
        : (this.firstRoute?this.restore(''):null)??empty;
      this.firstRoute=false;
      if(![0,1,2,3].includes(p.filter))p.filter=0;
      this.pos.set(p);
      if(previous.match!==p.match || previous.cup!==p.cup){
        window.scrollTo({top:0,behavior:'instant'});
        this.mode.set('');this.clearFeedback();this.problem.set(null);
      }
      if(p.cup!==this.sheet()?.id){this.sheet.set(null);this.stale.set(true);void this.refresh(true);}
      else if(p.match && !this.current())void this.refresh(true);
      else this.remember('',p);
    });
    void this.live.watch([],()=>{},()=>this.refresh(true),true).then(()=>this.refresh(true));
  }
  go(part:Partial<Position>){
    if(this.busy())return;
    void this.router.navigate([], {relativeTo:this.route,queryParams:{...this.pos(),...part}});
  }
  @HostListener('window:offline') lost(){this.generation++;this.online.set(false);this.stale.set(true);this.clearFeedback();}
  @HostListener('window:online')
  @HostListener('window:pageshow')
  @HostListener('document:visibilitychange')
  wake(){
    this.clearFeedback();
    this.online.set(navigator.onLine);
    this.stale.set(true);
    if(!document.hidden)void this.refresh(true);
  }
  private changed(reason:Problem='changed'){
    this.mode.set('');this.clearFeedback();
    this.problem.set(reason);
  }
  private clearFeedback(){
    this.receipt=undefined;
    this.accepted.set(null);
    clearTimeout(this.savedTimer);
  }
  // SignalR and the POST can both request a read. Only the winning read can confirm the receipt.
  private reconcileFeedback(current:Game|undefined){
    if(this.accepted() && this.accepted()?.revision!==current?.revision)this.clearFeedback();
    const receipt=this.receipt;
    this.receipt=undefined;
    if(receipt && receipt.revision===current?.revision){
      this.accepted.set(receipt);
      this.savedTimer=window.setTimeout(()=>this.accepted.set(null),2200);
    }
  }
  async refresh(choices=false){
    if(!this.online()||this.disposed)return;
    if(this.live.state()!=='connected')this.clearFeedback();
    const generation=++this.generation;
    try{
      if(choices || !this.cups().length){
        const choices=await firstValueFrom(this.http.get<{cups:Cup[];participant:boolean}>(this.url).pipe(timeout(10000)));
        if(generation!==this.generation)return;
        this.cups.set(choices.cups);this.auth.setDuties(choices);
      }
      let pos=this.pos();
      if(!this.cups().some(c=>c.id===pos.cup)){
        if(pos.cup)this.changed('revoked');
        pos={...empty,cup:this.cups()[0]?.id??0};
        this.sheet.set(null);this.pos.set(pos);
      }
      const sheet=pos.cup?await firstValueFrom(this.http.get<Sheet>(this.url+'/'+pos.cup).pipe(timeout(10000))):null;
      if(generation!==this.generation)return;
      this.sampled=performance.now();this.tick.set(this.sampled);
      this.sheet.set(sheet);
      pos=this.pos();
      if(pos.pitch && !this.pitches().includes(pos.pitch))pos={...pos,pitch:''};
      const current=this.current();
      this.reconcileFeedback(current);
      if(pos.match && !current){this.changed();pos={...pos,match:0,pitch:'',filter:0};}
      if(this.mode() && current && current.revision!==this.draftRevision && !this.busy())this.conflict();
      const pending=this.pending();
      if(pending && (!this.cups().some(c=>c.id===pending.cup) ||
          pending.cup===pos.cup && !sheet?.matches.some(m=>m.id===pending.match))){
        this.clearPending();this.changed('check');
      }
      this.pos.set(pos);this.remember('',pos);this.stale.set(false);this.loaded.set(true);
      const q=this.route.snapshot.queryParamMap;
      if(Number(q.get('cup'))!==pos.cup || Number(q.get('match'))!==pos.match || (q.get('pitch')??'')!==pos.pitch)
        void this.router.navigate([],{relativeTo:this.route,queryParams:{...pos},replaceUrl:true});
    }catch(e){
      if(generation!==this.generation)return;
      this.stale.set(true);this.clearFeedback();
      if(e instanceof HttpErrorResponse && [401,403,404].includes(e.status)){
        this.sheet.set(null);this.cups.set([]);this.changed('revoked');
        if(e.status===401)void this.router.navigate(['/login'],{queryParams:{returnUrl:this.router.url}});
      }
    }
  }
  edit(mode:'correct'|'finish',m:Game){
    if(this.blocked())return;
    this.draftRevision=m.revision;this.mode.set(mode);this.clearFeedback();this.problem.set(null);
    // On a phone the confirmation can land directly under the original finish tap.
    clearTimeout(this.finishTimer);
    this.reviewingFinish.set(mode==='finish');
    if(mode==='finish')this.finishTimer=window.setTimeout(()=>this.reviewingFinish.set(false),repeatGuardMs);
    this.scoreA=mode==='correct'?m.homeScore:m.homePenalties;
    this.scoreB=mode==='correct'?m.awayScore:m.awayPenalties;
  }
  canConfirm(){
    if(this.blocked() || this.reviewingFinish() || !this.mode())return false;
    if(this.mode()==='finish' && !this.tying())return true;
    return [this.scoreA,this.scoreB].every(n=>n!=null&&Number.isInteger(n)&&n>=0) &&
      (this.mode()==='correct'||this.scoreA!==this.scoreB);
  }
  confirm(){
    if(!this.canConfirm())return;
    if(this.mode()==='correct')this.play('correct',{homeScore:this.scoreA,awayScore:this.scoreB});
    else if(this.mode()==='finish')this.play('finish',this.tying()?{homePenalties:this.scoreA,awayPenalties:this.scoreB}:{});
  }
  private conflict(){
    this.changed('conflict');
  }
  play(action:string,extra:object={}){
    const m=this.current();
    if(!m || this.blocked() || action==='event' && performance.now()-this.lastTap<repeatGuardMs)return;
    if(action==='event')this.lastTap=performance.now();
    const cmd={cup:this.pos().cup,match:m.id,key:crypto.randomUUID(),
      body:{action,revision:this.mode()?this.draftRevision:m.revision,...extra}};
    this.remember('.command',cmd);this.pending.set(cmd);
    void this.submit(cmd,true);
  }
  private clearPending(){this.pending.set(null);this.remember('.command',null);}
  async submit(cmd:Pending,firstAttempt=false){
    if(this.busy()||this.unavailable()||cmd!==this.pending())return;
    this.busy.set(true);this.problem.set(null);this.clearFeedback();this.mode.set('');
    try{
      const {revision}=await firstValueFrom(this.http.post<{revision:string}>(this.url+'/'+Number(cmd.cup)+'/matches/'+Number(cmd.match),
        cmd.body,{headers:{'Idempotency-Key':cmd.key}}).pipe(timeout(12000)));
      this.clearPending();
      if(cmd.match===this.pos().match && cmd.cup===this.pos().cup && this.online()){
        // A retry can return a historical receipt. Never infer a new goal from a changed score.
        const {action,event,home}=cmd.body;
        const scoring=event==='Goal'||event==='PenaltyGoal'||event==='OwnGoal';
        const goalHome=firstAttempt && action==='event' && scoring ? (event==='OwnGoal'?!home:home) : undefined;
        this.receipt={revision,goalHome};
      }
    }catch(e){
      if(e instanceof HttpErrorResponse && [400,403,404,409,422].includes(e.status)){
        this.clearPending();
        if(e.error?.message==='progressionLocked')this.problem.set('locked');
        else if(e.status===409)this.conflict();
        else if(e.status===403)this.changed();
        else this.problem.set('failed');
      }
    }finally{
      this.stale.set(true);
      // An interrupted POST is already unconfirmed even if a subsequent read is slow.
      const interrupted=!!this.pending();
      if(interrupted)this.busy.set(false);
      await this.refresh(true);
      if(!interrupted)this.busy.set(false);
    }
  }
}
