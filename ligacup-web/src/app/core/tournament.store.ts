import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom, Observable, timeout } from 'rxjs';
import { Listing } from './commercial';
import { ApiService } from './api.service';
import { LiveService } from './live.service';
import { LiveUpdate, Match, TournamentDetail } from './models';

/**
 * Single source of truth for the tournament currently on screen. Live pushes patch the
 * cached detail in place so the tables and bracket repaint without another round trip.
 */
@Injectable({ providedIn: 'root' })
export class TournamentStore {
    private readonly api = inject(ApiService);
    private readonly live = inject(LiveService);

    readonly listing = signal<Listing | null>(null);
    readonly linked = signal<TournamentDetail[]>([]);
    readonly stale = signal(false);
    readonly lastUpdate = signal<LiveUpdate | null>(null);
    readonly detail = signal<TournamentDetail | null>(null);
    readonly loading = signal(false);
    readonly error = signal<string | null>(null);
    readonly connectionState = this.live.state;
    private readonly offline = signal(false);
    readonly lastUpdated = signal<number | null>(null);
    readonly updateStatus = computed(() => {
        if (this.offline() || this.connectionState() === 'disconnected') return 'lost';
        if (this.connectionState() === 'connecting') return 'reconnecting';
        return this.stale() ? 'awaiting' : 'active';
    });
    readonly pending = computed(() => this.updateStatus() !== 'active');

    readonly groupMatches = computed(
        () => this.detail()?.matches.filter((match) => match.stage === 'Group') ?? [],
    );

    readonly liveMatches = computed(
        () =>
            this.detail()?.matches.filter(
                (match) =>
                    match.status === 'Live' || match.status === 'HalfTime' || match.status === 'Paused',
            ) ?? [],
    );

    private admin = false;
    private generation = 0;
    private readonly lifecycle = inject(DestroyRef);


    async load(slug: string, admin = false): Promise<void> {
        const generation = ++this.generation;
        this.admin = admin;
        this.loading.set(true);
        this.error.set(null);

        try {
            const detail = await firstValueFrom(this.api.getTournament(slug, this.admin));
            if (generation !== this.generation || this.lifecycle.destroyed) return;
            this.detail.set(detail);
            await this.live.watch(
                slug,
                (update) => this.apply(update),
                async () => this.reload(),
                admin,
            );
        } catch {
            if (generation !== this.generation || this.lifecycle.destroyed) return;
            this.detail.set(null);
            this.error.set('That tournament could not be loaded.');
        } finally {
            if (generation === this.generation) this.loading.set(false);
        }
    }

    async reload(): Promise<void> {
        if (this.lifecycle.destroyed) return;
        const generation = this.generation;
        const slug = this.detail()?.tournament.slug;
        if (slug) {
            const result = await firstValueFrom(this.api.getTournament(slug, this.admin));
            if (generation === this.generation && !this.lifecycle.destroyed) this.detail.set(result);
        }
    }

    /** Applies a locally issued change straight away, ahead of the broadcast arriving. */
    patchMatch(match: Match): void {
        const current = this.detail();
        if (!current) {
            return;
        }

        this.detail.set({
            ...current,
            matches: current.matches.map((existing) => (existing.id === match.id ? match : existing)),
        });
    }

    private apply(update: LiveUpdate): void {
        const current = this.detail();
        if (!current || current.tournament.slug !== update.slug) {
            return;
        }

        this.detail.set(mergeUpdate(current, update));
    }

    /** One page owns the public subscription, even when an event spans several competitions. */
    follow(route: string | number, preview = false, singleMatch = false): () => void {
        let closed = false, running = false, queued = false;
        let timer = 0;
        const events = new AbortController();
        const get = <T>(source: Observable<T>) => firstValueFrom(source.pipe(timeout(12000)));
        const reset = () => {
            this.detail.set(null);
            this.listing.set(null);
            this.linked.set([]);
            this.lastUpdate.set(null);
            this.lastUpdated.set(null);
        };
        reset();
        this.offline.set(!navigator.onLine);
        this.loading.set(true);
        this.error.set(null);
        this.stale.set(true);

        const stop = () => {
            closed = true;
            events.abort();
            window.clearTimeout(timer);
            void this.live.stop();
        };
        const apply = (update: LiveUpdate) => {
            if (closed) return;
            // Do not let an older inflight snapshot overwrite a more recent push.
            const matches = (d: TournamentDetail) => d.tournament.id === update.match.tournamentId
                && d.tournament.slug === update.slug;
            const main = this.detail();
            if (main && matches(main)) this.apply(update);
            else if (this.linked().some(matches)) {
                this.linked.update(list => list.map(d => matches(d) ? mergeUpdate(d, update) : d));
            } else return;
            if (running) queued = true;
            this.lastUpdate.set(update);
            if (!this.pending()) this.lastUpdated.set(Date.now());
        };
        const reconcile = () => {
            if (!closed) this.stale.set(true);
            return refresh();
        };
        const refresh = async () => {
            if (closed) return;
            if (running) { queued = true; return; }
            running = true;
            window.clearTimeout(timer);
            try {
                const slug = typeof route === 'number' ? (await get(this.api.publicLink(route))).slug : route;
                const event = await get(this.api.listing(slug, preview));
                if (closed) return;
                if (typeof route === 'number' && event.id !== route || this.listing() && this.listing()!.id !== event.id)
                    throw {status: 404};
                const categories = new Map<number, string>();
                if (!preview && !singleMatch) for (const o of event.offerings) {
                    if (o.competitionSlug && o.competitionId && o.competitionId !== event.id)
                        categories.set(o.competitionId, o.competitionSlug);
                }

                // Join before reading scores. A slow or blocked hub must not block HTTP access.
                const joined = this.live.watch(preview ? slug : [slug, ...categories.values()], apply, reconcile, preview);
                const ready = await Promise.race([joined.then(() => true), new Promise<boolean>(r => setTimeout(() => r(false), 650))]);
                if (!ready) void joined.then(() => { if (!closed && this.live.state() === 'connected') void reconcile(); });
                if (closed) return;
                const [main, ...children] = await Promise.all([
                    get(this.api.getTournament(slug, preview)),
                    ...Array.from(categories, async ([id, name]) => {
                        try {
                            const data = await get(this.api.getTournament(name));
                            return data.tournament.id === id ? data : null;
                        } catch (e) {
                            if ((e as {status?: number}).status === 404) return null;
                            throw e;
                        }
                    })
                ] as const);
                if (closed) return;
                if (main.tournament.id !== event.id) throw {status: 404};
                if (!queued || !this.detail()) {
                    this.listing.set(event);
                    this.detail.set(main);
                    this.linked.set(children.filter((c): c is TournamentDetail => c !== null));
                }
                // A queued refresh means this response may predate a push or a new subscription.
                this.stale.set(queued || !ready || !navigator.onLine || children.includes(null));
                if (!queued && navigator.onLine && !children.includes(null)) {
                    this.lastUpdate.set(null);
                    this.lastUpdated.set(Date.now());
                }
                this.error.set(null);
            } catch (error) {
                if (closed) return;
                this.stale.set(true);
                if ([400,401,403,404,410,412].includes((error as {status: number}).status)) {
                    reset();
                    stop();
                    this.error.set('unavailable');
                } else if (!this.detail()) this.error.set('pending');
            } finally {
                running = false;
                if (!closed) {
                    this.loading.set(false);
                    const delay = queued ? 100 : this.stale() || this.live.state() !== 'connected'
                        ? 7000 : 45000 + Math.random() * 15000;
                    queued = false;
                    timer = window.setTimeout(() => { if (!document.hidden) void refresh(); }, delay);
                } else if (this.error()) this.loading.set(false);
            }
        };
        const resume = () => {
            this.offline.set(!navigator.onLine);
            this.stale.set(true);
            if (!document.hidden && navigator.onLine) void refresh();
        };
        window.addEventListener('offline', resume, {signal: events.signal});
        window.addEventListener('online', resume, {signal: events.signal});
        window.addEventListener('pageshow', resume, {signal: events.signal});
        document.addEventListener('visibilitychange', resume, {signal: events.signal});
        void refresh();
        return stop;
    }
}

export function mergeUpdate(current: TournamentDetail, update: LiveUpdate): TournamentDetail {
    // A result may change participants in later ties as well as the match just played.
    const changed = new Map(update.bracket.map(item => [item.match.id, item.match]));
    changed.set(update.match.id, update.match);
    const matches = current.matches.map(m => changed.get(m.id) ?? m);
    if (!matches.some(m => m.id === update.match.id)) matches.push(update.match);
    return { ...current, matches, tables: update.tables, bracket: update.bracket, topScorers: update.topScorers };
}
