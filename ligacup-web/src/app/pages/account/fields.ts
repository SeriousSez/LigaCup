import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ClubLocationField, validLocation } from '../../shared/club-location';
import { Accounts, Person, Profile, teamTypes, TeamType } from '../../core/accounts';
import { ageGroups, playingFormats, playingLevels } from '../../core/organizer';
import { validPhone } from '../../core/registration';
import { countryOptions } from '../../core/countries';
import { SelectField } from '../../shared/select-field';
import { PasswordInput, PasswordControl } from '../../shared/password-input';

@Component({
  selector:'app-team-fields',imports:[FormsModule,SelectField,ClubLocationField],styleUrl:'./forms.scss',
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`
    <div class="fields">
      <label>{{da()?'Klubnavn':'Club name'}}<input required maxlength="120" autocomplete="organization" [(ngModel)]="team().club"></label>
      <label>{{da()?'Holdnavn':'Team name'}}<input required maxlength="120" [(ngModel)]="team().name"></label>
      <label>{{da()?'Land':'Country'}}<app-select [label]="da()?'Land':'Country'" [options]="countries()" [ngModel]="team().country" (ngModelChange)="country($event)"/></label>
      <label>{{da()?'Holdtype':'Team type'}}<app-select [label]="da()?'Holdtype':'Team type'" [placeholder]="da()?'Vælg holdtype':'Select team type'" [options]="types()" [ngModel]="team().teamType" (ngModelChange)="type($event)"/></label>
      @if(team().teamType==='Youth'){
        <label>{{da()?'Aldersgruppe':'Age group'}}<app-select [label]="da()?'Aldersgruppe':'Age group'" [placeholder]="da()?'Vælg aldersgruppe':'Select age group'" [options]="ages" [(ngModel)]="team().ageGroup"/></label>
      }
    </div>
    @if(!team().teamType && team().birthYear){
      <p class="note">{{da()?'Årgang':'Birth year'}} {{team().birthYear}} · {{da()?'Vælg holdtype nu eller senere. Vi bevarer din årgang.':'Choose a team type now or later. Your birth year is preserved.'}}</p>
    }
    <h3>{{da()?'Valgfri oplysninger':'Optional details'}}</h3>
    <app-club-location [country]="team().country" [club]="team().club" [value]="team().location" (changed)="team().location=$event"/>
    <div class="fields thirds">
      <label>{{da()?'Spilleform':'Playing format'}}<app-select [label]="da()?'Spilleform':'Playing format'" [placeholder]="da()?'Ikke angivet':'Not specified'" [options]="formats()" [(ngModel)]="team().playingFormat"/></label>
      <label>{{da()?'Niveau':'Level'}}<app-select [label]="da()?'Niveau':'Level'" [placeholder]="da()?'Ikke angivet':'Not specified'" [options]="levels()" [(ngModel)]="team().level"/></label>
      <label>{{da()?'Antal spillere':'Squad size'}}<input type="number" inputmode="numeric" min="1" max="2147483647" step="1" [(ngModel)]="team().squadSize"></label>
    </div>
  `
})
export class TeamFields {
  readonly team=input.required<Profile>();
  readonly a=inject(Accounts);
  readonly da=this.a.da;
  readonly types=computed(()=>teamTypes(this.da()));
  readonly ages=ageGroups.map(value=>({value,label:value}));
  type(value:TeamType){
    this.team().teamType=value;
    if(value==='Senior')this.team().ageGroup=null;
  }
  country(value:string){
    if(value!==this.team().country)this.team().location=null;
    this.team().country=value;
  }
  private readonly original=computed(()=>({format:this.team().playingFormat,level:this.team().level}));
  readonly formats=computed(()=>this.choices(playingFormats,this.original().format));
  readonly levels=computed(()=>this.choices(playingLevels,this.original().level));
  private choices(values:string[],original:string|null){
    const choices=values.map(value=>({value,label:value}));
    if(original && !values.includes(original))
      choices.push({value:original,label:original+(this.da()?' (tidligere værdi)':' (legacy value)')});
    return [{value:'',label:this.da()?'Ikke angivet':'Not specified'},...choices];
  }
  readonly countries=computed(()=>countryOptions(this.a.i.locale()));
  static valid(p:Profile){
    const classified=p.teamType==='Youth'?!!p.ageGroup && ageGroups.includes(p.ageGroup):
      p.ageGroup==null && (p.teamType==='Senior' || (!p.teamType && !!p.birthYear && 'id' in p));
    return !!p.club?.trim() && !!p.name?.trim() && !!p.country && classified && validLocation(p.location,p.country) &&
      (p.squadSize==null || (Number.isInteger(p.squadSize) && p.squadSize>0 && p.squadSize<=2147483647));
  }
}

@Component({
  selector:'app-person-fields',imports:[FormsModule],styleUrl:'./forms.scss',
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`<div class="fields">
    <label>{{da()?'Fornavn':'First name'}}<input autocomplete="given-name" required maxlength="60" [(ngModel)]="person().firstName"></label>
    <label>{{da()?'Efternavn':'Last name'}}<input autocomplete="family-name" required maxlength="60" [(ngModel)]="person().lastName"></label>
    @if(signup()){<label>E-mail<input type="email" required maxlength="200" autocomplete="email" [(ngModel)]="person().email"></label>}
    <label>{{da()?'Telefon (valgfri)':'Phone (optional)'}}<input autocomplete="tel" type="tel" placeholder="+45 12 34 56 78" maxlength="40" [(ngModel)]="person().phone"></label>
  </div>`
})
export class PersonFields {
  readonly da=inject(Accounts).da;
  readonly person=input.required<Person>();
  readonly signup=input(false);
  static valid(p:Person){
    return !!p.firstName?.trim() && !!p.lastName?.trim() &&
      (!p.phone?.trim() || validPhone(p.phone));
  }
}

@Component({
  selector:'app-new-password',imports:[FormsModule,PasswordControl,PasswordInput],styleUrl:'./forms.scss',
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`<p id="password-hint" class="muted">{{hint()}}</p>
  <div class="fields">
    <div><label for="new-password">{{da()?'Adgangskode':'Password'}}</label>
      <app-password-input><input id="new-password" type="password" appPassword autocomplete="new-password" required aria-describedby="password-hint" [(ngModel)]="values().password"/></app-password-input></div>
    <div><label for="confirmation">{{da()?'Gentag adgangskode':'Repeat password'}}</label>
      <app-password-input><input id="confirmation" type="password" appPassword autocomplete="new-password" required aria-describedby="password-hint" [(ngModel)]="values().confirmation"/></app-password-input></div>
  </div>`
})
export class NewPassword {
  private readonly a=inject(Accounts);
  readonly da=this.a.da;
  readonly hint=computed(()=>this.a.i.t().users.passwordHint);
  readonly values=input.required<{password:string;confirmation:string}>();
}
