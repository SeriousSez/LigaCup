import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { environment } from '../../environments/environment';
import { AuthService } from './auth.service';
import { LiveUpdate } from './models';

export type LiveConnectionState = 'disconnected' | 'connecting' | 'connected';

@Injectable({ providedIn: 'root' })
export class LiveService {
    private readonly auth = inject(AuthService);
    private connection?: HubConnection;
    private key = '';
    private retry?: number;
    private handler?: (update: LiveUpdate) => void;
    private refresh?: () => Promise<void>;
    readonly state = signal<LiveConnectionState>('disconnected');

    constructor() {
        inject(DestroyRef).onDestroy(() => void this.stop());
    }

    async watch(
        slug: string | string[],
        onUpdate: (update: LiveUpdate) => void,
        onReconnect: () => Promise<void>,
        privateWorkspace = false,
    ): Promise<void> {
        const slugs = [...new Set(typeof slug === 'string' ? [slug] : slug)].sort();
        const key = JSON.stringify([privateWorkspace, slugs]);
        this.handler = onUpdate;
        this.refresh = onReconnect;
        if (this.connection && this.key === key) return;

        void this.stop();
        this.key = key;
        this.state.set('connecting');
        const contract = document.querySelector<HTMLMetaElement>('meta[name="ligacup-contract"]')?.content;
        const query = contract ? '?contract=' + encodeURIComponent(contract) : '';
        const hub = this.connection = new HubConnectionBuilder()
            .withUrl(environment.apiBaseUrl + '/hubs/live' + query, privateWorkspace ? {
                accessTokenFactory: async () => (await this.auth.validToken()) ?? '',
            } : {})
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(environment.production ? LogLevel.Warning : LogLevel.Information)
            .build();

        // A replaced connection can still fire close/reconnect callbacks.
        const current = () => this.connection === hub;
        const refresh = () => current() && this.refresh?.().catch(() => undefined);
        hub.on(!slugs.length && privateWorkspace ? 'matchDayChanged' : privateWorkspace ? 'workspaceChanged' : 'tournamentChanged', refresh);
        if (!privateWorkspace) hub.on('liveUpdate', update => current() && this.handler?.(update));
        hub.onreconnecting(() => { if (current()) this.state.set('connecting'); });
        const retry = () => {
            if (!current()) return;
            this.state.set('disconnected');
            window.clearTimeout(this.retry);
            this.retry = window.setTimeout(() => void connect(true), 5000 + Math.random() * 3000);
        };
        const connect = async (rejoin: boolean) => {
            if (!current()) return;
            this.state.set('connecting');
            try {
                if (hub.state === HubConnectionState.Disconnected) await hub.start();
                for (const name of slugs) {
                    if (!current()) return;
                    if (privateWorkspace) await hub.invoke('JoinWorkspace', name, this.auth.organization()?.id);
                    else await hub.invoke('JoinTournament', name);
                }
                // A public group join restores transport only. The page separately tracks catch-up.
                if (rejoin && !privateWorkspace) {
                    if (current()) this.state.set('connected');
                    await refresh();
                    return;
                }
                if (rejoin) await refresh();
                if (current()) this.state.set('connected');
            } catch {
                if (!current()) return;
                await hub.stop().catch(() => undefined);
                retry();
                if (rejoin) void refresh();
            }
        };
        hub.onreconnected(() => connect(true));
        hub.onclose(retry);
        await connect(false);
    }

    async stop(): Promise<void> {
        const previous = this.connection;
        this.connection = undefined;
        window.clearTimeout(this.retry);
        this.state.set('disconnected');
        // Closing the transport releases every group atomically, even after a slug rename.
        await previous?.stop().catch(() => undefined);
    }
}
