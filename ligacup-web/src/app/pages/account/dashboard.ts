import { AccountMailNotice, type Purpose } from './staging-mail';
import { AppearanceControls } from '../../shared/appearance-controls';
import { Component, computed, effect, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ConditionalFee } from '../../shared/conditional-fee';
import { RegistrationStatus } from '../../shared/registration-status';
import { paymentLabel } from '../../core/payment';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faChartSimple, faUsers, faClipboardList, faCalendarDays, faReceipt, faGear } from '@fortawesome/free-solid-svg-icons';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { classification, Account, Accounts, displayName, Entry, ManagedTeam, newProfile, Profile, validEmail } from '../../core/accounts';
import { validPassword } from '../../core/password-policy';
import { AuthService } from '../../core/auth.service';
import { countryName } from '../../core/countries';
import { price } from '../../core/commercial';
import { capacityText } from '../../core/i18n/capacity';
import { PasswordControl, PasswordInput } from '../../shared/password-input';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { Confirmation } from '../../shared/confirmation';
import { TeamFields, PersonFields, NewPassword } from './fields';

@Component({
  imports:[AppearanceControls,ConditionalFee,AccountMailNotice,RegistrationStatus,FontAwesomeModule,RouterLink,FormsModule,DatePipe,NgTemplateOutlet,TeamFields,PersonFields,NewPassword,PasswordControl,PasswordInput,ConfirmDialog],
  templateUrl:'./dashboard.html',changeDetection: ChangeDetectionStrategy.Eager,
styleUrls:['./forms.scss','./dashboard.scss']
})
export class Dashboard {
  readonly classification=classification;
  readonly a=inject(Accounts);
  readonly da=this.a.da;
  readonly auth=inject(AuthService);
  readonly confirm=inject(Confirmation);
  private readonly router=inject(Router);
  private readonly identity=this.auth.user()?.username;
  readonly account=signal<Account|null>(null);
  readonly name=computed(()=>displayName(this.account(),this.identity??'',this.da()?'Min konto':'My account'));
  readonly teams=signal<ManagedTeam[]>([]);
  readonly entries=signal<Entry[]>([]);
  readonly active=computed(()=>this.teams().filter(t=>!t.archivedUtc));
  readonly current=computed(()=>this.entries().filter(e=>!['Cancelled','Declined','Expired'].includes(e.status)));
  readonly pending=computed(()=>this.current().filter(e=>e.status==='Submitted'));
  readonly waiting=computed(()=>this.current().filter(e=>e.status==='Waiting'));
  readonly offers=computed(()=>this.current().filter(e=>e.canDecide));
  readonly upcoming=computed(()=>this.current().filter(e=>!this.past(e)&&e.status==='Accepted')
      .sort((a,b)=>(a.tournamentDateUtc??'~').localeCompare(b.tournamentDateUtc??'~')));
  readonly eventCount=computed(()=>new Set(this.upcoming().map(e=>e.tournamentId)).size);
  readonly previous=computed(()=>this.current().filter(e=>this.past(e)&&e.status==='Accepted'));
  readonly filter=signal<number|'Waiting'|'Submitted'|null>(null);
  readonly filtered=computed(()=>{
    const filter=this.filter();
    if(filter==='Waiting')return this.waiting();
    if(filter==='Submitted')return this.pending();
    return this.entries().filter(e=>!filter||e.managedTeamId===filter);
  });
  readonly payments=computed(()=>this.entries().filter(e=>e.paymentEnabled && e.payment &&
    (e.payment.canPay || e.payment.capturedMinor || e.payment.refundedMinor ||
      !['Free','NothingDue','Unavailable'].includes(e.payment.state))));
  readonly icons=[faChartSimple, faUsers, faClipboardList, faCalendarDays, faReceipt, faGear];
  private readonly route=inject(ActivatedRoute);
  readonly guideTabs=['overview','teams','registrations','tournaments','payments','settings'];
  readonly settingsPanel=this.guideTabs.indexOf('settings');
  readonly panel=signal(0);
  readonly tabs=computed(()=>this.da()?['Overblik','Mine hold','Mine tilmeldinger','Mine stævner','Betalinger og kvitteringer','Kontoindstillinger']:
    ['Overview','My teams','My registrations','My tournaments','Payments and receipts','Account settings']);
  readonly edit=signal<Profile|null>(null);
  private editId=0;
  private key=crypto.randomUUID();
  readonly busy=signal(false);
  readonly error=signal('');
  readonly feedback=signal('');
  readonly cap=computed(()=>capacityText[this.a.i.language()]);
  readonly price=price;
  readonly country=countryName;
  readonly mail=signal<{address:string;purpose:Purpose}|null>(null);
  email=''; currentPassword=''; emailPassword='';
  passwords={password:'',confirmation:''};

  constructor(){
    this.a.watchSession(()=>{
      if(this.account()?.verifiedUtc===null) {
        this.mail.set(null);
        void this.reload();
      }
    });
    effect(()=>{
      if(!this.identity || this.auth.user()?.username!==this.identity){
        this.account.set(null);this.teams.set([]);this.entries.set([]);this.edit.set(null);
        this.mail.set(null);this.email=this.currentPassword=this.emailPassword=this.passwords.password=this.passwords.confirmation='';
        if(this.auth.expired() || !this.identity)void this.router.navigate(['/login'],{queryParams:{returnUrl:this.router.url}});
        else if(!this.auth.isLoggedIn())void this.router.navigateByUrl('/login');
      }
    });
    this.route.queryParamMap.subscribe(params=>{
      const requested=Math.max(0,this.guideTabs.indexOf(params.get('view')??''));
      this.panel.set(this.account()?.verifiedUtc===null?this.settingsPanel:requested);
      const filter=params.get('filter');
      this.filter.set(requested!==2?null:filter==='Waiting'||filter==='Submitted'?filter:Number(filter)||null);
      if(!requested)this.edit.set(null);
    });
    void this.reload();
  }
  feeLabel(e:Entry){
    if(['Cancelled','Expired','Declined'].includes(e.status))
      return this.da()?'Tidligere oplyst gebyr':'Previously quoted fee';
    return this.da()?'Deltagergebyr':'Participation fee';
  }
  private past(e:Entry){
    if(e.endsUtc)return Date.parse(e.endsUtc)<Date.now();
    if(!e.tournamentDateUtc)return false;
    const day=new Date(e.tournamentDateUtc);
    return day.setHours(23,59,59,999)<Date.now();
  }
  reload(retry=false){
    return this.run(async()=>{
      await (retry?this.a.retry():this.a.ready);
      if(!this.a.enabled())return this.error.set(this.a.unavailable());
      await this.load();
    });
  }
  private async load(){
    const profile=await this.a.get<Account>('');
    if(this.identity!==this.auth.user()?.username)return;
    if(profile.verifiedUtc){
      const [teams,entries]=await Promise.all([this.a.get<ManagedTeam[]>('/teams'),this.a.get<Entry[]>('/entries')]);
      if(this.identity!==this.auth.user()?.username)return;
      this.teams.set(teams);this.entries.set(entries);
    }else this.panel.set(this.settingsPanel);
    this.account.set(profile);
  }
  private async run(task:()=>Promise<void>){
    if(this.busy())return;
    this.error.set('');this.feedback.set('');this.busy.set(true);
    try{await task();}catch(e){this.error.set(this.a.failure(e));}
    finally{this.busy.set(false);}
  }
  show(n:number,filter:number|'Waiting'|'Submitted'|null=null){
    void this.router.navigate([], {relativeTo:this.route,queryParams:n?{view:this.guideTabs[n],filter}:{},replaceUrl:true});
    this.mail.set(null);
    this.panel.set(n);this.filter.set(filter);this.edit.set(null);this.feedback.set('');this.error.set('');
    this.currentPassword=this.emailPassword=this.passwords.password=this.passwords.confirmation='';
    window.scrollTo(0,0);
    setTimeout(()=>document.getElementById('participant-title')?.focus({preventScroll:true}));
  }
  start(t?:ManagedTeam){
    this.editId=t?.id??0;this.key=crypto.randomUUID();
    this.edit.set(t?{...t}:newProfile());this.error.set('');
    setTimeout(()=>document.querySelector<HTMLInputElement>('app-team-fields input')?.focus());
  }
  async save(){
    const t=this.edit();
    if(!t||!TeamFields.valid(t))return this.error.set(this.da()?'Kontrollér holdtype, aldersgruppe, placering og holdoplysninger.':'Check team type, age group, location and team details.');
    await this.run(async()=>{
      if(this.editId)await this.a.put('/teams/'+this.editId,t);
      else await this.a.create(t,this.key);
      this.edit.set(null);await this.load();
    });
  }
  async remove(team:ManagedTeam,id:number,name:string){
    if(await this.confirm.ask((this.da()?'Fjern holdleder ':'Remove manager ')+name+'?'))
      await this.run(async()=>{
        await this.a.post('/teams/'+team.id+'/members/'+id+'/remove',{version:team.version});
        await this.load();
      });
  }
  async archive(team:ManagedTeam){
    if(await this.confirm.ask(this.da()?'Arkivér '+team.name+'? Tilmeldinger bevares.':'Archive '+team.name+'? Registrations are retained.'))
      await this.run(async()=>{await this.a.post('/teams/'+team.id+'/archive',{version:team.version});await this.load();});
  }
  readonly paymentLabel=paymentLabel;
  async decide(e:Entry,action:string,label:string){
    const note=action==='cancel'?(this.da()
      ? ' Du opgiver holdets plads. En eventuel betaling refunderes ikke automatisk. Arrangøren vurderer refundering særskilt.'
      : ' You give up this team’s place. Any payment is not automatically refunded. The organizer reviews refunds separately.'):'';
    if(await this.confirm.ask(label+' · '+e.name+' · '+e.category+'?'+note,action!=='accept'))
      await this.run(async()=>{await this.a.post('/entries/'+e.id,{action,expected:e.status});await this.load();});
  }
  settings(kind:'profile'|'email'|'password'|'resend'){
    this.mail.set(null);
    const u=this.account()!, da=this.da();
    const {password,confirmation}=this.passwords;
    if(kind==='password'&&!validPassword(password,confirmation))return this.error.set(this.a.i.t().users.passwordHint+(da?' Gentag den samme adgangskode.':' Repeat the same password.'));
    if(kind==='profile'&&!PersonFields.valid(u) || kind==='email'&&!validEmail(this.email))
      return this.error.set(da?'Kontrollér oplysningerne.':'Check the details.');
    return this.run(async()=>{
      if(kind==='profile'){
        await this.a.put('/profile',u);
        this.a.profileRevision.update(value => value + 1);
        this.feedback.set(da?'Oplysninger gemt.':'Details saved.');
      }else if(kind==='password'){
        await this.a.post('/password',{password:this.currentPassword,newPassword:password,confirmation});
        this.auth.forget();
      }else{
        const address=kind==='email'?this.email:u.email;
        await this.a.post('/'+kind,{email:address,language:this.a.i.language(),password:kind==='email'?this.emailPassword:undefined});
        this.emailPassword='';
        this.mail.set({address,purpose:kind==='email'?'ChangeEmail':'Verify'});
      }
    });
  }
}
