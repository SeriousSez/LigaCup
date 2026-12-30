import { HttpClient } from '@angular/common/http';
import { NotificationSettings } from "./notification-settings";
import { viewChild, Component, HostListener, computed, inject, input, output, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { OrganizationContact, Purpose } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { environment } from '../../../environments/environment';
import { Confirmation } from '../../shared/confirmation';
import { SelectField } from '../../shared/select-field';
import { StatusToast } from '../../shared/status-toast';

@Component({
 selector:'app-contact-emails', imports:[NotificationSettings,FormsModule,SelectField,StatusToast],
 template:`@if(!embedded()){<header class="page-head"><h1>{{ c().contactOrg }}</h1><button class="outlined" (click)="edit(blank())">{{ c().newContact }}</button></header>}
 @if(!embedded() || manage()){<section class="panel stack">@for(row of rows();track row.id){<div class="contact"><div><strong>{{ row.email }}</strong><p>{{ row.label }} · {{ c()[row.purpose] }}</p></div>
 <button class="outlined" (click)="edit(row)">{{ t().common.edit }}</button></div>}</section>}
 @if(draft();as d){<fieldset class="panel stack" [disabled]="busy()">
 <label>{{ c().email }}<input type="email" required maxlength="200" [(ngModel)]="d.email" (ngModelChange)="d.verified=false;d.primaryPublic=false"></label>
 <label>{{ c().label }}<input maxlength="80" [(ngModel)]="d.label"></label>
 <label>{{ c().purpose }}<app-select [label]="c().purpose" [options]="options()" [(ngModel)]="d.purpose" /></label>
 @for(flag of flags;track flag.key){<label class="row"><input type="checkbox" [ngModel]="d[flag.key]" (ngModelChange)="setFlag(d,flag.key,$event)"
   [disabled]="(flag.key==='tournamentDefault' && !d.tournamentEligible) || (flag.key==='primaryPublic' && !(d.isPublic && d.active && d.verified))">{{ c()[flag.text] }}</label>}
 <div><button class="primary" [attr.aria-busy]="busy()" [disabled]="!dirty()" (click)="save()">{{ c().save }}</button></div></fieldset>}
 @if(!embedded() && !draft()){<app-notification-settings/>}
 @if(error()){<p role="alert">{{ error() }} <button class="outlined" (click)="reload()">{{ t().editing.reload }}</button></p>}
 @if(saved()){<app-status-toast [message]="t().common.saved" (dismissed)="saved.set(false)" />}`,
 changeDetection: ChangeDetectionStrategy.Eager,
 styles:`.contact{display:flex;justify-content:space-between;align-items:center;gap:1rem;border-bottom:1px solid var(--surface-line);overflow-wrap:anywhere}.row input{width:auto}.panel{margin-block:1rem}`
})
export class ContactEmails {
 readonly notifications=viewChild(NotificationSettings);
 readonly embedded=input(false);readonly manage=input(false);readonly changed=output<void>();
 readonly t=inject(I18nService).t;readonly c=computed(()=>this.t().commercial);
 readonly rows=signal<OrganizationContact[]>([]);readonly draft=signal<OrganizationContact|null>(null);
 readonly busy=signal(false);readonly error=signal('');readonly saved=signal(false);
 readonly flags=[{key:'active',text:'active'},{key:'verified',text:'verified'},{key:'isPublic',text:'publicEmail'},{key:'primaryPublic',text:'primary'},
   {key:'tournamentEligible',text:'tournamentEligible'},{key:'tournamentDefault',text:'tournamentDefault'}] as const;
 readonly options=computed(()=>(['General','Tournament','Registration','Payment','Operational'] as Purpose[]).map(value=>({value,label:this.c()[value]})));
 private readonly url=environment.apiBaseUrl+'/api/admin/organization/contacts';private readonly http=inject(HttpClient);private readonly confirm=inject(Confirmation);private baseline='';
 ngOnInit(){if(this.embedded() && !this.manage()){const row=this.blank();this.baseline=JSON.stringify(row);this.draft.set(row);}else void this.load();}
 blank():OrganizationContact{return {id:0,email:'',label:'',active:true,verified:false,isPublic:false,primaryPublic:false,tournamentEligible:false,tournamentDefault:false,purpose:'General'};}
 setFlag(row:OrganizationContact, key:typeof this.flags[number]['key'], value:boolean){
   row[key]=value;
   if(!row.tournamentEligible)row.tournamentDefault=false;
   if(!(row.isPublic && row.active && row.verified))row.primaryPublic=false;
 }
 async edit(row:OrganizationContact){if(!await this.canDeactivate())return;this.baseline=JSON.stringify(row);this.draft.set(structuredClone(row));this.error.set('');}
 dirty(){return !!this.draft()&&JSON.stringify(this.draft())!==this.baseline;}
 canDeactivate(){return !this.busy()&&(!(this.dirty()||this.notifications()?.dirty())||this.confirm.ask(this.t().workspace.discard));}
 @HostListener('window:beforeunload',['$event']) warn(e:BeforeUnloadEvent){if(this.dirty()||this.notifications()?.dirty())e.preventDefault();}
 private async load(){try{this.rows.set(await firstValueFrom(this.http.get<OrganizationContact[]>(this.url)));}catch{this.error.set(this.t().organization.listFailed);}}
 async reload(){if(await this.canDeactivate()){this.error.set('');this.draft.set(null);await this.load();}}
 async save(){if(this.busy())return;this.busy.set(true);this.error.set('');this.saved.set(false);
 try{const row=await firstValueFrom(this.http.post<OrganizationContact>(this.url,this.draft()));this.baseline=JSON.stringify(row);this.draft.set(row);await this.load();if(!this.embedded())this.draft.set(null);this.saved.set(true);this.changed.emit();}
 catch{this.error.set(this.t().organization.changeFailed);}finally{this.busy.set(false);}}
}
