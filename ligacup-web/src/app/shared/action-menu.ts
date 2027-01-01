import { Component, ElementRef, HostListener, inject, input, viewChild, ChangeDetectionStrategy } from '@angular/core';

@Component({
  selector: 'app-action-menu',
  template: `
    <details #menu (toggle)="position()" (keydown)="navigate($event)">
      <summary class="action outlined" [title]="label()" [attr.aria-label]="label()"><ng-content select="[menuTrigger]">{{ label() }}</ng-content></summary>
      <div class="items" (click)="close(true)"><ng-content /></div>
    </details>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host { position:relative; display:inline-block; }
    :host(.work-account) { min-width:0; }
    :host(.work-account) summary {
      display:flex; align-items:center; gap:.6rem; padding:.25rem .6rem .25rem .3rem;
      background:transparent; color:var(--on-forest); min-height:44px; border:1px solid transparent;
      border-radius:2rem; cursor:pointer; font-weight:650; list-style:none;
    }
    :host(.work-account) summary::-webkit-details-marker, :host(.work-account) summary::after { display:none; }
    :host(.work-account) summary:hover, :host(.work-account) details[open] summary {
      background:var(--hover-on-forest); border-color:var(--line-on-forest);
    }
    :host(.work-account) .items {
      display:block; left:auto; right:0; width:min(19.5rem,calc(100vw - 2rem)); min-width:0; color:var(--text); background:var(--surface);
      border-radius:.9rem; padding:0; box-shadow:var(--popup-shadow);
      overscroll-behavior:contain; translate:0 4px;
    }
    @media(max-width:440px) {
      :host(.work-account) summary { padding:.1rem .25rem; gap:.28rem; }
    }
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
  @HostListener('focusout', ['$event'])
  leave(event: FocusEvent) {
    if (event.relatedTarget instanceof Node && !this.host.nativeElement.contains(event.relatedTarget)) this.close();
  }
  @HostListener('document:click', ['$event.target'])
  outside(target: EventTarget | null): void { if (target instanceof Node && !this.host.nativeElement.contains(target)) this.close(); }
  @HostListener('keydown.escape', ['$event'])
  escape(event: Event): void { if (this.menu().nativeElement.open) { event.preventDefault(); event.stopPropagation(); this.close(true); } }
}
