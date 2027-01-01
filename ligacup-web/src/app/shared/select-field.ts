import { I18nService } from '../core/i18n/i18n.service';
import {
  Component,
  ElementRef,
  HostListener,
  computed,
  forwardRef,
  inject,
  input,
  signal,
  ChangeDetectionStrategy
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faCheck, faChevronDown } from '@fortawesome/free-solid-svg-icons';

export interface SelectOption<T = unknown> {
  value: T;
  label: string;
  disabled?: boolean;
  amount?: string;
  unit?: string;
}

let nextId = 0;

/**
 * Replaces the native select so the options can be themed. Follows the ARIA combobox
 * pattern: focus stays on the trigger and the active option is tracked with
 * aria-activedescendant, which keeps keyboard and screen reader behaviour predictable.
 */
@Component({
  selector: 'app-select',
  imports: [FontAwesomeModule],
  providers: [
    {
      provide: NG_VALUE_ACCESSOR,
      useExisting: forwardRef(() => SelectField),
      multi: true,
    },
  ],
  template: `
    <button
      type="button"
      class="trigger"
      role="combobox"
      [attr.aria-expanded]="open()"
      aria-haspopup="listbox"
      [attr.aria-controls]="open() ? listId : null"
      [attr.aria-activedescendant]="open() && activeIndex() >= 0 ? optionId(activeIndex()) : null"
      [attr.aria-label]="accessibleName() || null"
      [disabled]="isDisabled()"
      (click)="toggle()"
      (keydown)="onKeydown($event)"
    >
      <span class="value" [class.placeholder]="!selectedOption()">
        {{ selectedOption()?.label ?? placeholder() }}
        @if (selectedOption()?.amount; as amount) { · <span class="money">{{ amount }}</span>{{selectedOption()?.unit}}}
      </span>
      <fa-icon [icon]="faChevronDown" class="chevron" [class.up]="open()" />
    </button>

    @if (open()) {
      <div class="options" [class.open-up]="openUp()">
        @if (options().length >= 20) {
          <input type="search" role="combobox" aria-expanded="true" [attr.aria-controls]="listId"
            [attr.aria-activedescendant]="activeIndex() >= 0 ? optionId(activeIndex()) : null" [attr.aria-label]="t().workspace.searchOptions" [placeholder]="t().workspace.searchOptions"
            [value]="query()" (input)="filterOptions($event)" (keydown)="onKeydown($event)" />
        }
        <ul role="listbox" [id]="listId" [attr.aria-label]="label()">
        @for (option of visible(); track $index) {
          <li
            role="option"
            [id]="optionId($index)"
            [attr.aria-selected]="option.value === value()"
            [class.active]="activeIndex() === $index"
            [class.selected]="option.value === value()"
            [class.disabled]="option.disabled === true" [attr.aria-disabled]="!!option.disabled"
            (mouseenter)="!option.disabled && activeIndex.set($index)"
            (click)="choose($index, $event)"
          >
            <span>{{ option.label }}@if (option.amount) { · <span class="money">{{ option.amount }}</span>{{option.unit}}}</span>
            @if (option.value === value()) {
              <fa-icon [icon]="faCheck" />
            }
          </li>
        }
      </ul></div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host {
      position: relative;
      display: block;
    }

    ul { list-style: none; padding: 0; margin: 0; }
    .options input { position: sticky; top: 0; }
    .trigger {
      width: 100%;
      display: grid;
      grid-template-columns: 1fr auto;
      align-items: center;
      gap: 0.5rem;
      text-align: left;
      padding: .5rem .7rem;
      line-height: 1.5;
      background: var(--surface);
      font-size: 16px;
    }

    .value {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: normal; overflow-wrap: anywhere;
    }

    li .money { white-space: nowrap; overflow-wrap: normal; }

    .value.placeholder {
      color: var(--text-muted);
    }

    .chevron {
      color: var(--text-muted);
      font-size: 0.8rem;
      transition: transform 120ms ease;
    }

    .chevron.up {
      transform: rotate(180deg);
    }

    .options {
      position: absolute;
      z-index: 30;
      top: calc(100% + 0.25rem);
      left: var(--panel-left, 0px);
      width: max-content;
      min-width: min(100%, calc(100vw - 1rem));
      max-width: calc(100vw - 1rem);
      margin: 0;
      padding: 0.25rem;
      list-style: none;
      background: var(--surface-raised);
      border: 1px solid var(--accent);
      border-radius: 10px;
      box-shadow: var(--shadow);
      max-height: min(50vh, 320px);
      overflow-y: auto;
      -webkit-overflow-scrolling: touch;
    }

    :host(.inline-options) .options {
      position: static;
      width: 100%;
      margin-top: .25rem;
    }

    .options.open-up {
      top: auto;
      bottom: calc(100% + 0.25rem);
    }

    li {
      display: grid;
      grid-template-columns: 1fr auto;
      align-items: center;
      gap: 0.5rem;
      padding: 0.6rem 0.65rem;
      min-height: var(--tap);
      border-radius: 8px;
      cursor: pointer;
      color: var(--text);
    }

    li span {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: normal;
      overflow-wrap: break-word;
    }

    li.active {
      background: var(--selected);
    }

    li.selected {
      color: var(--accent);
      font-weight: 600;
    }

    li.disabled {
      color: var(--disabled-ink);
      background: var(--disabled-fill);
      cursor: not-allowed;
    }

    li i {
      font-size: 0.8rem;
    }
  `,
})
export class SelectField<T = unknown> implements ControlValueAccessor {
  protected readonly faCheck = faCheck;
  protected readonly faChevronDown = faChevronDown;
  readonly options = input<SelectOption<T>[]>([]);
  readonly placeholder = input('');
  readonly label = input('');

  protected readonly accessibleName = computed(() => {
    const option = this.selectedOption();
    return [this.label(), option?.label || this.placeholder(), (option?.amount ?? '') + (option?.unit ?? '')].filter(Boolean).join(' · ');
  });
  protected readonly t = inject(I18nService).t;
  protected readonly query = signal('');
  protected readonly visible = computed(() => {
    const term = this.query().trim().toLocaleLowerCase();
    return term ? this.options().filter(option => option.label.toLocaleLowerCase().includes(term)) : this.options();
  });

  protected filterOptions(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
    this.activeIndex.set(this.visible().findIndex(option => !option.disabled));
  }

  private readonly host: ElementRef<HTMLElement> = inject(ElementRef);
  private readonly instance = nextId++;
  private scrollPanel: Element | null = null;

  protected readonly listId = `select-list-${this.instance}`;
  protected readonly open = signal(false);
  protected readonly openUp = signal(false);
  protected readonly activeIndex = signal(0);
  protected readonly value = signal<T | null>(null);
  protected readonly isDisabled = signal(false);

  protected readonly selectedOption = computed(
    () => this.options().find((option) => option.value === this.value()) ?? null,
  );

  private onChange: (value: T | null) => void = () => { };
  private onTouched: () => void = () => { };

  writeValue(value: T | null): void {
    this.value.set(value);
  }

  registerOnChange(fn: (value: T | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.isDisabled.set(isDisabled);
    if (isDisabled) this.close();
  }

  protected optionId(index: number): string {
    return `${this.listId}-option-${index}`;
  }

  protected toggle(): void {
    // WebKit can leave pointer focus on the parent dialog. Escape belongs to the open list.
    this.trigger()?.focus({ preventScroll: true });
    this.open() ? this.close() : this.openList();
  }

  protected choose(index: number, event?: MouseEvent): void {
    event?.preventDefault();
    event?.stopPropagation();
    const option = this.visible()[index];
    if (!option || option.disabled || this.trigger()?.matches(':disabled')) {
      return;
    }

    this.value.set(option.value);
    this.onChange(option.value);
    this.close();
    this.trigger()?.focus();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (!this.open()) {
      if (['ArrowDown', 'ArrowUp', 'Enter', ' '].includes(event.key)) {
        event.preventDefault();
        this.openList();
      }
      return;
    }

    if (event.target instanceof HTMLInputElement && [' ', 'Home', 'End'].includes(event.key)) return;
    switch (event.key) {
      case 'ArrowDown':
        event.preventDefault();
        this.move(1);
        break;
      case 'ArrowUp':
        event.preventDefault();
        this.move(-1);
        break;
      case 'Home':
        event.preventDefault();
        this.highlight(this.visible().findIndex(o => !o.disabled));
        break;
      case 'End':
        event.preventDefault();
        this.highlight(this.visible().map(o => !o.disabled).lastIndexOf(true));
        break;
      case 'Enter':
      case ' ':
        event.preventDefault();
        this.choose(this.activeIndex());
        break;
      case 'Escape':
        event.preventDefault();
        event.stopPropagation();
        this.close();
        this.trigger()?.focus();
        break;
      case 'Tab':
        this.close();
        break;
    }
  }

  @HostListener('document:click', ['$event'])
  protected onDocumentClick(event: MouseEvent): void {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) {
      this.close();
    }
  }

  @HostListener('window:resize')
  @HostListener('window:scroll')
  protected reposition(): void {
    if (this.open()) {
      requestAnimationFrame(() => this.updatePlacement());
    }
  }

  private trigger() { return this.host.nativeElement.querySelector<HTMLButtonElement>('.trigger'); }

  private highlight(index: number): void {
    this.activeIndex.set(index);
    this.host.nativeElement.querySelector('#' + this.optionId(index))?.scrollIntoView({ block: 'nearest' });
  }

  private openList(): void {
    if (this.isDisabled() || this.trigger()?.matches(':disabled')) {
      return;
    }

    this.query.set('');
    const selected = this.options().findIndex((option) => option.value === this.value());
    this.activeIndex.set(selected >= 0 && !this.options()[selected].disabled ? selected : this.options().findIndex(o => !o.disabled));
    this.open.set(true);
    this.scrollPanel = this.host.nativeElement.closest('[data-scroll-panel]');
    this.scrollPanel?.addEventListener('scroll', this.onPanelScroll);
    requestAnimationFrame(() => {
      if (!this.open()) return;
      this.updatePlacement();
      this.highlight(this.activeIndex());
      this.host.nativeElement.querySelector<HTMLInputElement>('input[type=search]')?.focus({ preventScroll: true });
    });
  }

  private close(): void {
    if (!this.open()) {
      return;
    }

    this.open.set(false);
    this.scrollPanel?.removeEventListener('scroll', this.onPanelScroll);
    this.openUp.set(false);
    this.onTouched();
  }

  private readonly onPanelScroll = () => this.reposition();

  ngOnDestroy() {
    this.scrollPanel?.removeEventListener('scroll', this.onPanelScroll);
  }

  private updatePlacement(): void {
    const hostRect = this.host.nativeElement.getBoundingClientRect();
    const options = (this.host.nativeElement as HTMLElement).querySelector('.options');
    if (!options) {
      return;
    }

    const panel = options as HTMLElement;
    if (getComputedStyle(panel).position === 'static') return;
    const bounds = this.scrollPanel?.getBoundingClientRect();
    if (bounds) panel.style.maxWidth = hostRect.width + 'px';
    const left = bounds ? hostRect.left : Math.max(8, Math.min(hostRect.left, document.documentElement.clientWidth - panel.offsetWidth - 8));
    panel.style.setProperty('--panel-left', (left - hostRect.left) + 'px');
    const gap = 4;
    const spaceAbove = hostRect.top - (bounds?.top ?? 0) - gap;
    const spaceBelow = (bounds?.bottom ?? window.innerHeight) - hostRect.bottom - gap;
    const menuHeight = Math.min(options.scrollHeight, Math.min(window.innerHeight * 0.5, 320));
    const up = spaceBelow < menuHeight && spaceAbove > spaceBelow;
    this.openUp.set(up);
    (options as HTMLElement).style.maxHeight = Math.min(320, window.innerHeight * .5, Math.max(0, up ? spaceAbove : spaceBelow)) + 'px';
  }

  /** Steps over disabled options so keyboard users never land on one. */
  private move(direction: number): void {
    const options = this.visible();
    if (options.length === 0) {
      return;
    }

    let index = this.activeIndex();
    for (let step = 0; step < options.length; step++) {
      index = (index + direction + options.length) % options.length;
      if (!options[index].disabled) {
        this.highlight(index);
        return;
      }
    }
  }
}
