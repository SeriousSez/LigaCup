import { Component, ElementRef, OnDestroy, ViewChild, input, output, ChangeDetectionStrategy } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faXmark } from '@fortawesome/free-solid-svg-icons';

let nextDrawer = 0;

/** showModal supplies inert background, top-layer placement and native Escape handling. */
@Component({
  selector: 'app-drawer',
  imports: [FontAwesomeModule],
  template: `
    <dialog #panel aria-modal="true" [attr.aria-labelledby]="heading" [style.--width]="width()"
      (cancel)="$event.preventDefault(); dismiss()" (keydown)="contain($event)"
      (pointerdown)="rememberBackdrop($event)" (click)="backdrop && $event.target === panel && dismiss()">
      <div class="sheet">
        <header>
          <div><h2 [id]="heading">{{ title() }}</h2>@if(subtitle()){<p>{{subtitle()}}</p>}</div>
          <button type="button" class="neutral close" [attr.aria-label]="closeLabel()" (click)="dismiss()" autofocus>
            <fa-icon [icon]="closeIcon" />
          </button>
        </header>
        <div data-scroll-panel><ng-content /></div>
        <footer>
          @if(secondaryLabel()){
            <button type="button" class="neutral" (click)="secondary.emit()">{{secondaryLabel()}}</button>
          }
          <button type="button" class="primary" [disabled]="disabled()" (click)="primary.emit()">
            <span aria-live="polite" [attr.aria-busy]="busy()">{{primaryLabel()}}</span>
            @if(busy()){<span aria-hidden="true">…</span>}
          </button>
        </footer>
      </div>
    </dialog>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    dialog {
      margin:0 0 0 auto; padding:0; border:0; width:min(var(--width),100%);
      max-width:none; height:100dvh; max-height:none; overflow:hidden; color:var(--text);
      transform:translateX(100%); transition:transform 190ms ease, display 190ms allow-discrete, overlay 190ms allow-discrete;
    }
    dialog[open]{transform:none}
    dialog::backdrop{background:rgb(13 36 26 / 0%);transition:background 190ms,display 190ms allow-discrete,overlay 190ms allow-discrete}
    dialog[open]::backdrop{background:rgb(13 36 26 / 32%)}
    @starting-style {
      dialog[open]{transform:translateX(100%)}
      dialog[open]::backdrop{background:rgb(13 36 26 / 0%)}
    }
    .sheet{height:100%;display:grid;grid-template-rows:auto minmax(0,1fr) auto;grid-template-columns:minmax(0,1fr);
      --edge:clamp(1rem,5vw,1.5rem);padding:env(safe-area-inset-top) env(safe-area-inset-right) var(--safe-bottom) env(safe-area-inset-left)}
    header,footer{display:flex;align-items:center;justify-content:space-between;gap:.5rem;padding:1rem var(--edge)}
    header{border-bottom:1px solid var(--surface-line)}
    h2,p{margin:0}p{color:var(--text-muted);font-size:.875rem}
    .close{font-size:1.3rem;min-width:44px;padding:0}
    [data-scroll-panel]{overflow-y:auto;overscroll-behavior:contain;padding:0 var(--edge);scroll-padding-block:.75rem}
    footer{border-top:1px solid var(--surface-line);background:var(--surface);flex-wrap:wrap}
    footer button{padding-inline:.6rem}footer .primary{flex:1}
    @media(max-width:32rem){dialog{width:100%}header,footer{padding-block:.65rem}}
    @media(max-width:23rem){footer button{width:100%}footer{gap:0}}
    @media(prefers-reduced-motion:reduce){dialog,dialog::backdrop{transition:none}}
  `
})
export class Drawer implements OnDestroy {
  readonly title = input.required<string>();
  readonly closeLabel = input.required<string>();
  readonly subtitle = input('');
  readonly width = input('27rem');
  readonly primaryLabel = input.required<string>();
  readonly secondaryLabel = input('');
  readonly busy = input(false);
  readonly disabled = input(false);
  readonly primary = output<void>();
  readonly secondary = output<void>();
  readonly dismissed = output<void>();
  readonly closeIcon = faXmark;
  readonly heading = 'drawer-title-' + nextDrawer++;
  protected backdrop = false;
  @ViewChild('panel', { static:true }) private panel!: ElementRef<HTMLDialogElement>;
  private opener?: HTMLElement;

  open(opener: HTMLElement) {
    const panel = this.panel.nativeElement;
    if (panel.open) return;
    this.opener = opener;
    panel.showModal();
    panel.querySelector<HTMLElement>('[data-scroll-panel]')!.scrollTop = 0;
    panel.querySelector<HTMLElement>('.close')!.focus({preventScroll:true});
  }
  dismiss() {
    this.close();
    this.dismissed.emit();
  }
  close() {
    this.panel.nativeElement.close();
    if (this.opener?.isConnected) this.opener.focus({preventScroll:true});
    this.opener = undefined;
  }
  ngOnDestroy() { this.close(); }

  protected rememberBackdrop(event: PointerEvent): void {
    // Returning false from an Angular listener cancels focus on nested controls.
    this.backdrop = event.target === event.currentTarget;
  }

  protected contain(event: KeyboardEvent) {
    if (event.key !== 'Tab') return;
    const focusable = [...this.panel.nativeElement.querySelectorAll<HTMLElement>(
      'a[href],button,input,textarea,select,[tabindex],summary'
    )].filter(el => el.tabIndex >= 0 && !el.matches(':disabled') && el.getClientRects().length);
    const first = focusable[0], last = focusable.at(-1);
    if (event.shiftKey ? document.activeElement === first : document.activeElement === last) {
      event.preventDefault();
      (event.shiftKey ? last : first)?.focus();
    }
  }
}
