import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { environment } from '../../environments/environment';
import { utcDateTime } from './date-time';
import {
    CreateUserRequest,
    Group,
    Match,
    MatchEventType,
    MatchStage,
    MatchStatus,
    Player,
    SaveTournamentRequest,
    Team,
    TournamentDetail,
    TournamentSummary,
    UpdateUserRequest,
    User,
} from './models';

@Injectable({ providedIn: 'root' })
export class ApiService {
    private readonly http = inject(HttpClient);
    private readonly base = environment.apiBaseUrl;

    getTournaments(admin = false) {
        return this.http.get<TournamentSummary[]>(`${this.base}/api/${admin ? 'admin/' : ''}tournaments`);
    }

    getUsers() {
        return this.http.get<User[]>(`${this.base}/api/admin/users`);
    }

    createUser(request: CreateUserRequest) {
        return this.http.post<User>(`${this.base}/api/admin/users`, request);
    }

    updateUser(id: number, request: UpdateUserRequest) {
        return this.http.put<User>(`${this.base}/api/admin/users/${id}`, request);
    }

    resetUserPassword(id: number, password: string) {
        return this.http.put<void>(`${this.base}/api/admin/users/${id}/password`, { password });
    }

    deleteUser(id: number) {
        return this.http.delete<void>(`${this.base}/api/admin/users/${id}`);
    }

    publicLink(id: number) {
        return this.http.get<{id: number; slug: string; title: string}>(this.base + '/api/tournaments/public/' + id);
    }

    listing(slug: string, preview = false) {
        return this.http.get<import('./commercial').Listing>(this.base +
            (preview ? '/api/admin/commercial/preview/' : '/api/listings/') + encodeURIComponent(slug));
    }

    getTournament(slug: string, admin = false) {
        return this.http.get<TournamentDetail>(`${this.base}/api/${admin ? 'admin/' : ''}tournaments/${encodeURIComponent(slug)}`);
    }

    createTournament(request: SaveTournamentRequest) {
        return this.http.post<string>(`${this.base}/api/admin/tournaments`, {
            ...request, tournamentDateUtc: utcDateTime(request.tournamentDateUtc),
        });
    }

    updateTournament(id: number, request: SaveTournamentRequest) {
        return this.http.put<TournamentSummary>(`${this.base}/api/admin/tournaments/${id}`, {
            ...request, tournamentDateUtc: utcDateTime(request.tournamentDateUtc),
        });
    }

    deleteTournament(id: number) {
        return this.http.delete<void>(`${this.base}/api/admin/tournaments/${id}`);
    }

    uploadRulesImage(file: File, id: number) {
        const formData = new FormData();
        formData.append('file', file);
        return this.http.post<{ url: string }>(`${this.base}/api/admin/tournaments/${id}/rules/images`, formData);
    }

    createGroup(tournamentId: number, name: string, sortOrder: number) {
        return this.http.post<Group>(`${this.base}/api/admin/tournaments/${tournamentId}/groups`, {
            name,
            sortOrder,
        });
    }

    deleteGroup(tournamentId: number, groupId: number) {
        return this.http.delete<void>(
            `${this.base}/api/admin/tournaments/${tournamentId}/groups/${groupId}`,
        );
    }

    addTeams(id:number,names:string[],existingTeamIds:number[]){
        return this.http.post<{added: number}>(`${this.base}/api/admin/tournaments/${id}/teams/bulk`,{names,existingTeamIds});
    }
    allocateGroups(id:number,count:number,teamIds:number[],revision?:string){
        return this.http.post(`${this.base}/api/admin/tournaments/${id}/groups/allocate`,{count,teamIds,revision});
    }
    eventPlan(id:number){return this.http.get<import('./organizer').PlanEditor>(this.base+'/api/admin/commercial/'+id);}
    prepareCategory(id:number,category:number,version:number){
        return this.http.post<{slug:string}>(this.base+'/api/admin/organizer/events/'+id+'/categories/'+category+'/prepare?version='+version,{});
    }
    saveTeam(tournamentId: number, teamId: number | null, body: Partial<Team>) {
        const payload = {
            revision: body.revision,
            name: body.name,
            squadSize: body.squadSize??null,
            shortName: body.shortName ?? null,
            colorHex: body.colorHex ?? null,
            logoUrl: body.logoUrl ?? null,
            manager: body.manager ?? null,
            groupId: body.groupId ?? null,
            pointsAdjustment: body.pointsAdjustment ?? 0,
        };

        return teamId
            ? this.http.put<Team>(
                `${this.base}/api/admin/tournaments/${tournamentId}/teams/${teamId}`,
                payload,
            )
            : this.http.post<Team>(`${this.base}/api/admin/tournaments/${tournamentId}/teams`, payload);
    }

    assignTeamGroup(tournamentId: number, teamId: number, groupId: number | null) {
        return this.http.put<void>(`${this.base}/api/admin/tournaments/${tournamentId}/teams/${teamId}/group`, { groupId });
    }

    deleteTeam(tournamentId: number, teamId: number) {
        return this.http.delete<void>(
            `${this.base}/api/admin/tournaments/${tournamentId}/teams/${teamId}`,
        );
    }

    savePlayer(playerId: number | null, body: Partial<Player>) {
        const payload = {
            revision: body.revision,
            teamId: body.teamId,
            name: body.name,
            shirtNumber: body.shirtNumber ?? null,
            position: body.position ?? null,
            isActive: body.isActive ?? true,
        };

        return playerId
            ? this.http.put<Player>(`${this.base}/api/admin/tournaments/players/${playerId}`, payload)
            : this.http.post<Player>(`${this.base}/api/admin/tournaments/players`, payload);
    }

    deletePlayer(playerId: number) {
        return this.http.delete<void>(`${this.base}/api/admin/tournaments/players/${playerId}`);
    }

    generateFixtures(
        tournamentId: number,
        includeGroupStage: boolean,
        includeKnockoutStage: boolean,
        replaceExisting: boolean,
        byeTeamIds: (number | null)[] | null,
        firstHomeTeamId: number | null,
        teamsSittingOut: number | null,
    ) {
        return this.http.post<{ generated: number }>(
            `${this.base}/api/admin/tournaments/${tournamentId}/fixtures`,
            { includeGroupStage, includeKnockoutStage, replaceExisting, byeTeamIds, firstHomeTeamId, teamsSittingOut },
        );
    }

    seedKnockout(tournamentId: number) {
        return this.http.post<{ seeded: number }>(
            `${this.base}/api/admin/tournaments/${tournamentId}/knockout/seed`,
            {},
        );
    }

    saveMatch(
        tournamentId: number,
        matchId: number | null,
        body: {
            revision?: string;
            groupId: number | null;
            stage: MatchStage;
            round: number;
            sortOrder: number;
            homeTeamId: number | null;
            awayTeamId: number | null;
            homePlaceholder: string | null;
            awayPlaceholder: string | null;
            kickoffUtc: string | null;
            pitchNumber: number | null;
            pitchLabel?: string | null;
            venue: string | null;
        },
    ) {
        const payload = { ...body, kickoffUtc: utcDateTime(body.kickoffUtc) };
        return matchId
            ? this.http.put<Match>(
                `${this.base}/api/admin/tournaments/${tournamentId}/matches/${matchId}`,
                payload,
            )
            : this.http.post<Match>(`${this.base}/api/admin/tournaments/${tournamentId}/matches`, payload);
    }

    saveMatches(tournamentId: number, matches: Match[]) {
        return this.http.put<Match[]>(`${this.base}/api/admin/tournaments/${tournamentId}/matches/bulk`, {
            matches: matches.map(match => ({ id: match.id, revision: match.revision, changes: {
                ...match, kickoffUtc: utcDateTime(match.kickoffUtc),
                homePlaceholder: match.homeTeamId === null ? match.homeTeamName : null,
                awayPlaceholder: match.awayTeamId === null ? match.awayTeamName : null,
            } })),
        });
    }

    copyRound(tournamentId: number, sourceRound: number, targetRound: number) {
        return this.http.post<Match[]>(`${this.base}/api/admin/tournaments/${tournamentId}/rounds/copy`, { sourceRound, targetRound });
    }

    deleteMatch(tournamentId: number, matchId: number) {
        return this.http.delete<void>(
            `${this.base}/api/admin/tournaments/${tournamentId}/matches/${matchId}`,
        );
    }

    adjustScore(matchId: number, side: 'home' | 'away', delta: 1 | -1, revision?: string) {
        return this.http.post<Match>(
            `${this.base}/api/live/matches/${matchId}/score/${side}/${delta}`,
            {}, { headers: revision ? { 'If-Match': `"${revision}"` } : {} },
        );
    }

    setScore(
        matchId: number,
        homeScore: number,
        awayScore: number,
        homePenalties: number | null,
        awayPenalties: number | null,
        revision?: string,
    ) {
        return this.http.put<Match>(`${this.base}/api/live/matches/${matchId}/score`, {
            revision,
            homeScore,
            awayScore,
            homePenalties,
            awayPenalties,
        });
    }

    setStatus(matchId: number, status: MatchStatus, revision?: string) {
        return this.http.put<Match>(`${this.base}/api/live/matches/${matchId}/status`, { status }, {headers: revision ? {'If-Match': `"${revision}"`} : {}});
    }

    setStoppage(matchId: number, stoppageMinutes: number, revision?: string) {
        return this.http.put<Match>(`${this.base}/api/live/matches/${matchId}/stoppage`, {
            stoppageMinutes,
        }, {headers: revision ? {'If-Match': `"${revision}"`} : {}});
    }

    addEvent(
        matchId: number,
        teamId: number,
        playerId: number | null,
        type: MatchEventType,
        minute: number,
        note: string | null,
        revision?: string,
    ) {
        return this.http.post<Match>(`${this.base}/api/live/matches/${matchId}/events`, {
            teamId,
            playerId,
            type,
            minute,
            note,
        }, {headers: revision ? {'If-Match': `"${revision}"`} : {}});
    }

    deleteEvent(matchId: number, eventId: number, revision?: string) {
        return this.http.delete<Match>(`${this.base}/api/live/matches/${matchId}/events/${eventId}`, {headers: revision ? {'If-Match': `"${revision}"`} : {}});
    }
}
