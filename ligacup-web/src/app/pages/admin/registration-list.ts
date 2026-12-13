import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AdminSetup } from './admin-setup';
import { capacityText } from '../../core/i18n/capacity';
import { registrationText } from '../../core/i18n/registration';
import { Allocation, Fee, RegistrationStatus } from '../../core/registration';
import { countryName } from '../../core/countries';
import { price } from '../../core/commercial';
import { Confirmation } from '../../shared/confirmation';
import { SelectField } from '../../shared/select-field';

interface Entry extends Fee {
  id:number; name:string; category:string; offeringId:number|null; allocation:Allocation; expiresUtc:string|null;
  contactName:string|null; email:string|null; phone:string|null;
}
interface RegistrationRow {
  reference:string; club:string; country:string; createdUtc:string; status:RegistrationStatus;
  contactName:string; email:string; phone:string; notes:string|null; teams:Entry[];
}
interface Policy {
  capacity:number|null; inheritCapacity:boolean; waitingList:boolean|null; waitingLimit:number|null;
  inheritWaitingLimit:boolean; offerMinutes:number|null;
}
interface Category extends Policy {
  id:number; name:string; limit:number|null; occupied:number; reserved:number; waiting:number;
  remaining:number|null; over:number; queue:number[];
}
interface Dashboard {
  version:number; defaultCapacity:number|null; defaultWaitingList:boolean; defaultWaitingLimit:number|null;
  defaultOfferMinutes:number; categories:Category[];
}
@Component({
  imports:[DatePipe, FormsModule, SelectField], templateUrl:'./registration-list.html',
  styles:`article{border-top:1px solid var(--surface-line);padding-block:1rem;overflow-wrap:anywhere}h3{margin:0}
  .metrics,.actions{display:flex;flex-wrap:wrap;gap:.65rem;align-items:center}.metrics{margin:.5rem 0}
  .metrics span{background:var(--surface-alt,#f3f5ef);padding:.35rem .65rem;border-radius:.35rem}
  .policy{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,13rem),1fr));gap:1rem;margin:1rem 0}
  .policy label{display:grid;align-content:start;gap:.35rem}.policy .check{display:flex;align-items:center;gap:.4rem}
  li{margin-block:.75rem}.over{color:#882f25;font-weight:700}section{margin-bottom:1rem}`
})
export class RegistrationList {
  private readonly workspace = inject(AdminSetup);
  private readonly http = inject(HttpClient);
  private readonly confirm = inject(Confirmation);
  private readonly router = inject(Router);
  readonly i = this.workspace.i18n;
  readonly s = computed(()=>registrationText[this.i.language()]);
  readonly c = computed(()=>capacityText[this.i.language()]);
  readonly price = price;
  readonly countryName = countryName;
  readonly rows = signal<RegistrationRow[]|null>(null);
  readonly board = signal<Dashboard|null>(null);
  readonly busy = signal(false);
  readonly notice = signal<'updated'|'failed'|null>(null);
  readonly editing = signal<number|null>(null);
  draft!:Policy;
  private generation = 0;
  private get url(){return environment.apiBaseUrl+'/api/admin/registrations/'+encodeURIComponent(this.workspace.slug());}
  constructor(){ effect(()=>{this.workspace.slug(); untracked(()=>void this.reload());}); }
  async reload(){
    const generation = ++this.generation;
    this.busy.set(true); this.editing.set(null); this.notice.set(null); this.rows.set(null); this.board.set(null);
    const url = this.url;
    try {
      let board:Dashboard|null = null;
      try { board = await firstValueFrom(this.http.post<Dashboard>(url+'/capacity',{})); }
      catch(e){ if(!(e instanceof HttpErrorResponse && e.status===404)) throw e; }
      const rows = await firstValueFrom(this.http.get<RegistrationRow[]>(url));
      if(generation === this.generation){ this.board.set(board); this.rows.set(rows); }
    } catch { if(generation===this.generation) this.notice.set('failed'); }
    finally { if(generation===this.generation) this.busy.set(false); }
  }
  edit(category?:Category){
    const b = this.board()!;
    this.draft = category ? {...category} : {capacity:b.defaultCapacity, inheritCapacity:false, waitingList:b.defaultWaitingList,
      waitingLimit:b.defaultWaitingLimit, inheritWaitingLimit:false, offerMinutes:b.defaultOfferMinutes};
    this.editing.set(category?.id ?? 0);
  }
  async command(path:string, body:unknown = {}){
    if(this.busy()) return;
    this.busy.set(true); this.notice.set(null);
    try {
      await firstValueFrom(this.http.post(this.url+path,body));
      await this.reload();
      if(this.rows()) this.notice.set('updated');
    } catch { this.notice.set('failed'); }
    finally { this.busy.set(false); }
  }
  save(){
    const {capacity,inheritCapacity,waitingList,waitingLimit,inheritWaitingLimit,offerMinutes} = this.draft;
    return this.command('/settings',{version:this.board()!.version,offeringId:this.editing() || null,
      capacity,inheritCapacity,waitingList,waitingLimit,inheritWaitingLimit,offerMinutes});
  }
  eligible(e:Entry){return !['Cancelled','Declined','Expired'].includes(e.allocation);}
  hasEligible(row:RegistrationRow){return row.teams.some(e=>this.eligible(e));}
  async cancel(row:RegistrationRow, team?:Entry){
    if(await this.confirm.ask((team ? this.c().confirmTeam : this.c().confirmAll)+' '+(team?.name ?? row.reference)))
      await this.command('/'+encodeURIComponent(row.reference)+(team?'/teams/'+team.id:'')+'/cancel');
  }
  position(e:Entry){return (this.board()?.categories.find(c=>c.id===e.offeringId)?.queue.indexOf(e.id) ?? -1)+1;}
  async openOffer(id:number){
    if(this.busy()) return;
    this.busy.set(true);
    try{
      const info = await firstValueFrom(this.http.post<{credential:string}>(this.url+'/teams/'+id+'/offer-access',{}));
      await this.router.navigate(['/registration/place-offer'],{info});
    } catch {this.notice.set('failed');} finally {this.busy.set(false);}
  }
}
