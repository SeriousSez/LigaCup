import { Component, ElementRef, ViewChild, inject, input, signal } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faLink, faUpload } from '@fortawesome/free-solid-svg-icons';
import { firstValueFrom } from 'rxjs';
import { sanitizeRichHtml } from '../../core/rich-html';
import { effect } from '@angular/core';
import { AdminSetup } from './admin-setup';

type RichTextEditor = 'rules' | 'parking';
type RichTextImageSize = 'small' | 'medium' | 'large' | 'full';
@Component({
  imports: [FontAwesomeModule],
  template: `
@if (kind() === 'rules') {
        <section class="card stack rules-section" data-guide-target="admin-rules">
        <div class="rules-header">
          <h3>{{ t().setup.rules }}</h3>
          <div class="rules-actions">
            <button class="primary" type="button" (click)="workspace.saveSettings()" [disabled]="workspace.busy() || !workspace.hasUnsavedSettingsChanges()">
              {{ t().editing.saveSettings }}
            </button>
          </div>
        </div>
        <div class="stack rules-content-panel">
          <h4>{{ t().setup.rulesContent }}</h4>
          <div class="rules-editor">
            <div class="rules-toolbar" role="toolbar" [attr.aria-label]="t().setup.rulesContent" (mousedown)="$event.preventDefault()">
              <button type="button" [title]="t().setup.rulesBold" [attr.aria-label]="t().setup.rulesBold" (click)="formatRules('bold')"><strong>B</strong></button>
              <button type="button" [title]="t().setup.rulesItalic" [attr.aria-label]="t().setup.rulesItalic" (click)="formatRules('italic')"><em>I</em></button>
              <button type="button" [title]="t().setup.rulesList" [attr.aria-label]="t().setup.rulesList" (click)="formatRules('insertUnorderedList')">&#8226;</button>
              <button type="button" [title]="t().setup.rulesNumberedList" [attr.aria-label]="t().setup.rulesNumberedList" (click)="formatRules('insertOrderedList')">&#35;</button>
              <button type="button" [title]="t().setup.rulesHeading" [attr.aria-label]="t().setup.rulesHeading" (click)="formatRules('formatBlock', 'h3')">H</button>
              <button type="button" [title]="t().setup.rulesUnderline" [attr.aria-label]="t().setup.rulesUnderline" (click)="formatRules('underline')"><u>U</u></button>
              <button type="button" [title]="t().setup.rulesQuote" [attr.aria-label]="t().setup.rulesQuote" (click)="formatRules('formatBlock', 'blockquote')">&ldquo;</button>
              <button type="button" [title]="t().setup.rulesImageUrl" [attr.aria-label]="t().setup.rulesImageUrl" (click)="insertRulesImageFromUrl()"><fa-icon [icon]="faLink" aria-hidden="true" /></button>
              <button type="button" [title]="t().setup.rulesImageUpload" [attr.aria-label]="t().setup.rulesImageUpload" [disabled]="uploadingRuleImage()" (click)="rulesImageInput.click()"><fa-icon [icon]="faUpload" aria-hidden="true" /></button>
              <span class="image-size-controls" role="group">
                <button type="button" [title]="t().setup.rulesImageSmall" [attr.aria-label]="t().setup.rulesImageSmall" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'small')">S</button>
                <button type="button" [title]="t().setup.rulesImageMedium" [attr.aria-label]="t().setup.rulesImageMedium" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'medium')">M</button>
                <button type="button" [title]="t().setup.rulesImageLarge" [attr.aria-label]="t().setup.rulesImageLarge" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'large')">L</button>
                <button type="button" [title]="t().setup.rulesImageFull" [attr.aria-label]="t().setup.rulesImageFull" [disabled]="!selectedRulesImage()" (click)="resizeSelectedImage('rules', 'full')">100%</button>
              </span>
              <button type="button" [title]="t().setup.rulesUndo" [attr.aria-label]="t().setup.rulesUndo" (click)="formatRules('undo')">&larr;</button>
              <button type="button" [title]="t().setup.rulesRedo" [attr.aria-label]="t().setup.rulesRedo" (click)="formatRules('redo')">&rarr;</button>
              <button type="button" [title]="t().setup.rulesClear" [attr.aria-label]="t().setup.rulesClear" (click)="formatRules('removeFormat')">&times;</button>
            </div>
            <input #rulesImageInput class="sr-only" tabindex="-1" [attr.aria-label]="t().setup.rulesImageUpload" type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="uploadRulesImage($event)" />
            <div #rulesContent class="rules-content" contenteditable="true" role="textbox" aria-multiline="true" [attr.aria-label]="kind() === 'rules' ? t().setup.rules : t().setup.parking" (click)="selectEditorImage($event, 'rules')" (mouseup)="saveRulesSelection()" (keyup)="saveRulesSelection()" (paste)="pasteRulesImage($event)" (drop)="dropRichContent($event, 'rules')" (input)="updateRules($event)"></div>
          </div>
          <span class="muted">{{ t().setup.rulesContentHelp }}</span>
        </div>
</section>
} @else {
        <section class="card stack rules-section">
          <div class="rules-header">
            <h3>{{ t().setup.parking }}</h3>
            <div class="rules-actions">
              <button class="primary" type="button" (click)="workspace.saveSettings()" [disabled]="workspace.busy() || !workspace.hasUnsavedSettingsChanges()">
                {{ t().editing.saveSettings }}
              </button>
            </div>
          </div>
          <div class="stack rules-content-panel">
            <h4>{{ t().setup.parkingContent }}</h4>
            <div class="rules-editor">
              <div class="rules-toolbar" role="toolbar" [attr.aria-label]="t().setup.parkingContent" (mousedown)="$event.preventDefault()">
                <button type="button" [title]="t().setup.rulesBold" [attr.aria-label]="t().setup.rulesBold" (click)="formatParking('bold')"><strong>B</strong></button>
                <button type="button" [title]="t().setup.rulesItalic" [attr.aria-label]="t().setup.rulesItalic" (click)="formatParking('italic')"><em>I</em></button>
                <button type="button" [title]="t().setup.rulesList" [attr.aria-label]="t().setup.rulesList" (click)="formatParking('insertUnorderedList')">&#8226;</button>
                <button type="button" [title]="t().setup.rulesNumberedList" [attr.aria-label]="t().setup.rulesNumberedList" (click)="formatParking('insertOrderedList')">&#35;</button>
                <button type="button" [title]="t().setup.rulesHeading" [attr.aria-label]="t().setup.rulesHeading" (click)="formatParking('formatBlock', 'h3')">H</button>
                <button type="button" [title]="t().setup.rulesUnderline" [attr.aria-label]="t().setup.rulesUnderline" (click)="formatParking('underline')"><u>U</u></button>
                <button type="button" [title]="t().setup.rulesQuote" [attr.aria-label]="t().setup.rulesQuote" (click)="formatParking('formatBlock', 'blockquote')">&ldquo;</button>
                <button type="button" [title]="t().setup.rulesImageUrl" [attr.aria-label]="t().setup.rulesImageUrl" (click)="insertParkingImageFromUrl()"><fa-icon [icon]="faLink" aria-hidden="true" /></button>
                <button type="button" [title]="t().setup.rulesImageUpload" [attr.aria-label]="t().setup.rulesImageUpload" [disabled]="uploadingRuleImage()" (click)="parkingImageInput.click()"><fa-icon [icon]="faUpload" aria-hidden="true" /></button>
                <span class="image-size-controls" role="group">
                  <button type="button" [title]="t().setup.rulesImageSmall" [attr.aria-label]="t().setup.rulesImageSmall" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'small')">S</button>
                  <button type="button" [title]="t().setup.rulesImageMedium" [attr.aria-label]="t().setup.rulesImageMedium" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'medium')">M</button>
                  <button type="button" [title]="t().setup.rulesImageLarge" [attr.aria-label]="t().setup.rulesImageLarge" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'large')">L</button>
                  <button type="button" [title]="t().setup.rulesImageFull" [attr.aria-label]="t().setup.rulesImageFull" [disabled]="!selectedParkingImage()" (click)="resizeSelectedImage('parking', 'full')">100%</button>
                </span>
                <button type="button" [title]="t().setup.rulesUndo" [attr.aria-label]="t().setup.rulesUndo" (click)="formatParking('undo')">&larr;</button>
                <button type="button" [title]="t().setup.rulesRedo" [attr.aria-label]="t().setup.rulesRedo" (click)="formatParking('redo')">&rarr;</button>
                <button type="button" [title]="t().setup.rulesClear" [attr.aria-label]="t().setup.rulesClear" (click)="formatParking('removeFormat')">&times;</button>
              </div>
              <input #parkingImageInput class="sr-only" tabindex="-1" [attr.aria-label]="t().setup.rulesImageUpload" type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="uploadParkingImage($event)" />
              <div #parkingContent class="rules-content" contenteditable="true" role="textbox" aria-multiline="true" [attr.aria-label]="kind() === 'rules' ? t().setup.rules : t().setup.parking" (click)="selectEditorImage($event, 'parking')" (mouseup)="saveParkingSelection()" (keyup)="saveParkingSelection()" (paste)="pasteParkingImage($event)" (drop)="dropRichContent($event, 'parking')" (input)="updateParking($event)"></div>
            </div>
            <span class="muted">{{ t().setup.parkingContentHelp }}</span>
          </div>
        </section>
}
  `,
})
export class ContentEditor {
  protected readonly workspace = inject(AdminSetup);
  protected readonly i18n = this.workspace.i18n;
  protected readonly t = this.i18n.t;
  protected readonly faLink = faLink;
  protected readonly faUpload = faUpload;
  canDeactivate(): boolean { return !this.uploadingRuleImage(); }
  readonly kind = input.required<RichTextEditor>();
  constructor() {
    effect(() => {
      this.workspace.contentVersion();
      const kind = this.kind(), editor = this.editor(kind);
      if (editor) editor.innerHTML = sanitizeRichHtml(this.workspace.settings[kind]);
    });
  }
  protected readonly uploadingRuleImage = signal(false);

  private rulesContent?: ElementRef<HTMLElement>;
  private parkingContent?: ElementRef<HTMLElement>;

  @ViewChild('rulesContent') private set rulesEditor(element: ElementRef<HTMLElement> | undefined) {
    this.rulesContent = element;
    if (element) {
      element.nativeElement.innerHTML = sanitizeRichHtml(this.workspace.settings.rules);
      this.rulesSelection = null;
      this.selectedRulesImage.set(null);
    }
  }

  @ViewChild('parkingContent') private set parkingEditor(element: ElementRef<HTMLElement> | undefined) {
    this.parkingContent = element;
    if (element) {
      element.nativeElement.innerHTML = sanitizeRichHtml(this.workspace.settings.parking);
      this.parkingSelection = null;
      this.selectedParkingImage.set(null);
    }
  }
  private rulesSelection: Range | null = null;
  private parkingSelection: Range | null = null;
  protected readonly selectedRulesImage = signal<HTMLImageElement | null>(null);
  protected readonly selectedParkingImage = signal<HTMLImageElement | null>(null);

  formatRules(command: string, value?: string): void {
    this.formatEditor('rules', command, value);
  }

  formatParking(command: string, value?: string): void {
    this.formatEditor('parking', command, value);
  }

  private formatEditor(kind: RichTextEditor, command: string, value?: string): void {
    const selection = window.getSelection();
    const savedSelection = this.editorSelection(kind);
    if (savedSelection && selection) {
      selection.removeAllRanges();
      selection.addRange(savedSelection);
    }
    this.editor(kind)?.focus();
    document.execCommand(command, false, value);
    this.saveEditorSelection(kind);
    this.updateEditor(kind);
  }

  insertRulesImageFromUrl(): void {
    this.insertImageFromUrl('rules');
  }

  insertParkingImageFromUrl(): void {
    this.insertImageFromUrl('parking');
  }

  private insertImageFromUrl(kind: RichTextEditor): void {
    const value = window.prompt(this.t().setup.rulesImageUrlPrompt)?.trim();
    if (!value) {
      return;
    }

    try {
      const url = new URL(value);
      if (url.protocol !== 'https:') {
        throw new Error('Invalid image protocol');
      }

      const alt = window.prompt(this.t().setup.rulesImageAltPrompt);
      if (alt !== null) {
        this.insertImage(kind, url.href, alt.trim());
      }
    } catch {
      this.workspace.message.set(this.t().setup.rulesImageInvalidUrl);
    }
  }

  async uploadRulesImage(event: Event): Promise<void> {
    await this.uploadEditorImage(event, 'rules');
  }

  async uploadParkingImage(event: Event): Promise<void> {
    await this.uploadEditorImage(event, 'parking');
  }

  private async uploadEditorImage(event: Event, kind: RichTextEditor): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) {
      return;
    }

    await this.uploadImageFile(file, kind, true);
    input.value = '';
  }

  async pasteRulesImage(event: ClipboardEvent): Promise<void> {
    await this.pasteEditorImage(event, 'rules');
  }

  async pasteParkingImage(event: ClipboardEvent): Promise<void> {
    await this.pasteEditorImage(event, 'parking');
  }

  private async pasteEditorImage(event: ClipboardEvent, kind: RichTextEditor): Promise<void> {
    const clipboard = event.clipboardData;
    const imageItem = Array.from(clipboard?.items ?? [])
      .find((item) => item.kind === 'file' && item.type.startsWith('image/'));
    const file = imageItem?.getAsFile()
      ?? Array.from(clipboard?.files ?? []).find((candidate) => candidate.type.startsWith('image/'));
    if (!file) {
      const html = clipboard?.getData('text/html');
      if (html) {
        event.preventDefault();
        document.execCommand('insertHTML', false, sanitizeRichHtml(html));
        this.updateEditor(kind);
      }
      return;
    }

    event.preventDefault();
    this.saveEditorSelection(kind);
    await this.uploadImageFile(file, kind, false);
  }

  private async uploadImageFile(file: File, kind: RichTextEditor, promptForAlt: boolean): Promise<void> {
    this.uploadingRuleImage.set(true);
    this.workspace.message.set(null);
    try {
      const result = await firstValueFrom(this.workspace.api.uploadRulesImage(file, this.workspace.detail()!.tournament.id));
      const defaultAlt = file.name.replace(/\.[^.]+$/, '')
        || (kind === 'parking' ? this.t().setup.parking : this.t().setup.rulesContent);
      const alt = promptForAlt
        ? window.prompt(this.t().setup.rulesImageAltPrompt, defaultAlt)
        : defaultAlt;
      if (alt !== null && !this.insertImage(kind, result.url, alt.trim())) {
        this.workspace.message.set(this.t().setup.rulesImageUploadFailed);
      }
    } catch {
      this.workspace.message.set(this.t().setup.rulesImageUploadFailed);
    } finally {
      this.uploadingRuleImage.set(false);
    }
  }

  async dropRichContent(event: DragEvent, kind: RichTextEditor): Promise<void> {
    event.preventDefault();
    const transfer = event.dataTransfer;
    if (!transfer) return;
    const image = Array.from(transfer.files).find((file) => file.type.startsWith('image/'));
    if (image) {
      this.saveEditorSelection(kind);
      await this.uploadImageFile(image, kind, false);
      return;
    }
    this.editor(kind)?.focus();
    const html = transfer.getData('text/html');
    document.execCommand(html ? 'insertHTML' : 'insertText', false,
      html ? sanitizeRichHtml(html) : transfer.getData('text/plain'));
    this.updateEditor(kind);
  }

  private insertImage(kind: RichTextEditor, source: string, alt: string): boolean {
    const editor = this.editor(kind);
    const selection = window.getSelection();
    if (!editor || !selection) {
      return false;
    }

    const savedSelection = this.editorSelection(kind);
    if (savedSelection && editor.contains(savedSelection.commonAncestorContainer)) {
      selection.removeAllRanges();
      selection.addRange(savedSelection);
    } else {
      const end = document.createRange();
      end.selectNodeContents(editor);
      end.collapse(false);
      selection.removeAllRanges();
      selection.addRange(end);
    }

    editor.focus();
    const inserted = document.execCommand('insertImage', false, source);
    if (!inserted) {
      const image = document.createElement('img');
      image.src = source;
      editor.append(image);
    }

    const image = [...editor.querySelectorAll('img')]
      .reverse()
      .find((candidate) => candidate.src === source);
    if (image) {
      image.alt = alt;
      image.loading = 'lazy';
      this.setSelectedImage(kind, image);
    }

    this.saveEditorSelection(kind);
    this.updateEditor(kind);
    return true;
  }

  selectEditorImage(event: MouseEvent, kind: RichTextEditor): void {
    const image = event.target instanceof HTMLImageElement ? event.target : null;
    this.setSelectedImage(kind, image);
  }

  resizeSelectedImage(kind: RichTextEditor, size: RichTextImageSize): void {
    const editor = this.editor(kind);
    const image = this.selectedImage(kind);
    if (!editor || !image || !editor.contains(image)) {
      this.setSelectedImage(kind, null);
      return;
    }

    image.classList.remove('rte-image-small', 'rte-image-medium', 'rte-image-large', 'rte-image-full');
    image.classList.add(`rte-image-${size}`);
    this.updateEditor(kind);
  }

  saveRulesSelection(): void {
    this.saveEditorSelection('rules');
  }

  saveParkingSelection(): void {
    this.saveEditorSelection('parking');
  }

  private saveEditorSelection(kind: RichTextEditor): void {
    const selection = window.getSelection();
    const editor = this.editor(kind);
    if (!selection || !editor || selection.rangeCount === 0) {
      return;
    }

    const range = selection.getRangeAt(0);
    if (editor.contains(range.commonAncestorContainer)) {
      this.setEditorSelection(kind, range.cloneRange());
    }
  }

  updateRules(event: Event): void {
    this.workspace.settings.rules = this.serializedEditorHtml(event.target as HTMLElement);
  }

  updateParking(event: Event): void {
    this.workspace.settings.parking = this.serializedEditorHtml(event.target as HTMLElement);
  }

  private editor(kind: RichTextEditor): HTMLElement | undefined {
    return kind === 'rules' ? this.rulesContent?.nativeElement : this.parkingContent?.nativeElement;
  }

  private editorSelection(kind: RichTextEditor): Range | null {
    return kind === 'rules' ? this.rulesSelection : this.parkingSelection;
  }

  private selectedImage(kind: RichTextEditor): HTMLImageElement | null {
    return kind === 'rules' ? this.selectedRulesImage() : this.selectedParkingImage();
  }

  private setSelectedImage(kind: RichTextEditor, image: HTMLImageElement | null): void {
    const current = this.selectedImage(kind);
    if (current !== image) {
      current?.classList.remove('is-selected');
    }
    image?.classList.add('is-selected');

    if (kind === 'rules') {
      this.selectedRulesImage.set(image);
    } else {
      this.selectedParkingImage.set(image);
    }
  }

  private setEditorSelection(kind: RichTextEditor, selection: Range | null): void {
    if (kind === 'rules') {
      this.rulesSelection = selection;
    } else {
      this.parkingSelection = selection;
    }
  }

  private updateEditor(kind: RichTextEditor): void {
    const editor = this.editor(kind);
    if (editor) {
      if (kind === 'rules') {
        this.workspace.settings.rules = this.serializedEditorHtml(editor);
      } else {
        this.workspace.settings.parking = this.serializedEditorHtml(editor);
      }
    }
  }

  private serializedEditorHtml(editor: HTMLElement): string {
    const copy = editor.cloneNode(true) as HTMLElement;
    copy.querySelectorAll('.is-selected').forEach((element) => element.classList.remove('is-selected'));
    return sanitizeRichHtml(copy.innerHTML);
  }

}
