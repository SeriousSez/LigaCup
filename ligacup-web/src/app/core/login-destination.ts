interface Destinations {
  administration: boolean;
  internal: boolean;
  preview: boolean;
  matches: boolean;
  assigned: boolean;
}

export function defaultDestination(access: Destinations): string {
  return access.administration && access.internal ? '/admin' : access.assigned ? '/match-day/matches' : '/account';
}

// Only application routes. Reject encoded path separators, dot segments, outlets,
// login/proof routes and protocol-relative URLs before invoking the Angular router.
export function safeReturnUrl(requested: string | null): string | undefined {
  if (!requested || !/^\/[\p{L}\p{N}_/%-]*(?:\?[\p{L}\p{N}_=&.+%:@,-]*)?$/u.test(requested)) return;
  const [path, query] = requested.split('?');
  try {
    // Angular serializes non-ASCII slugs. Never allow encoded ASCII to disguise a route.
    if (/%[0-7]/.test(path) || !/^\/(?:[\p{L}\p{N}_-]+(?:\/[\p{L}\p{N}_-]+)*)?$/u.test(decodeURIComponent(path))) return;
    if (query && /[\x00-\x1f\x7f\\%]/.test(decodeURIComponent(query))) return;
  } catch { return; }
  // Invitations are authenticated inline with a one-use, in-memory proof.
  if (path.startsWith('/match-day/') && path !== '/match-day/matches') return;
  if (/^\/(login|signup|registration)(\/|$)/i.test(path) || /^\/account\//i.test(path)) return;
  return requested;
}

export function loginDestination(requested: string | null, access: Destinations): string {
  const fallback = defaultDestination(access);
  const target = safeReturnUrl(requested);
  if (!target) return fallback;
  const path = target.split('?')[0];
  if (path === '/match-day/matches' && !access.matches) return fallback;
  if (/^\/admin(\/|$)/i.test(path) && !access.administration) return fallback;
  if (/^\/preview(\/|$)/i.test(path) && !access.preview) return fallback;
  return target;
}
