import { HttpClient } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthService } from './auth.service';

export const modes = ['system', 'light', 'dark'] as const;
export const themes = {
  classic: 'LigaCup Classic', midnight: 'Midnight', graphite: 'Graphite', stadium: 'Stadium', crimson: 'Crimson'
};
export interface Preferences {
  mode: typeof modes[number];
  theme: keyof typeof themes;
}

const guestKey = 'ligacup.appearance';

export function preferences(value?: Partial<Preferences> | null): Preferences {
  return {
    mode: value?.mode && modes.includes(value.mode) ? value.mode : 'system',
    theme: typeof value?.theme === 'string' && Object.hasOwn(themes, value.theme) ? value.theme : 'classic'
  };
}

function guest(): Preferences {
  try { return preferences(JSON.parse(localStorage.getItem(guestKey) ?? 'null')); }
  catch { return preferences(); }
}

@Injectable({ providedIn: 'root' })
export class Appearance {
  private readonly auth = inject(AuthService);
  private readonly http = inject(HttpClient);
  private readonly url = environment.apiBaseUrl + '/api/auth/appearance';
  private readonly visitor = signal(guest());
  private readonly username = computed(() => this.auth.user()?.username);
  private activeUser = this.username();
  readonly opener = signal<HTMLElement | null>(null);
  private readonly changes = signal<Partial<Preferences>>({});
  readonly value = computed(() => {
    const user = this.auth.user();
    return user ? preferences({ ...user.appearance, ...this.changes() }) : this.visitor();
  });
  readonly state = signal<'idle' | 'saving' | 'saved' | 'failed'>('idle');
  private revision = 0;
  private session = 0;

  constructor() {
    effect(() => {
      if (this.activeUser === this.username()) return;
      this.activeUser = this.username();
      this.opener.set(null);
      this.session++;
      this.revision++;
      this.changes.set({});
      this.state.set('idle');
    });
    effect(() => this.apply(this.value()));
    window.addEventListener('focus', () => void this.synchronise());
    window.addEventListener('storage', e => {
      if (!e.key || e.key === guestKey) this.visitor.set(guest());
    });
  }

  private apply(value: Preferences) {
    const root = document.documentElement;
    root.dataset['mode'] = value.mode;
    root.dataset['theme'] = value.theme;
  }

  /** Reconcile other devices before rendering the app. Offline startup uses the cached session. */
  async synchronise() {
    const user = this.username();
    if (!user || this.state() === 'saving' || this.state() === 'failed') return;
    const revision = ++this.revision;
    try {
      const remote = await firstValueFrom(this.http.get<Preferences>(this.url).pipe(timeout(2500)));
      if (revision !== this.revision || user !== this.username()) return;
      this.auth.cacheAppearance(user, preferences(remote));
      this.apply(this.value());
    } catch { /* Leave the last known appearance in place. */ }
  }

  choose(change: Partial<Preferences>) {
    this.revision++;
    if (this.username()) this.changes.update(pending => ({ ...pending, ...change }));
    else this.visitor.update(previous => ({ ...previous, ...change }));
    this.apply(this.value());
    if (this.state() !== 'saving') void this.save();
  }

  async save() {
    const user = this.username();
    const session = this.session;
    if (!user) {
      try {
        localStorage.setItem(guestKey, JSON.stringify(this.visitor()));
        this.state.set('saved');
      } catch { this.state.set('failed'); }
      return;
    }
    // Serialize writes. Rapid choices coalesce, and a mode switch never replaces
    // the theme from another device. Discard completions from a previous login.
    this.state.set('saving');
    while (session === this.session && user === this.username()) {
      const pending = this.changes();
      try {
        const saved = await firstValueFrom(this.http.patch<Preferences>(this.url, pending, { timeout: 10000 }));
        if (session !== this.session || user !== this.username()) return;
        this.auth.cacheAppearance(user, preferences(saved));
        const next = { ...this.changes() };
        if (next.mode === pending.mode) delete next.mode;
        if (next.theme === pending.theme) delete next.theme;
        this.changes.set(next);
        if (!next.mode && !next.theme) {
          this.state.set('saved');
          return;
        }
      } catch {
        if (session === this.session && user === this.username()) this.state.set('failed');
        return;
      }
    }
  }
}
