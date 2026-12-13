import { Component, ElementRef, HostListener, inject, input, viewChild } from '@angular/core';

@Component({
  selector: 'app-action-menu',
  template: `
    <details #menu (toggle)="position()" (keydown)="navigate($event)">
      <summary class="action outlined" [title]="label()" [attr.aria-label]="label()"><ng-content select="[menuTrigger]">{{ label() }}</ng-content></summary>
      <div class="items" (click)="close(true)"><ng-content /></div>
    </details>
  `,
  styles: `
    :host { position:relative; display:inline-block; }
    summary::after { content: "▾"; font-size: .75em; }
    .items { position:absolute; left:var(--menu-left,0); top:var(--menu-top,100%); bottom:var(--menu-bottom,auto); z-index:12; display:grid; gap:.3rem; padding:.5rem;
      width:max-content; min-width:min(12rem,90vw); max-width:calc(100vw - 1rem); max-height:var(--menu-height,50vh); overflow-y:auto; background:var(--surface-raised);
      border:1px solid var(--surface-line); border-radius:var(--control-radius); box-shadow:var(--shadow); }
  `,
})
export class ActionMenu {
  readonly label = input.required<string>();
  private readonly menu = viewChild.required<ElementRef<HTMLDetailsElement>>('menu');
  private readonly host = inject(ElementRef<HTMLElement>);
  @HostListener('window:resize')
  @HostListener('window:scroll')
  position(): void {
    const menu = this.menu().nativeElement;
    if (!menu.open) return;
    const panel = menu.querySelector<HTMLElement>('.items')!;
    const anchor = menu.querySelector('summary')!.getBoundingClientRect();
    const left = Math.max(8, Math.min(anchor.right - panel.offsetWidth, document.documentElement.clientWidth - panel.offsetWidth - 8));
    const below = innerHeight - anchor.bottom - 8;
    const above = anchor.top - 8;
    const up = below < panel.scrollHeight && above > below;
    panel.style.setProperty('--menu-left', (left - anchor.left) + 'px');
    panel.style.setProperty('--menu-height', Math.max(0,up ? above : below) + 'px');
    panel.style.setProperty('--menu-top', up ? 'auto' : '100%');
    panel.style.setProperty('--menu-bottom', up ? '100%' : 'auto');
  }
  navigate(event: KeyboardEvent): void {
    if (!['ArrowDown','ArrowUp','Home','End'].includes(event.key)) return;
    const menu = this.menu().nativeElement;
    const items = Array.from(menu.querySelectorAll<HTMLElement>('.items a[href],.items button:not(:disabled)'));
    if (!items.length) return;
    event.preventDefault();
    menu.open = true;
    this.position();
    const index = items.indexOf(document.activeElement as HTMLElement);
    const next = event.key === 'Home' ? 0 : event.key === 'End' ? items.length - 1 :
      event.key === 'ArrowDown' ? (index + 1) % items.length : (index <= 0 ? items.length - 1 : index - 1);
    items[next].focus();
  }
  close(restore = false): void {
    const menu = this.menu().nativeElement;
    if (!menu.open) return;
    menu.open = false;
    if (restore) menu.querySelector('summary')?.focus();
  }
  @HostListener('document:click', ['$event.target'])
  outside(target: EventTarget | null): void { if (target instanceof Node && !this.host.nativeElement.contains(target)) this.close(); }
  @HostListener('keydown.escape', ['$event'])
  escape(event: Event): void { if (this.menu().nativeElement.open) { event.preventDefault(); event.stopPropagation(); this.close(true); } }
}
