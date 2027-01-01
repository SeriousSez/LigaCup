import { Component, ElementRef, Injectable, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';

@Injectable({providedIn: 'root'})
export class GuideLauncher {
  readonly trigger = signal<HTMLElement | null>(null);
}

@Component({
  selector: 'button[appGuide]',
  host: {
    type: 'button', class: 'guide-help', 'aria-haspopup': 'dialog',
    '[attr.aria-label]': 'label()', '[title]': 'label()', '(click)': 'open()'
  },
  template: '?',
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host { width:44px; height:44px; padding:0; flex:none; border-radius:50%;
      color:var(--text); background:var(--surface); font-size:1.15rem; font-weight:750;
      border:1px solid var(--surface-line); }
  `
})
export class GuideButton {
  private readonly trigger = inject(ElementRef<HTMLElement>);
  private readonly launcher = inject(GuideLauncher);
  private readonly i = inject(I18nService);
  label() { return this.i.t().adminGuide.libraryTitle; }
  open() { this.launcher.trigger.set(this.trigger.nativeElement); }
}
