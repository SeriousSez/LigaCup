// Only application routes. Reject encoded path separators, dot segments, outlets,
// login/proof routes and protocol-relative URLs before invoking the Angular router.
export function loginDestination(requested: string | null, administration: boolean): string {
  const fallback = administration ? '/admin' : '/account';
  if (!requested || !/^\/(?:[\w-]+(?:\/[\w-]+)*)?(?:\?[\w=&.+%-]*)?$/.test(requested)) return fallback;
  const [path, query] = requested.split('?');
  if (query) {
    try {
      if (/[\x00-\x1f\x7f\\%]/.test(decodeURIComponent(query))) return fallback;
    } catch { return fallback; }
  }
  if (/^\/(login|signup|registration)(\/|$)/i.test(path) || /^\/account\//i.test(path)) return fallback;
  if (/^\/(admin|preview)(\/|$)/i.test(path) && !administration) return fallback;
  return requested;
}
