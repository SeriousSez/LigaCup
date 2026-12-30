import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, ElementRef, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { EnquiryFormat, EnquiryStatus, EnquiryType, enquiries, statuses } from '../../core/enquiries';
import { I18nService } from '../../core/i18n/i18n.service';
import { SelectField } from '../../shared/select-field';

interface Summary {
  reference: string; club: string | null; name: string; type: EnquiryType; status: EnquiryStatus;
  createdUtc: string; area: string | null; preferredDate: string | null; teams: number | null;
}
interface Detail extends Summary {
  email: string; phone: string | null; message: string | null; language: 'da' | 'en';
  ages: string | null; format: EnquiryFormat | null; version: number; updatedUtc: string | null;
}

@Component({
  selector: 'app-enquiry-inbox',
  imports: [DatePipe, FormsModule, SelectField],
  templateUrl: './enquiry-inbox.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './enquiry-inbox.scss',
})
export class EnquiryInbox {
  private readonly http = inject(HttpClient);
  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);
  private readonly url = environment.apiBaseUrl + '/api/admin/organization/enquiries';
  protected readonly i = inject(I18nService);
  protected readonly words = computed(() => enquiries[this.i.language()]);
  protected readonly options = computed(() => statuses.map(value => ({value, label: this.words()[value]})));
  protected readonly filters = computed(() => [{value: null, label: this.words().all}, ...this.options()]);
  protected readonly results = signal<{items: Summary[]; more: boolean} | null>(null);
  protected readonly detail = signal<Detail | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal(false);
  protected readonly saved = signal(false);
  protected page = 0;
  protected query = '';
  protected filter: EnquiryStatus | null = null;
  protected status: EnquiryStatus = 'New';

  ngOnInit() { void this.list(); }

  protected email(address: string) {
    return 'mailto:' + encodeURIComponent(address).replace('%40', '@');
  }

  private focusTitle() {
    requestAnimationFrame(() => this.host.nativeElement.querySelector('h1')?.focus());
  }

  protected async list(page = 0) {
    if (this.busy()) return;
    if (this.detail()) this.focusTitle();
    this.detail.set(null);
    this.error.set(false);
    this.busy.set(true);
    this.results.set(null);
    try {
      const result = await firstValueFrom(this.http.post<{items: Summary[]; more: boolean}>(
        this.url + '/search', {query: this.query, status: this.filter, page},
        // Avoid retaining a private search in the command retry cache after a network error.
        {headers: {'Idempotency-Key': crypto.randomUUID()}}));
      this.page = page;
      this.results.set(result);
    } catch { this.error.set(true); }
    finally { this.busy.set(false); }
  }

  protected async open(reference: string) {
    if (this.busy()) return;
    this.error.set(false);
    this.saved.set(false);
    this.busy.set(true);
    try {
      const item = await firstValueFrom(this.http.get<Detail>(this.url + '/' + reference));
      this.status = item.status;
      this.detail.set(item);
      this.focusTitle();
    } catch { this.error.set(true); }
    finally { this.busy.set(false); }
  }

  protected async save(item: Detail) {
    if (this.busy()) return;
    this.error.set(false);
    this.saved.set(false);
    this.busy.set(true);
    try {
      const change = await firstValueFrom(this.http.post<Pick<Detail,'status'|'version'|'updatedUtc'>>(
        this.url + '/' + item.reference + '/status', {version: item.version, status: this.status}));
      this.detail.set({...item, ...change});
      this.saved.set(true);
    } catch { this.error.set(true); }
    finally { this.busy.set(false); }
  }
}
