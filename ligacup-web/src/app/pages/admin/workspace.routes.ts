import { inject } from '@angular/core';
import { environment } from '../../../environments/environment';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { adminGuard, administratorGuard, organizationPicker, tournamentAdminGuard } from '../../core/admin.guard';
import { unsavedChangesGuard } from '../../core/unsaved-changes.guard';
import type { Strings } from '../../core/i18n/strings';

const membership = (allowed: (auth: AuthService) => boolean): CanActivateFn => async (_, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  await auth.loadOrganizations();
  return allowed(auth) || organizationPicker(auth, router, state.url);
};
const tournamentSection: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const id = auth.organization()?.id;
  const refreshed = await auth.loadOrganizations(true);
  if (!auth.canEdit() || auth.organization()?.id !== id) return router.createUrlTree(['/admin']);
  return refreshed;
};
const title = (key: keyof Strings['workspace']) => ({ titleLabel: (s: Strings) => s.workspace[key] });
export const workspaceRoutes: Routes = [{
  path: '', canActivate: [adminGuard],
  loadComponent: () => import('./workspace-shell').then(m => m.WorkspaceShell),
  children: [
    { path: '', pathMatch: 'full', data: title('overview'), loadComponent: () => import('./admin-home').then(m => m.AdminHome) },
    { path: 'org/tournaments', data: title('tournaments'), canActivate: [membership(a => !!a.organization())], loadComponent: () => import('./tournament-management').then(m => m.TournamentManagement) },
    { path: 'org/create', data: title('create'), canActivate: [membership(a => a.canCreateTournament())], canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./create-tournament').then(m => m.CreateTournament) },
    ...['info','categories','registration','practical','publication','venue'].map((section,index)=>({
      path:'org/plan/:slug/'+section, data:{editor:index+1}, canActivate:[tournamentAdminGuard],
      canDeactivate:[unsavedChangesGuard], loadComponent:()=>import('./create-tournament').then(m=>m.CreateTournament)
    })),
    { path:'org/plan/:slug',canActivate:[tournamentAdminGuard],canDeactivate:[unsavedChangesGuard],loadComponent:()=>import('./create-tournament').then(m=>m.CreateTournament) },
    { path: 'org/venues', canActivate:[membership(a=>a.canEdit())], canDeactivate:[unsavedChangesGuard], loadComponent:()=>import('./venues').then(m=>m.Venues) },
    { path: 'org/users', canActivate: [membership(a => a.canViewWebsiteUsers())],
      loadComponent: () => import('./website-users').then(m => m.WebsiteUsers) },
    { path: 'org/members', canDeactivate: [unsavedChangesGuard], canActivate: [membership(a => a.canManageMembers())], loadComponent: () => import('./organization-panel').then(m => m.MembersPage) },
    { path:'org/preview/:slug', redirectTo:'/preview/:slug', pathMatch:'full' },
    { path: 'org/enquiries', canActivate: [membership(a => environment.enquiriesEnabled && a.organization()?.role === 'Owner')], loadComponent: () => import('./enquiry-inbox').then(m => m.EnquiryInbox) },
    { path: 'org/contacts', canActivate: [membership(a => a.organization()?.role === 'Owner')], canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./contact-emails').then(m => m.ContactEmails) },
    { path: 'org/settings', canActivate: [membership(a => a.organization()?.role === 'Owner')], canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./organization-settings').then(m => m.OrganizationSettings) },
    { path: 'platform/organizations', canDeactivate: [unsavedChangesGuard], data: title('organizations'), canActivate: [administratorGuard], loadComponent: () => import('./platform-organizations').then(m => m.PlatformOrganizations) },
    { path: 'platform/accounts', data: title('accounts'), canActivate: [administratorGuard], canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./admin-users').then(m => m.AdminUsers) },
    { path: 'users', redirectTo: 'platform/accounts', pathMatch: 'full' },
    { path: 'tournaments/:slug', canActivate: [tournamentAdminGuard], canDeactivate: [unsavedChangesGuard],
      canActivateChild: [tournamentSection],
      data: { tournamentWorkspace: true }, loadComponent: () => import('./admin-setup').then(m => m.AdminSetup),
      children: [
        { path: '', pathMatch: 'full', data: title('overview'), loadComponent: () => import('./tournament-overview').then(m => m.TournamentOverview) },
        { path: 'registrations/new', canDeactivate:[unsavedChangesGuard], data:{manualRegistration:true}, loadComponent: () => import('../tournament/registration').then(m=>m.Registration) },
        { path: 'registrations', loadComponent: () => import('./registration-list').then(m => m.RegistrationList) },
        { path: 'commercial', canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./commercial-editor').then(m => m.CommercialEditor) },
        { path: 'settings', data: title('settings'), loadComponent: () => import('./tournament-settings').then(m => m.TournamentSettings) },
        { path: 'teams', data: title('teams'), loadComponent: () => import('./roster-pages').then(m => m.TeamsPage) },
        { path: 'groups', data: title('groups'), loadComponent: () => import('./roster-pages').then(m => m.GroupsPage) },
        { path: 'schedule', data: title('schedule'), loadComponent: () => import('./schedule-page').then(m => m.SchedulePage) },
        { path: 'rules', canDeactivate: [unsavedChangesGuard], data: { kind: 'rules' }, loadComponent: () => import('./content-editor').then(m => m.ContentEditor) },
        { path: 'parking', canDeactivate: [unsavedChangesGuard], data: { kind: 'parking' }, loadComponent: () => import('./content-editor').then(m => m.ContentEditor) },
        { path:'helpers', loadComponent:()=>import('./helpers').then(m=>m.Helpers) },
        { path: 'live', data: title('live'), canDeactivate: [unsavedChangesGuard], loadComponent: () => import('./live-console').then(m => m.LiveConsole) },
      ] },
    { path: ':slug/live', redirectTo: 'tournaments/:slug/live', pathMatch: 'full' },
    { path: ':slug', redirectTo: 'tournaments/:slug', pathMatch: 'full' },
  ],
}];
