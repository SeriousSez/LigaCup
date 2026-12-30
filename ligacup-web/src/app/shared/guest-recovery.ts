import { HttpClient } from '@angular/common/http';
import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { Accounts } from '../core/accounts';
import { rememberGuest, takeCheckoutLink } from '../core/checkout-access';

@Component({
  imports:[RouterLink],
  template:`<section>
    <a routerLink="/">{{t('← Til forsiden','← Back to home')}}</a>
    <h1>{{t('Find din tilmelding','Find your registration')}}</h1>
    @if(accounts.guestRecovery() && proof()){
      <p>{{t('Åbn betalingsoversigten for denne tilmelding. Linket kan bruges én gang.','View the payment summary for this registration. The link can be used once.')}}</p>
      <button class="primary" [disabled]="busy()" (click)="exchange()">{{t('Åbn tilmelding','Open registration')}}</button>
    } @else if(sent()){
      <p role="status">{{t('Hvis oplysningerne passer, sender vi et link til kontaktadressen. Det virker i 15 minutter.','If the details match, we’ll send a link to the contact address. It expires in 15 minutes.')}}</p>
      <button class="outlined" (click)="sent.set(false)">{{t('Prøv igen','Try again')}}</button>
    } @else if(accounts.guestRecovery()){
      <p>{{t('Brug referencen og den mailadresse, du oplyste som gæst. Du kan se din betaling eller fortsætte, hvor du slap.','Use your registration reference and the email you gave as a guest. Check your payment or pick up where you left off.')}}</p>
      <form (submit)="$event.preventDefault();request(code.value,email.value)">
        <label>{{t('Tilmeldingsreference','Registration reference')}}<input #code required maxlength="32" placeholder="LC-XXXX-XXXX" autocomplete="off"></label>
        <label>{{t('Kontaktens mailadresse','Contact email')}}<input #email required maxlength="200" type="email" autocomplete="email"></label>
        <button class="primary" [disabled]="busy()">{{t('Send et sikkert link','Send a secure link')}}</button>
      </form>
    } @else if(accounts.availability()!=='loading'){
      <p>{{t('Gå tilbage til den oprindelige fane, eller kontakt arrangøren. Betal ikke igen.','Return to the original tab or contact the organizer. Do not pay again.')}}</p>
    }
    @if(busy()){<p role="status">{{t('Vent et øjeblik…','Just a moment…')}}</p>}
    @if(error()){<p role="alert">{{error()}}</p>}
    <a routerLink="/account" [queryParams]="{view:'registrations'}">{{t('Se mine tilmeldinger','View my registrations')}}</a>
  </section>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles:`section{max-width:32rem;margin:clamp(1rem,6vw,5rem) auto;padding:1.25rem;display:grid;gap:1.3rem}
    h1,p{margin:0}form,label{display:grid;gap:.55rem;min-width:0}form{gap:1.2rem}input{width:100%;min-width:0}
    p{line-height:1.6}label{font-weight:600}h1{font-size:clamp(1.7rem,5vw,2.4rem);color:var(--forest)}`
})
export class GuestRecovery {
  readonly accounts = inject(Accounts);
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly base = environment.apiBaseUrl+'/api/payments/recovery/';
  readonly proof = signal(takeCheckoutLink());
  readonly busy = signal(false);
  readonly sent = signal(false);
  readonly error = signal('');
  t(da:string,en:string){return this.accounts.da()?da:en;}
  async request(reference:string,email:string){
    if(this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await firstValueFrom(this.http.post(this.base+'request',{reference,email,language:this.accounts.i.language()}));
      this.sent.set(true);
    } catch { this.error.set(this.t('Vent nogle minutter, og prøv igen.','Wait a few minutes and try again.')); }
    finally { this.busy.set(false); }
  }
  async exchange(){
    if(this.busy() || !this.proof()) return;
    this.busy.set(true);
    try {
      const result = await firstValueFrom(this.http.post<{reference:string;access:string}>(this.base+'exchange',this.proof()));
      rememberGuest(result.reference,result.access);
      await this.router.navigate(['/checkout',result.reference],{replaceUrl:true});
    } catch { this.error.set(this.t('Linket kan ikke bruges. Bed om et nyt link.','This link cannot be used. Request a new link.')); }
    finally { this.busy.set(false); this.proof.set(null); }
  }
}
