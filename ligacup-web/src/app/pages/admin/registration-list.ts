import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, OnDestroy, afterRenderEffect, viewChild, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AdminSetup } from './admin-setup';
import { capacityText } from '../../core/i18n/capacity';
import { registrationText } from '../../core/i18n/registration';
import { Allocation, blankAdult, validAdult } from '../../core/registration';
import { CapacityBoard, Category, ConversionPreview, EntryDetail, EntryPage, Policy, TransferPreview } from '../../core/registration-management';
import { countryName, countryOptions } from '../../core/countries';
import { price } from '../../core/commercial';
import { Confirmation } from '../../shared/confirmation';
import { SelectField } from '../../shared/select-field';
import { AdultFields } from '../tournament/adult-fields';
import { AuthService } from '../../core/auth.service';
import { paymentLabel, PaymentState } from '../../core/payment';
import { PaymentPanel } from '../../shared/payment-panel';

type Panel = 'detail'|'correct'|'transfer'|'convert'|'policy'|'decision';
interface Simulation { active:boolean; version:number; reservationMinutes:number; currencies:string[] }
@Component({
  imports:[PaymentPanel,DatePipe, FormsModule, RouterLink, SelectField, AdultFields],
  templateUrl:'./registration-list.html', styleUrl:'./registration-list.scss'
})
export class RegistrationList implements OnDestroy {
  readonly workspace=inject(AdminSetup);
  readonly auth=inject(AuthService);
  readonly simulation=signal<Simulation|null>(null);
  readonly stripe=signal<Simulation|null>(null);
  readonly vipps=signal<Simulation|null>(null);
  private readonly configUrl=environment.apiBaseUrl+'/api/admin/payments/configuration';
  private async loadSimulation(scope:number){
    this.simulation.set(null);
    this.stripe.set(null);
    this.vipps.set(null);
    if(this.auth.organization()?.role!=='Owner')return;
    try {
      const config=await firstValueFrom(this.http.get<Simulation>(this.configUrl));
      if(scope===this.scope)this.simulation.set(config);
      if(scope!==this.scope)return;
      await Promise.allSettled((['stripe','vipps'] as const).map(async provider=>{
        const external=await firstValueFrom(this.http.get<Simulation>(this.configUrl+'/'+provider));
        if(scope===this.scope)this[provider].set(external);
      }));
    } catch { /* No configuration controls outside simulation environments. */ }
  }
  async toggleSimulation(config:Simulation, provider:'stripe'|'vipps'|''=''){
    const scope=this.scope;
    const org=this.auth.organization();
    if(!org || org.role!=='Owner' || this.busy())return;
    const action=provider==='vipps'? (config.active?this.tr('Slå MobilePay-test fra','Disable MobilePay test'):this.tr('Aktivér MobilePay-test','Enable MobilePay test'))
      : provider==='stripe' ? (config.active?this.tr('Slå Stripe-test fra','Disable Stripe test'):this.tr('Aktivér Stripe-test','Enable Stripe test'))
      : config.active?this.tr('Slå simulering fra','Disable simulation'):this.tr('Aktivér simulering','Enable simulation');
    if(!await this.confirm.ask(action+' · '+org.name+'?',false) || scope!==this.scope || org.id!==this.auth.organization()?.id)return;
    this.busy.set(true);
    try {
      const currencies=config.currencies.length?config.currencies:['DKK','EUR','SEK'];
      await firstValueFrom(this.http.post(this.configUrl+(provider?'/'+provider:''),{...config,currencies,active:!config.active}));
    } catch {
      if(scope===this.scope)this.error.set(this.tr('Kontrollér indstillingerne igen.', 'Check the settings again.'));
    } finally {
      if(scope===this.scope){await this.loadSimulation(scope);this.busy.set(false);}
    }
  }
  private readonly http=inject(HttpClient);
  private readonly confirm=inject(Confirmation);
  private readonly route=inject(ActivatedRoute);
  private readonly router=inject(Router);
  readonly i=this.workspace.i18n;
  readonly s=computed(()=>registrationText[this.i.language()]);
  readonly c=computed(()=>capacityText[this.i.language()]);
  readonly countries=computed(()=>countryOptions(this.i.locale()));
  readonly countryName=countryName; readonly price=price; readonly blankAdult=blankAdult;
  readonly categoryLabel=computed(()=>this.tr('Række','Category'));
  readonly sortOptions=computed(()=>[
    {value:'name',label:this.tr('Hold','Team')},{value:'club',label:this.s().club},{value:'category',label:this.categoryLabel()},
    {value:'country',label:this.s().country},{value:'status',label:'Status'},{value:'date',label:this.tr('Tilmeldt','Registered')},
    {value:'fee',label:this.tr('Gebyr','Fee')}
  ]);
  private readonly capacityPreference=signal<boolean|null>(null);
  readonly capacityExpanded=computed(()=>this.capacityPreference()??((this.board()?.categories.length??0)<=4));
  private readonly panel=viewChild<ElementRef<HTMLDialogElement>>('panel');
  readonly board=signal<CapacityBoard|null>(null);
  readonly pageData=signal<EntryPage|null>(null);
  readonly detail=signal<EntryDetail|null>(null);
  readonly mode=signal<Panel|null>(null);
  readonly error=signal(''); readonly busy=signal(false); readonly loading=signal(false);
  readonly changed=signal(false);
  readonly paymentLabel=paymentLabel;
  readonly paymentOptions=computed(()=>[{value:'',label:this.tr('Alle betalingsstatusser','All payment statuses')},
    ...(['Outstanding','Pending','Paid','PartiallyPaid','PartiallyRefunded','Refunded','ReconciliationRequired','Free','Unavailable','NothingDue','Expired'] as PaymentState[])
      .map(value=>({value,label:paymentLabel(value,this.i.language())}))]);
  payment=''; afterPayment=false;
  search=''; status=''; category:number|null=null; sort='date'; desc=true; page=1; size=25;
  readonly statuses:Allocation[]=['Submitted','Accepted','Waiting','Offered','CheckoutReserved','Cancelled','Declined','Expired'];
  readonly categoryOptions=computed(()=>[{value:null,label:this.tr('Alle rækker','All categories')},...(this.board()?.categories??[]).map(o=>({value:o.id,label:o.name}))]);
  readonly statusOptions=computed(()=>[{value:'',label:this.tr('Alle statusser','All statuses')},...this.statuses.map(s=>({value:s,label:this.statusLabel(s)})),
    {value:'registered',label:this.tr('Alle hold med plads','All allocated teams')},{value:'cancelledRegistration',label:this.tr('Annullerede tilmeldinger','Cancelled registrations')}]);
  form!:EntryDetail; policy!:Policy; policyId:number|null=null;
  destination:number|null=null; transfer:TransferPreview|null=null; acceptWaiting=false;
  conversion:ConversionPreview|null=null; convertCategory=0; convertEntry:number|null=null;
  decision=''; reason='';
  private scope=0; private queryId=0; private timer?:ReturnType<typeof setTimeout>;
  private get url(){return environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(this.workspace.slug());}
  constructor(){
    afterRenderEffect(()=>{
      const mode=this.mode();
      this.detail()?.id;
      const panel=this.panel()?.nativeElement;
      if(!mode || !panel)return;
      if(!panel.open)panel.showModal();
      panel.querySelector('.dialog-body')?.scrollTo(0,0);
      panel.querySelector<HTMLElement>('h2')?.focus({preventScroll:true});
    });
    effect(()=>{this.workspace.slug();untracked(()=>{
      let preference:string|null=null;
      try{preference=sessionStorage.getItem(this.capacityKey());}catch{}
      this.capacityPreference.set(preference===null?null:preference==='open');
      this.scope++; this.queryId++; clearTimeout(this.timer); this.close(); this.board.set(null);this.pageData.set(null);
      void this.loadSimulation(this.scope);
      this.page=1;this.category=null;this.status='';this.payment='';this.search='';void this.refresh();
    });});
  }
  ngOnDestroy(){this.scope++; this.queryId++;clearTimeout(this.timer);}
  private capacityKey(){return 'ligacup.capacity.'+this.workspace.slug();}
  toggleCapacity(){
    const open=!this.capacityExpanded();
    this.capacityPreference.set(open);
    try{sessionStorage.setItem(this.capacityKey(),open?'open':'closed');}catch{}
  }
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  statusLabel(s:Allocation){
    return ({Submitted:this.tr('Tilmeldt','Registered'),Accepted:this.tr('Plads bekræftet','Place confirmed'),Waiting:this.c().wait,
      Offered:this.tr('Plads tilbudt','Place offered'),CheckoutReserved:this.c().reservation,Expired:this.tr('Udløbet','Expired'),
      Cancelled:this.s().Cancelled,Declined:this.s().Declined})[s];
  }
  historyDetail(action:string|null,detail:string){
    if(action!=='correct')return detail;
    const fields:Record<string,string>={club:this.s().club,contact:this.s().adult,notes:this.s().notes,teamName:this.s().team,teamContact:this.tr('Holdkontakt','Team contact')};
    return detail.split(', ').map(key=>fields[key]??key).join(', ');
  }
  actionLabel(action:string|null,status:Allocation){
    const labels:Record<string,string>={manual:this.tr('Oprettet af arrangør','Added by organizer'),submitted:this.s().received,
      correct:this.tr('Oplysninger rettet','Information corrected'),transfer:this.tr('Flyttet til anden række','Category transferred'),
      convert:this.tr('Hold overført til turneringen','Team transferred to tournament'),withdraw:this.tr('Hold trukket fra turneringen','Team withdrawn from tournament'),
      confirmedAfterPayment:this.tr('Plads bekræftet efter betaling','Place confirmed after payment'),
      confirm:this.tr('Plads bekræftet af arrangør','Place confirmed by organizer'),cancel:this.c().cancelTeam,cancelAll:this.c().cancelAll,reject:this.tr('Hold afvist','Team rejected'),
      rejectAll:this.tr('Tilmelding afvist','Registration rejected')};
    return labels[action??'']??this.statusLabel(status);
  }
  issue(code:string){
    const m:Record<string,string>={activeOffer:this.tr('Holdet har et aktivt tilbud. Afvent deltagerens svar eller svarfrist.','This team has an active offer. Wait for the participant’s response or the deadline.'),withdrawFirst:this.tr('Træk først holdet fra turneringen. Se sportsstatus i holddetaljerne.','Withdraw the team from the tournament first. Check sporting participation in team details.'),
      sportFixtures:this.tr('Kampen er planlagt. Håndter kampprogrammet i konkurrencen.','Scheduled fixtures protect this roster. Review the competition schedule.'),
      sportResults:this.tr('Holdet har registrerede resultater og kan ikke trækkes.','This team has recorded results and cannot be withdrawn.'),
      sportActive:this.tr('Ændringer kræver en konkurrence i kladde.','Roster preparation requires a draft competition.'),
      sportGroup:this.tr('Fjern først holdet fra gruppen i konkurrencen.','Remove the group assignment in the competition first.'),
      sportRoster:this.tr('Spillere eller sportslige indstillinger beskytter holdet.','Players or sporting settings protect this team.'),
      nameConflict:this.tr('Navnet bruges allerede. Ret holdnavnet før overførsel.','This team name is already in use. Correct the name before transferring the team.'),
      Full:this.s().Full,Closed:this.s().Closed,NotYetOpen:this.s().NotYetOpen,Unavailable:this.s().Unavailable,
      staleRegistration:this.tr('Tilmeldingen er ændret. Genåbn detaljerne for at hente den nye version.','This registration changed. Reopen details to load the latest version.'),
      revision:this.tr('Indstillingerne er ændret. Opdater oversigten.','Settings changed. Refresh the overview.'),
      transferChanged:this.tr('Destinationen er ændret. Hent en ny forhåndsvisning.','Destination availability changed. Preview the transfer again.'),
      conversionChanged:this.tr('Holdlisten er ændret. Forhåndsvis igen.','The roster changed. Preview the selection again.'),
      squadLimit:this.tr('Ret spillerantallet, så det passer til rækken.','Correct the player count for this category.'),
      ineligible:this.tr('Holdets aktuelle status tillader ikke denne handling.','The current entry status does not allow this action.')};
    return m[code]??this.c().failed;
  }
  transferIssue(code:string){
    const from=this.detail()?.category??'';
    const to=this.categoryName(this.destination??0);
    switch(code){
      case 'withdrawFirst':return this.tr('Holdet er knyttet til en konkurrence. Gennemgå den sportslige deltagelse før en flytning.','This team is linked to a competition. Review its sporting participation before transferring it.');
      case 'Full':return this.tr(`${to} er fuldt booket og kan ikke tage holdet på ventelisten. Vælg en anden række.`,`${to} is full and cannot take this team on its waiting list. Choose another category.`);
      case 'Closed':return this.tr(`Tilmeldingen til ${to} er lukket. Holdet bliver i ${from}.`,`Registration for ${to} is closed. The team stays in ${from}.`);
      case 'NotYetOpen':return this.tr(`${to} er endnu ikke åben for flytninger.`,`${to} is not open for transfers yet.`);
      case 'Unavailable':return this.tr(`${to} kan ikke modtage holdet. Vælg en anden række.`,`${to} cannot accept this team. Choose another category.`);
      case 'transferChanged':return this.tr(`Vilkårene for ${to} er ændret. Forhåndsvis flytningen igen.`,`The terms for ${to} have changed. Preview the transfer again.`);
      default:return this.issue(code);
    }
  }
  private failure(e:unknown){
    if(this.mode()==='transfer' && e instanceof HttpErrorResponse && e.status===409){
      this.transfer=null;
      this.error.set(this.transferIssue(e.error?.message));
      return;
    }
    this.error.set(e instanceof HttpErrorResponse && e.status===404?
      this.tr('Tilmeldinger er deaktiveret i dette miljø. Brug Hold til at tilføje deltagere direkte.','Registration is disabled in this environment. Use Teams to add participants directly.'):e instanceof HttpErrorResponse && e.status===400?this.s().invalid:this.issue(e instanceof HttpErrorResponse?e.error?.message:''));}
  private post<T>(path:string,body:unknown={}){return firstValueFrom(this.http.post<T>(this.url+path,body));}
  async refresh(){
    const scope=this.scope;this.error.set('');
    try{const b=await this.post<CapacityBoard>('/capacity?compact=true');if(scope!==this.scope)return;this.board.set(b);this.afterPayment=b.confirmation.afterPayment;await this.load();
      const id=Number(this.route.snapshot.queryParamMap.get('convert'));
      if(id && !this.conversion && b.categories.some(c=>c.id===id))await this.previewConversion(id);}
    catch(e){if(scope===this.scope)this.failure(e);}
  }
  async load(){
    const request=++this.queryId;this.loading.set(true);
    try{
      const params={q:this.search,payment:this.payment,status:this.status,...(this.category?{category:this.category}:{}),sort:this.sort,desc:this.desc,page:this.page,size:this.size};
      const data=await this.post<EntryPage>('/entries/search',params);
      if(request!==this.queryId)return;
      if(this.page>1 && !data.rows.length){this.page=Math.max(1,Math.ceil(data.count/this.size));await this.load();return;}
      this.pageData.set(data);
    }catch(e){if(request===this.queryId)this.failure(e);}
    finally{if(request===this.queryId)this.loading.set(false);}
  }
  filter(delay=0){clearTimeout(this.timer);this.page=1;this.queryId++;if(delay)this.timer=setTimeout(()=>void this.load(),delay);else void this.load();}
  metric(status:string){this.status=this.status===status?'':status;this.filter();}
  selectSort(sort:string){this.sort=sort;this.desc=sort==='date';this.filter();}
  order(sort:string){this.desc=this.sort===sort?!this.desc:sort==='date';this.sort=sort;this.filter();}
  pages(){return Math.max(1,Math.ceil((this.pageData()?.count??0)/this.size));}
  close(){this.mode.set(null);this.detail.set(null);this.error.set('');}
  async task(fn:()=>Promise<void>){if(this.busy())return;this.busy.set(true);this.error.set('');this.changed.set(false);
    try{await fn();}catch(e){this.failure(e);}finally{this.busy.set(false);}}
  async paymentUpdated(id:number){
    const scope=this.scope;
    await this.refresh();
    if(scope!==this.scope || this.detail()?.id!==id || this.mode()!=='detail')return;
    try{
      const latest=await this.post<EntryDetail>('/entries/'+id+'/detail');
      if(scope===this.scope && this.detail()?.id===id && this.mode()==='detail')this.detail.set(latest);
    }catch(e){if(scope===this.scope)this.failure(e);}
  }
  async show(id:number){
    const scope=this.scope;
    const d=await this.post<EntryDetail>('/entries/'+id+'/detail');if(scope!==this.scope)return;
    this.detail.set(d);this.mode.set('detail');this.error.set('');
  }
  open(id:number){return this.task(()=>this.show(id));}
  private async saved(id?:number){if(id)await this.show(id);else this.close();await this.refresh();this.changed.set(true);}
  edit(){this.form=structuredClone(this.detail()!);this.mode.set('correct');}
  validCorrection(){const f=this.form;return f.name.trim() && f.club.trim() && f.country && validAdult(f.contact) && (!f.teamContact||validAdult(f.teamContact));}
  correct(){return this.task(async()=>{const f=this.form;await this.post('/entries/'+f.id+'/correct',{
    revision:f.revision,playerCount:f.playerCount,name:f.name,club:f.club,country:f.country,clubIdentifier:f.clubIdentifier,notes:f.notes,contact:f.contact,teamContact:f.teamContact
  });await this.saved(f.id);});}
  terminal(s:Allocation){return s==='Cancelled'||s==='Declined'||s==='Expired';}
  allocated(s:Allocation){return s==='Submitted'||s==='Accepted';}
  hasActiveSiblings(d:EntryDetail){return d.siblings.length>1 && d.siblings.some(t=>!this.terminal(t.allocation));}
  decisionTitle(){
    switch(this.decision){
      case 'confirm':return this.tr('Bekræft plads','Confirm place');
      case 'reject':return this.tr('Afvis hold','Reject team');
      case 'cancel':return this.c().cancelTeam;
      case 'rejectAll':return this.tr('Afvis hele tilmeldingen','Reject entire registration');
      default:return this.c().cancelAll;
    }
  }
  decide(action:string){this.decision=action;this.reason='';this.mode.set('decision');}
  applyDecision(){return this.task(async()=>{const d=this.detail()!;
    await this.post('/entries/'+d.id+'/decision',{revision:d.revision,action:this.decision,reason:this.reason});await this.saved(d.id);});}
  async withdraw(){
    const d=this.detail()!;
    if(await this.confirm.ask(this.tr('Træk holdet fra turneringen? Holdet beholder sin tilmeldte plads.','Withdraw the team from the tournament? Its registered place will be retained.')))
      await this.task(async()=>{await this.post('/entries/'+d.id+'/withdraw',{revision:d.revision,action:'withdraw'});await this.saved(d.id);});
  }
  beginTransfer(){this.destination=null;this.transfer=null;this.acceptWaiting=false;this.mode.set('transfer');}
  transferOptions(){return (this.board()?.categories??[]).filter(o=>o.id!==this.detail()?.offeringId).map(o=>({value:o.id,label:o.name}));}
  previewTransfer(){return this.task(async()=>{this.acceptWaiting=false;this.transfer=null;const d=this.detail()!;
    this.transfer=await this.post<TransferPreview>('/entries/'+d.id+'/transfer',{destination:this.destination,revision:d.revision});});}
  applyTransfer(){return this.task(async()=>{const d=this.detail()!;await this.post('/entries/'+d.id+'/transfer',{
    destination:this.destination,revision:d.revision,preview:this.transfer!.token,acceptWaiting:this.acceptWaiting});await this.saved(d.id);});}
  previewConversion(category:number,id:number|null=null){return this.task(async()=>{
    this.convertCategory=category;this.convertEntry=id;this.conversion=await this.post<ConversionPreview>('/conversion',{category,entryId:id});
    this.mode.set('convert');});}
  canConvert(){const lines=this.conversion?.preview.lines??[];return lines.some(l=>!l.sportingTeamId)&&lines.every(l=>!l.blocked);}
  applyConversion(){return this.task(async()=>{await this.post('/conversion',{category:this.convertCategory,entryId:this.convertEntry,preview:this.conversion!.token});await this.saved(this.convertEntry??undefined);});}
  categoryName(id:number){return this.board()?.categories.find(c=>c.id===id)?.name??'';}
  saveConfirmation(){
    return this.task(async()=>{
      await this.post('/confirmation',{version:this.board()!.confirmation.version,afterPayment:this.afterPayment});
      await this.saved();
    });
  }
  editPolicy(o?:Category){const b=this.board()!;this.policyId=o?.id??null;this.policy=o?{...o}:{capacity:b.defaultCapacity,inheritCapacity:false,
    waitingList:b.defaultWaitingList,waitingLimit:b.defaultWaitingLimit,inheritWaitingLimit:false,offerMinutes:b.defaultOfferMinutes};this.mode.set('policy');}
  savePolicy(){return this.task(async()=>{const p=this.policy;await this.post('/settings',{capacity:p.capacity,inheritCapacity:p.inheritCapacity,waitingList:p.waitingList,
    waitingLimit:p.waitingLimit,inheritWaitingLimit:p.inheritWaitingLimit,offerMinutes:p.offerMinutes,version:this.board()!.version,offeringId:this.policyId});await this.saved();});}
  openOffer(){return this.task(async()=>{const info=await this.post<{credential:string}>('/teams/'+this.detail()!.id+'/offer-access');
    await this.router.navigate(['/registration/place-offer'],{info});});}
}
