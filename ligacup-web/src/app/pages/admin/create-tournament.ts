import { DatePipe, Location } from '@angular/common';
import { ChangeDetectorRef, Component, HostListener, inject, signal, ViewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiService } from '../../core/api.service';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { Editor, Publication, price } from '../../core/commercial';
import { PlanEditor, Venue, emptyVenue, emptyPlan, emptyCategory, minorUnits, moneyText } from '../../core/organizer';
import { Confirmation } from '../../shared/confirmation';
import { DateTimePicker } from '../../shared/date-time-picker';
import { SelectField } from '../../shared/select-field';
import { ImageUpload } from '../../shared/image-upload';
import { VenueEditor } from './venue-editor';
import { ContactEmails } from './contact-emails';

type Category=Editor['offerings'][number];
type Property='age'|'level'|'playingFormat';
@Component({
 imports:[FormsModule,RouterLink,DatePipe,DateTimePicker,SelectField,ImageUpload,VenueEditor,ContactEmails],
 templateUrl:'./event-planner.html',
 styles:`.steps,.actions{display:flex;flex-wrap:wrap;gap:.45rem;margin:1rem 0}.steps button[aria-current=step]{background:var(--forest);color:white}
  fieldset{min-width:0}.fields{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,14rem),1fr));gap:.9rem}
  .category,details{border-block-start:1px solid var(--surface-line);padding-block:.65rem}.category summary,details summary{cursor:pointer;min-height:44px;font-weight:650}
  .actions{align-items:center}.actions [role=status]{margin-inline-start:auto}h2{margin-block:.35rem 1rem}.hint{color:var(--text-muted)}.panel{margin-bottom:1rem}
  @media(max-width:600px){.steps{display:grid;grid-template-columns:1fr 1fr}.steps button{text-align:start}.actions{align-items:stretch}.actions button{flex:1 1 auto}}`
})
export class CreateTournament {
 readonly i=inject(I18nService);readonly t=this.i.t;readonly auth=inject(AuthService);
 private readonly route=inject(ActivatedRoute);private readonly router=inject(Router);private readonly location=inject(Location);
 private readonly http=inject(HttpClient);private readonly api=inject(ApiService);private readonly confirm=inject(Confirmation);
 private readonly changes=inject(ChangeDetectorRef);
 readonly base=environment.apiBaseUrl;private readonly url=this.base+'/api/admin/organizer';
 d=emptyPlan(); id=0;slug='';step=1; loaded=signal(false);busy=signal(false);message=signal('');error=signal('');
 private baseline='';
 private pendingCreate:{key:string;body:unknown;draft:PlanEditor}|null=null;
 private pendingKey(){return 'ligacup.pendingEvent.'+this.auth.user()?.username+'.'+this.auth.organization()?.id;}
 private remember(value:typeof this.pendingCreate){this.pendingCreate=value;
   try{if(value)sessionStorage.setItem(this.pendingKey(),JSON.stringify(value));else sessionStorage.removeItem(this.pendingKey());}catch{/* In-memory retry remains available. */}}
 get recoveryNeeded(){return !!this.pendingCreate;}
  readonly venues=signal<Venue[]>([]);creatingVenue:Venue|null=null;addingContact=false;
 @ViewChild(ContactEmails) contactForm?:ContactEmails;
 @ViewChild(VenueEditor) venueForm?:VenueEditor;
 readonly currencies=['DKK','EUR','SEK'].map(value=>({value,label:value}));
 readonly props:Property[]=['age','playingFormat','level'];
 readonly standards:Record<Property,string[]>={age:Array.from({length:15},(_,i)=>'U'+(i+5)),playingFormat:['3v3','5v5','8v8','11v11'],level:['A','B','C','D']};
 private presetKey(){return 'ligacup.categoryPresets.'+this.auth.user()?.username+'.'+this.auth.organization()?.id;}
 private loadPresets(){
   try{
     const stored=JSON.parse(localStorage.getItem(this.presetKey())??'null');
     for(const key of this.props){
       if(Array.isArray(stored?.[key]))this.standards[key]=this.presetValues(stored[key]);
     }
   }catch{/* Default choices remain available when browser storage is unavailable. */}
 }
 private presetValues(values:unknown[]):string[]{
   const valid=values.filter((value):value is string=>typeof value==='string').map(value=>value.trim())
     .filter(value=>value.length>0 && value.length<=40 && value!=='*');
   return [...new Set(valid)].slice(0,100);
 }
 updatePresets(key:Property,text:string){
   this.standards[key]=this.presetValues(text.split(','));
   try{localStorage.setItem(this.presetKey(),JSON.stringify(this.standards));}
   catch{this.error.set(this.tr('Valgene gælder kun i denne session.','These choices apply to this session only.'));}
 }
 readonly custom=new WeakMap<Category,Set<Property>>();
 readonly feeInputs=new Map<Category|'default',string>();
 readonly formatPrice=price;
 tr(da:string,en:string){return this.i.language()==='da'?da:en;}
 steps(){return [this.tr('Grundoplysninger','Basic information'),this.t().commercial.offerings,this.tr('Tilmelding','Registration'),
   this.tr('Praktisk information','Practical information'),this.tr('Gennemse og udgiv','Review and publish')];}
 constructor(){void this.load();this.route.queryParamMap.subscribe(params=>{const step=Number(params.get('step'));
   if(this.loaded() && step>=1 && step<=5 && !this.creatingVenue && !this.addingContact)void this.go(step);});}
 private async load(){
   try{
     this.loadPresets();
     const slug=this.route.snapshot.paramMap.get('slug');
     const [venues,contacts]=await Promise.all([firstValueFrom(this.http.get<Venue[]>(this.url+'/venues')),this.contacts()]);
     this.venues.set(venues);
     if(!slug){try{const raw=sessionStorage.getItem(this.pendingKey());if(raw){
       const pending=JSON.parse(raw);
       if(pending.key && pending.body && pending.draft?.planning){this.pendingCreate=pending;this.d=pending.draft;
         this.message.set(this.tr('Kontrollér den seneste lagring.','Recover the last save.'));}}}catch{/* A fresh draft remains usable. */}}
     this.d.contactOptions=contacts;
     if(slug){const cup=await firstValueFrom(this.api.getTournament(slug,true));const state=await firstValueFrom(this.http.get<PlanEditor>(this.base+'/api/admin/commercial/'+cup.tournament.id));this.accept(state);}
     this.step=Number(this.route.snapshot.queryParamMap.get('step'))||this.d.planning.wizardStep||1;
     this.step=Math.max(1,Math.min(5,this.step));this.baseline=this.signature();this.loaded.set(true);
   }catch{this.error.set(this.t().organization.listFailed);}
 }
 private contacts(){return firstValueFrom(this.http.get<Editor['contactOptions']>(this.url+'/contact-options'));}
 private accept(state:PlanEditor){this.d=state;this.id=state.preview.id;this.slug=state.preview.slug;this.feeInputs.clear();this.baseline=this.signature();}
 private signature(){return JSON.stringify([this.d,this.creatingVenue]);}
 dirty(){return this.loaded() && this.signature()!==this.baseline;}
 async canDeactivate(){if(this.busy() || this.venueForm?.busy())return false;
   if(this.contactForm && !await this.contactForm.canDeactivate())return false;
   return !this.dirty() || this.confirm.ask(this.t().workspace.discard);}
 @HostListener('window:beforeunload',['$event']) warn(e:BeforeUnloadEvent){if(this.dirty()||this.busy())e.preventDefault();}
 async go(n:number){if(this.busy() || this.recoveryNeeded || this.creatingVenue || this.addingContact)return;this.step=n;this.d.planning.wizardStep=n;this.message.set('');}
 venueOptions(){const p=this.d.planning;const options=this.venues().filter(v=>!v.archived).map(v=>({value:v.versionId,label:v.details.name}));
   if(p.venueVersionId && !options.some(o=>o.value===p.venueVersionId))options.unshift({value:p.venueVersionId,label:p.venueSnapshot!.name+' · '+this.tr('gemt version','saved version')});
   return options;}
 selectVenue(id:number){const v=this.venues().find(v=>v.versionId===id);if(!v)return;
   const available=v.details.pitches.filter(p=>p.active).map(p=>p.identifier);
   const pitches=this.d.planning.venueId===v.id?this.d.planning.pitches.filter(p=>available.includes(p)):available;
   Object.assign(this.d.planning,{venueVersionId:id,venueId:v.id,venueSnapshot:v.details,pitches});}
 newVenue(){this.creatingVenue=emptyVenue();}
 venueSaved(v:Venue){this.venues.update(rows=>[...rows,v]);this.creatingVenue=null;this.selectVenue(v.versionId);}
 togglePitch(id:string){const p=this.d.planning;p.pitches=p.pitches.includes(id)?p.pitches.filter(v=>v!==id):[...p.pitches,id];}
 suggest(o:Category){return [o.age,o.playingFormat,o.level].filter(Boolean).join(' · ');}
 add(copy?:Category){const o=copy?{...copy,id:0,competitionId:null}:emptyCategory();o.name=copy?o.name:this.suggest(o);this.d.offerings.push(o);}
 async remove(o:Category){if(await this.confirm.ask(this.t().common.confirmDelete))this.d.offerings=this.d.offerings.filter(v=>v!==o);}
 options(key:Property){return [...this.standards[key].map(value=>({value,label:value})),{value:'*',label:this.tr('Andet','Custom')}];}
 isCustom(o:Category,key:Property){return !!this.custom.get(o)?.has(key)||!!o[key]&&!this.standards[key].includes(o[key]!);}
 change(o:Category,key:Property,value:string,typing=false){const auto=!o.name||o.name===this.suggest(o);const set=this.custom.get(o)??new Set<Property>();
   if(!typing){if(value==='*')set.add(key);else set.delete(key);this.custom.set(o,set);}
   o[key]=value==='*'?'':value;if(auto)o.name=this.suggest(o);}
 text(o:Category|'default'){const d=this.d;return this.feeInputs.get(o)??moneyText(o==='default'?d.defaultFeeMinor:o.feeMinor,o==='default'?d.defaultCurrency:o.currency,this.i.language()==='da');}
 amount(o:Category|'default',value:string){this.feeInputs.set(o,value);const minor=minorUnits(value,o==='default'?this.d.defaultCurrency:o.currency)??-1;
   if(o==='default')this.d.defaultFeeMinor=minor;else o.feeMinor=minor;}
 fee(o:Category){return price({...o,feeMinor:o.inheritFee?this.d.defaultFeeMinor:o.feeMinor,currency:o.inheritFee?this.d.defaultCurrency:o.currency},this.i.locale());}
 toggleContact(id:number){this.d.contactIds=this.d.contactIds.includes(id)?this.d.contactIds.filter(v=>v!==id):[...this.d.contactIds,id];}
 async contactSaved(){try{this.d.contactOptions=await this.contacts();this.addingContact=false;this.changes.markForCheck();}
   catch{this.error.set(this.t().organization.listFailed);}}
 selectedContacts(){return this.d.contactOptions.filter(c=>!this.d.contactIds.length || this.d.contactIds.includes(c.id));}
 missing(){
   const d=this.d,p=d.planning,c=this.t().commercial;
   const invalidPeriod=(start:string|null,end:string|null)=>!!start&&!!end&&Date.parse(end)<=Date.parse(start);
   const fields:string[]=[];
   if(!p.name.trim())fields.push(c.publicTitle);
   if(d.resultsOnly)return fields;
   if(!p.tournamentDateUtc||d.endsUtc&&Date.parse(d.endsUtc)<Date.parse(p.tournamentDateUtc))fields.push(c.dates);
   if(!(d.venue?.trim()||p.venueSnapshot))fields.push(c.venue);
   if(!d.offerings.some(o=>o.active) || d.offerings.some(o=>!o.name.trim()&&!this.suggest(o)))fields.push(c.offerings);
   if(!this.selectedContacts().length)fields.push(c.contacts);
   if(d.defaultFeeMinor<0 || d.offerings.some(o=>!o.inheritFee&&o.feeMinor<0))fields.push(c.fee);
   if((d.defaultCapacity??0)<0 || d.offerings.some(o=>!o.inheritCapacity&&(o.capacity??0)<0))fields.push(c.capacity);
   if(invalidPeriod(d.opensUtc,d.closesUtc) || d.offerings.some(o=>invalidPeriod(o.opensUtc??d.opensUtc,o.closesUtc??d.closesUtc)))fields.push(c.registration);
   return fields;
 }
 async save(publication:Publication=this.d.publication):Promise<boolean>{
   if(this.busy() || this.creatingVenue || this.addingContact)return false;
   if(!this.d.planning.name.trim()){this.error.set(this.t().adminHome.nameRequired);return false;}
   if(this.d.defaultFeeMinor<0 || this.d.offerings.some(o=>!o.inheritFee&&o.feeMinor<0)){this.error.set(this.t().commercial.invalid+' · '+this.t().commercial.fee);return false;}
   this.busy.set(true);this.error.set('');this.message.set('');
   const {preview,required,contactOptions,planning,defaultFeeMinor,defaultCurrency,defaultCapacity,...listing}=this.d;
   const body={...planning,wizardStep:this.step,defaultFeeMinor,defaultCurrency,defaultCapacity,listing:{...listing,publication,
       offerings:listing.offerings.map((o,sortOrder)=>({...o,feeMinor:o.inheritFee?0:o.feeMinor,capacity:o.inheritCapacity?null:o.capacity,name:o.name.trim()||this.suggest(o),sortOrder}))}};
   try{
     if(!this.id && !this.pendingCreate)this.remember({key:crypto.randomUUID(),body:structuredClone(body),draft:structuredClone(this.d)});
     const pending=this.pendingCreate;
     const state=await firstValueFrom(this.http.post<PlanEditor>(this.url+'/events/'+this.id,pending?.body??body,
       pending?{headers:{'Idempotency-Key':pending.key}}:{}));
     if(pending)this.remember(null);
     this.accept(state);this.message.set(this.t().common.saved);
     if(!this.route.snapshot.paramMap.get('slug'))this.location.replaceState('/admin/org/plan/'+encodeURIComponent(this.slug));
     return true;
   }catch(e){const err=e as HttpErrorResponse;const field=Object.keys(err.error?.errors??{})[0];
     if(err.status>=400 && err.status<500 && err.status!==408)this.remember(null);
     this.error.set(err.status===409?this.t().commercial.conflict:this.t().organization.changeFailed+(field?' · '+field:''));return false;
   }finally{this.busy.set(false);}
 }
 async preview(){if((!this.id || this.dirty()) && !await this.save())return;await this.router.navigate(['/preview',this.slug]);}
 rich(value:string|null){return /<[a-z][\s\S]*?>/i.test(value??'');}
 async editContent(section:'rules'|'parking'){
   if((!this.id || this.dirty()) && !await this.save())return;
   await this.router.navigate(['/admin/tournaments',this.slug,section]);
 }
 async closeContact(){if(!this.contactForm || await this.contactForm.canDeactivate())this.addingContact=false;}
 async withdraw(){if(await this.confirm.ask(this.t().commercial.unpublish+'?'))await this.save('Unpublished');}
 async publish(){if(await this.confirm.ask(this.t().commercial.publish+'?'))await this.save('Published');}
 async upload(file:File){if(!this.id && !await this.save())return;this.busy.set(true);
   try{const r=await firstValueFrom(this.api.uploadRulesImage(file,this.id));this.d.coverUrl=new URL(r.url).pathname;}
   catch{this.error.set(this.t().setup.rulesImageUploadFailed);}finally{this.busy.set(false);}}
 async prepare(index:number){if((this.dirty()||!this.id)&&!await this.save())return;
   const o=this.d.offerings[index];this.busy.set(true);
   try{const r=await firstValueFrom(this.http.post<{slug:string}>(this.url+'/events/'+this.id+'/categories/'+o.id+'/prepare?version='+this.d.version,{}));
     this.busy.set(false);await this.router.navigate(['/admin/tournaments',r.slug,'teams']);}
   catch{this.error.set(this.t().organization.changeFailed);}finally{this.busy.set(false);}}
}
