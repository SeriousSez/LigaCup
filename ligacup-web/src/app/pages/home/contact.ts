import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { draft, enquiries, enquiryTypes, required, submission } from '../../core/enquiries';
import { I18nService } from '../../core/i18n/i18n.service';
import { SelectField } from '../../shared/select-field';
import { GeneralContacts } from './general-contacts';

@Component({
  selector: 'app-contact',
  imports: [FormsModule, RouterLink, GeneralContacts, SelectField],
  templateUrl: './contact.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './contact.scss',
})
export class ContactPage {
  private readonly http = inject(HttpClient);
  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);
  protected readonly i = inject(I18nService);
  protected readonly t = this.i.t;
  protected readonly enabled = environment.enquiriesEnabled;
  protected readonly words = computed(() => enquiries[this.i.language()]);
  protected readonly types = computed(() => enquiryTypes.map(value => ({value, label: this.words()[value]})));
  protected readonly formats = computed(() => [
    {value: null, label: this.words().undecided}, {value: 'Indoor', label: this.words().Indoor},
    {value: 'Outdoor', label: this.words().Outdoor},
  ]);
  protected readonly contacts = [
    {key:'club', type:'text', autocomplete:'organization', max:120},
    {key:'name', type:'text', autocomplete:'name', max:120},
    {key:'email', type:'email', autocomplete:'email', max:200},
    {key:'phone', type:'tel', autocomplete:'tel', max:32},
    {key:'area', type:'text', autocomplete:'address-level2', max:100},
  ] as const;
  protected readonly data = draft();
  protected readonly required = required;
  protected readonly copyFeedback = signal<'copied'|'copyFailed'|null>(null);
  protected readonly busy = signal(false);
  protected readonly reference = signal('');
  protected readonly failure = signal<'retry'|'invalid'|'limited'|'duplicate'|null>(null);
  protected readonly errors = signal<string[]>([]);
  private pending?: {body: string; id: string};

  protected error(key: string) {
    if (!this.errors().includes(key)) return '';
    const words = this.words();
    if (key === 'email') return words.badEmail;
    if (key === 'phone') return words.badPhone;
    if (key === 'teams') return words.badTeams;
    if ((key === 'club' || key === 'name' || key === 'message') && !this.data[key].trim()) return words.missing;
    return words.fix;
  }

  protected changeTopic() {
    this.errors.update(errors => errors.filter(k => ['name', 'email', 'phone', 'area'].includes(k)));
    this.failure.set(this.errors().length ? 'invalid' : null);
  }

  protected async copy() {
    try {
      await navigator.clipboard.writeText(this.reference());
      this.copyFeedback.set('copied');
    } catch {
      this.copyFeedback.set('copyFailed');
    }
  }

  protected clear(key: string) {
    this.errors.update(errors => errors.filter(k => k !== key));
    this.failure.set(null);
  }

  private focus(selector: string) {
    requestAnimationFrame(() => this.host.nativeElement.querySelector<HTMLElement>(selector)?.focus());
  }

  protected async send(form: HTMLFormElement) {
    if (this.busy() || this.reference()) return;
    this.failure.set(null);
    const bad = Array.from(form.querySelectorAll<HTMLInputElement>('input:invalid,textarea:invalid')).map(el => el.name);
    for (const field of this.contacts) {
      if (required(this.data.type, field.key) && !this.data[field.key].trim()) bad.push(field.key);
    }
    if (required(this.data.type, 'message') && !this.data.message.trim()) bad.push('message');
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.data.email.trim())) bad.push('email');
    if (bad.length) {
      this.failure.set('invalid');
      this.errors.set(bad);
      this.focus('[aria-invalid=true]');
      return;
    }
    this.errors.set([]);
    const payload = submission(this.data, this.i.language());
    const body = JSON.stringify(payload);
    if (this.pending?.body !== body) this.pending = {body, id: crypto.randomUUID()};
    this.busy.set(true);
    try {
      const result = await firstValueFrom(this.http.post<{reference: string}>(
        environment.apiBaseUrl + '/api/contact/enquiries', {...payload, requestId: this.pending.id}));
      if (!result?.reference) throw new Error();
      this.reference.set(result.reference);
      this.pending = undefined;
      this.focus('.confirmation');
    } catch (e) {
      const response = e instanceof HttpErrorResponse ? e : null;
      const fields: string[] = response?.error?.fields || [];
      this.errors.set(fields);
      this.failure.set(response?.status === 429 ? 'limited' : response?.status === 409 ? 'duplicate' :
        fields.length ? 'invalid' : 'retry');
      this.focus(fields.length ? '[aria-invalid=true]' : '[role=alert]');
    } finally { this.busy.set(false); }
  }
}
