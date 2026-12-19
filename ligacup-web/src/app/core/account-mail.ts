import domains from './synthetic-domains.json';

export function privateTestmail(staging:boolean,address:string) {
  if(!staging)return false;
  const parts=address.trim().toLowerCase().split('@');
  if(parts.length!==2 || !parts[0])return false;
  const host=parts[1].normalize('NFKC').replace(/[。．｡]/g,'.');
  return host.includes('.') && domains.some(domain=>host===domain || host.endsWith('.'+domain));
}

export type Purpose='Verify'|'Reset'|'ChangeEmail';

export function requestNotice(purpose:Purpose,da:boolean,resent=false) {
  switch(purpose) {
    case 'Reset': return resent
      ? da?'Du har bedt om et nyt link til at nulstille din adgangskode.':'You requested another password reset link.'
      : da
      ? 'Hvis adressen tilhører en bekræftet konto, får du et link til at nulstille din adgangskode.'
      : 'If this address belongs to a verified account, you’ll receive a password reset link.';
    case 'ChangeEmail': return da
      ? 'Du har bedt om et bekræftelseslink til den nye adresse. Din nuværende adresse gælder, indtil du har bekræftet ændringen.'
      : 'You requested a confirmation link for the new address. Your current address stays active until you confirm the change.';
    case 'Verify': return resent
      ? da?'Du har bedt om en ny bekræftelsesmail.':'You requested another verification email.'
      : da?'Du har bedt om en bekræftelsesmail.':'You requested a verification email.';
  }
}
