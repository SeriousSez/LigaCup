import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, HostListener, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom, timeout } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { LiveService } from '../../core/live.service';
import { MatchEventType, MatchStage, MatchStatus } from '../../core/models';
import { LanguageButton } from '../../shared/language-button';

interface Game {
  id:number; home:string|null; away:string|null; homeScore:number; awayScore:number;
  homePenalties:number|null; awayPenalties:number|null; revision:string; pitch:string|null;
  kickoffUtc:string|null; finishedUtc:string|null; stage:MatchStage; status:MatchStatus;
  clock:{period:number; elapsedSeconds:number; isRunning:boolean};
  events:{id:number;home:boolean;type:MatchEventType;minute:number}[];
}
interface Cup {id:number; name:string; tournamentDateUtc:string|null;}
interface Sheet {
  id:number; name:string; category:string; periodDurationMinutes:number; periodCount:number;
  trackMatchClock:boolean; trackCards:boolean; allowTimeouts:boolean; matches:Game[]; pitches:string[]|null;
}
interface Position {cup:number; match:number; pitch:string; filter:number}
interface Pending {key:string; cup:number; match:number; body:{action:string;revision:string}}
const active = (m:Game)=>['Live','Paused','HalfTime'].includes(m.status);
const rank = (m:Game)=>active(m)?0:m.status==='Scheduled'?1:m.status==='Finished'?2:3;
const order = (m:Game)=>m.finishedUtc ? -Date.parse(m.finishedUtc) : m.kickoffUtc? Date.parse(m.kickoffUtc) : Number.MAX_SAFE_INTEGER;
const empty:Position={cup:0,match:0,pitch:'',filter:0};

@Component({
  selector:'app-day', imports:[FormsModule,DatePipe,RouterLink,LanguageButton],providers:[LiveService],
  templateUrl:'./day.html', styleUrl:'./day.scss'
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
  readonly cups=signal<Cup[]>([]);
  readonly sheet=signal<Sheet|null>(null);
  readonly pos=signal<Position>(empty);
  readonly current=computed(()=>this.sheet()?.matches.find(m=>m.id===this.pos().match));
  readonly active=active;
  readonly list=computed(()=>this.sheet()?.matches.filter(m=>!this.pos().pitch || m.pitch===this.pos().pitch)
    .sort((a,b)=>rank(a)-rank(b)||order(a)-order(b)||a.id-b.id)??[]);
  readonly visible=computed(()=>this.list().filter(m=>!this.pos().filter || (this.pos().filter===1?active(m):m.status==='Finished')));
  readonly next=computed(()=>this.list().find(m=>m.id!==this.current()?.id && (active(m)||m.status==='Scheduled')&&m.home&&m.away));
  readonly pitches=computed(()=>[...new Set([...(this.sheet()?.pitches??[]),...this.sheet()?.matches.map(m=>m.pitch)??[]])]
    .filter((p):p is string=>!!p).sort((a,b)=>a.localeCompare(b,undefined,{numeric:true})));
  readonly online=signal(navigator.onLine);
  readonly stale=signal(true);
  readonly loaded=signal(false);
  readonly busy=signal(false);
  readonly pending=signal<Pending|null>(null);
  readonly feedback=signal('');
  readonly problem=signal('');
  readonly tick=signal(0);
  readonly blocked=computed(()=>!this.online()||this.busy()||this.stale()||!!this.pending());
  readonly elapsed=computed(()=>{
    const clock=this.current()?.clock;
    if(!clock)return 0;
    return clock.elapsedSeconds+(clock.isRunning && !this.stale()?Math.max(0,Math.floor((this.tick()-this.sampled)/1000)):0);
  });
  readonly clock=computed(()=>Math.floor(this.elapsed()/60).toString().padStart(2,'0')+':'+(this.elapsed()%60).toString().padStart(2,'0'));
  readonly tying=computed(()=>this.current()?.stage!=='Group' && this.current()?.homeScore===this.current()?.awayScore);
  readonly mode=signal<'correct'|'finish'|''>('');
  scoreA:number|null=null;
  scoreB:number|null=null;
  event:MatchEventType='PenaltyGoal';
  private draftRevision='';
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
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
    destroy.onDestroy(()=>{this.disposed=true;clearInterval(ticker);clearInterval(poll);this.generation++;});
    this.pending.set(this.restore('.command'));
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(q=>{
      const previous=this.pos();
      const p:Position=q.has('cup') ? {cup:Number(q.get('cup')), match:Number(q.get('match')), pitch:q.get('pitch')??'', filter:Number(q.get('filter'))}
        : (this.firstRoute?this.restore(''):null)??empty;
      this.firstRoute=false;
      this.pos.set(p);
      if(previous.match!==p.match || previous.cup!==p.cup){
        window.scrollTo({top:0,behavior:'instant'});
        this.mode.set(''); this.feedback.set('');this.problem.set('');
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
  @HostListener('window:offline') lost(){this.generation++;this.online.set(false);this.stale.set(true);}
  @HostListener('window:online')
  @HostListener('window:pageshow')
  @HostListener('document:visibilitychange')
  wake(){
    this.online.set(navigator.onLine);
    this.stale.set(true);
    if(!document.hidden)void this.refresh(true);
  }
  private changed(){
    this.mode.set('');this.feedback.set('');
    this.problem.set(this.tr('Din opgave er ændret. Tjek dine kampe igen.','Your assignment changed. Check your matches again.'));
  }
  async refresh(choices=false){
    if(!this.online()||this.disposed)return;
    const generation=++this.generation;
    try{
      if(choices || !this.cups().length){
        const {cups}=await firstValueFrom(this.http.get<{cups:Cup[]}>(this.url).pipe(timeout(10000)));
        if(generation!==this.generation)return;
        this.cups.set(cups);this.auth.matchDay.set(!!cups.length);
      }
      let pos=this.pos();
      if(!this.cups().some(c=>c.id===pos.cup)){
        if(pos.cup)this.changed();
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
      if(pos.match && !current){this.changed();pos={...pos,match:0,pitch:'',filter:0};}
      if(this.mode() && current && current.revision!==this.draftRevision && !this.busy())this.conflict();
      const pending=this.pending();
      if(pending && (!this.cups().some(c=>c.id===pending.cup) ||
          pending.cup===pos.cup && !sheet?.matches.some(m=>m.id===pending.match))){
        this.clearPending();this.changed();
        this.problem.update(s=>s+this.tr(' Få arrangøren til at kontrollere den seneste handling.',' Ask the organizer to check the last action.'));
      }
      this.pos.set(pos);this.remember('',pos);this.stale.set(false);this.loaded.set(true);
      const q=this.route.snapshot.queryParamMap;
      if(Number(q.get('cup'))!==pos.cup || Number(q.get('match'))!==pos.match || (q.get('pitch')??'')!==pos.pitch)
        void this.router.navigate([],{relativeTo:this.route,queryParams:{...pos},replaceUrl:true});
    }catch(e){
      if(generation!==this.generation)return;
      this.stale.set(true);
      if(e instanceof HttpErrorResponse && [401,403,404].includes(e.status)){
        this.sheet.set(null);this.cups.set([]);this.changed();
        if(e.status===401)void this.router.navigate(['/login'],{queryParams:{returnUrl:'/match-day/matches'}});
      }
    }
  }
  edit(mode:'correct'|'finish',m:Game){
    this.draftRevision=m.revision;this.mode.set(mode);this.feedback.set('');
    this.scoreA=mode==='correct'?m.homeScore:m.homePenalties;
    this.scoreB=mode==='correct'?m.awayScore:m.awayPenalties;
  }
  valid(){
    return [this.scoreA,this.scoreB].every(n=>n!=null&&Number.isInteger(n)&&n>=0) &&
      (this.mode()!=='finish'||this.scoreA!==this.scoreB);
  }
  confirm(){
    if(this.mode()==='correct')this.play('correct',{homeScore:this.scoreA,awayScore:this.scoreB});
    else if(this.mode()==='finish')this.play('finish',this.tying()?{homePenalties:this.scoreA,awayPenalties:this.scoreB}:{});
  }
  private conflict(){
    this.mode.set('');
    this.problem.set(this.tr('En anden har opdateret kampen. Kontrollér stillingen, før du prøver igen.',
      'Someone else updated the match. Check the score before trying again.'));
  }
  play(action:string,extra:object={}){
    const m=this.current();
    if(!m || this.blocked() || action==='event' && performance.now()-this.lastTap<450)return;
    if(action==='event')this.lastTap=performance.now();
    const cmd={cup:this.pos().cup,match:m.id,key:crypto.randomUUID(),
      body:{action,revision:this.mode()?this.draftRevision:m.revision,...extra}};
    this.remember('.command',cmd);this.pending.set(cmd);
    void this.submit(cmd);
  }
  private clearPending(){this.pending.set(null);this.remember('.command',null);}
  async submit(cmd:Pending){
    if(this.busy()||!this.online())return;
    this.busy.set(true);this.problem.set('');this.feedback.set('');this.mode.set('');
    try{
      await firstValueFrom(this.http.post(this.url+'/'+Number(cmd.cup)+'/matches/'+Number(cmd.match),
        cmd.body,{headers:{'Idempotency-Key':cmd.key}}).pipe(timeout(12000)));
      this.clearPending();
      if(cmd.match===this.pos().match && cmd.cup===this.pos().cup)this.feedback.set(this.tr('Gemt','Saved'));
      this.stale.set(true);
    }catch(e){
      this.stale.set(true);
      if(e instanceof HttpErrorResponse && [400,403,404,409,422].includes(e.status)){
        this.clearPending();
        if(e.error?.message==='progressionLocked')this.problem.set(this.tr('En senere kamp er begyndt. Kontakt arrangøren.','A later match has started. Contact the organizer.'));
        else if(e.status===409)this.conflict();
        else if(e.status===403)this.changed();
        else this.problem.set(this.tr('Kunne ikke gemme. Kontrollér kamp og resultat.','Could not save. Check the match and score.'));
      }
    }finally{
      await this.refresh(true);this.busy.set(false);
    }
  }
}
