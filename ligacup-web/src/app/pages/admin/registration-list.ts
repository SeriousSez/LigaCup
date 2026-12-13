import { Component, computed, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { catchError, of, startWith, switchMap } from 'rxjs';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { environment } from '../../../environments/environment';
import { AdminSetup } from './admin-setup';
import { registrationText } from '../../core/i18n/registration';
import { Fee, RegistrationStatus } from '../../core/registration';
import { countryName } from '../../core/countries';
import { price } from '../../core/commercial';

interface Entry extends Fee { name: string; category: string; contactName: string | null; email: string | null; phone: string | null }
interface RegistrationRow {
  reference: string; club: string; country: string; clubIdentifier: string | null; createdUtc: string; status: RegistrationStatus;
  contactName: string; email: string; phone: string; notes: string | null; teams: Entry[];
}
@Component({
  imports:[DatePipe], template:`<section class="panel"><h2>{{ s().list }}</h2>
  @if(rows();as entries){@for(row of entries;track row.reference){
    <article><h3>{{ row.club }} · {{ countryName(row.country,i.locale()) }}</h3><p>{{ row.reference }} · {{ row.createdUtc|date:'short':undefined:i.locale() }} · {{ s()[row.status] }}</p>
    <ul>@for(team of row.teams;track $index){<li><strong>{{ team.name }}</strong> · {{ team.category }} · <span class="money">{{ price(team,i.locale()) }}</span>
      @if(team.contactName){<br>{{ team.contactName }} · {{ team.email }} · {{ team.phone }}}</li>}</ul>
    <p>{{ row.contactName }} · {{ row.email }} · {{ row.phone }}</p>@if(row.notes){<p>{{ row.notes }}</p>}
    </article>} @empty{<p>{{ s().empty }}</p>}}
    @else{<p role="status">{{ rows()===null?s().failed:s().loading }}</p>}</section>`,
  styles:'article{border-top:1px solid var(--surface-line);padding-block:1rem;overflow-wrap:anywhere}h3{margin:0}'
})
export class RegistrationList {
  private readonly workspace = inject(AdminSetup);
  readonly i = this.workspace.i18n;
  readonly s = computed(()=>registrationText[this.i.language()]);
  readonly price = price;
  readonly countryName = countryName;
  private readonly http = inject(HttpClient);
  readonly rows = toSignal(toObservable(this.workspace.slug).pipe(switchMap(slug=>
    this.http.get<RegistrationRow[]>(environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(slug))
      .pipe(startWith(undefined),catchError(()=>of(null))))));
}
