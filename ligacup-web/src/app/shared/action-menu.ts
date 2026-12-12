import { Component, ElementRef, HostListener, inject, input, viewChild } from '@angular/core';

@Component({
  selector: 'app-action-menu',
  template: `
    <details #menu>
      <summary [attr.aria-label]="label()"><ng-content select="[menuTrigger]">{{ label() }}</ng-content></summary>
      <div class="items" (click)="close(true)"><ng-content /></div>
    </details>
  `,
  styles: `
    :host { position:relative; display:inline-block; }
    summary { padding-inline:.65rem; border:1px solid var(--surface-line); border-radius:var(--control-radius); }
    .items { position:absolute; inset-inline-end:0; z-index:12; display:grid; gap:.3rem; padding:.5rem;
      width:max-content; max-width:min(16rem,80vw); background:var(--surface-raised);
      border:1px solid var(--surface-line); border-radius:var(--control-radius); box-shadow:var(--shadow); }
  `,
})
export class ActionMenu {
  readonly label = input.required<string>();
  private readonly menu = viewChild.required<ElementRef<HTMLDetailsElement>>('menu');
  private readonly host = inject(ElementRef<HTMLElement>);
  close(restore = false): void {
    const menu = this.menu().nativeElement;
    if (!menu.open) return;
    menu.open = false;
    if (restore) menu.querySelector('summary')?.focus();
  }
  @HostListener('document:click', ['$event.target'])
  outside(target: EventTarget | null): void { if (target instanceof Node && !this.host.nativeElement.contains(target)) this.close(); }
  @HostListener('keydown.escape', ['$event'])
  escape(event: Event): void { event.preventDefault(); this.close(true); }
}
