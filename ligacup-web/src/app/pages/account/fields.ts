import { Component, computed, inject, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Accounts, Person, Profile } from '../../core/accounts';
import { countryOptions } from '../../core/countries';
import { SelectField } from '../../shared/select-field';
import { PasswordInput, PasswordControl } from '../../shared/password-input';

@Component({
  selector:'app-team-fields',imports:[FormsModule,SelectField],styleUrl:'./forms.scss',
  template:`
    <div class="fields">
      <label>{{da()?'Klubnavn':'Club name'}}<input required maxlength="120" autocomplete="organization" [(ngModel)]="team().club"></label>
      <label>{{da()?'Holdnavn':'Team name'}}<input required maxlength="120" [(ngModel)]="team().name"></label>
      <label>{{da()?'Årgang':'Birth year'}}<input required type="number" min="1900" [max]="year" placeholder="2017" [(ngModel)]="team().birthYear"></label>
      <label>{{da()?'Land':'Country'}}<app-select [label]="da()?'Land':'Country'" [options]="countries()" [(ngModel)]="team().country"/></label>
    </div>
    <h3>{{da()?'Valgfri oplysninger':'Optional details'}}</h3>
    <div class="fields thirds">
      <label>{{da()?'Spilleform':'Format'}}<input maxlength="40" placeholder="5v5" [(ngModel)]="team().playingFormat"></label>
      <label>{{da()?'Niveau':'Level'}}<input maxlength="60" [(ngModel)]="team().level"></label>
      <label>{{da()?'Antal spillere':'Squad size'}}<input type="number" min="1" [(ngModel)]="team().squadSize"></label>
    </div>
  `
})
export class TeamFields {
  readonly team=input.required<Profile>();
  readonly a=inject(Accounts);
  readonly da=this.a.da;
  readonly year=new Date().getFullYear();
  readonly countries=computed(()=>countryOptions(this.a.i.locale()));
  static valid(p:Profile){
    return !!p.club?.trim() && !!p.name?.trim() && !!p.country && Number.isInteger(p.birthYear) &&
      p.birthYear!>=1900 && p.birthYear!<=new Date().getFullYear() &&
      (p.squadSize==null || (Number.isInteger(p.squadSize) && p.squadSize>0 && p.squadSize<=2147483647));
  }
}

@Component({
  selector:'app-person-fields',imports:[FormsModule],styleUrl:'./forms.scss',
  template:`<div class="fields">
    <label>{{da()?'Fornavn':'First name'}}<input autocomplete="given-name" required maxlength="60" [(ngModel)]="person().firstName"></label>
    <label>{{da()?'Efternavn':'Last name'}}<input autocomplete="family-name" required maxlength="60" [(ngModel)]="person().lastName"></label>
    @if(signup()){<label>E-mail<input type="email" required maxlength="200" autocomplete="email" [(ngModel)]="person().email"></label>}
    <label>{{da()?'Telefon (valgfri)':'Phone (optional)'}}<input autocomplete="tel" type="tel" placeholder="+45" maxlength="40" [(ngModel)]="person().phone"></label>
  </div>`
})
export class PersonFields {
  readonly da=inject(Accounts).da;
  readonly person=input.required<Person>();
  readonly signup=input(false);
  static valid(p:Person){
    return !!p.firstName?.trim() && !!p.lastName?.trim() &&
      (!p.phone?.trim() || (/^[\d+(). /-]+$/.test(p.phone) && p.phone.replace(/\D/g,'').length>=4));
  }
}

@Component({
  selector:'app-new-password',imports:[FormsModule,PasswordControl,PasswordInput],styleUrl:'./forms.scss',
  template:`<div class="fields">
    <div><label for="new-password">{{da()?'Adgangskode (mindst 8 tegn)':'Password (8+ characters)'}}</label>
      <app-password-input><input id="new-password" type="password" appPassword autocomplete="new-password" required maxlength="256" [(ngModel)]="values().password"/></app-password-input></div>
    <div><label for="confirmation">{{da()?'Gentag adgangskode':'Repeat password'}}</label>
      <app-password-input><input id="confirmation" type="password" appPassword autocomplete="new-password" required maxlength="256" [(ngModel)]="values().confirmation"/></app-password-input></div>
  </div>`
})
export class NewPassword {
  readonly da=inject(Accounts).da;
  readonly values=input.required<{password:string;confirmation:string}>();
}
