import { Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Accounts } from '../../core/accounts';
import { accountLink } from '../../core/account-link';

const routes = { Verify: 'verify', Reset: 'reset', ChangeEmail: 'confirm-email' };
export type Purpose = keyof typeof routes;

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
        <p>{{da()?'Åbn din private testmail her inden for 10 minutter. Kun godkendte mailtests kan sende til en rigtig indbakke.':'Open your private test email here within 10 minutes. Only approved email tests can send to a real inbox.'}}</p>
        @if (purpose()==='Reset') {
          <p>{{da()?'Brug den browser, hvor du bekræftede kontoen eller loggede ind.':'Use the browser where you verified this account or signed in.'}}</p>
        }
        <button type="button" class="outlined" [disabled]="busy()" (click)="open()">
          {{da()?'Åbn testmail':'Open staging email'}}
        </button>
        @if (problem()) { <p role="status">{{problem()}}</p> }
      }
    </section>`,
  styles: ['section { overflow-wrap:anywhere; background:#edf5eb; color:var(--forest); padding:1rem; border-radius:var(--control-radius); }']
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
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set('');
    const purpose = this.purpose(), address = this.address();
    try {
      const mail = await this.accounts.post<{subject:string; to:string; body:string; action:string; submission:string}>('/staging-mail', {address,purpose});
      const [, link, note] = mail.body.split('\n\n');
      const target = new URL(link);
      const proof = accountLink(target.pathname,target.hash);
      if (target.origin !== location.origin || target.pathname !== '/account/'+routes[purpose] || !proof) throw new Error();
      this.token = proof.token;
      const issue = !['Capture','PolicyBlocked','Queued','Accepted'].includes(mail.submission);
      this.message.set({title:mail.action, subject:mail.subject, to:mail.to, note:issue
        ? (this.da()?'Brug testmailen her. Ekstern afsendelse kunne ikke bekræftes. ':'Use this test email. External submission could not be confirmed. ')+note
        : note});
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
