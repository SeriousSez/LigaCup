import type { Listing } from './commercial';
import type { Pitch } from './organizer';

export const environments = ['Unspecified','Indoor','Outdoor','Mixed'] as const;
export const surfaces = ['NaturalGrass','ArtificialGrass','SportsFloor','Other'] as const;
export type PlayingEnvironment = typeof environments[number];
export type Surface = typeof surfaces[number];
export interface Conditions {
  environment: PlayingEnvironment | null;
  surfaces: Surface[] | null;
  requireSurface: boolean;
}

const labels = {
  Unspecified: ['Ikke angivet','Unspecified'], Indoor: ['Indendørs','Indoor'],
  Outdoor: ['Udendørs','Outdoor'], Mixed: ['Blandet','Mixed'],
  NaturalGrass: ['Naturgræs','Natural grass'], ArtificialGrass: ['Kunstgræs','Artificial grass'],
  SportsFloor: ['Halgulv','Indoor sports flooring'], Other: ['Andet','Other']
};
export function conditionLabel(value: keyof typeof labels, da: boolean) {
  return labels[value][da ? 0 : 1];
}
export function environmentOptions(da: boolean) {
  return environments.map(value => ({value, label: conditionLabel(value,da)}));
}
export function defaultConditions(inherit = false): Conditions {
  return {environment: inherit ? null : 'Unspecified', surfaces: inherit ? null : [], requireSurface:false};
}
export function resolveConditions(defaults: Conditions, category?: Conditions): Conditions {
  return {
    environment: category?.environment ?? defaults.environment,
    surfaces: category?.surfaces ?? defaults.surfaces,
    requireSurface: category?.surfaces == null ? defaults.requireSurface : category.requireSurface
  };
}

export function suggestedEnvironment(selected: Pitch[]): PlayingEnvironment {
  if (!selected.length || selected.some(p => !p.environment || p.environment === 'Unspecified')) return 'Unspecified';
  return selected.every(p => p.environment === selected[0].environment) ? selected[0].environment : 'Mixed';
}
export function suitable(pitch: Pitch, c: Conditions) {
  return pitch.active && (c.environment === 'Unspecified' || c.environment === 'Mixed' || pitch.environment === c.environment)
    && (!c.requireSurface || pitch.surface !== 'Unspecified' && c.surfaces?.includes(pitch.surface));
}

export function surfaceText(c: Conditions, da: boolean) {
  if (!c.surfaces?.length) return '';
  const choices = c.surfaces.map(s => conditionLabel(s,da)).join(da ? ' eller ' : ' or ');
  return c.requireSurface ? choices : choices + (da ? ' (ønske)' : ' (preferred)');
}
export function conditionText(c: Conditions | undefined, da: boolean, format?: string | null) {
  const env = c?.environment;
  return [env && env !== 'Unspecified' ? conditionLabel(env,da) : '', format, c && surfaceText(c,da)]
    .filter(Boolean).join(' · ');
}

export function listingConditions(l: Listing, da: boolean) {
  const common = new Set(l.offerings.map(o => o.conditions && surfaceText(o.conditions, da)));
  const formats = new Set(l.offerings.map(o => o.playingFormat));
  const env = l.environment && l.environment !== 'Unspecified' && conditionLabel(l.environment,da);
  const surface = common.size === 1 && [...common][0];
  return env || surface ? [env, formats.size === 1 && [...formats][0], surface].filter(Boolean).join(' · ') : '';
}

// Indoor/outdoor and any sporting filters must match the SAME opportunity.
// Mixed describes the event as a whole, including a split across categories.
export function matchesOpportunity(l: Listing, filter: string, matches: (o: Listing['offerings'][number]) => boolean,
                                   hasCategoryFilter: boolean) {
  if (filter === 'Mixed' && l.environment !== 'Mixed') return false;
  const accepts = (env?: PlayingEnvironment | null) => !filter || filter === 'Mixed' || env === filter || env === 'Mixed';
  return l.offerings.length ? l.offerings.some(o => matches(o) && accepts(o.conditions?.environment))
    : !hasCategoryFilter && accepts(l.environment);
}
