import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, ElementRef, computed, inject, input, output, signal, viewChild, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { I18nService } from '../../core/i18n/i18n.service';
import { ActionMenu } from '../../shared/action-menu';

type Action = 'suspend'|'ban'|'close'|'reactivate'|'revoke'|'verify'|'reset';
interface Audit {
  id:number; actorId:number; action:Action|'deactivate'|'setPassword'|'update'|'delete';
  atUtc:string; reason?:string; untilUtc?:string;
}
interface Management {
  id:number; revision:string; status:'closed'|'active'|'inactive'|'suspended'|'banned';
  suspendedUntilUtc?:string; verified:boolean; mail:boolean; self:boolean; requiredOwner:boolean;
  archiveCount:number; history:Audit[]; more:boolean;
}

@Component({
  selector:'app-account-management', imports:[ActionMenu,DatePipe,FormsModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  templateUrl:'./account-management.html', styleUrl:'./account-management.scss'
})
export class AccountManagement {
  readonly id = input.required<number>();
  readonly name = input.required<string>();
  readonly platform = input(false);
  readonly changed = output<void>();
  readonly i = inject(I18nService);
  private readonly http = inject(HttpClient);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('panel');
  private readonly endpoint = computed(() => environment.apiBaseUrl + '/api/admin/' +
    (this.platform() ? 'users' : 'website-users') + '/' + this.id() + '/management');
  readonly data = signal<Management|null>(null);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  readonly action = signal<Action>('revoke');
  readonly disciplinary = computed(() => ['suspend','ban','close'].includes(this.action()));
  readonly labels = computed(() => ({
    suspend:this.tr('Suspendér midlertidigt','Suspend temporarily'),
    ban:this.tr('Udeluk på ubestemt tid','Ban indefinitely'),
    reactivate:this.tr('Genaktivér konto','Reactivate account'),
    revoke:this.tr('Log ud på alle enheder','Sign out on all devices'),
    verify:this.tr('Gensend bekræftelsesmail','Resend verification email'),
    reset:this.tr('Send link til ny adgangskode','Send password reset link'),
    close:this.tr('Luk konto permanent','Close account permanently'),
    update:this.tr('Kontodata ændret','Account updated'), deactivate:this.tr('Konto deaktiveret','Account deactivated'),
    delete:this.tr('Konto slettet','Account deleted'), setPassword:this.tr('Adgangskode ændret','Password changed')
  }));
  readonly actions = computed(() => {
    const d = this.data();
    const list: Action[] = [];
    if (!d || d.self || d.status==='closed') return list;
    if (d.status!=='active') list.push('reactivate');
    if (d.status==='active' && d.mail) list.push(d.verified ? 'reset' : 'verify');
    list.push('revoke');
    if (!d.requiredOwner) {
      if (d.status==='active') list.push('suspend');
      if (d.status!=='banned') list.push('ban');
      list.push('close');
    }
    return list;
  });
  reason = '';
  until = '';
  confirmId = '';

  ngOnInit() { void this.load(); }
  tr(da:string,en:string) { return this.i.language()==='da'?da:en; }
  status(d:Management) {
    return {active:this.tr('Aktiv','Active'),inactive:this.tr('Deaktiveret','Deactivated'),closed:this.tr('Lukket','Closed'),
      suspended:this.tr('Suspenderet','Suspended'),banned:this.tr('Udelukket','Banned')}[d.status];
  }
  async load(older=false) {
    const previous = older ? this.data()?.history : undefined;
    this.busy.set(true);
    this.error.set('');
    try {
      const cursor = previous?.at(-1)?.id;
      const d = await firstValueFrom(this.http.get<Management>(this.endpoint(), {params:cursor ? {before:cursor} : {}}));
      if (previous && this.data()?.revision===d.revision) d.history = [...previous,...d.history];
      else if (previous) { await this.load(); return; }
      this.data.set(d);
    } catch (e) {
      this.data.set(null);
      this.error.set(e instanceof HttpErrorResponse && e.status===403 ?
        this.tr('Denne konto kræver en platformadministrator.','This account requires a platform administrator.') :
        this.tr('Kunne ikke hente kontohistorikken.','Could not load account history.'));
    } finally { this.busy.set(false); }
  }
  ask(action:Action) {
    if (this.busy()) return;
    this.reason = this.until = this.confirmId = '';
    this.error.set('');
    this.notice.set('');
    this.action.set(action);
    // Let the action menu close and restore focus before opening the modal.
    queueMicrotask(() => this.dialog().nativeElement.showModal());
  }
  valid() {
    return !this.busy() && (!this.disciplinary() || !!this.reason.trim()) &&
      (this.action()!=='suspend' || Date.parse(this.until)>Date.now()) &&
      (this.action()!=='close' || this.confirmId===String(this.id()));
  }
  async apply() {
    if (!this.valid()) return;
    this.busy.set(true);
    const action = this.action();
    try {
      await firstValueFrom(this.http.post(this.endpoint(), {action,revision:this.data()!.revision,confirmed:true,
        reason:this.disciplinary()?this.reason.trim():null,language:this.i.language(),
        untilUtc:action==='suspend'?new Date(this.until).toISOString():null,confirmId:action==='close'?this.id():null},
        {headers:{'Idempotency-Key':crypto.randomUUID()}}));
      this.notice.set(action==='reset'||action==='verify' ? this.tr('E-mail sat i kø.','Email queued.') :
        this.tr('Kontoen er opdateret.','Account updated.'));
      this.changed.emit();
    } catch (e) {
      this.notice.set('');
      this.error.set(e instanceof HttpErrorResponse && e.status===429 ?
        this.tr('Vent, før du prøver igen.','Please wait before trying again.') :
        this.tr('Handlingen kunne ikke bekræftes. Genindlæs og kontrollér historikken.',
          'Could not confirm the action. Reload and check the history.'));
      return;
    } finally {
      this.dialog().nativeElement.close();
      this.busy.set(false);
    }
    await this.load();
  }
  cancel() { if (!this.busy()) this.dialog().nativeElement.close(); }
}
