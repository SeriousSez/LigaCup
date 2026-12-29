import { NavigationEnd, NavigationError, Router } from '@angular/router';
import { filter, firstValueFrom } from 'rxjs';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

import { environment } from './environments/environment';
import { readAccountLink } from './app/core/account-link';

import { readCheckoutLink } from './app/core/checkout-access';

declare global {
  interface Window {
    ligaStartup: {
      allowed: Promise<boolean>;
      ready(config: unknown, web?: string, contract?: string): Promise<void>;
      failed(cause: string): void;
      active(): boolean;
      started(): void;
    };
  }
}

async function start() {
  const guard = window.ligaStartup;
  let phase = 'startup';
  try {
    readCheckoutLink();
    readAccountLink();
    if (!await guard.allowed) return;
    phase = 'configuration';
    await environment.load();
    if (!guard.active()) return;
    phase = 'startup';
    const app = await bootstrapApplication(App, appConfig);
    const router = app.injector.get(Router);
    // A successful bootstrap can still leave an empty outlet if the first lazy chunk fails.
    if (!router.navigated) {
      const first = await firstValueFrom(router.events.pipe(
        filter(event => event instanceof NavigationEnd || event instanceof NavigationError)));
      if (first instanceof NavigationError) throw first.error;
    }
    guard.started();
  } catch (error) {
    // Limit console diagnostics to a fixed phase. Exceptions can contain a private URL.
    const cause = typeof error === 'string' && ['api','gate','configuration','incompatible'].includes(error) ? error : phase;
    guard.failed(cause);
  }
}
void start();
