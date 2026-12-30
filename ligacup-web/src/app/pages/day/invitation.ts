import { DatePipe } from '@angular/common';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AuthService } from '../../core/auth.service';
import { takeInvitation } from '../../core/account-link';
import { I18nService } from '../../core/i18n/i18n.service';
import { validPassword } from '../../core/password-policy';
import { GuideButton } from '../../shared/guide-button';
import { LanguageButton } from '../../shared/language-button';
import { NewPassword } from '../account/fields';

interface Offer { organization:string; tournament:string; expiresUtc:string; existing:boolean;
  entire:boolean; pitches:string[]; matches:number[]; }

@Component({
  imports:[GuideButton,RouterLink,FormsModule,LanguageButton,NewPassword,DatePipe],
  styleUrl:'./day.scss',
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`
  <main id="content" tabindex="-1" class="invite">
    <header>
      <a routerLink="/" class="mark" aria-label="LIGA CUP">
        <img src="assets/liga-cup-logo.png" width="44" height="44" alt="">
        <span>LIGA <i>CUP</i><small>{{i.t().brand.football}}</small></span>
      </a>
      <button appGuide></button>
      <button appLanguage></button>
    </header>
    <section class="sheet">
      <small>{{tr('Invitation til kampdagen','Match day invitation')}}</small>
      @if (offer();as o) {
        <h1 data-guide-target="invitation">{{o.tournament}}</h1>
        <p>{{o.organization}} · {{tr('Dommer eller hjælper','Referee or helper')}}</p>
        <strong data-guide-target="scope">{{o.entire ? tr('Hele stævnet','Entire tournament') : ''}}
          @for(p of o.pitches;track p){ {{tr('Bane','Pitch')}} {{p.slice(2)}} }
          @for(m of o.matches;track m){ {{tr('Kamp','Match')}} #{{m}} }
        </strong>
        <p>{{tr('Du kan styre kampuret og registrere mål og slutresultater.','You can run the clock and record goals and final scores.')}}</p>
        <p>{{tr('Udløber','Expires')}} {{o.expiresUtc|date:'d MMM y HH:mm':undefined:i.locale()}}</p>
        @if(!o.existing && !auth.isLoggedIn()){
          <h2>{{tr('Opret konto uden hold','Create an account without a team')}}</h2>
          <label>{{tr('Fornavn','First name')}}<input autocomplete="given-name" [(ngModel)]="person.firstName" maxlength="60"></label>
          <label>{{tr('Efternavn','Last name')}}<input autocomplete="family-name" [(ngModel)]="person.lastName" maxlength="60"></label>
          <app-new-password [values]="passwords"/>
        } @else if(o.existing && !auth.isLoggedIn()){
          <p>{{tr('Log ind med den inviterede konto.','Sign in with the invited account.')}}</p>
          <label>{{tr('E-mail','Email')}}<input type="email" autocomplete="username" [(ngModel)]="email"></label>
          <label>{{tr('Adgangskode','Password')}}<input type="password" autocomplete="current-password" [(ngModel)]="passwords.password"></label>
        } @else {
          <button class="outlined" (click)="auth.forget()">{{tr('Skift konto','Switch accounts')}}</button>
        }
        <button class="primary accept" [disabled]="busy()" (click)="accept()">{{tr('Acceptér invitation','Accept invitation')}}</button>
      }
      @if(busy()){<p role="status">{{tr('Vent et øjeblik…','Please wait…')}}</p>}
      @if(error()){<p role="alert">{{error()}}</p>}
      @if(!offer() && !busy()){<a routerLink="/login">{{tr('Log ind','Sign in')}}</a>}
    </section>
  </main>`
})
export class Invitation {
  readonly i=inject(I18nService);
  readonly auth=inject(AuthService);
  private readonly http=inject(HttpClient);
  private readonly router=inject(Router);
  private readonly proof=takeInvitation();
  private readonly url=environment.apiBaseUrl+'/api/account/helper/';
  readonly offer=signal<Offer|null>(null);
  readonly error=signal('');
  readonly busy=signal(true);
  readonly person={firstName:'',lastName:''};
  readonly passwords={password:'',confirmation:''};
  email='';
  tr(da:string,en:string){return this.i.language()==='da'?da:en;}
  async ngOnInit(){
    try{
      if(!this.proof) throw Error();
      this.i.setLanguage(this.proof.language);
      this.offer.set(await firstValueFrom(this.http.post<Offer>(this.url+'inspect',{token:this.proof.token})));
    } catch {this.unavailable();} finally {this.busy.set(false);}
  }
  unavailable(){
    this.offer.set(null);
    this.error.set(this.tr('Åbn det nyeste link i mailen. Er invitationen udløbet eller brugt, så kontakt arrangøren.',
      'Open the latest email link. If the invitation has expired or was used, contact the organizer.'));
  }
  async accept(){
    const offer=this.offer();
    if(!offer || this.busy())return;
    this.busy.set(true); this.error.set('');
    try {
      if(offer.existing && !this.auth.isLoggedIn())await firstValueFrom(this.auth.login(this.email,this.passwords.password));
      if(!offer.existing && (!validPassword(this.passwords.password,this.passwords.confirmation)||this.auth.isLoggedIn()))throw Error();
      const result=await firstValueFrom(this.http.post<{username:string}>(this.url+'accept',
        {token:this.proof!.token,...(offer.existing?{}:{person:this.person,...this.passwords})}));
      if(!offer.existing)await firstValueFrom(this.auth.login(result.username,this.passwords.password));
      await this.auth.loadOrganizations();
      await this.router.navigateByUrl('/match-day/matches',{replaceUrl:true});
    } catch(e) {
      if(e instanceof HttpErrorResponse && e.status===404)this.unavailable();
      else this.error.set(this.tr('Tjek navn og adgangskode. Brug kun den inviterede, bekræftede konto.',
        'Check the name and password. Use only the invited, verified account.'));
    } finally {this.busy.set(false);}
  }
}
