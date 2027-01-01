import { HttpInterceptorFn, provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import { environment } from '../environments/environment';
import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { Appearance } from './core/appearance';
import { ActivatedRouteSnapshot, BaseRouteReuseStrategy, RouteReuseStrategy, provideRouter, withInMemoryScrolling, withComponentInputBinding, withRouterConfig } from '@angular/router';
import { authInterceptor } from './core/auth.service';
import { commandRetryInterceptor } from './core/command-retry';
import { routes } from './app.routes';

class WorkspaceReuseStrategy extends BaseRouteReuseStrategy {
  override shouldReuseRoute(next: ActivatedRouteSnapshot, current: ActivatedRouteSnapshot): boolean {
    if (next.routeConfig?.path === ':slug/registration' &&
        (next.params['slug'] !== current.params['slug'] || next.queryParams['category'] !== current.queryParams['category'])) return false;
    if ((next.routeConfig?.data?.['tournamentWorkspace'] || next.routeConfig?.path?.startsWith('org/plan/:slug')) && next.params['slug'] !== current.params['slug']) return false;
    return super.shouldReuseRoute(next, current);
  }
}

const contractInterceptor: HttpInterceptorFn = (request, next) => {
  const contract = document.querySelector<HTMLMetaElement>('meta[name="ligacup-contract"]')?.content;
  return next(contract && request.url.startsWith(environment.apiBaseUrl + '/api/')
    ? request.clone({ setHeaders: { 'X-LigaCup-Contract': contract } }) : request);
};

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideAppInitializer(() => inject(Appearance).synchronise()),
    { provide: RouteReuseStrategy, useClass: WorkspaceReuseStrategy },
    provideRouter(routes, withRouterConfig({ paramsInheritanceStrategy: 'emptyOnly' }), withComponentInputBinding(), withInMemoryScrolling({ anchorScrolling: 'enabled', scrollPositionRestoration: 'enabled' })),
    provideHttpClient(withXhr(), withInterceptors([contractInterceptor, authInterceptor, commandRetryInterceptor])),
  ],
};
