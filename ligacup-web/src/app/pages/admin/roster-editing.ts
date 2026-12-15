import { signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SelectOption } from '../../shared/select-field';
import { Group, Player, Team } from '../../core/models';
import type { AdminSetup } from './admin-setup';

export class RosterEditing {
  constructor(private readonly workspace: AdminSetup) {}

  readonly selectedTeamId = signal<number | null>(null);
  readonly playerEdits: Record<number, Player> = {};
  editPlayer(player: Player): void { this.playerEdits[player.id] = structuredClone(player); }
  cancelPlayer(id: number): void { delete this.playerEdits[id]; }

  async updatePlayer(draft: Player): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const mode = this.workspace.detail()?.tournament.playerRegistrationMode;
      if ((mode !== 'Numbers' && !draft.name.trim()) ||
          (mode !== 'Names' && (!Number.isInteger(draft.shirtNumber) || draft.shirtNumber! < 0))) {
        this.workspace.message.set(this.workspace.t().setup.saveFailed);
        return;
      }
      await firstValueFrom(this.workspace.api.savePlayer(draft.id, {
        ...draft, name: mode === 'Numbers' && /^#\d+$/.test(draft.name) ? '#' + draft.shirtNumber : draft.name.trim() || '#' + draft.shirtNumber,
      }));
      this.cancelPlayer(draft.id);
      await this.workspace.store.reload();
    });
  }

  readonly editingTeamId = signal<number | null>(null);

  groupOptions(groups: Group[]): SelectOption<number | null>[] {
    return [
      { value: null, label: this.workspace.t().common.unassigned },
      ...groups.map((group) => ({ value: group.id as number | null, label: group.name })),
    ];
  }

  private pendingGroup: { name: string; sortOrder: number } | null = null;

  bulkNames = '';
  async addList(names:string[],existingTeamIds:number[]):Promise<number|null>{
    let added:number|null=null;
    await this.workspace.structuralCommand(async()=>{
      const data=this.workspace.detail()!;
      const result=await firstValueFrom(this.workspace.api.addTeams(data.tournament.id,names,existingTeamIds));
      this.bulkNames='';
      this.workspace.structuralFixtureChange.set(true);
      await this.workspace.store.reload();
      added=result.added;
    });
    return added;
  }
  async allocate(count:number){
    await this.workspace.structuralCommand(async()=>{
      const w=this.workspace,data=w.detail()!;
      if(w.settingsConflict()){w.message.set(w.t().editing.settingsConflict);return;}
      if(w.hasUnsavedSettingsChanges())await w.saveSettingsRequest(data.tournament.id);
      await firstValueFrom(w.api.allocateGroups(data.tournament.id,count,data.teams.map(t=>t.id),w.settings.revision));
      await w.store.reload();
      w.message.set(w.t().common.saved);
    });
  }
  newGroupName = '';
  newTeamName = '';
  newTeamShort = '';
  newTeamGroupId: number | null = null;
  playerDrafts: Record<number, string> = {};
  playerNumberDrafts: Record<number, string> = {};

  async addGroup(): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const data = this.workspace.detail();
      if (!data || !this.newGroupName.trim()) {
        return;
      }

      const name = this.newGroupName.trim();
      if (this.pendingGroup?.name !== name) this.pendingGroup = { name, sortOrder: data.groups.length };
      await firstValueFrom(this.workspace.api.createGroup(data.tournament.id, name, this.pendingGroup!.sortOrder));
      this.pendingGroup = null;
      this.newGroupName = '';
      await this.workspace.store.reload();
    });
  }

  async removeGroup(groupId: number): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const data = this.workspace.detail();
      if (!data) {
        return;
      }

      await firstValueFrom(this.workspace.api.deleteGroup(data.tournament.id, groupId));
      await this.workspace.store.reload();
    });
  }

  confirmRemoveGroup(groupId: number, groupName: string): void {
    this.workspace.requestConfirmation(groupName, () => this.removeGroup(groupId));
  }

  resetTeam(): void {
    this.newTeamName = '';
    this.newTeamShort = '';
    this.newTeamGroupId = null;
  }

  async addTeam(): Promise<boolean> {
    let saved = false;
    await this.workspace.structuralCommand(async () => {
      const data = this.workspace.detail();
      if (!data || !this.newTeamName.trim()) {
        return;
      }

      const added = await firstValueFrom(
        this.workspace.api.saveTeam(data.tournament.id, null, {
          name: this.newTeamName.trim(),
          shortName: this.newTeamShort.trim() || null,
          groupId: this.newTeamGroupId,
        }),
      );

      this.selectedTeamId.set(added.id);
      this.resetTeam();
      this.workspace.structuralFixtureChange.set(true);
      await this.workspace.store.reload();
      saved = true;
    });
    return saved;
  }

  async assignGroup(
    teamId: number,
    groupId: number | null,
  ): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const data = this.workspace.detail();
      if (!data) {
        return;
      }

      await firstValueFrom(this.workspace.api.assignTeamGroup(data.tournament.id, teamId, groupId));
      this.workspace.structuralFixtureChange.set(true);
      await this.workspace.store.reload();
    });
  }

  editTeam(teamId: number): void {
    this.editingTeamId.set(teamId);
  }

  async cancelTeamEdit(): Promise<void> {
    const id = this.editingTeamId();
    if (id !== null) this.workspace.teamDrafts.resolve(id, false);
    this.editingTeamId.set(null);
    this.workspace.draftRefresh.update(v => v + 1);
  }

  async saveTeam(team: Team): Promise<void> {
    if (this.workspace.teamDrafts.conflicts().some(c => c.id === team.id)) { this.workspace.message.set(this.workspace.t().editing.teamConflict); return; }
    const data = this.workspace.detail();
    const name = team.name.trim();
    if (this.workspace.busy() || !data || !name) {
      return;
    }

    this.workspace.busy.set(true);
    team.name = name;
    team.shortName = team.shortName?.trim() || null;
    team.pointsAdjustment ??= 0;

    try {
      const submitted = structuredClone(team);
      const saved = await firstValueFrom(this.workspace.api.saveTeam(data.tournament.id, team.id, submitted));
      this.workspace.teamDrafts.saved(team.id, submitted, { ...team, ...saved });
      await this.workspace.store.reload();
      this.editingTeamId.set(null);
      this.workspace.message.set(this.workspace.t().common.saved);
    } catch (failure) {
      await this.workspace.saveFailure(failure);
    } finally { this.workspace.busy.set(false); }
  }

  async removeTeam(teamId: number): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const data = this.workspace.detail();
      if (!data) {
        return;
      }

      try {
        await firstValueFrom(this.workspace.api.deleteTeam(data.tournament.id, teamId));
        for (const player of data.teams.find(team => team.id === teamId)?.players ?? []) this.cancelPlayer(player.id);
        delete this.playerDrafts[teamId];
        delete this.playerNumberDrafts[teamId];
        this.workspace.structuralFixtureChange.set(true);
        await this.workspace.store.reload();
      } catch (failure) {
        this.workspace.message.set(this.workspace.t().setup.removeTeamBlocked);
      }
    });
  }

  confirmRemoveTeam(teamId: number, teamName: string): void {
    this.workspace.requestConfirmation(teamName, () => this.removeTeam(teamId));
  }

  async addPlayer(teamId: number): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      const mode = this.workspace.detail()?.tournament.playerRegistrationMode ?? 'NamesAndNumbers';
      const name = (this.playerDrafts[teamId] ?? '').trim();
      const numberText = (this.playerNumberDrafts[teamId] ?? '').trim();
      const shirtNumber = numberText ? Number(numberText) : null;
      if ((mode !== 'Numbers' && !name) || (mode !== 'Names' && (!Number.isInteger(shirtNumber) || shirtNumber! < 0))) {
        return;
      }

      await firstValueFrom(this.workspace.api.savePlayer(null, {
        teamId,
        name: mode === 'Numbers' ? '#' + shirtNumber : name,
        shirtNumber: mode === 'Names' ? null : shirtNumber,
      }));
      this.playerDrafts[teamId] = '';
      this.playerNumberDrafts[teamId] = '';
      await this.workspace.store.reload();
    });
  }

  async removePlayer(playerId: number): Promise<void> {
    await this.workspace.structuralCommand(async () => {
      await firstValueFrom(this.workspace.api.deletePlayer(playerId));
      await this.workspace.store.reload();
    });
  }

  confirmRemovePlayer(playerId: number, playerName: string): void {
    this.workspace.requestConfirmation(playerName, () => this.removePlayer(playerId));
  }
}
