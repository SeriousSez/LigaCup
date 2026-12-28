export type EnquiryType = 'Tournament' | 'General' | 'Other';
export type EnquiryStatus = 'New' | 'InProgress' | 'Closed';
export type EnquiryFormat = 'Indoor' | 'Outdoor';

export const enquiryTypes: EnquiryType[] = ['Tournament', 'General', 'Other'];
export const statuses: EnquiryStatus[] = ['New', 'InProgress', 'Closed'];

export interface EnquiryDraft {
  type: EnquiryType;
  club: string;
  name: string;
  email: string;
  phone: string;
  area: string;
  preferredDate: string | null;
  teams: number | null;
  ages: string;
  format: EnquiryFormat | null;
  message: string;
  website: string;
}

export function draft(): EnquiryDraft {
  return { type: 'Tournament', club: '', name: '', email: '', phone: '', area: '', website: '',
    preferredDate: null, teams: null, ages: '', format: null, message: '' };
}

export function required(type: EnquiryType, field: keyof EnquiryDraft) {
  return field === 'name' || field === 'email' || field === (type === 'Tournament' ? 'club' : 'message');
}

export function submission(d: EnquiryDraft, language: string) {
  const { preferredDate, teams, ages, format, ...common } = d;
  return { ...common, language, ...(d.type === 'Tournament' ?
    { preferredDate: preferredDate || null, teams, ages, format } : {}) };
}

export const enquiries = {
  da: {
    title: 'Skal vi arrangere jeres næste fodboldstævne?',
    intro: 'LIGA CUP kan hjælpe jeres klub med planlægningen og afviklingen. Fortæl os lidt om jeres ønsker, så kontakter vi jer om mulighederne.',
    invitation: 'Vil jeres klub afholde et stævne?', action: 'Kontakt os',
    invitationCopy: 'Lad os tale om, hvordan LIGA CUP kan hjælpe med jeres næste fodboldstævne.',
    type: 'Hvad drejer det sig om?', Tournament: 'Planlægning af fodboldstævne',
    General: 'Generelt spørgsmål', Other: 'Andet',
    contacts: 'Kontaktoplysninger', club: 'Klubnavn', name: 'Kontaktperson', email: 'E-mail',
    phone: 'Telefonnummer', area: 'By eller område', required: 'Felter med * skal udfyldes.',
    event: 'Jeres stævne', optional: 'Udfyld kun det, I allerede ved.',
    preferredDate: 'Ønsket dato', teams: 'Forventet antal hold', ages: 'Aldersgrupper',
    format: 'Indendørs eller udendørs', Indoor: 'Indendørs', Outdoor: 'Udendørs', undecided: 'Ikke besluttet',
    message: 'Besked', hint: 'Undlad navne på børn og følsomme oplysninger.',
    privacy: 'Vi bruger dine oplysninger til at behandle og besvare din henvendelse.',
    send: 'Send henvendelse', sending: 'Sender henvendelse…', thanks: 'Tak for din henvendelse',
    received: 'Vi har modtaget din henvendelse. Gem referencen, hvis du vil kontakte os om den.',
    copy: 'Kopiér reference', copied: 'Referencen er kopieret.', copyFailed: 'Markér og kopiér referencen manuelt.',
    reference: 'Reference', invalid: 'Kontrollér de markerede felter.', fix: 'Kontrollér indholdet i feltet.',
    missing: 'Udfyld dette felt.', badEmail: 'Skriv en gyldig e-mailadresse.',
    badPhone: 'Skriv et telefonnummer med cifre og eventuelt landekode.', badTeams: 'Skriv et helt tal fra 1 til 9.999.',
    retry: 'Vi kunne ikke bekræfte modtagelsen. Dine oplysninger står her stadig. Prøv igen.',
    limited: 'Der er kommet mange henvendelser. Prøv igen senere, eller skriv til os på e-mail.',
    duplicate: 'Vi har allerede modtaget en tilsvarende henvendelse. Kontakt os på e-mail, hvis du vil tilføje noget.',
    inbox: 'Henvendelser', New: 'Ny', InProgress: 'Under behandling', Closed: 'Afsluttet',
    search: 'Søg efter klub, navn, e-mail eller reference', find: 'Søg', all: 'Alle statusser', status: 'Status',
    arrived: 'Modtaget', open: 'Åbn', back: 'Tilbage til henvendelser', language: 'Sprog', save: 'Gem status',
    saved: 'Status er gemt.', none: 'Ingen henvendelser fundet.', previous: 'Forrige', next: 'Næste',
    failed: 'Henvendelserne kunne ikke hentes. Prøv igen.', stale: 'Status kunne ikke gemmes. Genindlæs og kontrollér den aktuelle status.',
    view: 'Se henvendelse', updated: 'Senest ændret', page: 'Side'
  },
  en: {
    title: 'Let us organize your next football tournament',
    intro: 'LIGA CUP can help your club plan and run a football tournament. Tell us what you have in mind and we’ll get in touch to discuss the options.',
    invitation: 'Planning a football tournament?', action: 'Get in touch',
    invitationCopy: 'Let’s talk about how LIGA CUP can help with your club’s next tournament.',
    type: 'What’s your enquiry about?', Tournament: 'Tournament organization',
    General: 'General enquiry', Other: 'Other',
    contacts: 'Contact details', club: 'Club name', name: 'Contact person', email: 'Email address',
    phone: 'Phone number', area: 'City or area', required: 'Fields marked * are required.',
    event: 'Your tournament', optional: 'Just fill in what you already know.',
    preferredDate: 'Preferred date', teams: 'Estimated number of teams', ages: 'Age groups',
    format: 'Indoor or outdoor', Indoor: 'Indoor', Outdoor: 'Outdoor', undecided: 'Undecided',
    message: 'Message', hint: 'Please leave out children’s names and sensitive information.',
    privacy: 'We use your details to review and respond to your enquiry.',
    send: 'Send enquiry', sending: 'Sending enquiry…', thanks: 'Thank you for getting in touch',
    received: 'We’ve received your enquiry. Keep the reference in case you need to contact us about it.',
    copy: 'Copy reference', copied: 'Reference copied.', copyFailed: 'Select and copy the reference manually.',
    reference: 'Reference', invalid: 'Check the highlighted fields.', fix: 'Check the information in this field.',
    missing: 'Fill in this field.', badEmail: 'Enter a valid email address.',
    badPhone: 'Enter a phone number with digits and an optional country code.', badTeams: 'Enter a whole number from 1 to 9,999.',
    retry: 'We couldn’t confirm receipt. Your details are still here. Please try again.',
    limited: 'We’ve had a lot of requests. Please try later or contact us by email.',
    duplicate: 'We’ve already received a similar enquiry. Please email us if you’d like to add anything.',
    inbox: 'Enquiries', New: 'New', InProgress: 'In progress', Closed: 'Closed',
    search: 'Search by club, name, email or reference', find: 'Search', all: 'All statuses', status: 'Status',
    arrived: 'Received', open: 'Open', back: 'Back to enquiries', language: 'Language', save: 'Save status',
    saved: 'Status saved.', none: 'No enquiries found.', previous: 'Previous', next: 'Next',
    failed: 'Couldn’t load enquiries. Please try again.', stale: 'Couldn’t save the status. Reload and check the current status.',
    view: 'View enquiry', updated: 'Last updated', page: 'Page'
  }
};
