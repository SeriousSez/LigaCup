import { requestError } from '../../core/request-error';
import { signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiService } from '../../core/api.service';
import { localDateTime, utcDateTime } from '../../core/date-time';
import { SelectOption } from '../../shared/select-field';
import { Group, Match, Team, TournamentDetail } from '../../core/models';
import type { AdminSetup } from './admin-setup';

type FixtureView = 'rounds' | 'all';

export class ScheduleEditing {
  constructor(private readonly workspace: AdminSetup) {}

  readonly fixtureMessage = signal<string | null>(null);
  readonly replaceFixturesConfirmation = signal(false);

  generatorSnapshot: string | null = null;
  generationState(): string { return JSON.stringify([this.generateGroups, this.generateKnockout, this.replaceExisting, this.byeTeamIds, this.teamsSittingOut, this.firstHomeTeamId]); }

  private pendingCopy = new Map<number, number>();

  private pendingMatch: { round: number | undefined; body: Parameters<ApiService['saveMatch']>[2] } | null = null;

  generateGroups = true;
  generateKnockout = true;
  replaceExisting = false;
  byeTeamIds: (number | null)[] = [];
  teamsSittingOut: number | null = null;
  firstHomeTeamId: number | null = null;
  readonly fixtureView = signal<FixtureView>('rounds');

  matchTime(match: Match): string {
    return localDateTime(match.kickoffUtc).slice(11, 16);
  }

  teamOptions(teams: Team[], excludedTeamId: number | null): SelectOption<number | null>[] {
    return teams.map(team => ({ value: team.id, label: team.name, disabled: team.id === excludedTeamId }));
  }

  setMatchTime(match: Match, time: string): void {
    if (!time) {
      match.kickoffUtc = null;
      return;
    }

    const date = localDateTime(match.kickoffUtc || this.workspace.settings.tournamentDateUtc || new Date().toISOString()).slice(0, 10);
    match.kickoffUtc = utcDateTime(`${date}T${time}`);
  }

  hasScheduleChanges(match: Match): boolean {
    return this.workspace.matchDrafts.dirty(match.id);
  }


  moveMatchOrder(match: Match, offset: number): void {
    if (this.isFirstHomeMatch(match)) {
      return;
    }

    const ordered = this.orderedRoundMatches(match);
    const index = ordered.findIndex((candidate) => candidate.id === match.id);
    const nextIndex = Math.min(Math.max(index + offset, 0), ordered.length - 1);
    if (index === -1 || index === nextIndex || this.isCrossingFirstHomeMatch(ordered, index, nextIndex)) {
      return;
    }

    const [moved] = ordered.splice(index, 1);
    ordered.splice(nextIndex, 0, moved);
    ordered.forEach((candidate, position) => {
      candidate.sortOrder = position;
    });
  }

  canMoveMatchOrder(match: Match, offset: number): boolean {
    if (this.isFirstHomeMatch(match)) {
      return false;
    }

    const ordered = this.orderedRoundMatches(match);
    const index = ordered.findIndex((candidate) => candidate.id === match.id);
    const nextIndex = index + offset;
    return index !== -1
      && nextIndex >= 0
      && nextIndex < ordered.length
      && !this.isCrossingFirstHomeMatch(ordered, index, nextIndex);
  }

  private isFirstHomeMatch(match: Match): boolean {
    return this.firstHomeTeamId !== null
      && match.stage === 'Group'
      && match.round === 1
      && match.homeTeamId === this.firstHomeTeamId;
  }

  private isCrossingFirstHomeMatch(ordered: Match[], currentIndex: number, nextIndex: number): boolean {
    return ordered.slice(Math.min(currentIndex, nextIndex), Math.max(currentIndex, nextIndex) + 1)
      .some((candidate) => candidate !== ordered[currentIndex] && this.isFirstHomeMatch(candidate));
  }

  private orderedRoundMatches(match: Match): Match[] {
    const data = this.workspace.detail();
    if (!data) {
      return [];
    }

    const roundMatches = data.matches.filter((candidate) => candidate.stage === match.stage && candidate.round === match.round && candidate.groupId === match.groupId);
    return [...roundMatches].sort((left, right) => {
      const leftOrder = left.sortOrder ?? 0;
      const rightOrder = right.sortOrder ?? 0;
      return leftOrder - rightOrder || left.id - right.id;
    });
  }

  hasUnsavedScheduleChanges(): boolean {
    return this.workspace.detail()?.matches.some((match) => this.hasScheduleChanges(match)) ?? false;
  }

  async saveSchedule(match: Match): Promise<void> {
    if (this.workspace.matchDrafts.conflicts().some(c => c.id === match.id)) { this.workspace.message.set(this.workspace.t().editing.matchConflict); return; }
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    this.workspace.busy.set(true);
    try {
      const submitted = structuredClone(match);
      const saved = await this.saveScheduleRequest(data.tournament.id, submitted);
      this.workspace.matchDrafts.saved(saved.id, submitted, saved);
      this.workspace.store.patchMatch(saved);
      this.workspace.structuralFixtureChange.set(false);
      this.workspace.message.set(this.workspace.t().common.saved);
    } catch (failure) {
      await this.workspace.saveFailure(failure);
    } finally {
      this.workspace.busy.set(false);
    }
  }

  async saveAllSchedules(): Promise<boolean> {
    if (this.workspace.matchDrafts.conflicts().length) { this.workspace.message.set(this.workspace.t().editing.matchConflicts); return false; }
    const data = this.workspace.detail();
    if (!data) return false;

    const changedMatches = data.matches.filter((match) => this.hasScheduleChanges(match));
    if (!changedMatches.length) return true;

    this.workspace.busy.set(true);
    try {
      const submitted = structuredClone(changedMatches);
      const savedMatches = await firstValueFrom(this.workspace.api.saveMatches(data.tournament.id, submitted));
      for (const saved of savedMatches) {
        this.workspace.matchDrafts.saved(saved.id, submitted.find(m => m.id === saved.id)!, saved);
        this.workspace.store.patchMatch(saved);
      }
      this.workspace.structuralFixtureChange.set(false);
      this.workspace.message.set(this.workspace.t().common.saved);
      return true;
    } catch (failure) {
      await this.workspace.saveFailure(failure);
      return false;
    } finally {
      this.workspace.busy.set(false);
    }
  }

  private saveScheduleRequest(tournamentId: number, match: Match) {
    return firstValueFrom(this.workspace.api.saveMatch(tournamentId, match.id, {
      revision: match.revision,
      groupId: match.groupId,
      stage: match.stage,
      round: match.round,
      sortOrder: match.sortOrder,
      homeTeamId: match.homeTeamId,
      awayTeamId: match.awayTeamId,
      homePlaceholder: match.homeTeamId === null ? match.homeTeamName : null,
      awayPlaceholder: match.awayTeamId === null ? match.awayTeamName : null,
      kickoffUtc: match.kickoffUtc,
      pitchNumber: match.pitchNumber,
      pitchLabel: match.pitchLabel,
      venue: match.venue,
    }));
  }


  async generate(replacementConfirmed = false): Promise<void> {
    if (this.workspace.busy()) return;
    this.replaceFixturesConfirmation.set(false);
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    if (this.hasUnsavedScheduleChanges()) {
      this.fixtureMessage.set(this.workspace.t().setup.saveBeforeGenerate);
      return;
    }
    if (this.generateGroups && data.teams.length >= 2 && !this.validSitOutCount(data.teams.length)) {
      this.fixtureMessage.set(this.workspace.t().setup.invalidTeamsSittingOut);
      return;
    }
    const replace = this.replaceExisting && data.matches.length > 0;
    if (replace && !replacementConfirmed) {
      this.replaceFixturesConfirmation.set(true);
      return;
    }

    this.workspace.busy.set(true);
    this.fixtureMessage.set(null);

    try {
      if (this.workspace.settingsConflict()) { this.fixtureMessage.set(this.workspace.t().editing.settingsConflict); return; }
      if (this.workspace.hasUnsavedSettingsChanges()) {
        await this.workspace.saveSettingsRequest(data.tournament.id);
      }
      const result = await firstValueFrom(
        this.workspace.api.generateFixtures(
          data.tournament.id,
          this.generateGroups,
          this.generateKnockout,
          replace,
          this.selectedSitOutCount(data.teams.length) === 1 && this.byeRounds(data).length ? this.byeTeamIds : null,
          this.firstHomeTeamId,
          this.selectedSitOutCount(data.teams.length),
        ),
      );
      await this.workspace.store.reload();
      this.workspace.structuralFixtureChange.set(false);
      this.replaceExisting = false;
      this.generatorSnapshot = this.generationState();
      this.fixtureMessage.set(
        this.workspace.i18n.format(this.workspace.t().setup.generated, { count: result.generated }),
      );
    } catch (failure) {
      this.fixtureMessage.set(requestError(failure, this.workspace.t(), this.workspace.t().setup.generateBlocked));
    } finally {
      this.workspace.busy.set(false);
    }
  }

  byeRounds(data: TournamentDetail): number[] {
    if (data.tournament.format === 'League' || data.groups.length === 0) {
      return data.teams.length % 2 === 1 ? Array.from({ length: data.teams.length }, (_, index) => index + 1) : [];
    }

    return [];
  }

  selectedSitOutCount(teamCount: number): number {
    const natural = teamCount % 2;
    return this.teamsSittingOut !== null && this.validSitOutCount(teamCount)
      ? this.teamsSittingOut
      : natural;
  }

  validSitOutCount(teamCount: number): boolean {
    return this.teamsSittingOut === null ||
      (Number.isInteger(this.teamsSittingOut) && this.teamsSittingOut >= 0 && this.teamsSittingOut <= teamCount - 2);
  }

  byeTeamOptions(teams: Team[], roundMatches: Match[]): SelectOption<number | null>[] {
    const playingTeamIds = new Set(
      roundMatches.flatMap((match) => [match.homeTeamId, match.awayTeamId].filter((teamId): teamId is number => teamId !== null)),
    );

    return [
      { value: null, label: this.workspace.t().setup.autoBye },
      ...teams
        .filter((team) => !playingTeamIds.has(team.id))
        .map((team) => ({ value: team.id, label: team.name })),
    ];
  }

  firstHomeTeamOptions(teams: Team[]): SelectOption<number | null>[] {
    return [
      { value: null, label: this.workspace.t().setup.autoBye },
      ...teams.map((team) => ({ value: team.id, label: team.name })),
    ];
  }

  async addMatch(round?: number): Promise<void> {
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    if (this.workspace.busy()) return;
    if (this.pendingMatch && this.pendingMatch.round !== round) { this.workspace.message.set(this.workspace.t().editing.pendingMatch); return; }
    this.workspace.busy.set(true);
    try {
      const groupRounds = data.matches
        .filter((match) => match.stage === 'Group')
        .map((match) => match.round);
      const targetRound = round ?? (groupRounds.length ? Math.max(...groupRounds) + 1 : 1);
      const roundMatches = data.matches.filter((match) => match.stage === 'Group' && match.round === targetRound);
      this.pendingMatch ??= { round, body: {
        groupId: null,
        stage: 'Group',
        round: targetRound,
        sortOrder: roundMatches.length,
        homeTeamId: null,
        awayTeamId: null,
        homePlaceholder: null,
        awayPlaceholder: null,
        kickoffUtc: null,
        pitchNumber: null,
        venue: null,
      } };
      await firstValueFrom(this.workspace.api.saveMatch(data.tournament.id, null, this.pendingMatch.body));
      this.pendingMatch = null;
      try { await this.workspace.store.reload(); }
      catch { this.workspace.message.set(this.workspace.t().editing.matchAdded); }
    } catch (failure) {
      if ((failure as any)?.status >= 400 && (failure as any)?.status < 500) this.pendingMatch = null;
      await this.workspace.saveFailure(failure);
    } finally {
      this.workspace.busy.set(false);
    }
  }

  async copyRound(round: number): Promise<void> {
    if (this.workspace.busy()) return;
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    const sourceMatches = data.matches
      .filter((match) => match.stage === 'Group' && match.round === round)
      .sort((left, right) => left.sortOrder - right.sortOrder || left.id - right.id);
    if (!sourceMatches.length) {
      return;
    }

    const groupRounds = data.matches
      .filter((match) => match.stage === 'Group')
      .map((match) => match.round);
    const targetRound = this.pendingCopy.get(round) ?? Math.max(...groupRounds) + 1;
    this.pendingCopy.set(round, targetRound);

    this.workspace.busy.set(true);
    this.fixtureMessage.set(null);
    try {
      await firstValueFrom(this.workspace.api.copyRound(data.tournament.id, round, targetRound));
      this.pendingCopy.delete(round);
      try { await this.workspace.store.reload(); }
      catch { this.fixtureMessage.set(this.workspace.t().editing.roundCopied); return; }
      this.fixtureMessage.set(this.workspace.i18n.format(this.workspace.t().setup.roundCopied, { round: targetRound }));
    } catch (failure) {
      if ((failure as any)?.status >= 400 && (failure as any)?.status < 500) this.pendingCopy.delete(round);
      this.fixtureMessage.set(requestError(failure, this.workspace.t(), this.workspace.t().editing.requestFailed));
    } finally {
      this.workspace.busy.set(false);
    }
  }

  scheduleMatches(matches: Match[]): Match[] {
    return [...matches].sort((left, right) => {
      const leftRoundMatch = left.stage === right.stage && left.round === right.round && left.groupId === right.groupId;
      if (leftRoundMatch) {
        return (left.sortOrder ?? 0) - (right.sortOrder ?? 0) || left.id - right.id;
      }

      if (!left.kickoffUtc && right.kickoffUtc) {
        return -1;
      }

      if (left.kickoffUtc && !right.kickoffUtc) {
        return 1;
      }

      if (!left.kickoffUtc && !right.kickoffUtc) {
        return right.id - left.id;
      }

      return left.kickoffUtc!.localeCompare(right.kickoffUtc!);
    });
  }

  roundScheduleMatches(matches: Match[], round: number): Match[] {
    const ordered = this.scheduleMatches(matches);
    if (round !== 1 || this.firstHomeTeamId === null) {
      return ordered;
    }

    return ordered.sort((left, right) => {
      const leftIsFirstHome = left.homeTeamId === this.firstHomeTeamId;
      const rightIsFirstHome = right.homeTeamId === this.firstHomeTeamId;
      return Number(rightIsFirstHome) - Number(leftIsFirstHome);
    });
  }

  scheduleRounds(matches: Match[]) {
    const rounds = new Map<string, { key:string; round:number; stage:Match['stage']; isGroupRound:boolean; matches:Match[] }>();
    for (const match of matches) {
      const key = match.stage + '-' + match.round;
      const round = rounds.get(key) ?? { key, round:match.round, stage:match.stage, isGroupRound:match.stage === 'Group', matches:[] as Match[] };
      round.matches.push(match);
      rounds.set(key, round);
    }
    const stages: Match['stage'][] = ['Group','RoundOf32','RoundOf16','QuarterFinal','SemiFinal','ThirdPlacePlayOff','Final'];
    return [...rounds.values()].sort((a,b) => stages.indexOf(a.stage) - stages.indexOf(b.stage) || a.round - b.round);
  }

  async deleteSchedule(match: Match): Promise<void> {
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    this.workspace.busy.set(true);
    try {
      await firstValueFrom(this.workspace.api.deleteMatch(data.tournament.id, match.id));
      await this.workspace.store.reload();
    } catch (failure) {
      await this.workspace.saveFailure(failure);
    } finally {
      this.workspace.busy.set(false);
    }
  }

  confirmDeleteSchedule(match: Match): void {
    this.workspace.requestConfirmation(`${match.homeTeamName} - ${match.awayTeamName}`, () => this.deleteSchedule(match));
  }


  async seedKnockout(): Promise<void> {
    const data = this.workspace.detail();
    if (!data) {
      return;
    }

    this.workspace.busy.set(true);

    try {
      const result = await firstValueFrom(this.workspace.api.seedKnockout(data.tournament.id));
      await this.workspace.store.reload();
      this.fixtureMessage.set(this.workspace.i18n.format(this.workspace.t().setup.seeded, { count: result.seeded }));
    } catch {
      this.fixtureMessage.set(this.workspace.t().setup.seedFailed);
    } finally {
      this.workspace.busy.set(false);
    }
  }
}
