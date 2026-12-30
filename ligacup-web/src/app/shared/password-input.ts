import { Component, Directive, ElementRef, contentChild, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faEye, faEyeSlash } from '@fortawesome/free-solid-svg-icons';
import { I18nService } from '../core/i18n/i18n.service';

@Directive({
  selector: 'input[appPassword]',
  host: { '[type]': "visible() ? 'text' : 'password'" },
})
export class PasswordControl {
  readonly visible = signal(false);
  readonly element = inject<ElementRef<HTMLInputElement>>(ElementRef);
}

@Component({
  selector: 'app-password-input',
  imports: [FontAwesomeModule],
  template: `
    <ng-content select="input[appPassword]" />
    <button type="button" class="reveal" [attr.aria-controls]="control().element.nativeElement.id"
      [attr.aria-label]="control().visible() ? t().login.hidePassword : t().login.showPassword"
      (pointerdown)="$event.preventDefault()" (click)="toggle()">
      <fa-icon aria-hidden="true" [icon]="control().visible() ? eyeSlash : eye" />
    </button>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host { display: grid; min-width: 0; align-items: stretch; }
    .reveal { grid-area: 1 / 1; justify-self: end; align-self: stretch; width: var(--tap);
      z-index: 1; display: grid; place-items: center; padding: 0; border: 0;
      border-radius: 0 var(--control-radius) var(--control-radius) 0;
      background: transparent; color: var(--text); line-height: 1; }
    .reveal:hover, .reveal:active { background: var(--surface-raised); }
    fa-icon { display: grid; place-items: center; }
  `,
})
export class PasswordInput {
  protected readonly control = contentChild.required(PasswordControl);
  protected readonly t = inject(I18nService).t;
  protected readonly eye = faEye;
  protected readonly eyeSlash = faEyeSlash;

  protected toggle(): void {
    const control = this.control();
    control.visible.update(value => !value);
    control.element.nativeElement.focus({ preventScroll: true });
  }
}
