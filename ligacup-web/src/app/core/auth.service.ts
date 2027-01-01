import {
    HttpErrorResponse,
    HttpEvent,
    HttpHandlerFn,
    HttpInterceptorFn,
    HttpRequest,
    HttpClient,
} from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, firstValueFrom, catchError, from, switchMap, tap, throwError } from 'rxjs';
import { environment } from '../../environments/environment';
import { commandAccount } from './command-retry';
import { AuthResponse } from './models';

export type OrganizationRole = 'Owner' | 'Administrator' | 'TournamentManager' | 'Viewer';
export interface OrganizationContext {
    id: number;
    name: string;
    role: OrganizationRole;
    canCreateTournament?: boolean;
    canViewWebsiteUsers?: boolean;
    isWebsite?: boolean;
    description: string | null;
    contactEmail: string | null;
    revision: string;
}

// Mirrors OrganizationRole.CanEdit. A team Owner/Manager and a read-only
// organization Viewer have no administration responsibilities.
export function administrativeRole(role?: OrganizationRole): boolean {
    return role === 'Owner' || role === 'Administrator' || role === 'TournamentManager';
}

export function selectOrganization(choices: OrganizationContext[], preferred: number): OrganizationContext | null {
    return choices.find(o => o.id === preferred) ?? choices.find(o => o.isWebsite) ??
        (choices.length === 1 ? choices[0] : null);
}

const STORAGE_KEY = 'ligacup.auth';

/** Renew this far before the access token expires, so a slow request never races the clock. */
const RENEW_BEFORE_MS = 60_000;

@Injectable({ providedIn: 'root' })
export class AuthService {
    private readonly http = inject(HttpClient);
    private readonly router = inject(Router);
    private readonly session = signal<AuthResponse | null>(restore());

    constructor() {
        window.addEventListener?.('storage', event => {
            if (event.key !== STORAGE_KEY && event.key !== null) return;
            const updated = restore();
            if (updated?.username !== this.user()?.username) {
                this.session.set(null);
                this.organization.set(null);
                this.organizations.set([]);
                location.replace('/');
            } else this.session.set(updated);
        });
    }

    forget(): void { this.clear(); }

    cacheAppearance(username: string, appearance: NonNullable<AuthResponse['appearance']>): void {
        const session = this.session();
        if (!session || username !== session.username ||
            (session.appearance?.mode === appearance.mode && session.appearance.theme === appearance.theme)) return;
        const updated = { ...session, appearance };
        this.session.set(updated);
        // A preference response must never restore a logged-out or rotated credential.
        if (restore()?.refreshToken === session.refreshToken)
            localStorage.setItem(STORAGE_KEY, JSON.stringify(updated));
    }

    async verifyEmail(token: string): Promise<string | null> {
        // Renew before taking the snapshot so the bearer and refresh credentials agree.
        await this.validToken();
        const previous = this.session();
        const result = await firstValueFrom(this.http.post<{ session: AuthResponse } | null>(
            `${environment.apiBaseUrl}/api/account/verify`,
            previous ? { token, refreshToken: previous.refreshToken } : { token }
        ));
        if (!result?.session || !previous || previous.username !== result.session.username ||
            previous.refreshToken !== this.session()?.refreshToken ||
            previous.refreshToken !== restore()?.refreshToken) return null;
        this.store(result.session);
        return result.session.username;
    }

    /** Shared so several parallel requests trigger only one refresh call. */
    private inFlightRefresh: Promise<AuthResponse | null> | null = null;

    readonly user = computed(() => this.session());
    readonly isLoggedIn = computed(() => this.session() !== null);
    readonly isAdmin = computed(() => this.session()?.role === 'Admin');
    readonly expired = signal(false);
    readonly canAdminister = computed(() => !this.contextFailed() &&
        (this.isAdmin() || this.organizations().some(o => administrativeRole(o.role))));
    private readonly duties = signal({matches:false, participant:false, assigned:false});
    readonly matchDay = computed(() => this.duties().matches);
    readonly participant = computed(() => this.duties().participant);
    readonly assigned = computed(() => this.duties().assigned);
    readonly destinations = computed(() => ({
        administration: this.canAdminister(),
        // An existing grant elsewhere can still open its scoped workspace explicitly.
        internal: this.isAdmin() || this.organizations().some(o => o.isWebsite && administrativeRole(o.role)),
        preview: !this.contextFailed() && !!this.organization(),
        assigned: this.assigned(),
        matches: this.matchDay(),
    }));
    private dutyRequest = 0;
    setDuties(data: {cups: {assigned:boolean}[]; participant:boolean}) {
        this.dutyRequest++;
        this.duties.set({matches:data.cups.length > 0, participant:data.participant, assigned:data.cups.some(c => c.assigned)});
    }
    async loadDuties() {
        const name = this.user()?.username;
        if (!name) return false;
        const request = ++this.dutyRequest;
        try {
            const data = await firstValueFrom(this.http.get<{cups:{assigned:boolean}[],participant:boolean}>(
                environment.apiBaseUrl+'/api/match-day'));
            if (request !== this.dutyRequest || name !== this.user()?.username) return false;
            this.setDuties(data);
            return true;
        } catch { /* Keep navigation during a brief outage, but withhold private guides. */ return false; }
    }
    readonly contextFailed = signal(false);

    readonly organizations = signal<OrganizationContext[]>([]);
    readonly organization = signal<OrganizationContext | null>(null);
    readonly canCreateTournament = computed(() => this.organization()?.canCreateTournament === true);
    readonly canViewWebsiteUsers = computed(() => !this.contextFailed() &&
        (this.organization()?.canViewWebsiteUsers === true ||
            this.isAdmin() && (!this.organization() || this.organization()?.isWebsite === true)));
    readonly canEdit = computed(() => administrativeRole(this.organization()?.role));
    readonly canManageMembers = computed(() => ['Owner', 'Administrator'].includes(this.organization()?.role ?? ''));

    private contextRequest = 0;

    async loadOrganizations(keepContextOnNetworkFailure = false): Promise<boolean> {
        const request = ++this.contextRequest;
        const account = this.user()?.username;
        if (!account) return false;
        try {
            const memberships = await firstValueFrom(this.http.get<OrganizationContext[]>(`${environment.apiBaseUrl}/api/admin/organization/context`));
            if (request !== this.contextRequest || account !== this.user()?.username) return false;
            const editors = memberships.filter(o => administrativeRole(o.role));
            // Preserve a scoped read-only preview when the account has no editing scope.
            const choices = editors.length ? editors : memberships.filter(o => o.role === 'Viewer');
            this.contextFailed.set(false);
            this.organizations.set(choices);
            this.organization.set(selectOrganization(choices, Number(sessionStorage.getItem('ligacup.org.' + account))));
            return true;
        } catch (error) {
            if (request !== this.contextRequest || account !== this.user()?.username) return false;
            this.contextFailed.set(true);
            if (keepContextOnNetworkFailure && error instanceof HttpErrorResponse && (error.status === 0 || error.status >= 500)) return false;
            this.organizations.set([]);
            this.organization.set(null);
            return false;
        }
    }

    selectOrganization(id: number): void {
        const choice = this.organizations().find(o => o.id === id);
        if (!choice) return;
        sessionStorage.setItem('ligacup.org.' + this.user()?.username, String(id));
        this.organization.set(choice);
    }

    login(username: string, password: string) {
        return this.http
            .post<AuthResponse>(`${environment.apiBaseUrl}/api/auth/login`, { username, password })
            .pipe(tap((response) => this.store(response)));
    }

    async logout(): Promise<void> {
        const refreshToken = this.session()?.refreshToken;
        this.clear();

        if (refreshToken) {
            try {
                await this.http
                    .post<void>(`${environment.apiBaseUrl}/api/auth/logout`, { refreshToken })
                    .toPromise();
            } catch {
                // The local session is already gone, so a failed revoke is not worth surfacing.
            }
        }

        if (!this.isLoggedIn()) void this.router.navigate(['/']);
    }

    /** The access token, refreshed first when it is expired or about to be. */
    async validToken(): Promise<string | null> {
        const session = this.session();
        if (!session) {
            return null;
        }

        const expiresAt = new Date(session.expiresUtc).getTime();
        if (expiresAt - Date.now() > RENEW_BEFORE_MS) {
            return session.token;
        }

        const refreshed = await this.refresh();
        return refreshed?.token ?? null;
    }

    async refresh(): Promise<AuthResponse | null> {
        if (this.inFlightRefresh) return this.inFlightRefresh;
        const request = this.performRefresh();
        this.inFlightRefresh = request;
        try { return await request; }
        finally { if (this.inFlightRefresh === request) this.inFlightRefresh = null; }
    }

    private async performRefresh(): Promise<AuthResponse | null> {
        const refreshToken = this.session()?.refreshToken;
        if (!refreshToken) {
            this.clear();
            return null;
        }

        try {
            const response = await firstValueFrom(this.http
                .post<AuthResponse>(`${environment.apiBaseUrl}/api/auth/refresh`, { refreshToken }));

            if (this.session()?.refreshToken !== refreshToken) return null;
            if (!response) {
                this.clear(true);
                return null;
            }

            this.store(response);
            return response;
        } catch (error) {
            if (this.session()?.refreshToken !== refreshToken) return null;
            // A transport failure isn't evidence that the refresh credential expired.
            if (!(error instanceof HttpErrorResponse) || ![400,401].includes(error.status)) throw error;
            const latest = restore();
            if (latest && latest.refreshToken !== refreshToken) {
                if (latest.username !== this.user()?.username) return null;
                this.session.set(latest);
                return latest;
            }
            this.clear(true);
            return null;
        }
    }

    private store(response: AuthResponse): void {
        this.expired.set(false);
        if (response.username !== this.user()?.username) {
            this.contextRequest++;
            this.contextFailed.set(false);
            this.inFlightRefresh = null;
            this.setDuties({cups:[], participant:false});
            this.organization.set(null);
            this.organizations.set([]);
        }
        this.session.set(response);
        localStorage.setItem(STORAGE_KEY, JSON.stringify(response));
    }

    private clear(expired = false): void {
        this.contextRequest++;
        this.inFlightRefresh = null;
        this.expired.set(expired);
        this.contextFailed.set(false);
        this.session.set(null);
        this.setDuties({cups:[], participant:false});
        this.organization.set(null);
        this.organizations.set([]);
        localStorage.removeItem(STORAGE_KEY);
    }
}

/**
 * Keeps a stored session usable across restarts. The access token may well be expired
 * here, which is fine: the refresh token is what proves the session is still valid.
 */
function restore(): AuthResponse | null {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) {
        return null;
    }

    try {
        const parsed = JSON.parse(raw) as AuthResponse;
        return parsed.refreshToken ? parsed : null;
    } catch {
        localStorage.removeItem(STORAGE_KEY);
        return null;
    }
}

const AUTH_FREE_PATHS = ['/api/auth/login', '/api/auth/refresh', '/api/auth/logout', '/api/account/availability', '/api/contact/enquiries'];

export const authInterceptor: HttpInterceptorFn = (request, next) => {
    const auth = inject(AuthService);

    // Only attach the bearer token to our own API so it never leaks to third-party hosts.
    const { origin, pathname: path } = new URL(request.url, window.location.origin);
    const isOwnApi = origin === environment.apiBaseUrl;
    if (isOwnApi) {
        request = request.clone({ withCredentials: true });
    }
    const isAuthCall = AUTH_FREE_PATHS.includes(path) || (request.method === 'GET'
        && (path.startsWith('/api/tournaments/') || /^\/api\/listings\/[^/]+$/.test(path)));

    if (!isOwnApi || isAuthCall) {
        return next(request);
    }

    const account = auth.user()?.username ?? null;
    request.context.set(commandAccount, account);
    const selected = auth.organization()?.id;
    if (selected && (path.startsWith('/api/admin/') || path.startsWith('/api/live/'))) {
        request = request.clone({ setHeaders: { 'X-Organization-Id': String(selected) } });
    }
    return from(auth.validToken()).pipe(
        switchMap((token) => {
            if ((account && !token) || account !== (auth.user()?.username ?? null)) return throwError(() => new HttpErrorResponse({ status: 401 }));
            const authorised = token
                ? request.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
                : request;

            return next(authorised).pipe(
                catchError((error: unknown) => retryOnce(error, auth, authorised, next)),
            );
        }),
    );
};

/** A 401 can still mean a token revoked server-side, so try one forced refresh. */
function retryOnce(
    error: unknown,
    auth: AuthService,
    request: HttpRequest<unknown>,
    next: HttpHandlerFn,
): Observable<HttpEvent<unknown>> {
    if (!(error instanceof HttpErrorResponse) || error.status !== 401 || !auth.isLoggedIn() || request.context.get(commandAccount) !== auth.user()?.username) {
        return throwError(() => error);
    }

    return from(auth.refresh()).pipe(
        switchMap((session) => {
            if (!session || session.username !== request.context.get(commandAccount)) {
                return throwError(() => error);
            }

            return next(request.clone({ setHeaders: { Authorization: `Bearer ${session.token}` } }));
        }),
    );
}
