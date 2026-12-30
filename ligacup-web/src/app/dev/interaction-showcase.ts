import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faArrowRight, faPen, faPlus, faTrash } from '@fortawesome/free-solid-svg-icons';
import { I18nService } from '../core/i18n/i18n.service';
import { ActionMenu } from '../shared/action-menu';
import { ConfirmDialog } from '../shared/confirm-dialog';
import { DateTimePicker } from '../shared/date-time-picker';
import { SelectField } from '../shared/select-field';

@Component({
  imports: [FormsModule, FontAwesomeModule, ActionMenu, ConfirmDialog, DateTimePicker, SelectField],
  template: `
    <h1>{{ tr('Knapper og formularfelter', 'Buttons and form controls') }}</h1>
    <div class="samples">
      <section class="card variants" aria-labelledby="variant-heading">
        <h2 id="variant-heading">{{ tr('Handlinger', 'Actions') }}</h2>
        <div class="matrix">
          <span></span><strong>{{ tr('Normal', 'Normal') }}</strong><strong>{{ tr('Kompakt', 'Compact') }}</strong>
          @for (row of variants(); track row.style) {
            <span>{{ row.name }}</span>
            <button type="button" [class]="row.style" [disabled]="row.disabled">{{ row.first }}</button>
            <button type="button" [class]="'compact ' + row.style" [disabled]="row.disabled">{{ row.second }}</button>
          }
        </div>
      </section>
      <section class="card"><h2>{{ tr('Interaktion', 'Interaction') }}</h2>
        <div class="row"><button class="outlined hover-example">{{ tr('Markør over', 'Hover') }}</button>
          <button class="outlined pressed-example">{{ tr('Trykket', 'Pressed') }}</button>
          <button class="outlined focus-example">{{ tr('Tastaturfokus', 'Keyboard focus') }}</button></div>
        <div class="row"><button class="primary" data-save [disabled]="saving()" [attr.aria-busy]="saving()" (click)="save()">{{ tr('Gem ændringer', 'Save changes') }}</button>
          <button class="secondary" disabled aria-busy="true" [attr.aria-label]="tr('Gemmer', 'Saving')">{{ tr('Gem ændringer', 'Save changes') }}</button>
          <small role="status">{{ saving() ? tr('Gemmer…', 'Saving…') : saved() ? tr('Gemt', 'Saved') : '' }}</small></div>
        <button class="secondary action-full">{{ tr('Forhåndsvisning', 'Private preview') }}</button>
      </section>
      <section class="card"><h2>{{ tr('Formularfelter', 'Form controls') }}</h2>
        <div class="form-grid">
          <label>{{ tr('Søg', 'Search') }}<input type="search"></label>
          <label>{{ tr('Række', 'Category') }}<app-select [label]="tr('Række', 'Category')" [options]="options" [(ngModel)]="category" /></label>
          <label>{{ tr('Kampstart', 'Kickoff') }}<app-date-time-picker [ariaLabel]="tr('Kampstart', 'Kickoff')" [placeholder]="tr('Vælg tidspunkt', 'Select time')" [(ngModel)]="kickoff" /></label>
        </div>
        <label class="checkbox"><input type="checkbox">{{ tr('Vis arkiverede', 'Show archived') }}</label>
      </section>
      <section class="card"><h2>{{ tr('Tabel og dialog', 'Table and dialog') }}</h2>
        <div class="row"><button class="outlined"><fa-icon [icon]="plus" aria-hidden="true" />{{ tr('Tilføj bane', 'Add pitch') }}</button>
          <button class="primary">{{ tr('Fortsæt', 'Continue') }}<fa-icon [icon]="arrow" aria-hidden="true" /></button></div>
        <table><tbody><tr><th scope="row">U12</th><td><div class="row">
          <button class="outlined compact icon-button" [attr.aria-label]="tr('Rediger U12', 'Edit U12')" [title]="tr('Rediger U12', 'Edit U12')"><fa-icon [icon]="edit" aria-hidden="true" /></button>
          <button class="danger compact icon-button" [attr.aria-label]="tr('Fjern U12', 'Remove U12')" [title]="tr('Fjern U12', 'Remove U12')" (click)="dialog.set(true)"><fa-icon [icon]="trash" aria-hidden="true" /></button>
          <app-action-menu [label]="tr('Handlinger', 'Actions')"><button (click)="dialog.set(true)" class="danger">{{ tr('Fjern række', 'Remove category') }}</button></app-action-menu>
        </div></td></tr></tbody></table>
        <div class="row"><button class="neutral">{{ tr('Annuller', 'Cancel') }}</button>
          <button class="danger" (click)="dialog.set(true)">{{ tr('Fjern række', 'Remove category') }}</button></div>
      </section>
    </div>
    <app-confirm-dialog [open]="dialog()" [title]="tr('Fjern række', 'Remove category')" [message]="tr('Fjern U12?', 'Remove U12?')"
      [cancelLabel]="tr('Annuller', 'Cancel')" [confirmLabel]="tr('Fjern', 'Remove')" (confirmed)="dialog.set(false)" (cancelled)="dialog.set(false)" />
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './interaction-showcase.scss',
})
export class InteractionShowcase {
  private readonly i18n = inject(I18nService);
  protected tr(da: string, en: string) { return this.i18n.language() === 'da' ? da : en; }
  protected readonly variants = computed(() => [
    { style: 'primary', name: this.tr('Primær', 'Primary'), first: this.tr('Gem ændringer', 'Save changes'), second: this.tr('Fortsæt', 'Continue') },
    { style: 'secondary', name: this.tr('Sekundær', 'Secondary'), first: this.tr('Forhåndsvisning', 'Private preview'), second: this.tr('Åbn livekonsol', 'Open live console') },
    { style: 'outlined', name: this.tr('Omrids', 'Outlined'), first: this.tr('+ Tilføj bane', '+ Add pitch'), second: this.tr('Rediger', 'Edit') },
    { style: 'neutral', name: this.tr('Neutral', 'Neutral'), first: this.tr('Annuller', 'Cancel'), second: this.tr('Tilbage', 'Back') },
    { style: 'danger', name: this.tr('Destruktiv', 'Destructive'), first: this.tr('Fjern', 'Remove'), second: this.tr('Slet', 'Delete') },
    { style: 'primary disabled-example', name: this.tr('Deaktiveret', 'Disabled'), first: this.tr('Gem ændringer', 'Save changes'), second: this.tr('Offentliggør', 'Publish'), disabled: true },
  ]);
  protected readonly plus = faPlus;
  protected readonly arrow = faArrowRight;
  protected readonly edit = faPen;
  protected readonly trash = faTrash;
  protected readonly saving = signal(false);
  protected readonly saved = signal(false);
  protected readonly dialog = signal(false);
  protected readonly options = ['U9', 'U10', 'U12'].map(value => ({ value, label: value }));
  protected category = 'U9';
  protected kickoff = '';
  protected async save() {
    if (this.saving()) return;
    this.saving.set(true);
    await new Promise(resolve => setTimeout(resolve, 900));
    this.saving.set(false);
    this.saved.set(true);
  }
}
