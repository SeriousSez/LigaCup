// Fragments are removed before runtime configuration, analytics or Angular navigation.
let proof: {reference:string; token:string} | null = null;
export function readCheckoutLink() {
  if (location.pathname !== '/checkout/recover' || !location.hash) return;
  const match = /^#(LC-[A-Z2-9]{4}-[A-Z2-9]{4})\.([A-F0-9]{64})$/.exec(location.hash);
  history.replaceState(history.state, '', location.pathname);
  if (match) proof = { reference:match[1], token:match[2] };
}
export function takeCheckoutLink() {
  const saved = proof;
  proof = null;
  return saved;
}
const current = new Map<string,string>();
export function rememberGuest(reference:string, access:string) {
  current.set(reference,access);
  try { sessionStorage.setItem('ligacup.guest.'+reference,access); } catch { /* Memory covers this navigation. */ }
}
export function guestAccess(reference:string) {
  try { return sessionStorage.getItem('ligacup.guest.'+reference) ?? current.get(reference) ?? ''; }
  catch { return current.get(reference) ?? ''; }
}
