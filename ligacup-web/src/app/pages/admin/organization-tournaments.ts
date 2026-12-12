import { Injectable, computed, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Subject, catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';

@Injectable()
export class OrganizationTournaments {
  private readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly organizationId = computed(() => this.auth.organization()?.id);
  readonly refresh = new Subject<void>();
  private readonly response = toSignal(combineLatest([toObservable(this.organizationId), this.refresh.pipe(startWith(null))]).pipe(
    switchMap(([id]) => id ? this.api.getTournaments(true).pipe(
      map(cups => ({ id, cups:cups.filter(c=>!c.planningEventSlug), failed: false })), catchError(() => of({ id, cups: [], failed: true })), startWith(null)) : of(null))));
  readonly result = computed(() => {
    const current = this.response();
    return current?.id === this.organizationId() ? current : null;
  });
}
