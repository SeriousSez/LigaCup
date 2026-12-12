import type { Strings } from './core/i18n/strings';
import { Routes } from '@angular/router';

export const routes: Routes = [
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
    {
        path: 'admin',
        loadChildren: () => import('./pages/admin/workspace.routes').then(m => m.workspaceRoutes),
    },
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
