import type { Strings } from './core/i18n/strings';
import { Routes } from '@angular/router';
import { adminGuard, administratorGuard, tournamentAdminGuard } from './core/admin.guard';
import { unsavedChangesGuard } from './core/unsaved-changes.guard';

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
        canDeactivate: [unsavedChangesGuard],
        canActivate: [adminGuard],
        loadComponent: () => import('./pages/admin/admin-home').then((module) => module.AdminHome),
        data: { titleLabel: (s: Strings) => s.adminHome.title },
    },
    {
        path: 'admin/users',
        canDeactivate: [unsavedChangesGuard],
        canActivate: [administratorGuard],
        loadComponent: () => import('./pages/admin/admin-users').then((module) => module.AdminUsers),
        data: { titleLabel: (s: Strings) => s.users.title },
    },
    {
        path: 'admin/:slug',
        canActivate: [tournamentAdminGuard],
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/admin/admin-setup').then((module) => module.AdminSetup),
        data: { titleLabel: (s: Strings) => s.tournament.setup },
    },
    {
        path: 'admin/:slug/live',
        canDeactivate: [unsavedChangesGuard],
        canActivate: [tournamentAdminGuard],
        loadComponent: () => import('./pages/admin/live-console').then((module) => module.LiveConsole),
        data: { titleLabel: (s: Strings) => s.live.title },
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
