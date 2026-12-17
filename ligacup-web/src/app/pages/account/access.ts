import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { Accounts, newProfile, validEmail, validPassword } from '../../core/accounts';
import { AuthService } from '../../core/auth.service';
import { countryName } from '../../core/countries';
import { PasswordInput, PasswordControl } from '../../shared/password-input';
import { WizardSteps } from '../../shared/wizard-steps';
import { NewPassword, PersonFields, TeamFields } from './fields';

@Component({
  imports:[RouterLink,FormsModule,WizardSteps,PasswordControl,PasswordInput,NewPassword,PersonFields,TeamFields],
  templateUrl:'./access.html',styleUrls:['./forms.scss','./access.scss']
})
export class Access {
  readonly a=inject(Accounts);
  readonly auth=inject(AuthService);
  readonly da=this.a.da;
  readonly action=inject(ActivatedRoute).snapshot.data['action'] as 'signup'|'verify'|'forgot'|'reset'|'confirm-email';
  private token=location.hash.slice(1);
  readonly step=signal(1);
  readonly review=signal(false);
  readonly busy=signal(false);
  readonly problem=signal('');
  readonly done=signal(false);
  readonly resent=signal(false);
  readonly person={firstName:'',lastName:'',phone:'',email:''};
  readonly passwords={password:'',confirmation:''};
  readonly team=newProfile();
  readonly countryName=countryName;
  readonly labels=computed(()=>this.da()?['Opret konto','Opret dit hold','Bekræft e-mail']:['Create account','Create your team','Verify email']);
  readonly steps=computed(()=>this.labels().map((title,i)=>({title,done:i+1<this.step(),canNavigate:i===0 && this.step()===2 && !this.busy()})));
  readonly title=computed(()=>({
    signup:this.review()?(this.da()?'Tjek dine oplysninger':'Review your details'):this.labels()[this.step()-1],
    forgot:this.da()?'Glemt adgangskode?':'Forgot your password?',
    reset:this.da()?'Nulstil adgangskode':'Reset password',
    verify:this.labels()[2],
    'confirm-email':this.da()?'Bekræft ny e-mail':'Confirm new email'
  })[this.action]);

  constructor(){
    if(this.token) history.replaceState(history.state,'',location.pathname);
  }
  go(n:number,review=false){
    this.problem.set('');this.step.set(n);this.review.set(review);
    window.scrollTo(0,0);
    setTimeout(()=>document.getElementById('access-title')?.focus());
  }
  async submit(resend=false){
    if(this.busy() || this.done() || (this.step()===3 && !resend))return;
    const da=this.da(), lang=this.a.i.language(), email=this.person.email;
    const {password,confirmation}=this.passwords;
    this.problem.set('');
    if(this.action==='signup' && this.step()===1 || this.action==='forgot'){
      if(!validEmail(email))return this.problem.set(da?'Angiv en gyldig e-mailadresse.':'Enter a valid email address.');
    }
    if(this.action==='signup' && this.step()===1 || this.action==='reset'){
      if(!validPassword(password,confirmation))return this.problem.set(da?'Brug mindst 8 tegn, og gentag samme adgangskode.':'Use at least 8 characters and repeat the same password.');
    }
    if(this.action==='signup' && !resend){
      if(this.step()===1){
        if(!PersonFields.valid(this.person))return this.problem.set(da?'Kontrollér navn og telefonnummer.':'Check your name and phone number.');
        return this.go(2);
      }
      if(!TeamFields.valid(this.team))return this.problem.set(da?'Angiv klub, hold og en gyldig årgang. Kontrollér antal spillere.':'Enter club, team and a valid birth year. Check squad size.');
      if(!this.review())return this.go(2,true);
    }
    this.busy.set(true);
    try {
      if(resend || this.action==='forgot'){
        await this.a.post(resend?'/resend':'/forgot',{email,language:lang});
        if(resend)this.resent.set(true);else this.done.set(true);
      }else if(this.action==='signup'){
        await this.a.post('/signup',{email,password,confirmation,person:this.person,team:this.team,language:lang});
        this.go(3);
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
