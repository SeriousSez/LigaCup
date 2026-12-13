import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Listing, dateRange, price } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { RegistrationMessage, registrationText } from '../../core/i18n/registration';
import { blankAdult, Fee, Receipt, Review, TeamEntry, validAdult } from '../../core/registration';
import { SelectField } from '../../shared/select-field';
import { AdultFields } from './adult-fields';

@Component({
  imports:[AdultFields, DatePipe, FormsModule, RouterLink, SelectField],
  templateUrl:'./registration.html', styleUrl:'./registration.scss'
})
export class Registration {
  readonly i = inject(I18nService);
  readonly s = computed(()=>registrationText[this.i.language()]);
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  readonly slug = this.route.snapshot.paramMap.get('slug')!;
  private readonly url = environment.apiBaseUrl + '/api/listings/' + encodeURIComponent(this.slug);
  private readonly operation = crypto.randomUUID();
  readonly listing = signal<Listing | null>(null);
  readonly review = signal<Review | null>(null);
  readonly receipt = signal<Receipt | null>(null);
  readonly step = signal(0);
  readonly busy = signal(false);
  readonly ambiguous = signal(false);
  readonly error = signal<RegistrationMessage | null>(null);
  readonly options = computed(()=>(this.listing()?.offerings ?? []).map(o=>({
    value:o.id, label:o.name+' · '+price(o,this.i.locale())+(o.availability==='Open'?'':' · '+this.i.t().commercial[o.availability]),
    disabled:o.availability!=='Open'
  })));
  teams: TeamEntry[] = [{name:'', offeringId:Number(this.route.snapshot.queryParamMap.get('category')), contact:null}];
  club = ''; country = ''; clubIdentifier = ''; notes = '';
  readonly contact = blankAdult();
  readonly blankAdult = blankAdult;
  readonly price = price;
  readonly dates = dateRange;
  hasFee(totals: Fee[]) { return totals.some(fee=>fee.feeMinor>0); }

  constructor() { void this.refreshListing(); }
  private async refreshListing() {
    try {
      const listing = await firstValueFrom(this.http.get<Listing>(this.url));
      this.listing.set(listing);
      if (!listing.registrationEnabled) this.error.set('unavailable');
    } catch (e) {
      this.listing.set(null);
      this.error.set(e instanceof HttpErrorResponse && e.status === 404 ? 'unavailable' : 'failed');
    }
  }
  addTeam() { this.teams.push({ name:'', offeringId:0, contact:null }); }
  go(step: number) {
    this.error.set(null);
    this.step.set(step);
    window.scrollTo(0,0);
  }
  details() {
    const open = this.options().filter(o=>!o.disabled);
    if (this.teams.some(t=>!t.name.trim() || !open.some(o=>o.value===t.offeringId) || (t.contact && !validAdult(t.contact)))) {
      this.error.set('invalidTeam'); return;
    }
    this.go(1);
  }
  async getReview() {
    if (this.busy()) return;
    if (!this.club.trim() || !this.country.trim() || !validAdult(this.contact)) { this.error.set('invalid'); return; }
    this.busy.set(true);
    try {
      const review = await firstValueFrom(this.http.post<Review>(this.url+'/registration/review', this.teams.map(t=>t.offeringId)));
      this.review.set(review);
      this.go(2);
      if (review.lines.some(line => {
        const original = this.listing()?.offerings.find(o => o.id === line.offeringId);
        return !original || line.feeMinor !== original.feeMinor || line.currency !== original.currency || line.category !== original.name;
      })) this.error.set('reviewChanged');
    } catch (e) { await this.handleError(e); }
    finally { this.busy.set(false); }
  }
  async submit() {
    const review = this.review();
    if (!review || this.busy() || this.receipt()) return;
    this.busy.set(true);
    const body = {club:this.club, country:this.country, clubIdentifier:this.clubIdentifier, contact:this.contact,
      notes:this.notes, teams:this.teams, reviewToken:review.reviewToken};
    try {
      const receipt = await firstValueFrom(this.http.post<Receipt>(this.url+'/registration',body,{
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
      this.review.set(e.error.review);
      this.error.set('reviewChanged');
    } else if (e.status===409 && ['Full','Closed','NotYetOpen','Unavailable'].includes(reason)) {
      this.go(0);
      this.error.set(reason);
      await this.refreshListing();
    } else if (e.status===404) {
      this.listing.set(null); this.error.set('unavailable');
    } else if (e.status===400) {
      this.go(1); this.error.set('invalid');
    } else { this.error.set(e.status===429?'busy':'failed'); }
  }
}
