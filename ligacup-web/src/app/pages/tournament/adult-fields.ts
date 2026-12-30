import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Adult } from '../../core/registration';
import { I18nService } from '../../core/i18n/i18n.service';
import { registrationText } from '../../core/i18n/registration';

@Component({
  selector:'app-adult-fields', imports:[FormsModule],
  template:`
    <label>{{ s().name }}<input required maxlength="120" autocomplete="name" [(ngModel)]="adult().name"></label>
    <label>{{ s().email }}<input required type="email" maxlength="200" autocomplete="email" [(ngModel)]="adult().email"></label>
    <label>{{ s().phone }}<input required type="tel" maxlength="40" autocomplete="tel" [(ngModel)]="adult().phone"></label>
  `, changeDetection: ChangeDetectionStrategy.Eager,
 styles:':host,label{display:grid;gap:.45rem}:host{gap:.9rem}input{width:100%;box-sizing:border-box}'
})
export class AdultFields {
  readonly adult = input.required<Adult>();
  private readonly i = inject(I18nService);
  readonly s = computed(()=>registrationText[this.i.language()]);
}
