import { english, Strings } from './i18n/strings';

/** The API supplies an HTTP status and validation field names. Older endpoints have only a message. */
export function requestError(failure: unknown, t: Strings, fallback: string): string {
  const response = failure as { status?: number; error?: { message?: string; errors?: Record<string, unknown> } } | null;
  if (response?.status === 503) return t.workspace.unavailable;
  if (response?.status === 403) return t.organization.noMembership;
  if (t === english && response?.error?.message && (response.status ?? 500) < 500) return response.error.message;
  if (response?.status === 409) return t.workspace.conflict;
  const fields = response?.error?.errors;
  if (fields?.['byeTeamIds']) return t.workspace.invalidFields + ' ' + t.setup.byeTeamForRound;
  return fields ? t.workspace.invalidFields : fallback;
}
