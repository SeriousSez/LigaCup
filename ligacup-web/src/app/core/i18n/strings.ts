const workspaceEnglish = {
    searchTeams: "Search teams",
    manager: "Team manager", teamLogo: "Logo URL", teamColor: "Team colour (hex)", adjustment: "Points adjustment",
    filters: "Filters", failed: "Save failed", conflictLabel: "Conflict requires review", confirmTitle: "Confirm change", confirmAction: "Confirm", players: "players", invalidFields: "Check the selected values.",
    unavailable: "Temporarily unavailable",
    searchOptions: "Find an option",
    allValues: "All",
    clearFilters: "Clear filters",
    noMatchesFound: "No matches match these filters.",
    noTeamsFound: "No teams match your search.",
    backTeams: "Back to teams",
    allSaved: "All changes saved",
    unsaved: "Unsaved changes",
    conflict: "Save conflict. Your draft is preserved. Review the current values before retrying.",
    stage: "Stage",
    scoring: "Scoring and advancement",
    general: "General information",
    emptyGroup: "No teams assigned",
    draft: "Local draft",
    upcoming: "Upcoming tournaments",
    discard: 'Discard your unsaved changes?',
    overview: "Overview",
    workspace: "Administration",
    publicSite: "Public website",
    platform: "Platform administration",
    accounts: "Accounts",
    organizations: "Organizations",
    tournaments: "Tournaments",
    all: "All tournaments",
    active: "Active tournaments",
    noActive: "No tournaments are in progress.",
    create: "Create tournament",
    teams: "Teams and players",
    groups: "Groups",
    schedule: "Match schedule",
    settings: "Tournament settings",
    live: "Live console",
    search: "Search tournament names",
    sort: "Sort by",
    dateAsc: "Date, earliest first",
    dateDesc: "Date, latest first",
    nameAsc: "Name, A to Z",
    nameDesc: "Name, Z to A",
    allStates: "All statuses",
    noResults: "No tournaments match your search.",
    privateEmail: "The contact email is private to the administration workspace.",
    savedMember: "Membership updated.",
    confirmMember: "Save this membership change?",
    preparation: "Preparation",
    teamsAdded: "Teams added",
    groupsAdded: "Groups created",
    fixturesAdded: "Fixtures created",
    nextMatches: "Upcoming fixtures",
    activeMatches: "Active fixtures",
    noMatches: "No fixtures to show.",
    finished: "Completed matches",
    done: "Ready",
    pending: "Pending",
    actions: "Actions",
    dateRequired: "Choose a valid date.",
    saving: "Saving…",
    close: "Close menu",
    account: "Account",
    date: "Date",
    viewAll: "View all tournaments",
    loadFailed: "Could not load the tournament.",
};

type AdminGuideKey =
    | 'open' | 'close' | 'kicker' | 'title' | 'libraryTitle' | 'libraryText' | 'start' | 'restart' | 'completed' | 'allGuides'
    | 'hintTitle' | 'hintText' | 'show' | 'dismiss' | 'back' | 'next' | 'done' | 'visitorGuides' | 'organizerGuides' | 'createTitle' | 'createText' | 'createNameTitle' | 'createNameText'
    | 'createFormatTitle' | 'createFormatText' | 'createSubmitTitle' | 'createSubmitText' | 'setupTitle'
    | 'setupText' | 'setupRulesTitle' | 'setupRulesText' | 'setupTeamsTitle' | 'setupTeamsText'
    | 'setupFixturesTitle' | 'setupFixturesText' | 'liveTitle' | 'liveText' | 'livePickerTitle'
    | 'livePickerText' | 'liveScoreTitle' | 'liveScoreText' | 'liveStatusTitle' | 'liveStatusText'
    | 'matchTitle' | 'matchText' | 'matchScoreTitle' | 'matchScoreText' | 'matchEventsTitle' | 'matchEventsText' | 'matchDetailsTitle' | 'matchDetailsText'
    | 'eventsTitle' | 'eventsText' | 'eventsPickerTitle' | 'eventsPickerText' | 'eventsFormTitle' | 'eventsFormText'
    | 'squadsTitle' | 'squadsText' | 'squadsTabTitle' | 'squadsTabText' | 'squadsManageTitle' | 'squadsManageText'
    | 'rulesTitle' | 'rulesText' | 'rulesBasicsTitle' | 'rulesBasicsText' | 'rulesClockTitle' | 'rulesClockText' | 'rulesTiebreakersTitle' | 'rulesTiebreakersText'
    | 'scheduleTitle' | 'scheduleText' | 'scheduleTabTitle' | 'scheduleTabText' | 'scheduleGenerateTitle' | 'scheduleGenerateText' | 'scheduleEditTitle' | 'scheduleEditText'
    | 'usersTitle' | 'usersText' | 'usersCreateTitle' | 'usersCreateText' | 'usersManageTitle' | 'usersManageText'
    | 'connectivityTitle' | 'connectivityText' | 'connectivityStatusTitle' | 'connectivityStatusText' | 'connectivityUpdatesTitle' | 'connectivityUpdatesText'
    | 'noKnockout' | 'noMatches' | 'noPlayerTracking' | 'organizerOnly' | 'adminOnly';

const organizationEnglish = {
    organization: 'Organization',
    select: 'Select an organization',
    noMembership: 'No active organization membership.',
    administration: 'Organization administration',
    settings: 'Settings',
    email: 'Contact email',
    description: 'Description',
    saveSettings: 'Save settings',
    members: 'Members',
    role: 'Organization role',
    active: 'Active',
    inactive: 'Inactive',
    saveMember: 'Save member',
    addExisting: 'Add an existing account',
    addMember: 'Add member',
    createStaff: 'Create a staff account',
    newUsername: 'New username',
    initialPassword: 'Initial password',
    createAccount: 'Create account',
    membersFailed: 'Could not load members.',
    createFailed: 'Could not create this account.',
    changeFailed: 'Change declined. Check your permissions and the latest member list.',
    confirmOwner: 'Save ownership permissions for',
    platform: 'Platform organizations',
    activate: 'Activate',
    deactivate: 'Deactivate',
    createOrganization: 'Create organization',
    slug: 'Permanent slug',
    initialOwner: 'Initial owner',
    selectAccount: 'Select an account',
    create: 'Create',
    organizationsFailed: 'Could not load organizations.',
    statusFailed: 'Organization status could not be saved.',
    checkOrganization: 'Check the slug, name and active owner.',
    confirmDeactivate: 'Deactivate administration for',
    listFailed: 'Tournament list could not be loaded.',
    Owner: 'Owner',
    Administrator: 'Organization administrator',
    TournamentManager: 'Tournament manager',
    Viewer: 'Viewer',
};

const brandEnglish = {
    about: 'About LIGA CUP',
    contact: 'Contact',
    skip: 'Skip to content',
    menu: 'Menu',
    navigation: 'Main navigation',
    slogan: 'Where the joy of football wins',
    sloganLead: 'Where the joy of',
    sloganFinish: 'football wins',
    intro: 'Find your tournament and follow the action, from the first fixture to the final whistle.',
    browse: 'Explore tournaments',
    upcoming: 'Upcoming tournaments',
    all: 'All tournaments',
    directory: 'Tournament directory',
    directoryIntro: 'Find fixtures, live scores and standings for your tournament.',
    noUpcoming: 'There are no upcoming tournament dates in the calendar.',
    retry: 'Try again',
    aboutHeading: 'Football on the pitch. Community on the touchline.',
    aboutCopy: 'LIGA CUP brings players, coaches and families together around tournament football. Get to know Sezer Sahin and the idea behind our tournaments.',
    experience: 'Matchday',
    experienceCopy: 'Check the fixture list for your next match and pitch. Follow the score from the touchline and see where your team stands.',
    contactCopy: 'For questions about a specific tournament, speak to its organiser. You can find matchday information on the tournament page.',
    schedule: 'Fixtures',
    standings: 'Standings',
    fixturesCopy: 'Find kick-off times, opponents and pitches.',
    standingsCopy: 'Follow points and positions as results come in.',
    football: 'Football',
};

const editingEnglish = {
    saveSettings: 'Save all tournament settings',
    dismissNotice: 'Dismiss notification',
    saveHelp: "How changes are saved",
    scope: "Save scopes: tournament settings include rules, parking and display. Match saves include schedules only. Teams save individually. Live scoring and add/remove/copy actions apply immediately; copying uses the saved round. Generation options apply only when you generate fixtures.",
    dirtySetup: "Unsaved edits - save each affected form before leaving.",
    reload: "Reload server values (preserve drafts)",
    settingsChanged: "Server tournament settings changed. Your settings draft is preserved.",
    settings: "Server settings",
    keepSettings: "Keep my settings draft for review",
    discardSettings: "Discard settings draft and use server",
    compare: "Compare draft and server",
    keepMatch: "Keep my match draft for review",
    discardMatch: "Discard match draft and use server",
    keepTeam: "Keep my team draft for review",
    discardTeam: "Discard team draft and use server",
    keep: "Keep my draft for review",
    discard: "Discard draft and use server",
    dirtyCup: "Unsaved tournament form. Create saves this form only.",
    dirtyUsers: "Unsaved account edits. Save each account separately; password reset is a separate action.",
    reloadUsers: "Reload accounts (preserve drafts)",
    liveHelp: "Scores, status and event actions save immediately. Penalties and added time save separately.",
    dirtyLive: "Unsaved live form inputs.",
    saving: "Saving action...",
    reloadLive: "Reload server result (keep inputs)",
    penaltyBaseline: "Use displayed score as penalty-save baseline",
    saveTogether: "Save tournament settings and match schedules",
    discardCup: "Discard the unsaved tournament form?",
    discardUsers: "Discard unsaved account edits?",
    discardPassword: "Discard the unsaved password?",
    discardEvent: "Discard unsaved event, penalties or added-time inputs?",
    discardLive: "Discard unsaved inputs for this match?",
    accountConflict: "Resolve this account conflict before saving.",
    settingsConflict: "Resolve the tournament settings conflict before saving.",
    savedReload: "Tournament settings were saved. Reload failed; your drafts are preserved. Reload before saving settings again.",
    matchConflict: "Resolve this match conflict before saving.",
    matchConflicts: "Resolve match conflicts before saving.",
    teamConflict: "Resolve this team conflict before saving.",
    pendingMatch: "Retry the pending add-match action before adding a different match.",
    matchAdded: "Match added successfully. Reload failed; reload to see it.",
    roundCopied: "Round copied successfully. Reload failed; reload to see the saved round.",
    requestFailed: "Request failed. Your inputs are preserved. Retry the same action to recover its result.",
    sections: "Admin setup sections",
    reorder: "Reorder matches",
    matchChanged: "Match {id} conflict in {fields}",
    teamChanged: "Team {id} conflict in {fields}",
    accountChanged: "Account {id} changed on the server. Your draft is preserved.",
};

import { editorialDanish, editorialEnglish } from './editorial';
import { commercialDanish, commercialEnglish } from './commercial';

export interface Strings {
    editorial: typeof editorialEnglish;
    commercial: typeof commercialEnglish;
    updates: Record<'active' | 'reconnecting' | 'lost' | 'awaiting' | 'last', string>;
    workspace: typeof workspaceEnglish;
    editing: typeof editingEnglish;
    brand: typeof brandEnglish;
    organization: typeof organizationEnglish;
    nav: {
        tournaments: string;
        admin: string;
        signIn: string;
        signOut: string;
        languageLabel: string;
    };
    footer: string;
    common: {
        loading: string;
        save: string;
        saved: string;
        edit: string;
        cancel: string;
        add: string;
        remove: string;
        confirmDelete: string;
        teams: string;
        matches: string;
        season: string;
        name: string;
        tournamentDateTime: string;
        unassigned: string;
        somethingWentWrong: string;
    };
    datePicker: {
        placeholder: string;
        ariaLabel: string;
        previousMonth: string;
        nextMonth: string;
        time: string;
        clear: string;
        today: string;
        weekdays: string[];
    };
    guide: {
        open: string;
        close: string;
        kicker: string;
        title: string;
        libraryTitle: string;
        libraryText: string;
        start: string;
        overviewTitle: string;
        overviewText: string;
        fixturesTitle: string;
        fixturesText: string;
        knockoutTitle: string;
        knockoutText: string;
        skip: string;
        back: string;
        next: string;
        done: string;
        headerTitle: string;
        headerText: string;
        statusTitle: string;
        statusText: string;
        tabsTitle: string;
        tabsText: string;
        tableTitle: string;
        tableText: string;
        fixturesTabsTitle: string;
        fixturesTabsText: string;
        fixturesListTitle: string;
        fixturesListText: string;
        fixturesMatchTitle: string;
        fixturesMatchText: string;
        knockoutTabsTitle: string;
        knockoutTabsText: string;
        knockoutBracketTitle: string;
        knockoutBracketText: string;
        knockoutMatchTitle: string;
        knockoutMatchText: string;
    };
    adminGuide: Record<AdminGuideKey, string>;
    home: {
        tagline: string;
        openAdmin: string;
        empty: string;
        loading: string;
    };
    login: {
        title: string;
        subtitle: string;
        username: string;
        password: string;
        submit: string;
        submitting: string;
        failed: string;
        showPassword: string;
        hidePassword: string;
    };
    userRole: Record<'Viewer' | 'Editor' | 'Admin', string>;
    users: {
        title: string;
        subtitle: string;
        manage: string;
        username: string;
        email: string;
        role: string;
        active: string;
        lastLogin: string;
        never: string;
        newUser: string;
        password: string;
        passwordHint: string;
        create: string;
        created: string;
        save: string;
        saved: string;
        resetPassword: string;
        newPassword: string;
        passwordReset: string;
        deleteUser: string;
        confirmDelete: string;
        empty: string;
        roleHelp: string;
        you: string;
    };
    tournamentStatus: Record<'Draft' | 'InProgress' | 'Completed' | 'Archived', string>;
    matchStatus: Record<
        'Scheduled' | 'Live' | 'HalfTime' | 'Finished' | 'Postponed' | 'Abandoned' | 'Paused',
        string
    >;
    clock: {
        firstHalf: string;
        secondHalf: string;
        period: string;
        breakAfterPeriod: string;
        stoppage: string;
        addedTime: string;
        noClock: string;
    };
    format: Record<'GroupsOnly' | 'GroupsThenKnockout' | 'KnockoutOnly' | 'League', string>;
    stage: Record<
        'Group' | 'RoundOf32' | 'RoundOf16' | 'QuarterFinal' | 'SemiFinal' | 'ThirdPlacePlayOff' | 'Final',
        string
    >;
    stagePlural: Record<
        'RoundOf32' | 'RoundOf16' | 'QuarterFinal' | 'SemiFinal' | 'ThirdPlacePlayOff' | 'Final',
        string
    >;
    eventType: Record<
        | 'Goal'
        | 'OwnGoal'
        | 'PenaltyGoal'
        | 'PenaltyMissed'
        | 'Assist'
        | 'YellowCard'
        | 'RedCard'
        | 'Substitution',
        string
    >;
    tiebreaker: Record<
        | 'GoalDifference'
        | 'GoalsScored'
        | 'GoalsConceded'
        | 'Wins'
        | 'HeadToHeadPoints'
        | 'HeadToHeadGoalDifference'
        | 'HeadToHeadGoalsScored'
        | 'DisciplinaryPoints'
        | 'TeamName'
        | 'Lottery',
        string
    >;
    connection: {
        live: string;
        connected: string;
        connecting: string;
        offline: string;
    };
    table: {
        position: string;
        team: string;
        played: string;
        won: string;
        drawn: string;
        lost: string;
        goalsFor: string;
        goalsAgainst: string;
        goalDifference: string;
        points: string;
        form: string;
        qualifying: string;
        empty: string;
        playedFull: string;
        wonFull: string;
        drawnFull: string;
        lostFull: string;
        goalsForFull: string;
        goalsAgainstFull: string;
        goalDifferenceFull: string;
        pointsFull: string;
    };
    tournament: {
        notFound: string;
        playingNow: string;
        setup: string;
        liveConsole: string;
        tabs: { tables: string; fixtures: string; bracket: string; scorers: string; rules: string; parking: string };
        noTables: string;
        noFixtures: string;
        noRules: string;
        noParking: string;
        matchday: string;
        league: string;
        bye: string;
        fixtureViewLabel: string;
        byRounds: string;
        allMatches: string;
        scorers: { player: string; team: string; goals: string; assists: string; empty: string };
    };
    matchCard: {
        penalties: string;
        ownGoalShort: string;
        penaltyShort: string;
        pitch: string;
        openMaps: string;
    };
    matchPage: {
        open: string;
        back: string;
        notFound: string;
        events: string;
        noEvents: string;
        details: string;
        kickoff: string;
        venue: string;
        notes: string;
    };
    placeholder: {
        winner: string;
        loser: string;
        seed: string;
        tbd: string;
    };
    adminHome: {
        title: string;
        newTournament: string;
        create: string;
        trackPlayers: string;
        playerRegistration: string;
        playerRegistrationNames: string;
        playerRegistrationNumbers: string;
        playerRegistrationBoth: string;
        yourTournaments: string;
        setup: string;
        view: string;
        liveConsole: string;
        delete: string;
        deleteConfirm: string;
        empty: string;
        nameRequired: string;
        createFailed: string;
        deleteFailed: string;
        countSummary: string;
    };
    setup: {
        subtitle: string;
        publicPage: string;
        rules: string;
        defaultSettings: string;
        status: string;
        format: string;
        pointsWin: string;
        pointsDraw: string;
        pointsLoss: string;
        groupRounds: string;
        advancing: string;
        matchLength: string;
        trackPlayers: string;
        playerRegistration: string;
        playerRegistrationNames: string;
        playerRegistrationNumbers: string;
        playerRegistrationBoth: string;
        trackCards: string;
        thirdPlace: string;
        periodCount: string;
        periodDuration: string;
        breakDuration: string;
        matchInterval: string;
        matchIntervalHelp: string;
        matchesPerTimeSlot: string;
        trackMatchClock: string;
        allowTimeouts: string;
        useStoppageTime: string;
        rulesContent: string;
        rulesContentHelp: string;
        parking: string;
        parkingContent: string;
        parkingContentHelp: string;
        rulesBold: string;
        rulesItalic: string;
        rulesList: string;
        rulesHeading: string;
        rulesNumberedList: string;
        rulesUnderline: string;
        rulesQuote: string;
        rulesUndo: string;
        rulesRedo: string;
        rulesClear: string;
        rulesImageUrl: string;
        rulesImageUpload: string;
        rulesImageUrlPrompt: string;
        rulesImageAltPrompt: string;
        rulesImageInvalidUrl: string;
        rulesImageUploadFailed: string;
        rulesImageSmall: string;
        rulesImageMedium: string;
        rulesImageLarge: string;
        rulesImageFull: string;
        clockSection: string;
        clockHelp: string;
        tiebreakersTitle: string;
        tiebreakersHelp: string;
        moveUp: string;
        moveDown: string;
        saveRules: string;
        saveParking: string;
        saveFailed: string;
        groups: string;
        noGroups: string;
        groupPlaceholder: string;
        addGroup: string;
        teams: string;
        noShortName: string;
        pointsSuffix: string;
        teamPlaceholder: string;
        shortPlaceholder: string;
        addTeam: string;
        removeTeamBlocked: string;
        squads: string;
        noPlayers: string;
        playerPlaceholder: string;
        shirtNumberPlaceholder: string;
        fixtures: string;
        fixturesHelp: string;
        byeTeamForRound: string;
        teamsSittingOut: string;
        extraTeamSittingOut: string;
        invalidTeamsSittingOut: string;
        showMatchTimesOnly: string;
        hideMatchAddresses: string;
        autoBye: string;
        firstHomeTeam: string;
        schedule: string;
        addMatch: string;
        addMatchday: string;
        copyRound: string;
        roundCopied: string;
        saveSchedule: string;
        saveAllSchedule: string;
        saveScheduleChanges: string;
        unsavedScheduleTitle: string;
        unsavedScheduleMessage: string;
        stayOnPage: string;
        discardScheduleChanges: string;
        fixturesNeedReviewTitle: string;
        fixturesNeedReviewMessage: string;
        reviewFixtures: string;
        leaveAnyway: string;
        kickoff: string;
        pitchNumber: string;
        location: string;
        locationPlaceholder: string;
        locationOverridePlaceholder: string;
        homeTeam: string;
        awayTeam: string;
        groupStage: string;
        knockoutBracket: string;
        replaceExisting: string;
        generate: string;
        seedKnockout: string;
        generated: string;
        generateBlocked: string;
        saveBeforeGenerate: string;
        fixtureDisplay: string;
        saveFixtureDisplay: string;
        replaceFixturesWarning: string;
        seeded: string;
        seedFailed: string;
    };
    live: {
        title: string;
        setup: string;
        publicPage: string;
        matchPage: string;
        match: string;
        homeGoalAdd: string;
        homeGoalRemove: string;
        awayGoalAdd: string;
        awayGoalRemove: string;
        homePenalties: string;
        awayPenalties: string;
        saveShootout: string;
        setStoppage: string;
        recordEvent: string;
        team: string;
        player: string;
        notRecorded: string;
        type: string;
        minute: string;
        addEvent: string;
        eventNote: string;
        eventFeed: string;
        minuteShort: string;
        undo: string;
        tablesAuto: string;
    };
}

export const danish: Strings = {
    workspace: {
    searchTeams: "Søg efter hold",
    manager: "Holdleder", teamLogo: "Link til logo", teamColor: "Holdfarve (hex)", adjustment: "Pointjustering",
    filters: "Filtre", failed: "Kunne ikke gemme", conflictLabel: "Konflikt kræver gennemgang", confirmTitle: "Bekræft ændring", confirmAction: "Bekræft", players: "spillere", invalidFields: "Kontrollér de valgte værdier.",
    unavailable: "Midlertidigt utilgængelig",
    searchOptions: "Find en mulighed",
    allValues: "Alle",
    clearFilters: "Nulstil filtre",
    noMatchesFound: "Ingen kampe matcher filtrene.",
    noTeamsFound: "Ingen hold matcher din søgning.",
    backTeams: "Tilbage til hold",
    allSaved: "Alle ændringer er gemt",
    unsaved: "Ikke-gemte ændringer",
    conflict: "Ændringen kunne ikke gemmes på grund af en konflikt. Din kladde er bevaret. Gennemgå de aktuelle værdier, før du prøver igen.",
    stage: "Fase",
    scoring: "Point og avancement",
    general: "Generelle oplysninger",
    emptyGroup: "Ingen hold tildelt",
    draft: "Lokal kladde",
    upcoming: "Kommende stævner",    discard: 'Kassér dine ændringer?',    overview: "Overblik",
    workspace: "Administration",
    publicSite: "Offentlig hjemmeside",
    platform: "Platformadministration",
    accounts: "Brugerkonti",
    organizations: "Organisationer",
    tournaments: "Stævner",
    all: "Alle stævner",
    active: "Igangværende stævner",
    noActive: "Ingen stævner er i gang.",
    create: "Opret stævne",
    teams: "Hold og spillere",
    groups: "Puljer",
    schedule: "Kampprogram",
    settings: "Stævneindstillinger",
    live: "Livekonsol",
    search: "Søg efter stævnenavn",
    sort: "Sortering",
    dateAsc: "Dato, ældste først",
    dateDesc: "Dato, nyeste først",
    nameAsc: "Navn, A til Z",
    nameDesc: "Navn, Z til A",
    allStates: "Alle statusser",
    noResults: "Ingen stævner matcher søgningen.",
    privateEmail: "Kontaktmailen er kun synlig i administrationen.",
    savedMember: "Medlemskabet er opdateret.",
    confirmMember: "Gem denne ændring af medlemskabet?",
    preparation: "Forberedelse",
    teamsAdded: "Hold tilføjet",
    groupsAdded: "Puljer oprettet",
    fixturesAdded: "Kampprogram oprettet",
    nextMatches: "Kommende kampe",
    activeMatches: "Igangværende kampe",
    noMatches: "Ingen kampe at vise.",
    finished: "Afsluttede kampe",
    done: "Klar",
    pending: "Afventer",
    actions: "Handlinger",
    dateRequired: "Vælg en gyldig dato.",
    saving: "Gemmer…",
    close: "Luk menu",
    account: "Konto",
    date: "Dato",
    viewAll: "Se alle stævner",
    loadFailed: "Stævnet kunne ikke hentes.",
},
    editing: {
        saveSettings: 'Gem alle stævneindstillinger',
        dismissNotice: 'Luk beskeden',
        saveHelp: "Sådan gemmes ændringer",
        scope: "Gem regler, parkering og visning under stævneindstillinger. Gem kampprogrammet og hvert hold separat. Scoringer, tilføjelser, sletninger og kopieringer træder i kraft med det samme. En kopi bruger den gemte runde. Valg for kampgenerering anvendes, når du genererer kampe.",
        dirtySetup: "Du har ændringer. Gem hver berørt formular, før du forlader siden.",
        reload: "Hent seneste data og behold kladder",
        settingsChanged: "Stævneindstillingerne er ændret på serveren. Din kladde er bevaret.",
        settings: "Indstillinger på serveren",
        keepSettings: "Behold min indstillingskladde til gennemgang",
        discardSettings: "Kassér kladden og brug serverens indstillinger",
        compare: "Sammenlign kladde og serverdata",
        keepMatch: "Behold min kampkladde til gennemgang",
        discardMatch: "Kassér kampkladden og brug serverens data",
        keepTeam: "Behold min holdkladde til gennemgang",
        discardTeam: "Kassér holdkladden og brug serverens data",
        keep: "Behold min kladde til gennemgang",
        discard: "Kassér kladden og brug serverens data",
        dirtyCup: "Stævneformularen har ændringer. Opret gemmer denne formular.",
        dirtyUsers: "Du har kontoændringer. Gem hver konto separat. Nulstilling af adgangskoden sker særskilt.",
        reloadUsers: "Hent konti igen og behold kladder",
        liveHelp: "Resultater, kampstatus og hændelser gemmes med det samme. Gem straffespark og tillægstid separat.",
        dirtyLive: "Du har ændringer i kampformularen.",
        saving: "Gemmer handlingen...",
        reloadLive: "Hent resultatet igen og behold indtastninger",
        penaltyBaseline: "Brug den viste stilling som grundlag for straffespark",
        saveTogether: "Gem stævneindstillinger og kampprogram",
        discardCup: "Kassér de indtastede stævneoplysninger?",
        discardUsers: "Kassér kontoændringerne?",
        discardPassword: "Kassér den indtastede adgangskode?",
        discardEvent: "Kassér ændringer til hændelser, straffespark og tillægstid?",
        discardLive: "Kassér indtastningerne til denne kamp?",
        accountConflict: "Afklar kontoens ændringer, før du gemmer.",
        settingsConflict: "Afklar ændringerne til stævneindstillingerne, før du gemmer.",
        savedReload: "Indstillingerne er gemt. Dine kladder er bevaret. Hent data igen, før du gemmer indstillingerne på ny.",
        matchConflict: "Afklar kampens ændringer, før du gemmer.",
        matchConflicts: "Afklar kampændringerne, før du gemmer.",
        teamConflict: "Afklar holdets ændringer, før du gemmer.",
        pendingMatch: "Prøv at tilføje den ventende kamp igen, før du tilføjer en anden.",
        matchAdded: "Kampen er tilføjet. Hent data igen for at se den.",
        roundCopied: "Runden er kopieret. Hent data igen for at se den gemte runde.",
        requestFailed: "Handlingen mislykkedes. Dine indtastninger er bevaret. Prøv den samme handling igen for at hente resultatet.",
        sections: "Sektioner i stævneopsætningen",
        reorder: "Skift kamprækkefølge",
        matchChanged: "Kamp {id} har ændringer i {fields}",
        teamChanged: "Hold {id} har ændringer i {fields}",
        accountChanged: "Konto {id} er ændret på serveren. Din kladde er bevaret.",
    },
    editorial: editorialDanish,
    commercial: commercialDanish,
    updates: { active: 'Liveopdatering aktiv', reconnecting: 'Forbinder igen', lost: 'Forbindelse afbrudt',
        awaiting: 'Afventer opdatering', last: 'Sidst opdateret' },
    brand: {
        about: 'Om LIGA CUP',
        contact: 'Kontakt',
        skip: 'Gå til indhold',
        menu: 'Menu',
        navigation: 'Hovednavigation',
        slogan: 'Hvor fodboldglæden vinder',
        sloganLead: 'Hvor',
        sloganFinish: 'fodboldglæden vinder',
        intro: 'Find dit stævne, og følg kampene fra første fløjt til finalen.',
        browse: 'Find et stævne',
        upcoming: 'Kommende stævner',
        all: 'Alle stævner',
        directory: 'Stævneoversigt',
        directoryIntro: 'Find kampprogram, liveresultater og stillinger for dit stævne.',
        noUpcoming: 'Der er ingen kommende stævnedatoer i kalenderen.',
        retry: 'Prøv igen',
        aboutHeading: 'Fodbold på banen. Fællesskab på sidelinjen.',
        aboutCopy: 'LIGA CUP samler spillere, trænere og familier om stævnefodbold. Mød Sezer Sahin, og læs om tankerne bag vores stævner.',
        experience: 'På kampdagen',
        experienceCopy: 'Se i kampprogrammet, hvornår og hvor dit hold skal spille. Følg resultatet fra sidelinjen, og se holdets placering i puljen.',
        contactCopy: 'Har du spørgsmål om et bestemt stævne, så tag fat i stævnearrangøren. På stævnets side finder du praktisk information om kampdagen.',
        schedule: 'Kampprogram',
        standings: 'Stillinger',
        fixturesCopy: 'Se spilletider, modstandere og baner.',
        standingsCopy: 'Følg point og placeringer, når resultaterne kommer ind.',
        football: 'Fodbold',
    },
    organization: {
        organization: 'Organisation',
        select: 'Vælg en organisation',
        noMembership: 'Ingen aktive organisationsmedlemskaber.',
        administration: 'Organisationsadministration',
        settings: 'Indstillinger',
        email: 'Kontaktmail',
        description: 'Beskrivelse',
        saveSettings: 'Gem indstillinger',
        members: 'Medlemmer',
        role: 'Organisationsrolle',
        active: 'Aktiv',
        inactive: 'Inaktiv',
        saveMember: 'Gem medlem',
        addExisting: 'Tilføj en eksisterende konto',
        addMember: 'Tilføj medlem',
        createStaff: 'Opret en medarbejderkonto',
        newUsername: 'Nyt brugernavn',
        initialPassword: 'Midlertidig adgangskode',
        createAccount: 'Opret konto',
        membersFailed: 'Medlemmer kunne ikke indlæses.',
        createFailed: 'Kontoen kunne ikke oprettes.',
        changeFailed: 'Ændringen blev afvist. Kontrollér dine rettigheder og den seneste medlemsliste.',
        confirmOwner: 'Gem ejerrettigheder for',
        platform: 'Platformens organisationer',
        activate: 'Aktivér',
        deactivate: 'Deaktivér',
        createOrganization: 'Opret organisation',
        slug: 'Permanent URL-navn',
        initialOwner: 'Første ejer',
        selectAccount: 'Vælg en konto',
        create: 'Opret',
        organizationsFailed: 'Organisationer kunne ikke indlæses.',
        statusFailed: 'Organisationens status kunne ikke gemmes.',
        checkOrganization: 'Kontrollér URL-navn, navn og aktiv ejer.',
        confirmDeactivate: 'Deaktivér administrationen for',
        listFailed: 'Stævnelisten kunne ikke indlæses.',
        Owner: 'Ejer',
        Administrator: 'Organisationsadministrator',
        TournamentManager: 'Stævneleder',
        Viewer: 'Læseadgang',
    },
    nav: {
        tournaments: 'Stævner',
        admin: 'Administration',
        signIn: 'Log ind',
        signOut: 'Log ud',
        languageLabel: 'Skift sprog',
    },
    footer: 'LIGA CUP · stillingen opdateres automatisk',
    common: {
        loading: 'Indlæser...',
        save: 'Gem',
        saved: 'Gemt.',
        edit: 'Rediger',
        cancel: 'Annuller',
        add: 'Tilføj',
        remove: 'Fjern',
        confirmDelete: 'Er du sikker på, at du vil fjerne dette?',
        teams: 'hold',
        matches: 'kampe',
        season: 'Sæson',
        name: 'Navn',
        tournamentDateTime: 'Dato og tidspunkt',
        unassigned: 'Ingen pulje',
        somethingWentWrong: 'Noget gik galt.',
    },
    datePicker: {
        placeholder: 'Vælg dato og tidspunkt',
        ariaLabel: 'Dato og tidspunkt',
        previousMonth: 'Forrige måned',
        nextMonth: 'Næste måned',
        time: 'Tidspunkt',
        clear: 'Ryd',
        today: 'I dag',
        weekdays: ['M', 'T', 'O', 'T', 'F', 'L', 'S'],
    },
    guide: {
        open: 'Åbn guide',
        close: 'Luk guide',
        kicker: 'LIGA CUP guide',
        title: 'Sådan følger du stævnet',
        libraryTitle: 'Hvad vil du vide?',
        libraryText: 'Vælg en kort guide, og gå gennem funktionerne trin for trin.',
        start: 'Start guide',
        overviewTitle: 'Kom godt i gang',
        overviewText: 'Lær det vigtigste om stævnets side og stillingen.',
        fixturesTitle: 'Kampe og resultater',
        fixturesText: 'Se kampprogrammet og følg resultaterne efterhånden som de kommer.',
        knockoutTitle: 'Slutspillet',
        knockoutText: 'Få overblik over knockoutkampe og vejen mod finalen.',
        skip: 'Luk',
        back: 'Tilbage',
        next: 'Næste',
        done: 'Færdig',
        headerTitle: 'Stævnets overblik',
        headerText: 'Her kan du se sæsonen, antal hold og hvilken stævneform der bruges.',
        statusTitle: 'Live-status',
        statusText: 'Den grønne status viser, om siden modtager liveopdateringer fra stævnet.',
        tabsTitle: 'Skift visning',
        tabsText: 'Brug fanerne til at skifte mellem stilling, kampe, resultater og slutspil.',
        tableTitle: 'Læs stillingen',
        tableText: 'Tabellen opdateres automatisk med kampe, point, mål og form, når resultater registreres.',
        fixturesTabsTitle: 'Find kampprogrammet',
        fixturesTabsText: 'Åbn fanen Kampe og resultater for at se hele stævnets kampprogram.',
        fixturesListTitle: 'Se spillerunderne',
        fixturesListText: 'Kampene er samlet efter spillerunde, så du hurtigt kan finde den rigtige dag.',
        fixturesMatchTitle: 'Følg en kamp',
        fixturesMatchText: 'På kampkortet kan du se resultat, status og registrerede hændelser.',
        knockoutTabsTitle: 'Åbn slutspillet',
        knockoutTabsText: 'Når der er slutspilskampe, vises fanen Slutspil ved siden af de andre visninger.',
        knockoutBracketTitle: 'Læs slutspilsskemaet',
        knockoutBracketText: 'Skemaet viser vejen fra de første knockoutkampe til finalen.',
        knockoutMatchTitle: 'Se knockoutkampen',
        knockoutMatchText: 'Kampkortet viser hold, resultat og status for hver kamp i slutspillet.',
    },
    adminGuide: {
        open: 'Åbn guide', close: 'Luk guide', kicker: 'LIGA CUP guide', title: 'Kom godt i gang',
        libraryTitle: 'Hvad vil du vide?', libraryText: 'Vælg en kort guide til de vigtigste funktioner i LIGA CUP.', visitorGuides: 'Tilskuerguides', organizerGuides: 'Arrangørguides', start: 'Start guide', restart: 'Start igen', completed: 'Gennemført', allGuides: 'Alle guider', hintTitle: 'Ny til LIGA CUP?', hintText: 'Se en kort guide til de vigtigste funktioner.', show: 'Vis guide', dismiss: 'Luk guide', back: 'Tilbage', next: 'Næste', done: 'Færdig', noKnockout: 'Ingen af dine stævner har et slutspil endnu.',
        createTitle: 'Opret stævne', createText: 'Opret et nyt stævne fra administrationsforsiden.', createNameTitle: 'Giv stævnet et navn', createNameText: 'Skriv stævnets navn og vælg sæsonen, så den er let at finde.', createFormatTitle: 'Vælg format', createFormatText: 'Vælg liga, puljer eller knockout efter det stævne, du vil afvikle.', createSubmitTitle: 'Opret stævnet', createSubmitText: 'Tryk på Opret for at gemme stævnet og åbne det i administrationen.',
        setupTitle: 'Konfigurer stævne', setupText: 'Tilføj hold, puljer og regler, før kampene spilles.', setupRulesTitle: 'Start med reglerne', setupRulesText: 'Vælg format, point, tiebreakere og eventuelt kampur.', setupTeamsTitle: 'Tilføj hold og puljer', setupTeamsText: 'Opret puljer og tilføj hold med navn og forkortelse.', setupFixturesTitle: 'Generer kampprogrammet', setupFixturesText: 'Når holdene er klar, genererer du puljekampe og eventuelt slutspil.',
        liveTitle: 'Opdater live-resultater', liveText: 'Brug livekonsollen under kampene.', livePickerTitle: 'Vælg kampen', livePickerText: 'Vælg den kamp, du vil styre, fra kampvælgeren.', liveScoreTitle: 'Opdater stillingen', liveScoreText: 'Brug plus- og minusknapperne til at registrere mål for hvert hold.', liveStatusTitle: 'Styr kampens status', liveStatusText: 'Start kampen, sæt den på pause eller afslut den, når dommeren fløjter.',
        matchTitle: 'Følg en livekamp', matchText: 'Se resultat, kampur, hændelser og praktiske oplysninger på kampens egen side.',
        matchScoreTitle: 'Følg resultatet', matchScoreText: 'Resultat, kampstatus og kampur opdateres automatisk, mens kampen spilles.',
        matchEventsTitle: 'Se kampens hændelser', matchEventsText: 'Mål, kort, assists og udskiftninger vises her, så snart arrangøren registrerer dem.',
        matchDetailsTitle: 'Find kampoplysninger', matchDetailsText: 'Her finder du kampstart, bane, spillested og eventuelle noter.',
        eventsTitle: 'Registrer kamphændelser', eventsText: 'Registrer målscorere, kort, assists og udskiftninger under kampen.',
        eventsPickerTitle: 'Vælg den rigtige kamp', eventsPickerText: 'Start med at vælge kampen, som hændelsen hører til.',
        eventsFormTitle: 'Tilføj en hændelse', eventsFormText: 'Vælg hold, spiller, hændelsestype og minut. Resultatet opdateres automatisk ved mål.',
        squadsTitle: 'Opbyg spillertrupper', squadsText: 'Tilføj spillernavne og trøjenumre til stævnets hold.',
        squadsTabTitle: 'Åbn spillertrupper', squadsTabText: 'Fanen vises, når spillerregistrering er slået til for stævnet.',
        squadsManageTitle: 'Administrer spillerne', squadsManageText: 'Tilføj eller fjern spillere for hvert hold efter den valgte registreringsform.',
        rulesTitle: 'Konfigurer stævneregler', rulesText: 'Tilpas format, point, kampur og rækkefølgen af tiebreakere.',
        rulesBasicsTitle: 'Vælg grundreglerne', rulesBasicsText: 'Indstil stævneformat, point, antal runder, oprykning og spillerregistrering.',
        rulesClockTitle: 'Indstil kampuret', rulesClockText: 'Vælg perioder, spilletid, pauser, kampinterval og tillægstid.',
        rulesTiebreakersTitle: 'Prioriter tiebreakere', rulesTiebreakersText: 'Rækkefølgen bestemmer, hvordan hold med lige mange point placeres.',
        scheduleTitle: 'Administrer kampprogrammet', scheduleText: 'Generer kampe og tilpas hold, kampstart og bane.',
        scheduleTabTitle: 'Åbn kampprogrammet', scheduleTabText: 'Her genererer og redigerer du stævnets kampe.',
        scheduleGenerateTitle: 'Generer kampe', scheduleGenerateText: 'Vælg puljespil eller slutspil. Brug kun Erstat eksisterende, når det nuværende program må overskrives.',
        scheduleEditTitle: 'Tilpas tidsplanen', scheduleEditText: 'Rediger hold, kampstart, bane og eventuelt spillested for hver kamp, og gem ændringerne enkeltvis.',
        usersTitle: 'Administrer brugere', usersText: 'Opret brugere og styr deres adgang til administrationen.',
        usersCreateTitle: 'Opret en bruger', usersCreateText: 'Angiv brugernavn, adgangskode og rolle. Redaktører kan afvikle kampe, mens administratorer også kan styre brugere.',
        usersManageTitle: 'Vedligehold adgang', usersManageText: 'Skift rolle, deaktiver konti, nulstil adgangskoder eller fjern brugere.',
        connectivityTitle: 'Forstå liveforbindelsen', connectivityText: 'Se, hvordan live-status og automatiske opdateringer fungerer for tilskuere.',
        connectivityStatusTitle: 'Kontrollér forbindelsen', connectivityStatusText: 'Statusmærket viser, om siden modtager liveopdateringer. Siden forbinder automatisk igen efter en afbrydelse.',
        connectivityUpdatesTitle: 'Følg opdateringerne', connectivityUpdatesText: 'Resultater, status og hændelser ændres automatisk uden at genindlæse siden.',
        noMatches: 'Opret et kampprogram først.', noPlayerTracking: 'Kræver et stævne med spillerregistrering.', organizerOnly: 'Kræver adgang som arrangør.', adminOnly: 'Kræver administratoradgang.',
    },
    home: {
        tagline:
            'Live resultater, automatiske puljetabeller og et slutspilsskema, der udfylder sig selv, efterhånden som kampene bliver spillet.',
        openAdmin: 'Åbn administration',
        empty: 'Der er ikke oprettet nogen stævner endnu.',
        loading: 'Henter stævner...',
    },
    login: {
        title: 'Log ind',
        subtitle: 'Adgang for arrangøren til liveresultater og opsætning.',
        username: 'Brugernavn eller e-mail',
        password: 'Adgangskode',
        submit: 'Log ind',
        submitting: 'Logger ind...',
        failed: 'Brugernavn og adgangskode blev ikke godkendt.',
        showPassword: 'Vis adgangskode',
        hidePassword: 'Skjul adgangskode',
    },
    userRole: {
        Viewer: 'Standardkonto',
        Editor: 'Standardkonto (tidligere redaktør)',
        Admin: 'Platformadministrator',
    },
    users: {
        title: 'Brugere',
        subtitle: 'Opret og administrer adgang til LIGA CUP.',
        manage: 'Brugere',
        username: 'Brugernavn',
        email: 'E-mail',
        role: 'Rolle',
        active: 'Aktiv',
        lastLogin: 'Sidst logget ind',
        never: 'Aldrig',
        newUser: 'Ny bruger',
        password: 'Adgangskode',
        passwordHint: 'Brug en adgangskode på 12–256 tegn.',
        create: 'Opret bruger',
        created: 'Brugeren blev oprettet.',
        save: 'Gem',
        saved: 'Gemt.',
        resetPassword: 'Nulstil adgangskode',
        newPassword: 'Ny adgangskode',
        passwordReset: 'Adgangskoden blev nulstillet.',
        deleteUser: 'Slet',
        confirmDelete: 'Er du sikker på, at du vil slette denne bruger?',
        empty: 'Der er ingen andre brugere endnu.',
        roleHelp:
            'Sideadgang styres af organisationsmedlemskaber. Platformadministratorer kan administrere alle brugerkonti.',
        you: 'Dig',
    },
    tournamentStatus: {
        Draft: 'Kladde',
        InProgress: 'I gang',
        Completed: 'Afsluttet',
        Archived: 'Arkiveret',
    },
    matchStatus: {
        Scheduled: 'Planlagt',
        Live: 'Live',
        HalfTime: 'Pause',
        Finished: 'Slut',
        Postponed: 'Udsat',
        Abandoned: 'Afbrudt',
        Paused: 'Tid stoppet',
    },
    clock: {
        firstHalf: '1. halvleg',
        secondHalf: '2. halvleg',
        period: '{n}. periode',
        breakAfterPeriod: 'Pause efter periode',
        stoppage: 'Tillægstid',
        addedTime: 'Tillægstid (minutter)',
        noClock: 'Uret er slået fra for dette stævne.',
    },
    format: {
        League: 'Liga',
        GroupsOnly: 'Kun puljespil',
        GroupsThenKnockout: 'Puljespil og slutspil',
        KnockoutOnly: 'Rent slutspil',
    },
    stage: {
        Group: 'Puljespil',
        RoundOf32: '1/16-finale',
        RoundOf16: 'Ottendedelsfinale',
        QuarterFinal: 'Kvartfinale',
        SemiFinal: 'Semifinale',
        ThirdPlacePlayOff: 'Bronzekamp',
        Final: 'Finale',
    },
    stagePlural: {
        RoundOf32: '1/16-finaler',
        RoundOf16: 'Ottendedelsfinaler',
        QuarterFinal: 'Kvartfinaler',
        SemiFinal: 'Semifinaler',
        ThirdPlacePlayOff: 'Bronzekamp',
        Final: 'Finale',
    },
    eventType: {
        Goal: 'Mål',
        OwnGoal: 'Selvmål',
        PenaltyGoal: 'Scoret straffe',
        PenaltyMissed: 'Brændt straffe',
        Assist: 'Assist',
        YellowCard: 'Gult kort',
        RedCard: 'Rødt kort',
        Substitution: 'Udskiftning',
    },
    tiebreaker: {
        GoalDifference: 'Målforskel',
        GoalsScored: 'Scorede mål',
        GoalsConceded: 'Færrest indkasserede mål',
        Wins: 'Flest sejre',
        HeadToHeadPoints: 'Point i indbyrdes opgør',
        HeadToHeadGoalDifference: 'Målforskel i indbyrdes opgør',
        HeadToHeadGoalsScored: 'Scorede mål i indbyrdes opgør',
        DisciplinaryPoints: 'Færrest disciplinærpoint',
        TeamName: 'Alfabetisk',
        Lottery: 'Lodtrækning',
    },
    connection: {
        live: 'Live',
        connected: 'Forbundet',
        connecting: 'Forbinder',
        offline: 'Offline',
    },
    table: {
        position: '#',
        team: 'Hold',
        played: 'K',
        won: 'V',
        drawn: 'U',
        lost: 'T',
        goalsFor: 'MF',
        goalsAgainst: 'MI',
        goalDifference: '+/-',
        points: 'P',
        form: 'Form',
        qualifying: 'På en plads i slutspillet',
        empty: 'Der er ingen hold i denne pulje endnu.',
        playedFull: 'Kampe',
        wonFull: 'Vundet',
        drawnFull: 'Uafgjort',
        lostFull: 'Tabt',
        goalsForFull: 'Mål for',
        goalsAgainstFull: 'Mål imod',
        goalDifferenceFull: 'Målforskel',
        pointsFull: 'Point',
    },
    tournament: {
        notFound: 'Stævnet kunne ikke indlæses.',
        playingNow: 'Spilles nu',
        setup: 'Opsætning',
        liveConsole: 'Livekonsol',
        tabs: {
            tables: 'Stilling',
            fixtures: 'Kampe og resultater',
            bracket: 'Slutspil',
            scorers: 'Topscorere',
            rules: 'Regler',
            parking: 'Parkering',
        },
        noTables: 'Ingen puljetabeller endnu. Tilføj hold og generer kampprogrammet.',
        noFixtures: 'Der er ikke genereret et kampprogram endnu.',
        noRules: 'Stævnereglerne er ikke offentliggjort endnu.',
        noParking: 'Der er ikke offentliggjort parkeringsinformation endnu.',
        matchday: 'Spillerunde',
        league: 'Række',
        bye: 'Oversidder',
        fixtureViewLabel: 'Visning af kampe',
        byRounds: 'Runder',
        allMatches: 'Alle kampe',
        scorers: {
            player: 'Spiller',
            team: 'Hold',
            goals: 'Mål',
            assists: 'Assists',
            empty: 'Der er ikke registreret nogen mål endnu.',
        },
    },
    matchCard: {
        penalties: 'Straffesparkskonkurrence',
        ownGoalShort: '(selvmål)',
        penaltyShort: '(straffe)',
        pitch: 'Bane',
        openMaps: 'Åbn {address} i Kort',
    },
    matchPage: {
        open: 'Åbn kampen mellem {home} og {away}',
        back: 'Tilbage til stævnet',
        notFound: 'Kampen kunne ikke findes.',
        events: 'Kamphændelser',
        noEvents: 'Der er endnu ikke registreret nogen hændelser.',
        details: 'Kampoplysninger',
        kickoff: 'Kampstart',
        venue: 'Spillested',
        notes: 'Noter',
    },
    placeholder: {
        winner: 'Vinder af {label}',
        loser: 'Taber af {label}',
        seed: 'Seedning {label}',
        tbd: 'Ikke afgjort',
    },
    adminHome: {
        title: 'Administration',
        newTournament: 'Nyt stævne',
        create: 'Opret stævne',
        trackPlayers: 'Registrer spillere og målscorere',
        playerRegistration: 'Spillerregistrering',
        playerRegistrationNames: 'Kun navne',
        playerRegistrationNumbers: 'Kun numre',
        playerRegistrationBoth: 'Navne og numre',
        yourTournaments: 'Dine stævner',
        setup: 'Opsætning',
        view: 'Se',
        liveConsole: 'Livekonsol',
        delete: 'Slet',
        deleteConfirm: 'Vil du slette dette stævne og alle dets kampe, hold og spillere?',
        empty: 'Der er ikke noget her endnu. Opret dit første stævne ovenfor.',
        nameRequired: 'Giv stævnet et navn først.',
        createFailed: 'Stævnet kunne ikke oprettes.',
        deleteFailed: 'Stævnet kunne ikke slettes.',
        countSummary: '{teams} hold, {matches} kampe',
    },
    setup: {
        subtitle: 'Opsætning og regler',
        publicPage: 'Offentlig side',
        rules: 'Regler',
        defaultSettings: 'Standardindstillinger',
        status: 'Status',
        format: 'Format',
        pointsWin: 'Point for sejr',
        pointsDraw: 'Point for uafgjort',
        pointsLoss: 'Point for nederlag',
        groupRounds: 'Antal indbyrdes møder',
        advancing: 'Hold videre pr. pulje',
        matchLength: 'Kamplængde (minutter)',
        trackPlayers: 'Registrer spillere og målscorere',
        playerRegistration: 'Spillerregistrering',
        playerRegistrationNames: 'Kun navne',
        playerRegistrationNumbers: 'Kun numre',
        playerRegistrationBoth: 'Navne og numre',
        trackCards: 'Registrer kort',
        thirdPlace: 'Bronzekamp',
        periodCount: 'Antal perioder',
        periodDuration: 'Minutter pr. periode',
        breakDuration: 'Pause mellem perioder (minutter)',
        matchInterval: 'Pause mellem kampe (minutter)',
        matchIntervalHelp: 'Valgfri pause mellem kampe.',
        matchesPerTimeSlot: 'Kampe pr. tidsslot',
        trackMatchClock: 'Vis kampur',
        allowTimeouts: 'Tillad at uret stoppes undervejs',
        useStoppageTime: 'Tæl tillægstid (45+2)',
        rulesContent: 'Stævneregler',
        rulesContentHelp: 'Skriv regler og praktiske oplysninger, som deltagerne skal kunne se på den offentlige side.',
        parking: 'Parkering',
        parkingContent: 'Parkeringsinformation',
        parkingContentHelp: 'Skriv parkeringsvejledning, og indsæt eventuelt et kort eller billede.',
        rulesBold: 'Fed tekst',
        rulesItalic: 'Kursiv tekst',
        rulesList: 'Punktopstilling',
        rulesHeading: 'Overskrift',
        rulesNumberedList: 'Nummereret liste',
        rulesUnderline: 'Understreget tekst',
        rulesQuote: 'Citat',
        rulesUndo: 'Fortryd',
        rulesRedo: 'Gentag',
        rulesClear: 'Fjern formatering',
        rulesImageUrl: 'Indsæt billede fra link',
        rulesImageUpload: 'Upload billede',
        rulesImageUrlPrompt: 'Indtast billedets HTTPS-adresse:',
        rulesImageAltPrompt: 'Beskriv billedet kort for skærmlæsere:',
        rulesImageInvalidUrl: 'Billedadressen skal være en gyldig HTTPS-adresse.',
        rulesImageUploadFailed: 'Billedet kunne ikke uploades. Brug PNG, JPEG, GIF eller WebP på højst 5 MB.',
        rulesImageSmall: 'Lille billede',
        rulesImageMedium: 'Mellemstort billede',
        rulesImageLarge: 'Stort billede',
        rulesImageFull: 'Fuld bredde',
        clockSection: 'Kampur',
        clockHelp:
            'Uret starter, når du trykker Live, og står stille i pausen. To perioder à 45 minutter giver en almindelig fodboldkamp.',
        tiebreakersTitle: 'Kriterier ved pointlighed',
        tiebreakersHelp:
            'Anvendes efter point. Indbyrdes opgør sammenligner kun de hold, der stadig står lige.',
        moveUp: 'Flyt op',
        moveDown: 'Flyt ned',
        saveRules: 'Gem regler',
        saveParking: 'Gem parkering',
        saveFailed: 'Reglerne kunne ikke gemmes.',
        groups: 'Puljer',
        noGroups: 'Ingen puljer. Hold uden pulje danner én samlet række.',
        groupPlaceholder: 'Pulje A',
        addGroup: 'Tilføj pulje',
        teams: 'Hold',
        noShortName: 'Ingen forkortelse',
        pointsSuffix: 'point',
        teamPlaceholder: 'Holdnavn',
        shortPlaceholder: 'Holdforkortelse',
        addTeam: 'Tilføj hold',
        removeTeamBlocked: 'Slet holdets kampe, før holdet fjernes.',
        squads: 'Trupper',
        noPlayers: 'Ingen spillere endnu.',
        playerPlaceholder: 'Spillerens navn',
        shirtNumberPlaceholder: 'Nr.',
        fixtures: 'Kampprogram',
        schedule: 'Tidspunkter for kampe',
        byeTeamForRound: 'Hold der sidder over i runde',
        teamsSittingOut: 'Mindst antal hold der sidder over pr. runde',
        extraTeamSittingOut: 'Et ekstra hold sidder over, så alle kampe har to hold.',
        invalidTeamsSittingOut: 'Angiv et helt tal fra 0 til to færre end antallet af hold.',
        showMatchTimesOnly: 'Vis kun kampenes klokkeslæt',
        hideMatchAddresses: 'Skjul adresser ved kampe for besøgende',
        autoBye: 'Automatisk',
        firstHomeTeam: 'Første hjemmehold',
        addMatch: 'Tilføj kamp',
        addMatchday: 'Tilføj spillerunde',
        copyRound: 'Kopiér runde',
        roundCopied: 'Runden blev kopieret til spillerunde {round}.',
        saveSchedule: 'Gem kamp',
        saveAllSchedule: 'Gem alle kampændringer',
        saveScheduleChanges: 'Gem ændringer',
        unsavedScheduleTitle: 'Gem ændringer?',
        unsavedScheduleMessage: 'Du har ikke-gemte ændringer. Vil du gemme dem, inden du forlader siden?',
        stayOnPage: 'Fortsæt redigering',
        discardScheduleChanges: 'Kassér',
        fixturesNeedReviewTitle: 'Gennemgå kampprogrammet',
        fixturesNeedReviewMessage: 'Holdene eller puljeinddelingen er ændret. Gennemgå eller gendan kampprogrammet, så det stadig passer.',
        reviewFixtures: 'Gennemgå kampe',
        leaveAnyway: 'Forlad alligevel',
        kickoff: 'Starttidspunkt',
        pitchNumber: 'Bane nr.',
        location: 'Sted',
        locationPlaceholder: 'Adresse eller spillested',
        locationOverridePlaceholder: 'Brug stævnets sted',
        homeTeam: 'Hjemmehold',
        awayTeam: 'Udehold',
        fixturesHelp:
            'Generer et grundkampprogram, og tilpas det bagefter ved at tilføje eller fjerne enkelte kampe. Slutspilsskemaet oprettes med pladsholdere og udfylder sig selv, efterhånden som kampene bliver afgjort.',
        groupStage: 'Puljespil',
        knockoutBracket: 'Slutspilsskema',
        replaceExisting: 'Erstat eksisterende kampe',
        generate: 'Generer kampprogram',
        seedKnockout: 'Sæt slutspil ud fra stillingen',
        generated: 'Der blev oprettet {count} kampe.',
        generateBlocked: 'Kampprogrammet kunne ikke genereres.',
        saveBeforeGenerate: 'Gem dine kampændringer, før du genererer kampprogrammet.',
        fixtureDisplay: 'Visning for besøgende',
        saveFixtureDisplay: 'Gem indstillinger',
        replaceFixturesWarning: 'De valgte eksisterende kampe erstattes. Dine tilpassede tider, baner og resultater for disse kampe slettes. Vil du fortsætte?',
        seeded: 'Der blev sat {count} slutspilskampe ud fra stillingen.',
        seedFailed: 'Slutspillet kunne ikke sættes.',
    },
    live: {
        title: 'Livekonsol',
        setup: 'Opsætning',
        publicPage: 'Offentlig side',
        matchPage: 'Kampside',
        match: 'Kamp',
        homeGoalAdd: 'Tilføj mål til hjemmeholdet',
        homeGoalRemove: 'Fjern mål fra hjemmeholdet',
        awayGoalAdd: 'Tilføj mål til udeholdet',
        awayGoalRemove: 'Fjern mål fra udeholdet',
        homePenalties: 'Straffe hjemme',
        awayPenalties: 'Straffe ude',
        saveShootout: 'Gem straffesparkskonkurrence',
        setStoppage: 'Gem tillægstid',
        recordEvent: 'Registrer en hændelse',
        team: 'Hold',
        player: 'Spiller',
        notRecorded: 'Ikke registreret',
        type: 'Type',
        minute: 'Minut',
        addEvent: 'Tilføj hændelse',
        eventNote:
            'Mål tilføjet her ændrer også stillingen, så brug enten knapperne ovenfor eller hændelseslisten, ikke begge dele til det samme mål.',
        eventFeed: 'Hændelser',
        minuteShort: 'Min.',
        undo: 'Fortryd',
        tablesAuto: 'Stillingen opdateres automatisk',
    },
};

export const english: Strings = {
    workspace: workspaceEnglish,
    editing: editingEnglish,
    editorial: editorialEnglish,
    commercial: commercialEnglish,
    updates: { active: 'Live updates active', reconnecting: 'Reconnecting', lost: 'Connection lost',
        awaiting: 'Awaiting update', last: 'Last updated' },
    brand: brandEnglish,
    organization: organizationEnglish,
    nav: {
        tournaments: 'Tournaments',
        admin: 'Administration',
        signIn: 'Sign in',
        signOut: 'Sign out',
        languageLabel: 'Change language',
    },
    footer: 'LIGA CUP · live tables update automatically',
    common: {
        loading: 'Loading...',
        save: 'Save',
        saved: 'Saved.',
        edit: 'Edit',
        cancel: 'Cancel',
        add: 'Add',
        remove: 'Remove',
        confirmDelete: 'Are you sure you want to remove this?',
        teams: 'teams',
        matches: 'matches',
        season: 'Season',
        name: 'Name',
        tournamentDateTime: 'Date and time',
        unassigned: 'Unassigned',
        somethingWentWrong: 'Something went wrong.',
    },
    datePicker: {
        placeholder: 'Choose date and time',
        ariaLabel: 'Date and time',
        previousMonth: 'Previous month',
        nextMonth: 'Next month',
        time: 'Time',
        clear: 'Clear',
        today: 'Today',
        weekdays: ['M', 'T', 'W', 'T', 'F', 'S', 'S'],
    },
    guide: {
        open: 'Open guide',
        close: 'Close guide',
        kicker: 'LIGA CUP guide',
        title: 'Following a tournament',
        libraryTitle: 'What would you like to explore?',
        libraryText: 'Choose a short guide and walk through the features step by step.',
        start: 'Start guide',
        overviewTitle: 'Getting started',
        overviewText: 'Learn the essentials of the tournament page and table.',
        fixturesTitle: 'Fixtures and results',
        fixturesText: 'Find the schedule and follow results as they arrive.',
        knockoutTitle: 'The knockout stage',
        knockoutText: 'Understand the bracket and the route to the final.',
        skip: 'Close',
        back: 'Back',
        next: 'Next',
        done: 'Done',
        headerTitle: 'Tournament overview',
        headerText: 'See the season, number of teams and tournament format at a glance.',
        statusTitle: 'Live status',
        statusText: 'The status badge shows whether this page is receiving live tournament updates.',
        tabsTitle: 'Change views',
        tabsText: 'Use the tabs to switch between the table, fixtures, results and knockout bracket.',
        tableTitle: 'Read the table',
        tableText: 'The table updates automatically with matches, points, goals and form as results are recorded.',
        fixturesTabsTitle: 'Find the fixtures',
        fixturesTabsText: 'Open Fixtures & results to see the tournament schedule.',
        fixturesListTitle: 'Browse matchdays',
        fixturesListText: 'Matches are grouped by matchday so you can quickly find the right date.',
        fixturesMatchTitle: 'Follow a match',
        fixturesMatchText: 'The match card shows its result, status and recorded events.',
        knockoutTabsTitle: 'Open the knockout stage',
        knockoutTabsText: 'When knockout matches exist, the Knockout tab appears beside the other views.',
        knockoutBracketTitle: 'Read the bracket',
        knockoutBracketText: 'The bracket shows the route from the first knockout ties to the final.',
        knockoutMatchTitle: 'View a knockout match',
        knockoutMatchText: 'Each match card shows the teams, result and status for a knockout tie.',
    },
    adminGuide: {
        open: 'Open guide', close: 'Close guide', kicker: 'LIGA CUP guide', title: 'Getting started',
        libraryTitle: 'What would you like to explore?', libraryText: 'Choose a short guide to the most important LIGA CUP features.', visitorGuides: 'Visitor guides', organizerGuides: 'Organiser guides', start: 'Start guide', restart: 'Restart guide', completed: 'Completed', allGuides: 'All guides', hintTitle: 'New to LIGA CUP?', hintText: 'Take a short tour of the most important features.', show: 'Show me', dismiss: 'Dismiss guide', back: 'Back', next: 'Next', done: 'Done', noKnockout: 'None of your tournaments have a knockout stage yet.',
        createTitle: 'Create a tournament', createText: 'Create a new tournament from the admin home.', createNameTitle: 'Name the tournament', createNameText: 'Enter the tournament name and season so it is easy to find.', createFormatTitle: 'Choose the format', createFormatText: 'Choose league, groups or knockout for the tournament you want to run.', createSubmitTitle: 'Create the tournament', createSubmitText: 'Press Create to save the tournament and open it in admin.',
        setupTitle: 'Set up the tournament', setupText: 'Add teams, groups and rules before matches are played.', setupRulesTitle: 'Start with the rules', setupRulesText: 'Choose the format, points, tiebreakers and optional match clock.', setupTeamsTitle: 'Add teams and groups', setupTeamsText: 'Create groups and add teams with a name and short name.', setupFixturesTitle: 'Generate fixtures', setupFixturesText: 'When teams are ready, generate group fixtures and optionally the knockout stage.',
        liveTitle: 'Update live results', liveText: 'Use the live console during matches.', livePickerTitle: 'Choose the match', livePickerText: 'Select the match you want to control from the match picker.', liveScoreTitle: 'Update the score', liveScoreText: 'Use the plus and minus buttons to record goals for each team.', liveStatusTitle: 'Control match status', liveStatusText: 'Start, pause or finish the match as the referee calls it.',
        matchTitle: 'Follow a live match', matchText: 'See the score, clock, events and practical details on the dedicated match page.',
        matchScoreTitle: 'Follow the score', matchScoreText: 'The score, match status and clock update automatically while the match is played.',
        matchEventsTitle: 'Read the match events', matchEventsText: 'Goals, cards, assists and substitutions appear here as soon as the organiser records them.',
        matchDetailsTitle: 'Find match information', matchDetailsText: 'Kickoff, pitch, venue and any match notes are shown here.',
        eventsTitle: 'Record match events', eventsText: 'Record goalscorers, cards, assists and substitutions during a match.',
        eventsPickerTitle: 'Choose the right match', eventsPickerText: 'Start by selecting the match that the event belongs to.',
        eventsFormTitle: 'Add an event', eventsFormText: 'Choose the team, player, event type and minute. Goals update the score automatically.',
        squadsTitle: 'Build squads', squadsText: 'Add player names and shirt numbers to the tournament teams.',
        squadsTabTitle: 'Open squads', squadsTabText: 'This tab is available when player tracking is enabled for the tournament.',
        squadsManageTitle: 'Manage players', squadsManageText: 'Add or remove players for each team using the configured registration mode.',
        rulesTitle: 'Configure tournament rules', rulesText: 'Adjust the format, points, match clock and tiebreaker order.',
        rulesBasicsTitle: 'Choose the basic rules', rulesBasicsText: 'Set the tournament format, points, rounds, advancement and player tracking.',
        rulesClockTitle: 'Configure the match clock', rulesClockText: 'Choose periods, playing time, breaks, match intervals and added time.',
        rulesTiebreakersTitle: 'Prioritise tiebreakers', rulesTiebreakersText: 'The order determines how teams level on points are ranked.',
        scheduleTitle: 'Manage the schedule', scheduleText: 'Generate fixtures and adjust teams, kickoff times and pitches.',
        scheduleTabTitle: 'Open the schedule', scheduleTabText: 'Generate and edit the tournament fixtures here.',
        scheduleGenerateTitle: 'Generate fixtures', scheduleGenerateText: 'Choose group or knockout fixtures. Use Replace existing only when the current schedule may be overwritten.',
        scheduleEditTitle: 'Adjust the schedule', scheduleEditText: 'Edit teams, kickoff, pitch and an optional location override for each match, then save each change individually.',
        usersTitle: 'Manage users', usersText: 'Create users and control their access to administration.',
        usersCreateTitle: 'Create a user', usersCreateText: 'Set a username, password and role. Editors can run matches, while administrators can also manage users.',
        usersManageTitle: 'Maintain access', usersManageText: 'Change roles, deactivate accounts, reset passwords or remove users.',
        connectivityTitle: 'Understand live connectivity', connectivityText: 'See how live status and automatic updates work for visitors.',
        connectivityStatusTitle: 'Check the connection', connectivityStatusText: 'The status badge shows whether live updates are arriving. The page reconnects automatically after an interruption.',
        connectivityUpdatesTitle: 'Follow the updates', connectivityUpdatesText: 'Scores, status and events change automatically without reloading the page.',
        noMatches: 'Create a fixture schedule first.', noPlayerTracking: 'Requires a tournament with player tracking.', organizerOnly: 'Requires organiser access.', adminOnly: 'Requires administrator access.',
    },
    home: {
        tagline:
            'Live scores, automatic group tables and a knockout bracket that fills itself in as results come in.',
        openAdmin: 'Open admin',
        empty: 'No tournaments have been created yet.',
        loading: 'Loading tournaments...',
    },
    login: {
        title: 'Sign in',
        subtitle: 'Organiser access for live scoring and tournament setup.',
        username: 'Username or email',
        password: 'Password',
        submit: 'Sign in',
        submitting: 'Signing in...',
        failed: 'That username and password combination was not accepted.',
        showPassword: 'Show password',
        hidePassword: 'Hide password',
    },
    userRole: {
        Viewer: 'Standard account',
        Editor: 'Standard account (legacy editor)',
        Admin: 'Platform administrator',
    },
    users: {
        title: 'Users',
        subtitle: 'Create and manage access to LIGA CUP.',
        manage: 'Users',
        username: 'Username',
        email: 'Email',
        role: 'Role',
        active: 'Active',
        lastLogin: 'Last signed in',
        never: 'Never',
        newUser: 'New user',
        password: 'Password',
        passwordHint: 'Use a password of 12–256 characters.',
        create: 'Create user',
        created: 'The user was created.',
        save: 'Save',
        saved: 'Saved.',
        resetPassword: 'Reset password',
        newPassword: 'New password',
        passwordReset: 'The password was reset.',
        deleteUser: 'Delete',
        confirmDelete: 'Are you sure you want to delete this user?',
        empty: 'There are no other users yet.',
        roleHelp:
            'Organization memberships grant tournament access. Platform administrators can manage all user accounts.',
        you: 'You',
    },
    tournamentStatus: {
        Draft: 'Draft',
        InProgress: 'In progress',
        Completed: 'Completed',
        Archived: 'Archived',
    },
    matchStatus: {
        Scheduled: 'Scheduled',
        Live: 'Live',
        HalfTime: 'Half time',
        Finished: 'Full time',
        Postponed: 'Postponed',
        Abandoned: 'Abandoned',
        Paused: 'Clock stopped',
    },
    clock: {
        firstHalf: 'First half',
        secondHalf: 'Second half',
        period: 'Period {n}',
        breakAfterPeriod: 'Break after period',
        stoppage: 'Added time',
        addedTime: 'Added time (minutes)',
        noClock: 'The clock is switched off for this tournament.',
    },
    format: {
        League: 'League',
        GroupsOnly: 'Group stage only',
        GroupsThenKnockout: 'Groups then knockout',
        KnockoutOnly: 'Straight knockout',
    },
    stage: {
        Group: 'Group stage',
        RoundOf32: 'Round of 32',
        RoundOf16: 'Round of 16',
        QuarterFinal: 'Quarter-final',
        SemiFinal: 'Semi-final',
        ThirdPlacePlayOff: 'Third place play-off',
        Final: 'Final',
    },
    stagePlural: {
        RoundOf32: 'Round of 32',
        RoundOf16: 'Round of 16',
        QuarterFinal: 'Quarter-finals',
        SemiFinal: 'Semi-finals',
        ThirdPlacePlayOff: 'Third place play-off',
        Final: 'Final',
    },
    eventType: {
        Goal: 'Goal',
        OwnGoal: 'Own goal',
        PenaltyGoal: 'Penalty scored',
        PenaltyMissed: 'Penalty missed',
        Assist: 'Assist',
        YellowCard: 'Yellow card',
        RedCard: 'Red card',
        Substitution: 'Substitution',
    },
    tiebreaker: {
        GoalDifference: 'Goal difference',
        GoalsScored: 'Goals scored',
        GoalsConceded: 'Fewest goals conceded',
        Wins: 'Most wins',
        HeadToHeadPoints: 'Head-to-head points',
        HeadToHeadGoalDifference: 'Head-to-head goal difference',
        HeadToHeadGoalsScored: 'Head-to-head goals scored',
        DisciplinaryPoints: 'Fewest disciplinary points',
        TeamName: 'Alphabetical',
        Lottery: 'Lottery',
    },
    connection: {
        live: 'Live',
        connected: 'Connected',
        connecting: 'Connecting',
        offline: 'Offline',
    },
    table: {
        position: '#',
        team: 'Team',
        played: 'P',
        won: 'W',
        drawn: 'D',
        lost: 'L',
        goalsFor: 'GF',
        goalsAgainst: 'GA',
        goalDifference: 'GD',
        points: 'Pts',
        form: 'Form',
        qualifying: 'In a qualifying position',
        empty: 'No teams in this group yet.',
        playedFull: 'Played',
        wonFull: 'Won',
        drawnFull: 'Drawn',
        lostFull: 'Lost',
        goalsForFull: 'Goals for',
        goalsAgainstFull: 'Goals against',
        goalDifferenceFull: 'Goal difference',
        pointsFull: 'Points',
    },
    tournament: {
        notFound: 'That tournament could not be loaded.',
        playingNow: 'Playing now',
        setup: 'Setup',
        liveConsole: 'Live console',
        tabs: {
            tables: 'Tables',
            fixtures: 'Fixtures & results',
            bracket: 'Knockout',
            scorers: 'Top scorers',
            rules: 'Rules',
            parking: 'Parking',
        },
        noTables: 'No group tables yet. Add teams and generate the fixtures.',
        noFixtures: 'No fixtures have been generated yet.',
        noRules: 'Tournament rules have not been published yet.',
        noParking: 'Parking information has not been published yet.',
        matchday: 'Matchday',
        league: 'League',
        bye: 'Sitting out',
        fixtureViewLabel: 'Fixture view',
        byRounds: 'Rounds',
        allMatches: 'All matches',
        scorers: {
            player: 'Player',
            team: 'Team',
            goals: 'Goals',
            assists: 'Assists',
            empty: 'No goals recorded yet.',
        },
    },
    matchCard: {
        penalties: 'Penalties',
        ownGoalShort: '(og)',
        penaltyShort: '(pen)',
        pitch: 'Pitch',
        openMaps: 'Open {address} in Maps',
    },
    matchPage: {
        open: 'Open the match between {home} and {away}',
        back: 'Back to tournament',
        notFound: 'That match could not be found.',
        events: 'Match events',
        noEvents: 'No events have been recorded yet.',
        details: 'Match details',
        kickoff: 'Kickoff',
        venue: 'Venue',
        notes: 'Notes',
    },
    placeholder: {
        winner: 'Winner {label}',
        loser: 'Loser {label}',
        seed: 'Seed {label}',
        tbd: 'To be decided',
    },
    adminHome: {
        title: 'Admin',
        newTournament: 'New tournament',
        create: 'Create tournament',
        trackPlayers: 'Track players and goalscorers',
        playerRegistration: 'Player registration',
        playerRegistrationNames: 'Names only',
        playerRegistrationNumbers: 'Numbers only',
        playerRegistrationBoth: 'Names and numbers',
        yourTournaments: 'Your tournaments',
        setup: 'Set up',
        view: 'View',
        liveConsole: 'Live console',
        delete: 'Delete',
        deleteConfirm: 'Delete this tournament and all its fixtures, teams, and players?',
        empty: 'Nothing here yet. Create your first tournament above.',
        nameRequired: 'Give the tournament a name first.',
        createFailed: 'The tournament could not be created.',
        deleteFailed: 'The tournament could not be deleted.',
        countSummary: '{teams} teams, {matches} matches',
    },
    setup: {
        subtitle: 'Setup and rules',
        publicPage: 'Public page',
        rules: 'Rules',
        defaultSettings: 'Default settings',
        status: 'Status',
        format: 'Format',
        pointsWin: 'Points for a win',
        pointsDraw: 'Points for a draw',
        pointsLoss: 'Points for a loss',
        groupRounds: 'Times each pair meets',
        advancing: 'Teams advancing per group',
        matchLength: 'Match length (minutes)',
        trackPlayers: 'Track players and goalscorers',
        playerRegistration: 'Player registration',
        playerRegistrationNames: 'Names only',
        playerRegistrationNumbers: 'Numbers only',
        playerRegistrationBoth: 'Names and numbers',
        trackCards: 'Track cards',
        thirdPlace: 'Third place play-off',
        periodCount: 'Number of periods',
        periodDuration: 'Minutes per period',
        breakDuration: 'Break between periods (minutes)',
        matchInterval: 'Time between matches (minutes)',
        matchIntervalHelp: 'Optional pause between matches.',
        matchesPerTimeSlot: 'Matches per time slot',
        trackMatchClock: 'Show a match clock',
        allowTimeouts: 'Allow the clock to be stopped mid-period',
        useStoppageTime: 'Count added time (45+2)',
        rulesContent: 'Tournament rules',
        rulesContentHelp: 'Write rules and practical information for participants to read on the public page.',
        parking: 'Parking',
        parkingContent: 'Parking information',
        parkingContentHelp: 'Add parking directions and, if useful, a map or image.',
        rulesBold: 'Bold text',
        rulesItalic: 'Italic text',
        rulesList: 'Bullet list',
        rulesHeading: 'Heading',
        rulesNumberedList: 'Numbered list',
        rulesUnderline: 'Underlined text',
        rulesQuote: 'Quote',
        rulesUndo: 'Undo',
        rulesRedo: 'Redo',
        rulesClear: 'Clear formatting',
        rulesImageUrl: 'Insert image from URL',
        rulesImageUpload: 'Upload image',
        rulesImageUrlPrompt: 'Enter the image HTTPS address:',
        rulesImageAltPrompt: 'Briefly describe the image for screen readers:',
        rulesImageInvalidUrl: 'The image address must be a valid HTTPS URL.',
        rulesImageUploadFailed: 'Could not upload the image. Use PNG, JPEG, GIF or WebP up to 5 MB.',
        rulesImageSmall: 'Small image',
        rulesImageMedium: 'Medium image',
        rulesImageLarge: 'Large image',
        rulesImageFull: 'Full width',
        clockSection: 'Match clock',
        clockHelp:
            'The clock starts when you press Live and stands still during the interval. Two periods of 45 minutes gives a normal football match.',
        tiebreakersTitle: 'Tiebreakers, in order',
        tiebreakersHelp:
            'Applied after points. Head-to-head rules only compare the teams that are still level.',
        moveUp: 'Move up',
        moveDown: 'Move down',
        saveRules: 'Save rules',
        saveParking: 'Save parking',
        saveFailed: 'Could not save the rules.',
        groups: 'Groups',
        noGroups: 'No groups. Teams without a group form one combined league.',
        groupPlaceholder: 'Group A',
        addGroup: 'Add group',
        teams: 'Teams',
        noShortName: 'No short name',
        pointsSuffix: 'pts',
        teamPlaceholder: 'Team name',
        shortPlaceholder: 'Team abbreviation',
        addTeam: 'Add team',
        removeTeamBlocked: 'Delete the team fixtures before removing the team.',
        squads: 'Squads',
        noPlayers: 'No players yet.',
        playerPlaceholder: 'Player name',
        shirtNumberPlaceholder: 'No.',
        fixtures: 'Fixtures',
        schedule: 'Match schedule',
        byeTeamForRound: 'Team sitting out in round',
        teamsSittingOut: 'Minimum teams sitting out per round',
        extraTeamSittingOut: 'One additional team sits out so every match has two teams.',
        invalidTeamsSittingOut: 'Enter a whole number from 0 to two fewer than the number of teams.',
        showMatchTimesOnly: 'Show match times only',
        hideMatchAddresses: 'Hide match addresses from visitors',
        autoBye: 'Automatic',
        firstHomeTeam: 'First home team',
        addMatch: 'Add match',
        addMatchday: 'Add matchday',
        copyRound: 'Copy round',
        roundCopied: 'The round was copied to matchday {round}.',
        saveSchedule: 'Save match',
        saveAllSchedule: 'Save all match changes',
        saveScheduleChanges: 'Save changes',
        unsavedScheduleTitle: 'Save changes?',
        unsavedScheduleMessage: 'You have unsaved changes. Would you like to save them before leaving this page?',
        stayOnPage: 'Continue editing',
        discardScheduleChanges: 'Discard',
        fixturesNeedReviewTitle: 'Review fixtures',
        fixturesNeedReviewMessage: 'Teams or group assignments have changed. Review or regenerate the fixtures to keep the schedule accurate.',
        reviewFixtures: 'Review fixtures',
        leaveAnyway: 'Leave anyway',
        kickoff: 'Kickoff',
        pitchNumber: 'Pitch no.',
        location: 'Location',
        locationPlaceholder: 'Address or venue',
        locationOverridePlaceholder: 'Use tournament location',
        homeTeam: 'Home team',
        awayTeam: 'Away team',
        fixturesHelp:
            'Generate a starting schedule, then add or remove individual matches as needed. The knockout bracket is created with placeholders and fills itself in as ties are decided.',
        groupStage: 'Group stage',
        knockoutBracket: 'Knockout bracket',
        replaceExisting: 'Replace existing fixtures',
        generate: 'Generate schedule',
        seedKnockout: 'Seed knockout from tables',
        generated: 'Generated {count} fixtures.',
        generateBlocked: 'The fixtures could not be generated.',
        saveBeforeGenerate: 'Save your match changes before generating fixtures.',
        fixtureDisplay: 'Visitor display',
        saveFixtureDisplay: 'Save settings',
        replaceFixturesWarning: 'The selected existing fixtures will be replaced. Custom times, pitches and results for those matches will be deleted. Continue?',
        seeded: 'Filled {count} knockout ties from the group tables.',
        seedFailed: 'The knockout bracket could not be seeded.',
    },
    live: {
        title: 'Live console',
        setup: 'Setup',
        publicPage: 'Public page',
        matchPage: 'Match page',
        match: 'Match',
        homeGoalAdd: 'Add a home goal',
        homeGoalRemove: 'Remove a home goal',
        awayGoalAdd: 'Add an away goal',
        awayGoalRemove: 'Remove an away goal',
        homePenalties: 'Home penalties',
        awayPenalties: 'Away penalties',
        saveShootout: 'Save shootout',
        setStoppage: 'Save added time',
        recordEvent: 'Record an event',
        team: 'Team',
        player: 'Player',
        notRecorded: 'Not recorded',
        type: 'Type',
        minute: 'Minute',
        addEvent: 'Add event',
        eventNote:
            'Goals added here also move the scoreline, so use either the buttons above or the event feed, not both for the same goal.',
        eventFeed: 'Event feed',
        minuteShort: 'Min',
        undo: 'Undo',
        tablesAuto: 'Tables update automatically',
    },
};
