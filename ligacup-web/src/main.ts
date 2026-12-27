import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

import { environment } from './environments/environment';
import { readAccountLink } from './app/core/account-link';

import { readCheckoutLink } from './app/core/checkout-access';

readCheckoutLink();
readAccountLink();
environment.load().then(() => bootstrapApplication(App, appConfig)).catch(() => {
  const root = document.querySelector('app-root');
  if (root) root.textContent = 'LIGA CUP could not start. Please reload or contact the organiser.';
});
