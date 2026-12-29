import type { Listing, PublicPitch } from '../../core/commercial';
import type { Match, MatchStage, TournamentDetail } from '../../core/models';

export type Competition = { data: TournamentDetail; label: string };
export type Fixture = Competition & { match: Match; day: string; pitch: string; venue: string };
export function competitions(event: Listing, main: TournamentDetail, linked: TournamentDetail[]): Competition[] {
  return [main, ...linked].filter(d => d.teams.length || d.matches.length || d.tables.length)
    .map(data => {
      const names = event.offerings.filter(o => o.competitionId === data.tournament.id).map(o => o.name);
      return { data, label: names.join(' / ') || (linked.length ? data.tournament.name : '') };
    });
}

export function active(m: Match) {
  return m.status === 'Live' || m.status === 'Paused' || m.status === 'HalfTime';
}

export function dayOf(iso: string | null) {
  if (!iso) return '';
  const d = new Date(iso);
  return [d.getFullYear(), String(d.getMonth()+1).padStart(2,'0'), String(d.getDate()).padStart(2,'0')].join('-');
}

function key(label: string, venue: string) { return JSON.stringify([venue, label]); }

export function fixtures(event: Listing, cups: Competition[]): Fixture[] {
  return cups.flatMap(c => c.data.matches.map(match => {
    const venue = match.venue || (!c.data.tournament.hideMatchAddresses && c.data.tournament.location)
      || event.venue || event.address || '';
    const pitch = match.pitchLabel ?? match.pitchNumber?.toString();
    return { ...c, match, day: dayOf(match.kickoffUtc), pitch: pitch ? key(pitch, venue) : '', venue };
  })).sort((a,b) => (a.match.kickoffUtc ? Date.parse(a.match.kickoffUtc) : Infinity)
    - (b.match.kickoffUtc ? Date.parse(b.match.kickoffUtc) : Infinity)
    || a.match.round - b.match.round || a.match.sortOrder - b.match.sortOrder || a.match.id - b.match.id);
}

export function pitchList(event: Listing, games: Fixture[]) {
  const rows = new Map<string, { key: string; label: string; venue: string; pitch?: PublicPitch; games: Fixture[] }>();
  const configured = new Map(event.pitches?.map(p => [p.label, p]));
  const site = event.venue || event.address || '';
  for (const p of configured.values()) {
    const id = key(p.label, site);
    rows.set(id, {key: id, label: p.label, venue: site, pitch: p, games: []});
  }
  for (const game of games) {
    if (!game.pitch) continue;
    const label = game.match.pitchLabel ?? String(game.match.pitchNumber);
    if (!rows.has(game.pitch)) rows.set(game.pitch, {key: game.pitch, label, venue: game.venue, games: []});
    rows.get(game.pitch)!.games.push(game);
  }
  return [...rows.values()];
}

export function involves(m: Match, id: number) {
  return !id || m.homeTeamId === id || m.awayTeamId === id;
}

/** Only explicit participants qualify, even when a future tie references their current game. */
export function teamHighlight(games: Fixture[], team: number) {
  if (!team) return;
  const eligible = games.filter(g => involves(g.match, team)
    && !['Completed','Archived'].includes(g.data.tournament.status));
  return eligible.find(g => active(g.match)) ?? eligible.find(g => g.match.status === 'Scheduled');
}

export function roundSelection(stages: {stage: MatchStage}[], selected?: string) {
  const index = stages.findIndex(r => r.stage === selected);
  return {
    current: stages[index]?.stage ?? '',
    previous: index > 0 ? stages[index-1].stage : '',
    next: stages[index+1]?.stage ?? ''
  };
}

export function filterSchedule(games: Fixture[], team: number, pitch: string, status: string, day: string) {
  return games.filter(g => involves(g.match, team) && (!pitch || pitch === g.pitch)
    && (!status || g.match.status === status) && (!day || g.day === day));
}

export function groupBy<T>(items: T[], key: (item: T) => string) {
  const result = new Map<string,T[]>();
  for (const item of items) {
    const label = key(item);
    if (!result.has(label)) result.set(label, []);
    result.get(label)!.push(item);
  }
  return [...result].map(([label, items]) => ({label, items}));
}

export function rounds(games: Fixture[]) {
  const sorted = [...games].sort((a,b) => a.match.round - b.match.round);
  const stages: Exclude<MatchStage,'Group'>[] = ['RoundOf32','RoundOf16','QuarterFinal','SemiFinal','Final','ThirdPlacePlayOff'];
  const groups = stages.map(stage => ({stage, games: sorted.filter(g => g.match.stage === stage)}))
    .filter(r => r.games.length);
  return groups.map((r, i) => {
    // Draw the two-to-one join only when the persisted generator tokens agree.
    const next = groups[i+1]?.games;
    const connects = next && next.length * 2 === r.games.length
      && new Set(r.games.map(g => g.match.tie)).size === r.games.length
      && next.every(({match}, j) => {
        const a = r.games[j*2].match, b = r.games[j*2+1].match;
        return !!a.tie && !!b.tie && match.homeSource === 'Winner ' + a.tie && match.awaySource === 'Winner ' + b.tie;
      });
    return { ...r, connects: !!connects };
  });
}
