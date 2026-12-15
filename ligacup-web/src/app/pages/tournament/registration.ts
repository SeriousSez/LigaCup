import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, computed, HostListener, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Listing, dateRange, price, unitPrice } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { capacityText } from '../../core/i18n/capacity';
import { RegistrationMessage, registrationText } from '../../core/i18n/registration';
import { blankAdult, Fee, Receipt, Review, TeamEntry, adultIssue } from '../../core/registration';
import { countryName, countryOptions } from '../../core/countries';
import { Confirmation } from '../../shared/confirmation';
import { WizardSteps } from '../../shared/wizard-steps';
import { SelectField } from '../../shared/select-field';
import { RegistrationFees } from './registration-fees';
import { AdultFields } from './adult-fields';

@Component({
  imports:[RegistrationFees, WizardSteps, AdultFields, DatePipe, FormsModule, RouterLink, SelectField],
  templateUrl:'./registration.html', styleUrl:'./registration.scss'
})
export class Registration {
  readonly i = inject(I18nService);
  readonly s = computed(()=>registrationText[this.i.language()]);
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  readonly manual = !!this.route.snapshot.data['manualRegistration'];
  readonly manualNotice = computed(()=>this.i.language()==='da'
    ? 'Manuel tilmelding sender ingen mail og registrerer ingen betaling.'
    : 'Manual registration sends no email and records no payment.');
  readonly categoryLabel=computed(()=>this.manual?(this.i.language()==='da'?'Række':'Category'):this.s().category);
  readonly slug = this.route.snapshot.paramMap.get('slug') ?? this.route.parent!.snapshot.paramMap.get('slug')!;
  private readonly url = environment.apiBaseUrl + '/api/listings/' + encodeURIComponent(this.slug);
  private readonly submitUrl = this.manual ? environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(this.slug)+'/manual' : this.url+'/registration';
  private readonly operation = crypto.randomUUID();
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
    value:o.id, label:o.name+(o.canWait?' · '+this.cap().wait:o.availability==='Open'?'':' · '+this.i.t().commercial[o.availability]), amount:unitPrice(o,this.i.locale()),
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
  needsCount(team:TeamEntry){const o=this.category(team);return o?.pricingModel==='PerPlayer'||!!o?.squadLimit;}
  linePrice(line:Fee){
    if(line.pricingModel==='Free')return this.i.language()==='da'?'Gratis':'Free';
    return (line.pricingModel==='PerPlayer'?line.playerCount+' × '+price({feeMinor:line.unitPriceMinor!,currency:line.currency},this.i.locale())+' = ':'')+price(line,this.i.locale());
  }
  private fieldIssue(): string | null {
    if (this.step() === 0) {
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

  constructor() { void this.refreshListing(); }
  private async refreshListing() {
    try {
      const listing = await firstValueFrom(this.http.get<Listing>(this.manual?this.submitUrl:this.url));
      this.listing.set(listing);
      if(listing.offerings.length===1 && !this.teams[0].offeringId)this.teams[0].offeringId=listing.offerings[0].id;
      if (!listing.registrationEnabled) this.error.set('unavailable');
    } catch (e) {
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
      this.review.set(review);
      this.go(2);
      if (review.lines.some(line => {
        const original = this.listing()?.offerings.find(o => o.id === line.offeringId);
        return !original || line.unitPriceMinor !== original.feeMinor || line.pricingModel!==original.pricingModel || line.currency !== original.currency || line.category !== original.name;
      })) this.error.set('reviewChanged');
    } catch (e) { await this.handleError(e); }
    finally { this.busy.set(false); }
  }
  async submit() {
    const review = this.review();
    if (!review || this.busy() || this.receipt() || (this.hasWaiting() && !this.acknowledgeWaiting)) return;
    this.busy.set(true);
    const body = {club:this.club, country:this.country, contact:this.contact,
      notes:this.notes, teams:this.teams, acknowledgeWaiting:this.acknowledgeWaiting, reviewToken:review.reviewToken};
    try {
      const receipt = await firstValueFrom(this.http.post<Receipt>(this.submitUrl,body,{
        headers:{'Idempotency-Key':this.operation}
      }));
      this.receipt.set(receipt);
      this.go(3);
    } catch (e) {
      this.ambiguous.set(!(e instanceof HttpErrorResponse) || !e.status || e.status>=500);
      await this.handleError(e);
    } finally { this.busy.set(false); }
  }
  private async handleError(e: unknown) {
    if (!(e instanceof HttpErrorResponse)) { this.error.set('failed'); return; }
    const reason = e.error?.message;
    if (e.status===409 && reason==='reviewChanged') {
      this.acknowledgeWaiting = false;
      this.review.set(e.error.review);
      this.error.set('reviewChanged');
    } else if (e.status===409 && ['Full','Closed','NotYetOpen','Unavailable'].includes(reason)) {
      this.go(0);
      this.conflictedSelection = this.selectionKey();
      this.attempted.set(true);
      this.error.set(reason);
      await this.refreshListing();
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
