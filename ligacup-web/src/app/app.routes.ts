import { Routes } from '@angular/router';
import { adminGuard, administratorGuard, tournamentAdminGuard } from './core/admin.guard';
import { unsavedChangesGuard } from './core/unsaved-changes.guard';

export const routes: Routes = [
    {
        path: '',
        loadComponent: () => import('./pages/home/home').then((module) => module.Home),
        title: 'Liga Cup',
    },
    {
        path: 'login',
        loadComponent: () => import('./pages/login/login').then((module) => module.Login),
        title: 'Sign in - Liga Cup',
    },
    {
        path: 'admin',
        canDeactivate: [unsavedChangesGuard],
        canActivate: [adminGuard],
        loadComponent: () => import('./pages/admin/admin-home').then((module) => module.AdminHome),
        title: 'Admin - Liga Cup',
    },
    {
        path: 'admin/users',
        canDeactivate: [unsavedChangesGuard],
        canActivate: [administratorGuard],
        loadComponent: () => import('./pages/admin/admin-users').then((module) => module.AdminUsers),
        title: 'Brugere - Liga Cup',
    },
    {
        path: 'admin/:slug',
        canActivate: [tournamentAdminGuard],
        canDeactivate: [unsavedChangesGuard],
        loadComponent: () => import('./pages/admin/admin-setup').then((module) => module.AdminSetup),
        title: 'Setup - Liga Cup',
    },
    {
        path: 'admin/:slug/live',
        canDeactivate: [unsavedChangesGuard],
        canActivate: [tournamentAdminGuard],
        loadComponent: () => import('./pages/admin/live-console').then((module) => module.LiveConsole),
        title: 'Live console - Liga Cup',
    },
    {
        path: ':slug/matches/:matchId',
        loadComponent: () => import('./pages/match/match-detail').then((module) => module.MatchDetail),
        title: 'Match - Liga Cup',
    },
    {
        path: ':slug',
        loadComponent: () => import('./pages/tournament/tournament').then((module) => module.Tournament),
    },
    { path: '**', redirectTo: '' },
];
