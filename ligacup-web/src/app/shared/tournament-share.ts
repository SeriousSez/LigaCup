import { Component, computed, ElementRef, inject, input, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { ApiService } from '../core/api.service';
import { I18nService } from '../core/i18n/i18n.service';
import { publicLink } from '../core/public-link';

@Component({
  selector: 'app-tournament-share',
  template: `
    <button type="button" class="outlined" aria-haspopup="dialog" (click)="open()">
      {{ organizer() ? tr('QR-kode til stævnet','Tournament QR code') : tr('Del','Share') }}
    </button>
    <dialog #dialog aria-labelledby="share-heading" [class.full]="full()" (close)="full.set(false)">
      <div class="bar">
        <h2 id="share-heading">{{ tr('Del stævnet','Share tournament') }}</h2>
        <button type="button" class="neutral" (click)="dialog.close()">{{ tr('Luk','Close') }}</button>
      </div>
      @if (code(); as qr) {
        <section class="poster">
          <div class="brand"><img src="/assets/liga-cup-logo.png" alt=""> LIGA CUP</div>
          <h2>{{ qr.title }}</h2>
          <img class="qr" [src]="qr.png" [alt]="tr('QR-kode til stævnet','Tournament QR code')">
          <strong>{{ tr('Scan og følg stævnet','Scan to follow the tournament') }}</strong>
          <p>{{ tr('Se kampprogram, baner, live-resultater og stillinger.','View schedules, pitches, live scores and standings.') }}</p>
          <a [href]="qr.url" target="_blank" rel="noopener noreferrer">{{ qr.url }}</a>
        </section>
        <div class="tools">
          <button type="button" class="primary" (click)="copy(qr.url)">{{ tr('Kopiér link','Copy link') }}</button>
          @if (nativeShare) {
            <button type="button" (click)="share(qr)">{{ tr('Del','Share') }}</button>
          }
          <button type="button" (click)="full.set(true)">{{ tr('Fuld skærm','Fullscreen') }}</button>
          @if (organizer()) {
            <a class="action outlined" [download]="qr.name + '.png'" [href]="qr.png">↓ PNG</a>
            <a class="action outlined" [download]="qr.name + '.svg'" [href]="qr.svg">↓ SVG</a>
            <button type="button" class="secondary" (click)="print()">{{ tr('Udskriv','Print') }}</button>
          }
        </div>
        @if (full()) {
          <button type="button" class="outlined exit" (click)="full.set(false)">{{ tr('Tilbage','Back') }}</button>
        }
      }
      <div role="status">{{ message() }}</div>
    </dialog>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host {display:inline-block;max-width:100%}
    dialog{border:0;border-radius:1rem;color:var(--text);padding:1rem;width:min(30rem,96vw);max-width:96vw;
      max-height:96dvh;overflow:auto;overflow-wrap:anywhere;overscroll-behavior:contain}
    dialog::backdrop{background:var(--scrim)}
    .bar,.brand,.tools{display:flex;align-items:center;gap:.5rem;flex-wrap:wrap}
    .bar{justify-content:space-between;border-bottom:1px solid var(--surface-line);padding-bottom:.5rem}
    .bar h2{font-size:1.05rem;margin:0}
    .poster{text-align:center;padding:1rem 0;color:var(--text)}
    .poster h2,.poster p{margin:.35rem 0}
    .poster strong{font-size:1.15rem}
    .poster a{display:inline-block;min-height:1.6rem;font-weight:650;user-select:all;text-decoration:underline}
    .brand{justify-content:center;font-weight:900;font-size:1.15rem;font-style:italic;letter-spacing:-.04em}
    .brand img{width:2.5rem;height:2.5rem;object-fit:contain}
    .qr{display:block;width:min(100%,17rem,34dvh);margin:auto;image-rendering:pixelated}
    .tools>*{flex:1 1 7.5rem;padding-inline:.5rem}
    [role=status]:not(:empty){padding:1rem .25rem .25rem}
    @media screen {
      .full[open]{display:grid;align-content:center;justify-items:center;position:fixed;inset:0;
        width:100vw;max-width:none;height:100dvh;max-height:none;border-radius:0;padding:0}
      .full .qr{width:min(100vw,78dvh)}
      .full .bar,.full .tools,.full .poster>:not(.qr),.full [role=status]{display:none}
      .full .poster{padding:0}
    }
    @media print {
      dialog[open]{display:block;position:absolute;inset:0 auto auto 0;margin:0;width:100%;max-width:none;
        max-height:none;overflow:visible;padding:0}
      dialog::backdrop{background:var(--surface)}
      .bar,.tools,.exit,[role=status]{display:none}
      .poster{padding:10mm 0;break-inside:avoid}
      .brand,.poster strong{font-size:21pt}
      .brand img{width:20mm;height:20mm}
      .poster h2{font-size:26pt;line-height:1.1;margin:7mm auto 0}
      .poster p,.poster a{font-size:15pt;margin:4mm auto;max-width:155mm}
      .qr{width:118mm}
    }
  `
})
export class TournamentShare {
  readonly id = input.required<number>();
  readonly organizer = input(false);
  readonly published = input(true);
  private readonly api = inject(ApiService);
  private readonly i = inject(I18nService);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  readonly full = signal(false);
  readonly nativeShare = typeof navigator.share === 'function';
  readonly message = signal('');
  private readonly generated = signal<{ id: number; title: string; url: string; name: string; png: string; svg: string } | null>(null);
  readonly code = computed(() => this.published() && this.generated()?.id === this.id() ? this.generated() : null);
  tr(da: string, en: string) { return this.i.language() === 'da' ? da : en; }

  async open() {
    this.generated.set(null);
    this.message.set(this.i.t().common.loading);
    this.dialog().nativeElement.showModal();
    const id = this.id();
    if (!this.published()) return this.unavailable();
    try {
      const url = publicLink(location.origin, id, !environment.production);
      const [link, {default: encode}] = await Promise.all([firstValueFrom(this.api.publicLink(id)), import('qrcode-generator')]);
      if (link.id !== id || this.id() !== id) return this.unavailable();
      const qr = encode(0, 'Q');
      qr.addData(url);
      qr.make();
      const scale = 32, margin = 4;
      const canvas = document.createElement('canvas');
      const count = qr.getModuleCount();
      canvas.width = canvas.height = (count + margin * 2) * scale;
      const ctx = canvas.getContext('2d')!;
      ctx.fillStyle = '#fff';
      ctx.fillRect(0, 0, canvas.width, canvas.height);
      ctx.fillStyle = '#000';
      for (let y = 0; y < count; y++) for (let x = 0; x < count; x++)
        if (qr.isDark(y, x)) ctx.fillRect((x + margin) * scale, (y + margin) * scale, scale, scale);
      this.generated.set({ id, title: link.title, url, name: 'liga-cup-' + id, png: canvas.toDataURL(),
        svg: 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(qr.createSvgTag(12, margin * 12)) });
      this.message.set('');
    } catch (error) {
      if ((error as {status?: number}).status === 404) this.unavailable();
      else this.message.set(this.tr('Linket kunne ikke hentes. Prøv igen.', 'Unable to load the link. Try again.'));
    }
  }

  private unavailable() {
    this.message.set(this.tr('Udgiv stævnet, før det offentlige link kan bruges.',
      'Publish the tournament before using the public link.'));
  }
  async copy(url: string) {
    try {
      await navigator.clipboard.writeText(url);
      this.message.set(this.tr('Link kopieret','Link copied'));
    } catch {
      this.message.set(this.tr('Markér linket, og kopiér det manuelt.','Select the link and copy it manually.'));
    }
  }
  async share({title, url}: {title: string; url: string}) {
    try { await navigator.share({ title, url }); }
    catch (error) { if ((error as Error).name !== 'AbortError') await this.copy(url); }
  }
  print() { window.print(); }
}
