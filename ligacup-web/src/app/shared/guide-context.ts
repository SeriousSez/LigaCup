import type { OrganizationRole } from '../core/auth.service';
import type { Guide, Page } from '../core/i18n/guides';
import { destinations } from '../core/i18n/guides';

export interface GuideAccess {
  role?: OrganizationRole;
  platform: boolean;
  create?: boolean;
  website?: boolean;
  helper: boolean;
  participant: boolean;
  invitation: boolean;
  enquiries: boolean;
}

export function authorized(guide: Guide, user: GuideAccess): boolean {
  switch (guide.access) {
    case 'public': return true;
    case 'invitation': return user.invitation;
    case 'helper': return user.helper;
    case 'participant': return user.participant;
    case 'create': return user.create === true;
    case 'website': return user.website === true;
    case 'member':
    case 'edit': return ['Owner', 'Administrator', 'TournamentManager'].includes(user.role ?? '');
    case 'owner': return user.role === 'Owner' && (guide.id !== 'enquiries' || user.enquiries);
    case 'platform': return user.platform;
    default: return false;
  }
}

// Ordering only. Access, prerequisites, text and history belong to the existing lessons.
export const organizerSequence = [
  'create', 'fees', 'venue', 'confirmation', 'registrations', 'transfer',
  'setup', 'schedule', 'publication', 'qr', 'helpers', 'live'
] as const;

export function organizerLessons(catalogue: Guide[], user: GuideAccess): Guide[] {
  return organizerSequence
    .map(id => catalogue.find(g => g.id === id))
    .filter((g): g is Guide => !!g && g.audience === 'organizer' && authorized(g, user));
}

export function destination(page: Page, event?: string, sport?: string) {
  if (!Object.hasOwn(destinations, page)) return null;
  const path = destinations[page as keyof typeof destinations];
  if ((path.includes(':event') && !event) || (path.includes(':sport') && !sport)) return null;
  return path.replace(':event', encodeURIComponent(event ?? '')).replace(':sport', encodeURIComponent(sport ?? ''));
}

export function recommended(guide: Guide, path: string, view: string, event?: string, sport?: string): boolean {
  if (guide.access === 'helper') return path === '/match-day/matches';
  if (sport && path === '/admin/tournaments/' + encodeURIComponent(sport)) {
    return ['setup', 'schedule', 'live'].includes(guide.id) || (guide.id === 'registrations' && sport === event);
  }
  if (path === destination('manual', event)) return guide.id === 'registrations';
  switch (guide.id) {
    case 'discover': return path === '/' || path === destinations.directory;
    case 'create': return [destinations.admin, destinations.cups, destinations.create].some(p => p === path) ||
      /^\/admin\/org\/plan\/[^/]+$/.test(path);
    case 'my-entries': return path === '/account' && ['registrations','tournaments','payments'].includes(view);
    case 'account': return path === '/account' && !['registrations','tournaments','payments'].includes(view);
    case 'overview': return !view || view === 'overview';
    case 'knockout': return ['tables','bracket'].includes(view);
    case 'fixtures': return ['fixtures','pitches'].includes(view);
    case 'workspace': return path === '/admin' || path === destinations.cups;
    case 'transfer': return path === destination('teams',event,sport) || path === destination('registrations',event,sport);
    default: return guide.steps[0].page === 'here' || path === destination(guide.steps[0].page, event, sport);
  }
}

// Never store paths, step data, registration references or assignment details.
export async function progressKey(username?: string): Promise<string | null> {
  const prefix = 'ligacup.completed-guides.';
  if (!username) return prefix + 'anonymous';
  // A username can be an email. Keep it out of persisted keys and never fall back to shared history.
  try {
    const bytes = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(prefix + username));
    return prefix + 'account.' + Array.from(new Uint8Array(bytes), b => b.toString(16).padStart(2, '0')).join('');
  } catch { return null; }
}
export function completion(guide: Guide) { return guide.id + '@' + guide.revision; }
export function readProgress(storage: Storage, key: string): string[] {
  try {
    const saved: unknown = JSON.parse(storage.getItem(key) ?? '[]');
    return Array.isArray(saved) ? saved.filter((v): v is string => typeof v === 'string') : [];
  } catch { return []; }
}
