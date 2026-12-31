import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { Injectable, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { defaultDestination } from './login-destination';
import type { TournamentSummary } from './models';

@Injectable({providedIn:'root'})
export class WorkspaceEvent {
    readonly current = signal<{slug:string;parent:string|null;event:TournamentSummary;categories:TournamentSummary[]} | null>(null);
    eventFor(slug:string){const context=this.current();return context?.slug===slug ? context.parent??slug : slug;}
}

export const adminGuard: CanActivateFn = async (_route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);

    if (!auth.isLoggedIn() || !await auth.loadOrganizations()) {
        return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    }
    const access = auth.destinations();
    const allowed = state.url.startsWith('/preview/') ? access.preview : access.administration;
    return allowed || router.createUrlTree([defaultDestination(access)]);
};

// Keep a protected link through an explicit choice between multiple editing scopes.
export function organizationPicker(auth: AuthService, router: Router, url: string) {
    return auth.canAdminister() && !auth.organization() && auth.organizations().length > 1
        ? router.createUrlTree(['/admin'], {queryParams: {returnUrl: url}})
        : router.createUrlTree(['/admin']);
}

/** Account management is limited to administrators. */
export const administratorGuard: CanActivateFn = async (_route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);

    if (!auth.isLoggedIn()) {
        return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    }

    return auth.isAdmin() ? true : router.createUrlTree(['/admin']);
};

export const tournamentAdminGuard: CanActivateFn = async (route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);
    const api = inject(ApiService);
    const context = inject(WorkspaceEvent,{optional:true});
    if (!auth.isLoggedIn()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    if (await auth.loadOrganizations() && auth.canEdit()) {
        try {
            const cups = await firstValueFrom(api.getTournaments(true));
            const cup=cups.find(cup => cup.slug === route.paramMap.get('slug'));
            if(cup){
                const event=cups.find(item=>item.slug===cup.planningEventSlug)??cup;
                context?.current.set({slug:cup.slug,parent:cup.planningEventSlug??null,event,
                    categories:cups.filter(candidate=>candidate.planningEventSlug===event.slug)});
                return true;
            }
        } catch { /* The administration index can refresh available organizations. */ }
    }
    return organizationPicker(auth, router, state.url);
};
