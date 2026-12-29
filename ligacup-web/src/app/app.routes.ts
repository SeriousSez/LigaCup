import { editorialPaths, type EditorialPage } from './core/editorial-pages';
import type { Language } from './core/i18n/i18n.service';
import { adminGuard } from './core/admin.guard';
import { PRIVATE_PREVIEW } from './core/public-page';
import { TournamentStore } from './core/tournament.store';
import { LiveService } from './core/live.service';
import type { Strings } from './core/i18n/strings';
import { Accounts } from './core/accounts';
import { AuthService } from './core/auth.service';
import { inject } from '@angular/core';
import { Router, CanActivateFn, Routes } from '@angular/router';

import { reviewRoutes } from './review.routes';

function editorialRoute(page: EditorialPage, language: Language) {
    return {
        path: editorialPaths[language][page].slice(1),
        pathMatch: 'full' as const,
        loadComponent: page === 'about'
            ? () => import('./pages/home/about').then(m => m.About)
            : () => import('./pages/home/contact').then(m => m.ContactPage),
        data: { page, language, titleLabel: (s: Strings) => s.brand[page] },
    };
}

const accountGuard: CanActivateFn = async (route,state) => {
    const accounts=inject(Accounts), auth=inject(AuthService), router=inject(Router);
    if(route.data['action']){
        await accounts.ready;
        return accounts.enabled() || router.parseUrl('/login');
    }
    return auth.isLoggedIn() || router.createUrlTree(['/login'],{queryParams:{returnUrl:state.url}});
};

export const routes: Routes = [
    {path:'match-day/invitation',loadComponent:()=>import('./pages/day/invitation').then(m=>m.Invitation)},
    {path:'match-day/matches',canActivate:[accountGuard],loadComponent:()=>import('./pages/day/day').then(m=>m.Day)},
    { path: 'checkout/recover', loadComponent: () => import('./shared/guest-recovery').then(m => m.GuestRecovery) },
    { path: 'checkout/:reference', loadComponent: () => import('./shared/payment-return').then(m => m.Checkout) },
    { path: 'payment/:handle/:outcome', loadComponent: () => import('./shared/payment-return').then(m => m.PaymentReturn) },
    { path: 'payment', loadComponent: () => import('./shared/payment-return').then(m => m.PaymentReturn) },
    ...['signup','forgot','verify','reset','confirm-email'].map(action=>({
        path: action==='signup'?action:'account/'+action, data:{action}, canActivate:[accountGuard],
        loadComponent:()=>import('./pages/account/access').then(m=>m.Access)
    })),
    {path:'account', canActivate:[accountGuard],loadComponent:()=>import('./pages/account/dashboard').then(m=>m.Dashboard)},
    ...reviewRoutes,
    editorialRoute('about', 'da'), editorialRoute('about', 'en'),
    editorialRoute('contact', 'da'), editorialRoute('contact', 'en'),
    {
        path: '',
        loadComponent: () => import('./pages/home/home').then((module) => module.Home),
    },
    {
        path: 'staevner/oversigt',
        loadComponent: () => import('./pages/home/directory').then(module => module.Directory),
        data: { titleLabel: (s: Strings) => s.brand.directory },
    },
    {
        path: 'login',
        loadComponent: () => import('./pages/login/login').then((module) => module.Login),
        data: { titleLabel: (s: Strings) => s.login.title },
    },
    { path:'preview/:slug', canActivate:[adminGuard],providers:[TournamentStore,LiveService,{provide:PRIVATE_PREVIEW,useValue:true}],
      loadComponent:()=>import('./pages/tournament/tournament').then(m=>m.Tournament) },
    { path:'preview/:slug/matches/:matchId', canActivate:[adminGuard],providers:[TournamentStore,LiveService,{provide:PRIVATE_PREVIEW,useValue:true}],
      loadComponent:()=>import('./pages/match/match-detail').then(m=>m.MatchDetail) },
    {
        path: 'admin',
        loadChildren: () => import('./pages/admin/workspace.routes').then(m => m.workspaceRoutes),
    },
    { path: 'registration/place-offer', loadComponent: () => import('./pages/tournament/place-offer').then(m => m.PlaceOffer) },
    { path: ':slug/registration', loadComponent: () => import('./pages/tournament/registration').then(m => m.Registration) },
    {
        path: ':slug/matches/:matchId',
        loadComponent: () => import('./pages/match/match-detail').then((module) => module.MatchDetail),
        data: { titleLabel: (s: Strings) => s.live.matchPage },
    },
    {
        path: 't/:publicId',
        data: { titleLabel: (s: Strings) => s.nav.tournaments },
        loadComponent: () => import('./pages/tournament/tournament').then(m => m.Tournament),
    },
    {
        path: ':slug',
        data: { titleLabel: (s: Strings) => s.nav.tournaments },
        loadComponent: () => import('./pages/tournament/tournament').then((module) => module.Tournament),
    },
    { path: '**', redirectTo: '' },
];
