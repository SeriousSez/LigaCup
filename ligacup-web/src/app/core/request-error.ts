import { english, Strings } from './i18n/strings';

/** The API supplies an HTTP status and validation field names. Older endpoints have only a message. */
export function requestError(failure: unknown, t: Strings, fallback: string): string {
  const response = failure as { status?: number; error?: { message?: string; errors?: Record<string, unknown> } } | null;
  if (response?.status === 503) return t.workspace.unavailable;
  if (response?.status === 403) return t.organization.noMembership;
  const codes:Record<string,string[]> = {
    progressionLocked:['Rettelsen kan ændre en vinder eller en plads i slutspillet. Resultatet er uændret. Tjek slutspillet med stævneledelsen.','This correction could change a winner or a knockout place. The result is unchanged. Review progression with the organizer.'],
    Full:['Der er ikke nok ledige pladser i rækken.','There are too few places in this category.'],
    nameConflict:['Brug forskellige holdnavne.','Use distinct team names.'],
    correctRegistration:['Ret spillerantal under Holdtilmeldinger.','Change player count under Team registrations.'],
    sportGroup:['Fjern først holdet fra puljen.','Remove the team from its group first.'],
    scheduleOverlap:['Flyt kampen til en ledig tid eller bane. Husk pausen mellem kampe.','Choose an available time or pitch, including the break between matches.'],
    scheduleTeams:['Angiv starttid og tilføj mindst to hold.','Set a start time and add at least two teams.'],
    scheduleGroups:['Fordel alle hold med mindst to i hver pulje.','Assign all teams with at least two per group.'],
    scheduleFormat:['Vælg en kampfase, der passer til formatet.','Select a stage that fits the format.'],
    sportResults:['Kampe med resultater kan ikke erstattes.','Matches with results cannot be replaced.'],
    rosterChanged:['Holdlisten er ændret. Gennemgå den igen.','The list has changed. Review it again.'],
    squadSize:['Tjek trupgrænsen og antallet af spillere.','Check squad limit and roster size.'],
    endsUtc:['Tilføj baner eller forlæng stævnet.','Add pitches or extend the event.'],
    facilities:['Vælg en aktiv bane eller hal med bekræftet spillemiljø og krævet underlag, eller tilpas rækkens krav.','Select an active pitch or hall with a verified environment and required surface, or adjust the category requirements.'],
    facility:['Vælg en egnet bane eller hal til kampen. Kontrollér spillemiljø og underlag.','Choose a suitable pitch or hall for the match. Check its environment and surface.'],
    pitches:['Vælg mindst én aktiv bane.','Select at least one active pitch.']
  };
  const error=response?.error;
  const message=codes[Object.keys(error?.errors??{})[0]]??codes[error?.message??''];
  if(message)return message[t===english?1:0];
  if (t === english && response?.error?.message && (response.status ?? 500) < 500) return response.error.message;
  if (response?.status === 409) return t.workspace.conflict;
  const fields = response?.error?.errors;
  if (fields?.['byeTeamIds']) return t.workspace.invalidFields + ' ' + t.setup.byeTeamForRound;
  return fields ? t.workspace.invalidFields : fallback;
}
