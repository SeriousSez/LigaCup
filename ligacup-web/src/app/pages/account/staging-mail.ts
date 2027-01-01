import { Component, inject, input, signal, ChangeDetectionStrategy } from '@angular/core';
import { Router } from '@angular/router';
import { Accounts } from '../../core/accounts';
import { privateTestmail, requestNotice, type Purpose } from '../../core/account-mail';
export type { Purpose } from '../../core/account-mail';
import { accountLink } from '../../core/account-link';

const routes = { Verify: 'verify', Reset: 'reset', ChangeEmail: 'confirm-email' };

@Component({
  selector: 'app-staging-mail',
  template: `
    <section class="stack note" aria-live="polite">
      <strong>{{da()?'Testmail på staging':'Staging email'}}</strong>
      @if (message(); as mail) {
        <div>{{mail.subject}} · {{mail.to}}</div>
        <p>{{mail.note}}</p>
        <button type="button" class="primary" (click)="follow()">{{mail.title}}</button>
      } @else {
        <p>{{da()?'Åbn din private testmail her inden for 10 minutter.':'Open your private test email here within 10 minutes.'}}</p>
        @if (purpose()==='Reset') {
          <p>{{da()?'Brug den browser, hvor du bekræftede kontoen eller loggede ind.':'Use the browser where you verified this account or signed in.'}}</p>
        }
        <button type="button" class="outlined" [disabled]="busy()" (click)="open()">
          {{da()?'Åbn testmail':'Open staging email'}}
        </button>
        @if (problem()) { <p role="status">{{problem()}}</p> }
      }
    </section>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: ['section { overflow-wrap:anywhere; background:var(--surface-raised); color:var(--text); padding:1rem; border-radius:var(--control-radius); }']
})
export class StagingMail {
  readonly address = input.required<string>();
  readonly purpose = input.required<Purpose>();
  readonly returnUrl = input<string>();
  private readonly accounts = inject(Accounts);
  private readonly router = inject(Router);
  readonly da = this.accounts.da;
  readonly busy = signal(false);
  readonly problem = signal('');
  readonly message = signal<{title:string; subject:string; to:string; note:string} | null>(null);
  private token = '';

  async open() {
    if (this.busy() || !privateTestmail(this.accounts.staging(),this.address())) return;
    this.busy.set(true);
    this.problem.set('');
    const purpose = this.purpose(), address = this.address();
    try {
      const mail = await this.accounts.post<{subject:string; to:string; body:string; action:string}>('/staging-mail', {address,purpose});
      const [, link, note] = mail.body.split('\n\n');
      const target = new URL(link);
      const proof = accountLink(target.pathname,target.hash);
      if (target.origin !== location.origin || target.pathname !== '/account/'+routes[purpose] || !proof) throw new Error();
      this.token = proof.token;
      this.message.set({title:mail.action, subject:mail.subject, to:mail.to, note});
    } catch {
      this.problem.set(this.da()?'Ingen ny mail i denne browser. Vent et minut, og bed om et nyt link.':
        'No new message in this browser. Wait a minute and request another link.');
    } finally { this.busy.set(false); }
  }

  follow() {
    // Navigation info is transient. Do not copy the proof into a URL, history state or storage.
    void this.router.navigate(['/account',routes[this.purpose()]], {info:this.token,queryParams:{returnUrl:this.returnUrl()}});
  }
}

@Component({
  selector:'app-account-mail',
  imports:[StagingMail],
  styles:[':host{display:block}.note{background:var(--surface-raised);color:var(--text);padding:1rem;border-radius:var(--control-radius)}p{margin:0}'],
  changeDetection: ChangeDetectionStrategy.Eager,
  template:`
    @if(privateTestmail(accounts.staging(),address())){
      <app-staging-mail [address]="address()" [purpose]="purpose()" [returnUrl]="returnUrl()"/>
    }@else{
      <section role="status" class="stack" [class.note]="resent() || purpose()!=='Verify'">
        <p>{{requestNotice(purpose(),da(),resent())}}</p>
        @if(purpose()==='Reset' && accounts.staging()){
          <p>{{da()?'Brug den browser, hvor du bekræftede kontoen eller loggede ind.':'Use the browser where you verified your account or signed in.'}}</p>
        }
        <p>{{da()?'Tjek din indbakke og spammappe. Hvis mailen ikke kommer, så vent mindst et minut, før du prøver igen.':
          'Check your inbox and spam folder. If nothing arrives, wait at least a minute before trying again.'}}</p>
      </section>
    }
  `
})
export class AccountMailNotice {
  readonly accounts=inject(Accounts);
  readonly da=this.accounts.da;
  readonly address=input.required<string>();
  readonly purpose=input.required<Purpose>();
  readonly returnUrl=input<string>();
  readonly resent=input(false);
  readonly privateTestmail=privateTestmail;
  readonly requestNotice=requestNotice;
}
