import { Component, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';

@Component({selector:'app-image-upload',template:`
  <div class="stack"><strong>{{ label() }}</strong>
    @if (src()) { <img [src]="src()" [alt]="label()"> }
    <input hidden #picker type="file" accept="image/png,image/jpeg,image/gif,image/webp" (change)="choose(picker)">
    <div class="row"><button class="outlined" type="button" [disabled]="busy()" [attr.aria-busy]="busy()" (click)="picker.click()">{{ src() ? tr('Udskift billede','Replace image') : tr('Vælg billede','Choose image') }}</button>
    @if(src()){<button class="danger" type="button" [disabled]="busy()" (click)="remove.emit()">{{ t().commercial.remove }}</button>}</div>
    @if(busy()){<progress [attr.aria-label]="label()"></progress>}
    @if(error()){<p role="alert">{{ error() }}</p>}
  </div>`,changeDetection: ChangeDetectionStrategy.Eager,
styles:'img{max-width:100%;max-height:12rem;object-fit:contain;justify-self:start}'})
export class ImageUpload {
  readonly label=input.required<string>(); readonly src=input<string|null>(null); readonly busy=input(false);
  readonly selected=output<File>(); readonly remove=output<void>(); readonly error=signal('');
  readonly i=inject(I18nService); readonly t=this.i.t;
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  choose(input:HTMLInputElement){
    const file=input.files?.[0]; input.value=''; this.error.set('');
    if(!file)return;
    if(!['image/png','image/jpeg','image/gif','image/webp'].includes(file.type) || !file.size || file.size>5*1024*1024){
      this.error.set(this.tr('Vælg PNG, JPEG, GIF eller WebP på højst 5 MB.','Choose a PNG, JPEG, GIF or WebP up to 5 MB.'));return;
    }
    this.selected.emit(file);
  }
}
