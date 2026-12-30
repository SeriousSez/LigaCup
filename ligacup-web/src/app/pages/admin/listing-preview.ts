import { HttpClient } from '@angular/common/http';
import { Component, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { catchError, of, startWith, switchMap } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiService } from '../../core/api.service';
import { Editor } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { ListingDetail } from '../tournament/listing-detail';

@Component({imports:[ListingDetail], changeDetection: ChangeDetectionStrategy.Eager,
 template:`
  <h2>{{ t().commercial.preview }}</h2>
  @if(state();as d){<app-listing-detail [listing]="d.preview" />}
  @else if(state()===null){<p role="alert">{{ t().organization.listFailed }}</p>}
  @else{<p role="status">{{ t().common.loading }}</p>}`})
export class ListingPreview {
 readonly slug=input.required<string>();
 readonly t=inject(I18nService).t;
 private readonly api=inject(ApiService);
 private readonly http=inject(HttpClient);
 readonly state=toSignal(toObservable(this.slug).pipe(switchMap(slug=>this.api.getTournament(slug,true).pipe(
   switchMap(detail=>this.http.get<Editor>(environment.apiBaseUrl+'/api/admin/commercial/'+detail.tournament.id)),
   catchError(()=>of(null)),startWith(undefined)))));
}
