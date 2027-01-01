import { Component, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Accounts } from '../../core/accounts';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { PasswordControl, PasswordInput } from '../../shared/password-input';
import { AuthService } from '../../core/auth.service';
import { loginDestination, safeReturnUrl } from '../../core/login-destination';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
    selector: 'app-login',
    imports: [RouterLink, FormsModule, PasswordInput, PasswordControl],
    template: `
    <section class="login-layout"><div class="login-art" aria-hidden="true"><div class="pitch-art"></div><strong>{{ t().brand.slogan }}</strong></div><div class="login">
      <h1>{{ t().login.title }}</h1>
      <p class="muted">{{accounts.enabled()?(accounts.da()?'For deltagere og arrangører.':'For participants and organisers.'):t().login.subtitle}}</p>

      @if (auth.isLoggedIn() && auth.contextFailed()) {
        <p role="alert">{{ accounts.da()?'Kunne ikke hente dine adgangsrettigheder.':'Could not load your permissions.' }}</p>
        <button class="primary" [disabled]="busy()" (click)="finish()">{{ t().brand.retry }}</button>
        <a routerLink="/account">{{accounts.da()?'Min konto':'My account'}}</a>
      } @else {
      <form (ngSubmit)="submit()" class="stack">
        <label>
          {{ t().login.username }}
          <input name="username" [(ngModel)]="username" autocomplete="username" required />
        </label>
        <div class="field">
          <label for="password">{{ t().login.password }}</label>
          <app-password-input>
            <input id="password" appPassword type="password" name="password" [(ngModel)]="password" autocomplete="current-password" required />
          </app-password-input>
        </div>

        @if (failed()) {
          <p class="error" role="alert">{{ t().login.failed }}</p>
        }

        <button class="primary" type="submit" [disabled]="busy()" [attr.aria-busy]="busy()">
          {{ t().login.submit }}
        </button>
        @if (busy()) { <span role="status" class="sr-only">{{ t().login.submitting }}</span> }
      </form>
      }
      @if(accounts.availability()==='error'){
        <p role="alert">{{accounts.unavailable()}}</p>
        <button class="outlined" (click)="accounts.retry()">{{t().brand.retry}}</button>
      }
      @if(accounts.enabled()){
        <div class="spread"><a routerLink="/account/forgot" [queryParams]="continuation">{{accounts.da()?'Glemt adgangskode?':'Forgot your password?'}}</a>
          <a routerLink="/signup" [queryParams]="continuation">{{accounts.da()?'Opret konto':'Create account'}}</a></div>
      }</div>
    </section>
  `,
    changeDetection: ChangeDetectionStrategy.Eager,
    styles: `
    .login-layout { display: grid; grid-template-columns: minmax(0,.95fr) minmax(0,1fr); max-width: 56rem; margin: clamp(.5rem,5vw,5rem) auto; background: var(--surface); border: 1px solid var(--surface-line); border-radius: var(--radius); overflow: hidden; }
    .login-art { container-type: inline-size; position: relative; overflow: hidden; display: flex; align-items: flex-end; background: var(--brand-gradient); padding: 2rem; }
    .login-art strong { position: relative; color: var(--on-forest); font: italic 800 clamp(1.5rem,12cqi,3.8rem)/1 var(--display); letter-spacing: -.05em; }
    .login-art .pitch-art { --pitch-rotation: 28deg; --pitch-scale: 1.6; --pitch-opacity: .38; --pitch-mask: linear-gradient(var(--on-forest) 10%,transparent 90%); }
    @media (max-width: 600px) {
      .login-layout { grid-template-columns: 1fr; } .login-art { min-height: 7rem; padding: 1rem 1.5rem; } .login-art strong { max-width: 100%; }
    }
    .login { padding: clamp(1.25rem,3vw,2.5rem); width: 100%;
      max-width: 30rem;
      margin-inline: auto;
      display: grid;
      gap: 1rem;
    }

    .login p {
      margin: 0;
    }

    .field {
      display: grid;
      gap: 0.3rem;
    }

    .field label {
      font-size: 0.85rem;
      color: var(--text-muted);
    }

  `,
})
export class Login {
    readonly accounts = inject(Accounts);
    protected readonly auth = inject(AuthService);
    private readonly router = inject(Router);
    private readonly route = inject(ActivatedRoute);
    protected get continuation() { return {returnUrl: safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'))}; }

    protected readonly t = inject(I18nService).t;
    protected username = '';
    protected password = '';
    protected readonly busy = signal(false);
    protected readonly failed = signal(false);

    submit(): void {
        if (this.busy() || !this.username || !this.password) {
            return;
        }

        this.busy.set(true);
        this.failed.set(false);

        this.auth.login(this.username, this.password).subscribe({
            next: () => void this.finish(),
            error: () => {
                this.busy.set(false);
                this.failed.set(true);
            },
        });
    }

    async finish() {
        this.busy.set(true);
        try {
            const [loaded] = await Promise.all([this.auth.loadOrganizations(), this.auth.loadDuties()]);
            if (!loaded || !this.auth.isLoggedIn()) return;
            await this.router.navigateByUrl(loginDestination(this.continuation.returnUrl ?? null, this.auth.destinations()),
                {replaceUrl:true});
        } finally { this.busy.set(false); }
    }
}
