import type { Routes } from '@angular/router';

export const reviewRoutes: Routes = [{
  path: 'dev/interactions',
  loadComponent: () => import('./interaction-showcase').then(m => m.InteractionShowcase),
}];
