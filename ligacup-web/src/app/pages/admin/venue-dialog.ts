import { AfterViewInit, Component, ElementRef, OnDestroy, ViewChild, inject, input, output, ChangeDetectionStrategy } from '@angular/core';
import { Venue } from '../../core/organizer';
import { I18nService } from '../../core/i18n/i18n.service';
import { Confirmation } from '../../shared/confirmation';
import { VenueEditor } from './venue-editor';

@Component({selector:'app-venue-dialog',imports:[VenueEditor],template:`
  <dialog #panel aria-labelledby="venue-dialog-title" (cancel)="$event.preventDefault(); dismiss()">
    <header><h2 id="venue-dialog-title">{{ venue().id ? (da()?'Rediger spillested':'Edit venue') : (da()?'Nyt spillested':'New venue') }}</h2>
      <button class="neutral icon-button" type="button" [attr.aria-label]="i.t().workspace.close" (click)="dismiss()">×</button></header>
    <app-venue-editor [venue]="venue()" (saved)="finish($event)" (cancel)="dismiss()" />
  </dialog>`,changeDetection: ChangeDetectionStrategy.Eager,
styles:`dialog{width:min(43rem,calc(100vw - 1rem));max-height:90dvh;padding:0;border:1px solid var(--surface-line);border-radius:.85rem;color:var(--text);background:var(--surface);overscroll-behavior:contain}
  dialog::backdrop{background:var(--scrim)}header{display:flex;align-items:center;justify-content:space-between;padding:.8rem 1.15rem;border-bottom:1px solid var(--surface-line)}
  h2{margin:0}app-venue-editor{display:block;padding:1rem}`})
export class VenueDialog implements AfterViewInit,OnDestroy {
  readonly venue=input.required<Venue>();readonly saved=output<Venue>();readonly cancel=output<void>();
  readonly i=inject(I18nService);private confirm=inject(Confirmation);private initial='';
  readonly trigger=input<HTMLElement|null>(null);private returnTo:HTMLElement|null=null;
  @ViewChild('panel',{static:true}) panel!:ElementRef<HTMLDialogElement>;
  @ViewChild(VenueEditor) editor?:VenueEditor;
  da(){return this.i.language()==='da';}
  ngAfterViewInit(){this.initial=JSON.stringify(this.venue());this.returnTo=this.trigger()??document.activeElement as HTMLElement;this.panel.nativeElement.showModal();}
  ngOnDestroy(){this.panel.nativeElement.close();}
  private close(){this.panel.nativeElement.close();requestAnimationFrame(()=>{if(this.returnTo?.isConnected)this.returnTo.focus();});}
  finish(venue:Venue){this.close();this.saved.emit(venue);}
  async dismiss(){
    if(this.editor?.busy() || this.initial!==JSON.stringify(this.venue()) && !await this.confirm.ask(this.i.t().workspace.discard))return;
    this.close();this.cancel.emit();
  }
}
