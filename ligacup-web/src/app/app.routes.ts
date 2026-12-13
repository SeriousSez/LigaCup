import { adminGuard } from './core/admin.guard';
import { PRIVATE_PREVIEW } from './core/public-page';
import { TournamentStore } from './core/tournament.store';
import { LiveService } from './core/live.service';
import type { Strings } from './core/i18n/strings';
import { Routes } from '@angular/router';

import { reviewRoutes } from './review.routes';

export const routes: Routes = [
    ...reviewRoutes,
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
        path: ':slug',
        data: { titleLabel: (s: Strings) => s.nav.tournaments },
        loadComponent: () => import('./pages/tournament/tournament').then((module) => module.Tournament),
    },
    { path: '**', redirectTo: '' },
];
