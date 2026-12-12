import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faEye, faEyeSlash } from '@fortawesome/free-solid-svg-icons';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';

@Component({
    selector: 'app-login',
    imports: [FormsModule, FontAwesomeModule],
    template: `
    <section class="login-layout"><div class="login-art" aria-hidden="true"><div class="pitch-art"></div><strong>{{ t().brand.slogan }}</strong></div><div class="login">
      <h1>{{ t().login.title }}</h1>
      <p class="muted">{{ t().login.subtitle }}</p>

      <form (ngSubmit)="submit()" class="stack">
        <label>
          {{ t().login.username }}
          <input name="username" [(ngModel)]="username" autocomplete="username" required />
        </label>
        <div class="field">
          <label for="password">{{ t().login.password }}</label>
          <div class="password-field">
            <input
              id="password"
              [type]="showPassword() ? 'text' : 'password'"
              name="password"
              [(ngModel)]="password"
              autocomplete="current-password"
              required
            />
            <button
              type="button"
              class="reveal"
              [attr.aria-label]="showPassword() ? t().login.hidePassword : t().login.showPassword"
              [attr.aria-pressed]="showPassword()"
              (click)="showPassword.set(!showPassword())"
            >
              <fa-icon [icon]="showPassword() ? faEyeSlash : faEye" />
            </button>
          </div>
        </div>

        @if (failed()) {
          <p class="error" role="alert">{{ t().login.failed }}</p>
        }

        <button class="primary" type="submit" [disabled]="busy()">
          {{ busy() ? t().login.submitting : t().login.submit }}
        </button>
      </form></div>
    </section>
  `,
    styles: `
    .login-layout { display: grid; grid-template-columns: .95fr 1fr; max-width: 56rem; margin: clamp(.5rem,5vw,5rem) auto; background: white; border: 1px solid var(--surface-line); border-radius: var(--radius); overflow: hidden; }
    .login-art { position: relative; overflow: hidden; display: flex; align-items: flex-end; background: var(--forest); padding: 2rem; }
    .login-art strong { position: relative; color: white; font: italic 800 clamp(2.2rem,4vw,3.8rem)/1 var(--display); letter-spacing: -.05em; }
    .login-art .pitch-art { --pitch-rotation: 28deg; --pitch-scale: 1.6; --pitch-opacity: .38; --pitch-mask: linear-gradient(white 10%,transparent 90%); }
    @media (max-width: 600px) {
      .login-layout { grid-template-columns: 1fr; } .login-art { min-height: 7rem; padding: 1rem 1.5rem; } .login-art strong { max-width: 15ch; }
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

    .password-field {
      position: relative;
      display: block;
    }

    .field {
      display: grid;
      gap: 0.3rem;
    }

    .field label {
      font-size: 0.85rem;
      color: var(--text-muted);
    }

    .password-field input {
      padding-right: 3rem;
    }

    .reveal {
      position: absolute;
      right: 0.25rem;
      top: 50%;
      transform: translateY(-50%);
      border-color: transparent;
      min-height: var(--tap);
      padding-inline: 0.5rem;
      font-size: 1rem;
      line-height: 1;
    }
  `,
})
export class Login {
  protected readonly faEye = faEye;
  protected readonly faEyeSlash = faEyeSlash;
    private readonly auth = inject(AuthService);
    private readonly router = inject(Router);
    private readonly route = inject(ActivatedRoute);

    protected readonly t = inject(I18nService).t;
    protected username = '';
    protected password = '';
    protected readonly busy = signal(false);
    protected readonly failed = signal(false);
    protected readonly showPassword = signal(false);

    submit(): void {
        if (!this.username || !this.password) {
            return;
        }

        this.busy.set(true);
        this.failed.set(false);

        this.auth.login(this.username, this.password).subscribe({
            next: () => {
                const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') ?? '/admin';
                this.router.navigateByUrl(returnUrl);
            },
            error: () => {
                this.busy.set(false);
                this.failed.set(true);
            },
        });
    }
}
