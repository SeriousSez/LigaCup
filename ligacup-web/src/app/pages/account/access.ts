import { AccountMailNotice } from './staging-mail';
import { HttpErrorResponse } from '@angular/common/http';
import { takeAccountLink } from '../../core/account-link';
import { Component, computed, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { classification, Accounts, newProfile, validEmail } from '../../core/accounts';
import { validPassword } from '../../core/password-policy';
import { AuthService } from '../../core/auth.service';
import { safeReturnUrl } from '../../core/login-destination';
import { countryName } from '../../core/countries';
import { PasswordInput, PasswordControl } from '../../shared/password-input';
import { WizardSteps } from '../../shared/wizard-steps';
import { NewPassword, PersonFields, TeamFields } from './fields';

@Component({
  imports:[AccountMailNotice,RouterLink,FormsModule,WizardSteps,PasswordControl,PasswordInput,NewPassword,PersonFields,TeamFields],
  templateUrl:'./access.html',changeDetection: ChangeDetectionStrategy.Eager,
styleUrls:['./forms.scss','./access.scss']
})
export class Access {
  readonly classification=classification;
  readonly a=inject(Accounts);
  readonly auth=inject(AuthService);
  readonly da=this.a.da;
  readonly action=inject(ActivatedRoute).snapshot.data['action'] as 'signup'|'verify'|'forgot'|'reset'|'confirm-email';
  readonly returnUrl=safeReturnUrl(inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl'));
  private token='';
  readonly invalidLink=signal(false);
  readonly signInFirst=signal(false);
  readonly verifiedAccount=signal<string|null>(null);
  readonly continueToAccount=computed(()=>!!this.verifiedAccount() && this.verifiedAccount()===this.auth.user()?.username);
  readonly step=signal(1);
  readonly busy=signal(false);
  readonly problem=signal('');
  readonly done=signal(false);
  readonly resent=signal(false);
  readonly person={firstName:'',lastName:'',phone:'',email:''};
  readonly passwords={password:'',confirmation:''};
  readonly team=newProfile();
  readonly countryName=countryName;
  readonly labels=computed(()=>this.da()?['Opret konto','Opret dit hold','Gennemse','Bekræft e-mail']:['Create account','Create your team','Review','Verify email']);
  readonly steps=computed(()=>this.labels().map((title,i)=>({title,done:i+1<this.step(),canNavigate:i+1<this.step() && this.step()<4 && !this.busy()})));
  readonly title=computed(()=>({
    signup:this.step()===3?(this.da()?'Tjek dine oplysninger':'Review your details'):this.labels()[this.step()-1],
    forgot:this.da()?'Glemt adgangskode?':'Forgot your password?',
    reset:this.da()?'Nulstil adgangskode':'Reset password',
    verify:this.da()?'Bekræft din e-mail':'Verify your email',
    'confirm-email':this.da()?'Bekræft ny e-mail':'Confirm new email'
  })[this.action]);

  constructor(){
    const info=inject(Router).currentNavigation()?.extras.info;
    const link=takeAccountLink(this.action);
    if(link) {
      this.token=link.token;
      if(link.language) this.a.i.setLanguage(link.language);
    }
    else if(this.a.staging() && typeof info==='string') this.token=info;
    if(this.action==='verify' && !this.token)this.invalidLink.set(true);
  }
  async verify(){
    if(this.action!=='verify' || !this.token || this.busy() || this.done())return;
    this.busy.set(true);
    this.problem.set('');
    try {
      const username=await this.auth.verifyEmail(this.token);
      this.token='';
      this.verifiedAccount.set(username);
      this.done.set(true);
    }catch(e){
      if(e instanceof HttpErrorResponse && e.error?.errors?.token){
        this.token='';
        this.invalidLink.set(true);
      }else if(e instanceof HttpErrorResponse && e.error?.errors?.signInFirst){
        this.signInFirst.set(true);
      }else this.problem.set(this.a.failure(e));
    }finally{this.busy.set(false);}
  }
  go(n:number){
    this.problem.set('');this.step.set(n);
    window.scrollTo(0,0);
    setTimeout(()=>document.getElementById('access-title')?.focus());
  }
  async submit(resend=false){
    if(this.action==='verify' || this.busy() || (this.done() && !resend) || (this.step()===4 && !resend))return;
    const da=this.da(), lang=this.a.i.language(), email=this.person.email;
    const {password,confirmation}=this.passwords;
    this.problem.set('');
    if(this.action==='signup' && this.step()===1 || this.action==='forgot'){
      if(!validEmail(email))return this.problem.set(da?'Angiv en gyldig e-mailadresse.':'Enter a valid email address.');
    }
    if(this.action==='signup' && this.step()===1 || this.action==='reset'){
      if(!validPassword(password,confirmation))return this.problem.set(this.a.i.t().users.passwordHint+(da?' Gentag den samme adgangskode.':' Repeat the same password.'));
    }
    if(this.action==='signup' && !resend){
      if(this.step()===1){
        if(!PersonFields.valid(this.person))return this.problem.set(da?'Kontrollér navn og telefonnummer.':'Check your name and phone number.');
        return this.go(2);
      }
      if(!TeamFields.valid(this.team))return this.problem.set(da?'Kontrollér holdtype, aldersgruppe, placering og holdoplysninger.':'Check team type, age group, location and team details.');
      if(this.step()===2)return this.go(3);
    }
    this.busy.set(true);
    try {
      if(resend || this.action==='forgot'){
        await this.a.post(this.action==='forgot'?'/forgot':'/resend',{email,language:lang});
        if(resend)this.resent.set(true);else this.done.set(true);
      }else if(this.action==='signup'){
        await this.a.post('/signup',{email,password,confirmation,person:this.person,team:this.team,language:lang});
        this.go(4);
      }else{
        await this.a.post('/'+this.action,{token:this.token,password,confirmation});
        this.token='';
        this.auth.forget();
        this.done.set(true);
      }
      this.passwords.password=this.passwords.confirmation='';
    }catch(e){this.problem.set(this.a.failure(e));}
    finally{this.busy.set(false);}
  }
}
