import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, computed, effect, HostListener, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Listing, dateRange, price, unitPriceParts } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { capacityText } from '../../core/i18n/capacity';
import { RegistrationMessage, registrationText } from '../../core/i18n/registration';
import { blankAdult, Fee, Receipt, Review, TeamEntry, adultIssue } from '../../core/registration';
import { countryName, countryOptions } from '../../core/countries';
import { Confirmation } from '../../shared/confirmation';
import { WizardSteps } from '../../shared/wizard-steps';
import { SelectField } from '../../shared/select-field';
import { RegistrationStatus } from '../../shared/registration-status';
import { ConditionalFee } from '../../shared/conditional-fee';
import { RegistrationFees } from './registration-fees';
import { AuthService } from '../../core/auth.service';
import { classification, Accounts, Account, ManagedTeam, newProfile } from '../../core/accounts';
import { TeamFields } from '../account/fields';
import { AccountMailNotice } from '../account/staging-mail';
import { AdultFields } from './adult-fields';
import { guestAccess, rememberGuest } from '../../core/checkout-access';

@Component({
  imports:[ConditionalFee,RegistrationStatus,TeamFields,AccountMailNotice,RegistrationFees, WizardSteps, AdultFields, DatePipe, FormsModule, RouterLink, SelectField],
  templateUrl:'./registration.html', changeDetection: ChangeDetectionStrategy.Eager,
 styleUrl:'./registration.scss'
})
export class Registration {
  readonly i = inject(I18nService);
  readonly s = computed(()=>registrationText[this.i.language()]);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  readonly manual = !!this.route.snapshot.data['manualRegistration'];
  readonly manualNotice = computed(()=>this.i.language()==='da'
    ? 'Kontaktpersonen får en kvittering for tilmeldingen. Der registreres ingen betaling.'
    : 'The contact receives a registration summary. No payment is recorded.');
  readonly categoryLabel=computed(()=>this.manual?(this.i.language()==='da'?'Række':'Category'):this.s().category);
  readonly slug = this.route.snapshot.paramMap.get('slug') ?? this.route.parent!.snapshot.paramMap.get('slug')!;
  private readonly url = environment.apiBaseUrl + '/api/listings/' + encodeURIComponent(this.slug);
  private readonly submitUrl = this.manual ? environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(this.slug)+'/manual' : this.url+'/registration';
  private readonly operation = crypto.randomUUID();
  readonly guestAccess = Array.from(crypto.getRandomValues(new Uint8Array(32)), x => x.toString(16).padStart(2,'0')).join('');
  private readonly resumeKey = 'ligacup.checkout.' + this.slug;
  readonly previous = signal<{reference:string; access:string} | null>(null);
  readonly listing = signal<Listing | null>(null);
  readonly review = signal<Review | null>(null);
  readonly receipt = signal<Receipt | null>(null);
  readonly cap = computed(() => capacityText[this.i.language()]);
  readonly hasWaiting = computed(() => this.review()?.lines.some(line => line.allocation === 'Waiting') ?? false);
  acknowledgeWaiting = false;
  readonly step = signal(0);
  readonly busy = signal(false);
  readonly ambiguous = signal(false);
  readonly error = signal<RegistrationMessage | null>(null);
  readonly options = computed(()=>(this.listing()?.offerings ?? []).map(o=>({
    value:o.id, label:o.name+(o.canWait?' · '+this.cap().wait:o.availability==='Open'?'':' · '+this.i.t().commercial[o.availability]),
    ...unitPriceParts(o,this.i.locale()),
    disabled:o.availability!=='Open' && !o.canWait
  })));
  teams: TeamEntry[] = [{name:'', offeringId:Number(this.route.snapshot.queryParamMap.get('category')), contact:null}];
  club = ''; country = 'DK'; notes = '';
  readonly countries = computed(() => countryOptions(this.i.locale()));
  readonly countryName = countryName;
  readonly steps = computed(() => [this.s().teams, this.s().details, this.s().review].map((title, index) => ({
    title, done: index < this.step(), canNavigate: index < this.step() && !this.busy() && !this.ambiguous()
  })));
  readonly attempted = signal(false);
  readonly copyStatus = signal<'copied' | 'manualCopy' | null>(null);
  private rejected?: { read: () => string; original: string; issue: RegistrationMessage };
  private conflictedSelection = '';

  private readonly confirm = inject(Confirmation);
  private dirty() {
    return this.manual && !this.receipt() && (this.busy() || this.step() > 0
      || this.teams.length > 1 || this.teams.some(team=>!!(team.name || team.playerCount || team.contact)));
  }
  canDeactivate() {
    return !this.dirty() || (!this.busy() && this.confirm.ask(this.i.t().workspace.discard));
  }
  @HostListener('window:beforeunload',['$event']) warn(event:BeforeUnloadEvent) {
    if (this.dirty()) event.preventDefault();
  }
  private selectionKey() {
    return this.teams.map(team => [team.offeringId,team.playerCount].join('/')).join(',');
  }

  async copyReference() {
    const reference = this.receipt()?.reference;
    if (!reference) return;
    try {
      await navigator.clipboard.writeText(reference);
      this.copyStatus.set('copied');
    } catch {
      this.copyStatus.set('manualCopy');
    }
  }

  category(team:TeamEntry){return this.listing()?.offerings.find(o=>o.id===team.offeringId);}
  ifGuestClearCount(team:TeamEntry){if(!this.linked())team.playerCount=null;}
  needsCount(team:TeamEntry){const o=this.category(team);return !!team.managedTeamId||o?.pricingModel==='PerPlayer'||!!o?.squadLimit;}
  linePrice(line:Fee){
    if(line.pricingModel==='Free')return this.accounts.da()?'Gratis':'Free';
    return (line.pricingModel==='PerPlayer'?line.playerCount+' × '+price({feeMinor:line.unitPriceMinor!,currency:line.currency},this.i.locale())+' = ':'')+price(line,this.i.locale());
  }
  private fieldIssue(): string | null {
    if (this.step() === 0) {
      if(this.linked() && this.teams.some(t=>!t.managedTeamId))return this.accounts.da()?'Vælg et hold.':'Select a team.';
      for (const [index, team] of this.teams.entries()) {
        const open = this.options().some(o => o.value === team.offeringId && !o.disabled);
        const limit=this.category(team)?.squadLimit;
        if(open && this.needsCount(team) && (!Number.isInteger(team.playerCount) || team.playerCount!<1 || limit && team.playerCount!>limit))
          return (index+1)+' · '+(this.i.language()==='da'?'Angiv antal spillere':'Enter player count')+(limit?' (1–'+limit+')':'');
        const issue = !open ? 'chooseCategory' : !team.name.trim() ? 'enterTeam' : team.contact && adultIssue(team.contact);
        if (issue) return (index + 1) + ' · ' + this.s()[issue];
      }
    } else if (this.step() === 1) {
      const issue = !this.club.trim() ? 'enterClub' : !this.country ? 'chooseCountry' : adultIssue(this.contact);
      if (issue) return this.s()[issue];
    }
    return null;
  }

  private fieldRejected() {
    return this.rejected && this.rejected.read() === this.rejected.original;
  }

  warning() {
    const message = this.error();
    if (message && (!this.conflictedSelection || this.conflictedSelection === this.selectionKey())) return this.s()[message];
    if (this.rejected && this.fieldRejected()) return this.s()[this.rejected.issue];
    return this.attempted() ? this.fieldIssue() : null;
  }
  readonly contact = blankAdult();
  readonly blankAdult = blankAdult;
  readonly price = price;
  readonly dates = dateRange;
  hasFee(totals: Fee[]) { return totals.some(fee=>fee.feeMinor>0); }

  readonly accounts=inject(Accounts);
  private readonly auth=inject(AuthService);
  readonly identity=this.auth.user()?.username;
  get returnUrl(){
    const category=this.teams[0]?.offeringId;
    return this.router.createUrlTree([], {relativeTo:this.route,queryParamsHandling:'merge',
      queryParams:{category:category>0?category:null}}).toString();
  }
  readonly mode=signal<'loading'|'guest'|'manual'|'unverified'|'managed'|'expired'|'unavailable'|'profileError'|'teamsError'>(
    this.manual?'manual':this.identity?'loading':this.auth.expired()?'expired':'guest');
  readonly managed=signal<ManagedTeam[]>([]);
  readonly linked=computed(()=>this.mode()==='managed');
  readonly verificationEmail=signal('');
  readonly resent=signal(false);
  readonly creating=signal<number|null>(null);
  private addedFrom:number|null=null;
  readonly participantError=signal('');
  private key=crypto.randomUUID();
  draft=newProfile();

  constructor() {
    if (!this.manual && !this.identity) {
      try { this.previous.set(JSON.parse(sessionStorage.getItem(this.resumeKey) ?? 'null')); } catch { /* private browsing */ }
    }
    if(this.mode()!=='expired')void this.refreshListing();
    if(!this.manual && this.identity){
      this.accounts.watchSession(()=>{
        if(this.mode()==='unverified')void this.loadParticipant();
      });
      effect(()=>{
        if(this.identity!==this.auth.user()?.username){
          this.mode.set('expired');this.managed.set([]);this.teams=[];this.club=this.notes=this.country='';
          Object.assign(this.contact,blankAdult());this.receipt.set(null);this.review.set(null);
          this.listing.set(null);this.creating.set(null);this.draft=newProfile();
          this.verificationEmail.set('');this.resent.set(false);this.rejected=undefined;
          this.attempted.set(false);this.participantError.set('');this.error.set(null);
        }
      });
      void this.loadParticipant();
    }
  }
  async loadParticipant(){
    const retry=this.mode()==='unavailable';
    this.mode.set('loading');
    await (retry?this.accounts.retry():this.accounts.ready);
    if(this.identity!==this.auth.user()?.username)return;
    if(!this.accounts.enabled())return this.mode.set('unavailable');
    let account:Account;
    try{
      account=await this.accounts.get<Account>('');
      if(account.username!==this.identity)throw new Error();
    }catch{
      if(this.identity===this.auth.user()?.username)this.mode.set('profileError');
      return;
    }
    if(this.identity!==this.auth.user()?.username)return;
    if(!account.verifiedUtc){
      this.verificationEmail.set(account.email??'');
      this.mode.set('unverified');
      return;
    }
    try{
      const profiles=await this.accounts.get<ManagedTeam[]>('/teams');
      if(this.identity!==this.auth.user()?.username || this.step()!==0)return;
      this.managed.set(profiles.filter(t=>!t.archivedUtc));
      Object.assign(this.contact,{name:[account.firstName,account.lastName].filter(Boolean).join(' '),
        email:account.email??'',phone:account.phone??''});
      this.mode.set('managed');
    }catch{
      if(this.identity===this.auth.user()?.username)this.mode.set('teamsError');
    }
  }
  async resend(){
    if(this.busy() || !this.verificationEmail())return;
    this.busy.set(true);this.participantError.set('');this.resent.set(false);
    try{
      await this.accounts.post('/resend',{email:this.verificationEmail(),language:this.i.language()});
      if(this.identity===this.auth.user()?.username)this.resent.set(true);
    }catch(e){this.participantError.set(this.accounts.failure(e));}
    finally{this.busy.set(false);}
  }
  cancelCreate(){
    if(this.addedFrom!==null)this.teams.pop();
    this.focusTeam('.create-team',this.addedFrom??this.creating());
    this.addedFrom=null;
    this.creating.set(null);this.participantError.set('');
  }
  choices(team:TeamEntry){
    const fixed=this.teams.some(t=>t!==team && t.managedTeamId);
    return this.managed().map(t=>({value:t.id,label:[t.name,t.club,classification(t,this.accounts.da()),t.playingFormat,t.level].filter(Boolean).join(' · '),
      disabled:fixed && (this.club!==t.club || this.country!==t.country)}));
  }
  select(team:TeamEntry,id:number){
    const p=this.managed().find(t=>t.id===id);
    if(!p)return;
    this.club=p.club;this.country=p.country;
    Object.assign(team,{name:p.name,managedTeamId:p.id,profileVersion:p.version,playerCount:p.squadSize});
    this.participantError.set('');
  }
  private focusTeam(selector:string,index=this.creating()){
    if(index===null)return;
    setTimeout(()=>document.querySelectorAll('.registration fieldset')[index]?.querySelector<HTMLElement>(selector)?.focus());
  }
  startTeam(index:number){
    // Creating another team from an occupied row must not replace its selection or contact.
    if(this.teams[index].managedTeamId){
      if(this.teams.length>=20)return;
      this.addedFrom=index;
      this.teams.push({name:'',offeringId:this.teams[index].offeringId,contact:null});
      index=this.teams.length-1;
    }
    this.draft={...newProfile(),club:this.club,country:this.country};
    this.key=crypto.randomUUID();this.creating.set(index);
    this.focusTeam('app-team-fields input');
  }
  async saveTeam(index:number){
    if(this.busy())return;
    if(!TeamFields.valid(this.draft))return this.participantError.set(this.accounts.da()?'Kontrollér holdtype, aldersgruppe, placering og holdoplysninger.':'Check team type, age group, location and team details.');
    if(this.teams.some((t,i)=>i!==index&&t.managedTeamId) && (this.club!==this.draft.club.trim()||this.country!==this.draft.country))
      return this.participantError.set(this.accounts.da()?'Brug samme klub og land for alle hold.':'Use the same club and country for all teams.');
    this.busy.set(true);
    try{
      const created=await this.accounts.create(this.draft,this.key);
      if(this.identity!==this.auth.user()?.username)return;
      const teams=await this.accounts.get<ManagedTeam[]>('/teams');
      if(this.identity!==this.auth.user()?.username)return;
      this.managed.set(teams.filter(t=>!t.archivedUtc));
      if(!this.managed().some(t=>t.id===created.id))throw new Error();
      this.focusTeam('app-select .trigger');
      this.select(this.teams[index],created.id);this.creating.set(null);this.addedFrom=null;
    }catch(e){this.participantError.set(this.accounts.failure(e));}
    finally{this.busy.set(false);}
  }
  async refreshListing() {
    this.error.set(null);
    try {
      const listing = await firstValueFrom(this.http.get<Listing>(this.manual?this.submitUrl:this.url));
      if(this.identity && this.identity!==this.auth.user()?.username)return;
      this.listing.set(listing);
      if(listing.offerings.length===1 && !this.teams[0].offeringId)this.teams[0].offeringId=listing.offerings[0].id;
      if (!listing.registrationEnabled) this.error.set('unavailable');
    } catch (e) {
      if(this.identity!==this.auth.user()?.username)return;
      this.listing.set(null);
      this.conflictedSelection = '';
      this.error.set(e instanceof HttpErrorResponse && e.status === 404 ? 'unavailable' : 'failed');
    }
  }
  addTeam() { this.teams.push({ name:'', offeringId:this.options().length===1?this.options()[0].value:0, contact:null }); }
  go(step: number) {
    this.error.set(null);
    this.attempted.set(false);
    this.rejected = undefined;
    this.conflictedSelection = '';
    this.step.set(step);
    window.scrollTo(0,0);
  }
  details() {
    this.attempted.set(true);
    if (!this.fieldIssue() && !this.fieldRejected()) this.go(1);
  }
  async getReview() {
    if (this.busy()) return;
    this.attempted.set(true);
    if (this.fieldIssue() || this.fieldRejected()) return;
    this.busy.set(true);
    try {
      const review = await firstValueFrom(this.http.post<Review>(this.submitUrl+'/quote', this.teams.map(({offeringId,playerCount})=>({offeringId,playerCount}))));
      this.acknowledgeWaiting = false;
      if(this.identity && this.identity!==this.auth.user()?.username)return;
      this.review.set(review);
      this.go(2);
      if (review.lines.some(line => {
        const original = this.listing()?.offerings.find(o => o.id === line.offeringId);
        return !original || line.unitPriceMinor !== original.feeMinor || line.pricingModel!==original.pricingModel || line.currency !== original.currency || line.category !== original.name;
      })) this.error.set('reviewChanged');
    } catch (e) { await this.handleError(e); }
    finally { this.busy.set(false); }
  }
  resume(saved:{reference:string; access:string}) {
    if(!/^LC-[A-Z2-9]{4}-[A-Z2-9]{4}$/.test(saved.reference)) return;
    if(saved.access && !guestAccess(saved.reference)) rememberGuest(saved.reference,saved.access);
    void this.router.navigate(['/checkout',saved.reference]);
  }
  async submit() {
    const review = this.review();
    if (!review || this.busy() || this.receipt() || (this.hasWaiting() && !this.acknowledgeWaiting)) return;
    this.busy.set(true);
    const body = {club:this.club, country:this.country, contact:this.contact,
      notes:this.notes, teams:this.teams, acknowledgeWaiting:this.acknowledgeWaiting, reviewToken:review.reviewToken};
    try {
      const receipt = await firstValueFrom(this.http.post<Receipt>(this.submitUrl,body,{
        headers:{'X-LigaCup-Language':this.i.language(),'Idempotency-Key':this.operation, ...(!this.manual && !this.linked() ? {'X-Checkout-Access':this.guestAccess} : {})}
      }));
      if(this.identity!==this.auth.user()?.username && this.identity)return;
      this.receipt.set(receipt);
      if(receipt.paymentEnabled && !this.linked() && this.hasFee(receipt.teams)) {
        try { sessionStorage.setItem(this.resumeKey, JSON.stringify({reference:receipt.reference, access:this.guestAccess})); }
        catch { /* The current receipt remains usable without storage. */ }
      }
      this.go(3);
      if(review.checkoutEligible && receipt.paymentEnabled && this.hasFee(receipt.totals)) {
        if(!this.linked()) rememberGuest(receipt.reference,this.guestAccess);
        await this.router.navigate(['/checkout',receipt.reference],{replaceUrl:true});
      }
    } catch (e) {
      this.ambiguous.set(!(e instanceof HttpErrorResponse) || !e.status || e.status>=500);
      await this.handleError(e);
    } finally { this.busy.set(false); }
  }
  private async handleError(e: unknown) {
    if(this.identity!==this.auth.user()?.username)return;
    if (!(e instanceof HttpErrorResponse)) { this.error.set('failed'); return; }
    const reason = e.error?.message;
    if(e.status===409 && ['duplicateTeam','profileChanged'].includes(reason)){
      this.go(0);
      this.participantError.set(reason==='duplicateTeam'?(this.accounts.da()?'Holdet er allerede tilmeldt rækken.':'Team already registered in this category.'):
        (this.accounts.da()?'Holdet er ændret. Genindlæs siden.':'Team changed. Reload the page.'));
    } else if (e.status===409 && reason==='reviewChanged') {
      this.acknowledgeWaiting = false;
      this.review.set(e.error.review);
      this.error.set('reviewChanged');
      window.scrollTo(0,0);
    } else if (e.status===409 && ['Full','Closed','NotYetOpen','Unavailable'].includes(reason)) {
      this.go(0);
      this.conflictedSelection = this.selectionKey();
      this.attempted.set(true);
      await this.refreshListing();
      if(this.listing()?.registrationEnabled)this.error.set(reason);
    } else if (e.status===404) {
      this.listing.set(null); this.error.set('unavailable');
    } else if (e.status===400) {
      const field = Object.keys(e.error?.errors ?? {})[0] ?? '';
      const teamField = /^teams\[(\d+)\]\.(\w+)$/.exec(field);
      const team = teamField ? this.teams[Number(teamField[1])] : null;
      const key = teamField?.[2] ?? field;
      this.go(team || field==='playerCount' ? 0 : 1);
      if(field==='playerCount')await this.refreshListing();
      const adult = team ? team.contact : this.contact;
      const issues = {name:'enterName', email:'enterEmail', phone:'enterPhone'} as const;
      if (adult && (key === 'name' || key === 'email' || key === 'phone')) {
        const read = () => team && (!this.teams.includes(team) || team.contact !== adult) ? '' : adult[key];
        this.rejected = {read, original: read(), issue: issues[key]};
      } else if (key === 'club' || key === 'country' || key === 'notes') {
        const issue = key === 'club' ? 'enterClub' : key === 'country' ? 'chooseCountry' : 'invalid';
        this.rejected = {read: () => this[key], original: this[key], issue};
      } else {
        this.error.set('invalid');
      }
      this.attempted.set(true);
    } else { this.error.set(e.status===429?'busy':'failed'); }
  }
}
