import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faCircleCheck, faClock, faHourglassHalf, faCircleExclamation, faCircleXmark, faBan } from '@fortawesome/free-solid-svg-icons';
import { I18nService } from '../core/i18n/i18n.service';
import type { Allocation } from '../core/registration';

const states = {
  Submitted: [faClock, 'Afventer bekræftelse', 'Pending confirmation'],
  Accepted: [faCircleCheck, 'Bekræftet', 'Confirmed'],
  Waiting: [faHourglassHalf, 'På venteliste', 'On waiting list'],
  Offered: [faCircleExclamation, 'Plads tilbudt · Svar påkrævet', 'Place offered · Response required'],
  CheckoutReserved: [faClock, 'Midlertidigt reserveret', 'Temporarily reserved'],
  Cancelled: [faBan, 'Annulleret', 'Cancelled'],
  Declined: [faCircleXmark, 'Afvist', 'Declined'],
  Expired: [faClock, 'Udløbet', 'Expired'],
} as const;

@Component({
  selector: 'app-registration-status',
  imports: [FontAwesomeModule],
  template: `<strong [attr.data-state]="state()">
    <fa-icon [icon]="details()[0]" aria-hidden="true"/>{{details()[i.language()==='da'?1:2]}}
  </strong>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host{display:block;max-width:100%}
    strong{display:inline-flex;align-items:center;gap:.45rem;background:#edf0ef;color:#46524e;
      font-size:.87rem;line-height:1.35;padding:.4rem .8rem;border-radius:1.2rem}
    [data-state=Accepted]{background:#e2f5e5;color:#145732}
    [data-state=Submitted],[data-state=Waiting]{background:#fff1ce;color:#784508}
    [data-state=Offered]{background:var(--forest);color:var(--lime)}
    [data-state=Declined]{background:#fbe9e7;color:#85352d}
  `,
})
export class RegistrationStatus {
  readonly state = input.required<Allocation>();
  readonly i = inject(I18nService);
  readonly details = computed(() => states[this.state()]);
}
