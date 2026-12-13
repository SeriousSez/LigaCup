import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class Confirmation {
  readonly pending = signal<{ message: string; destructive: boolean; resolve: (accepted: boolean) => void } | null>(null);

  ask(message: string, destructive = true): Promise<boolean> {
    if (this.pending()) return Promise.resolve(false);
    return new Promise(resolve => this.pending.set({ message, destructive, resolve }));
  }

  finish(accepted: boolean): void {
    const prompt = this.pending();
    this.pending.set(null);
    prompt?.resolve(accepted);
  }
}
