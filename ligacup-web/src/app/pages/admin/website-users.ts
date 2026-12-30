import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { registrationText } from '../../core/i18n/registration';
import type { Allocation, RegistrationStatus } from '../../core/registration';
import { paymentLabel, PaymentState } from '../../core/payment';
import { moneyText } from '../../core/organizer';
import { SelectField } from '../../shared/select-field';

interface Person {
  id: number;
  firstName?: string;
  lastName?: string;
  email?: string;
  verified: boolean;
  isActive: boolean;
  createdUtc: string;
}
interface Directory {
  summary: { total: number; verified: number; active: number };
  count: number;
  pageSize: number;
  owner: boolean;
  rows: (Person & { teams: number; registrations?: number })[];
}
interface Detail {
  user: Person;
  more: boolean;
  teams: { club: string; name: string; ageGroup?: string; teamType?: string; playingFormat?: string }[];
  registrations?: {
    tournament: string; slug: string; tournamentDateUtc?: string; reference: string; name: string; category: string;
    status: RegistrationStatus;
    allocation: Allocation;
    payment?: { state: PaymentState; capturedMinor: number; dueMinor: number; refundedMinor: number; currency: string; receipt?: string };
  }[];
  duties?: { name: string; entire: boolean; pitches: number; matches: number }[];
}

@Component({
  imports: [DatePipe, FormsModule, RouterLink, SelectField],
  templateUrl: './website-users.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './website-users.scss',
})
export class WebsiteUsers {
  readonly i = inject(I18nService);
  readonly t = this.i.t;
  readonly text = computed(() => registrationText[this.i.language()]);
  readonly paymentLabel = paymentLabel;
  readonly money = moneyText;
  readonly result = signal<Directory | null>(null);
  readonly detail = signal<Detail | null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  private readonly http = inject(HttpClient);
  private readonly base = environment.apiBaseUrl + '/api/admin/website-users';
  query = '';
  filter = 'all';
  private criteria = { query: '', filter: 'all' };
  page = 1;
  detailPage = 1;
  readonly filters = computed(() => [
    {value:'all', label:this.tr('Alle brugere','All users')},
    {value:'verified', label:this.tr('Bekræftet e-mail','Verified email')},
    {value:'unverified', label:this.tr('Ubekræftet e-mail','Unverified email')},
    {value:'active', label:this.tr('Aktive','Active')},
    {value:'inactive', label:this.tr('Deaktiverede','Deactivated')},
  ]);
  readonly allocation = computed(() => ({
    Accepted:this.tr('Plads bekræftet','Place confirmed'), Submitted:this.tr('Afventer bekræftelse','Awaiting confirmation'),
    Waiting:this.tr('På venteliste','On waiting list'), Offered:this.tr('Plads tilbudt','Place offered'),
    CheckoutReserved:this.tr('Plads reserveret','Place reserved'), Expired:this.tr('Udløbet','Expired'),
    Cancelled:this.text().Cancelled, Declined:this.text().Declined,
  }));

  constructor() { void this.search(); }

  tr(da: string, en: string) { return this.i.language() === 'da' ? da : en; }
  name(u: Person) { return [u.firstName, u.lastName].filter(Boolean).join(' ') || this.tr('Bruger','User') + ' #' + u.id; }
  status(u: Person) { return u.isActive ? this.tr('Aktiv','Active') : this.tr('Deaktiveret','Deactivated'); }
  verified(u: Person) { return this.filters()[u.verified ? 1 : 2].label; }

  async search(page?: number) {
    if (this.busy()) return;
    if (page === undefined) this.criteria = {query:this.query.trim(), filter:this.filter};
    this.page = page ?? 1;
    this.detail.set(null);
    await this.load(async () => {
      this.result.set(await firstValueFrom(this.http.post<Directory>(this.base + '/search', {...this.criteria, page:this.page})));
    });
    if (page !== undefined) this.focus('website-count');
  }

  async open(id: number, page = 1) {
    if (this.busy()) return;
    this.detailPage = page;
    await this.load(async () => {
      this.detail.set(await firstValueFrom(this.http.get<Detail>(this.base + '/' + id, {params:{page}})));
    });
    this.focus('website-heading');
  }

  back() {
    const id = this.detail()?.user.id;
    this.detail.set(null);
    this.focus('person-' + id);
  }

  private focus(id: string) { requestAnimationFrame(() => document.getElementById(id)?.focus()); }

  private async load(read: () => Promise<void>) {
    this.busy.set(true);
    this.error.set('');
    try { await read(); }
    catch (e) {
      this.result.set(null);
      this.detail.set(null);
      this.error.set(e instanceof HttpErrorResponse && [401,403].includes(e.status)
        ? this.tr('Du har ikke adgang til brugerne.','You do not have access to website users.')
        : this.tr('Oplysningerne kunne ikke hentes. Prøv igen.','Could not load user information. Try again.'));
    } finally { this.busy.set(false); }
  }
}
