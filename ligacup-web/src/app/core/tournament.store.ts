import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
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

    readonly detail = signal<TournamentDetail | null>(null);
    readonly loading = signal(false);
    readonly error = signal<string | null>(null);
    readonly connectionState = this.live.state;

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

        const matches = current.matches.some((match) => match.id === update.match.id)
            ? current.matches.map((match) => (match.id === update.match.id ? update.match : match))
            : [...current.matches, update.match];

        this.detail.set({
            ...current,
            matches,
            tables: update.tables,
            bracket: update.bracket,
            topScorers: update.topScorers,
        });
    }
}
