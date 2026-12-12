import { firstValueFrom } from 'rxjs';
import { ApiService } from './api.service';
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

export const adminGuard: CanActivateFn = async (_route, state) => {
    const auth = inject(AuthService);
    const router = inject(Router);

    if (!auth.isLoggedIn()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    await auth.loadOrganizations();
    return true;
};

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
    if (!auth.isLoggedIn()) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
    if (await auth.loadOrganizations() && auth.canEdit()) {
        try {
            const cups = await firstValueFrom(api.getTournaments(true));
            if (cups.some(cup => cup.slug === route.paramMap.get('slug'))) return true;
        } catch { /* The administration index can refresh available organizations. */ }
    }
    return router.createUrlTree(['/admin']);
};
