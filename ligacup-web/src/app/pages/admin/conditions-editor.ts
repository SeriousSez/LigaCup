import { Component, inject, input, output, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../../core/i18n/i18n.service';
import { Conditions, conditionLabel, environmentOptions, resolveConditions, Surface, surfaces, surfaceText } from '../../core/playing-conditions';
import { SelectField } from '../../shared/select-field';

@Component({
  selector:'app-conditions-editor', imports:[FormsModule,SelectField],
  template:`
    @let c = value();
    <label>{{ title() }} · {{ tr('valgfrit','optional') }}
      <app-select [label]="title()" [options]="options()" [ngModel]="c.environment"
        (ngModelChange)="c.environment=$event; environmentChosen.emit()" />
    </label>
    <details>
      <summary>{{ tr('Underlag (valgfrit)','Surfaces (optional)') }} · {{ summary() }}</summary>
      @if (defaults()) {
        <label class="checkbox"><input type="checkbox" [checked]="c.surfaces===null" (change)="inherit()">
          {{ tr('Brug stævnets underlag','Use tournament surfaces') }}</label>
      }
      @if (c.surfaces !== null) {
        <div class="choices">
          @for (s of surfaces; track s) {
            <label class="checkbox"><input type="checkbox" [checked]="c.surfaces.includes(s)" (change)="toggle(s)">
              {{ label(s, da()) }}</label>
          }
        </div>
        @if (c.surfaces.length) {
          <label class="checkbox"><input type="checkbox" [(ngModel)]="c.requireSurface">
            {{ tr('Kræv et af de valgte underlag','Require one of these surfaces') }}</label>
          <small>{{ c.requireSurface ? tr('Kun baner med bekræftet underlag kan bruges.','Only verified surfaces can be scheduled.')
            : tr('Et ønske begrænser ikke kampplanen.','Preferences do not restrict scheduling.') }}</small>
        }
      }
    </details>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:`
    :host{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:.9rem 1.25rem;margin-block:.75rem;align-items:start}
    details{min-width:0}summary{cursor:pointer;font-weight:600;line-height:1.55;padding-block:.5rem}
    .choices{display:flex;flex-wrap:wrap;gap:.25rem .9rem}.checkbox{display:flex;align-items:center;gap:.45rem;margin-block:.35rem}
    small{color:var(--text-muted)}@media(max-width:650px){:host{grid-template-columns:minmax(0,1fr);gap:.4rem}}`
})
export class ConditionsEditor {
  readonly value = input.required<Conditions>();
  readonly defaults = input<Conditions>();
  readonly environmentChosen = output<void>();
  readonly surfaces = surfaces;
  readonly label = conditionLabel;
  private readonly i = inject(I18nService);
  da() { return this.i.language() === 'da'; }
  tr(da:string,en:string) { return this.da() ? da : en; }
  title() { return this.tr('Spillemiljø','Playing environment'); }
  options() {
    const choices = environmentOptions(this.da());
    const parent = this.defaults();
    return parent ? [{value:null,label:this.tr('Fra stævnet','Inherited')+' · '+conditionLabel(parent.environment!,this.da())}, ...choices] : choices;
  }
  summary() {
    const c = this.value();
    const effective = resolveConditions(this.defaults() ?? c, c);
    return (c.surfaces === null ? this.tr('Fra stævnet','Inherited') + ' · ' : '') +
      (surfaceText(effective,this.da()) || conditionLabel('Unspecified',this.da()));
  }
  inherit() {
    const c = this.value();
    c.surfaces = c.surfaces === null ? [] : null;
    c.requireSurface = false;
  }
  toggle(surface:Surface) {
    const c = this.value(), selected = c.surfaces ?? [];
    c.surfaces = selected.includes(surface) ? selected.filter(s => s !== surface) : [...selected,surface];
    if (!c.surfaces.length) c.requireSurface = false;
  }
}
