import { Component, inject, model, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../core/i18n/i18n.service';
@Component({selector:'app-colour-picker',imports:[FormsModule],template:`
  <fieldset><legend>{{ i.t().workspace.teamColor }}</legend><div class="swatches">
  @for(c of presets;track c[0]){<button type="button" [style.background]="c[0]" [attr.aria-label]="c[da()?1:2]" [title]="c[da()?1:2]" [attr.aria-pressed]="value()===c[0]" (click)="value.set(c[0])"></button>}
  </div><label>{{ da()?'Egen farve':'Custom colour' }}<input type="color" [ngModel]="value() || '#000000'" (ngModelChange)="value.set($event)"></label>
  <details><summary>{{ da()?'Farvekode (hex)':'Colour code (hex)' }}</summary><input aria-label="Hex" maxlength="9" [(ngModel)]="value"></details></fieldset>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:'fieldset{min-width:0;display:grid;gap:.6rem;padding:.75rem;border:1px solid var(--surface-line);border-radius:.5rem}label{display:flex;align-items:center;gap:.6rem}input[type=color]{width:3rem;padding:.15rem}details input{max-width:12rem}.swatches{display:flex;flex-wrap:wrap;gap:.3rem}.swatches button{width:var(--tap);min-height:var(--tap);border:2px solid var(--control-line)}.swatches [aria-pressed=true]{outline:3px solid var(--text)}'})
export class ColourPicker {
 readonly value=model<string|null>(null);readonly i=inject(I18nService);da(){return this.i.language()==='da';}
 readonly presets=[['#d93236','Rød','Red'],['#1765b1','Blå','Blue'],['#19713d','Grøn','Green'],['#f5c221','Gul','Yellow'],['#ffffff','Hvid','White'],['#171818','Sort','Black']];
}
