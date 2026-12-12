import { Component, inject, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../core/i18n/i18n.service';
@Component({selector:'app-colour-picker',imports:[FormsModule],template:`
  <fieldset><legend>{{ i.t().workspace.teamColor }}</legend><div class="swatches">
  @for(c of presets;track c[0]){<button type="button" [style.background]="c[0]" [attr.aria-label]="c[da()?1:2]" [title]="c[da()?1:2]" [attr.aria-pressed]="value()===c[0]" (click)="value.set(c[0])"></button>}
  </div><label>{{ da()?'Egen farve':'Custom colour' }}<input type="color" [ngModel]="value() || '#000000'" (ngModelChange)="value.set($event)"></label>
  <details><summary>Hex</summary><input aria-label="Hex" maxlength="9" [(ngModel)]="value"></details></fieldset>`,
  styles:'fieldset{min-width:0}.swatches{display:flex;flex-wrap:wrap;gap:.3rem}.swatches button{width:2.5rem;min-height:2.5rem;border:2px solid #777}.swatches [aria-pressed=true]{outline:3px solid var(--text)}'})
export class ColourPicker {
 readonly value=model<string|null>(null);readonly i=inject(I18nService);da(){return this.i.language()==='da';}
 readonly presets=[['#d93236','Rød','Red'],['#1765b1','Blå','Blue'],['#19713d','Grøn','Green'],['#f5c221','Gul','Yellow'],['#ffffff','Hvid','White'],['#171818','Sort','Black']];
}
