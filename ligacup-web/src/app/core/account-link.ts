// Strip account secrets before Angular routing or runtime configuration requests.
// The old fragment format is valid until the last pre-upgrade proof expires.
export function accountLink(path:string, hash:string) {
  const match = /^#([A-F0-9]{64})(?:\.(da|en))?$/.exec(hash);
  if (!/^\/account\/(verify|reset|confirm-email)$/.test(path) || !match) return null;
  return { path, token:match[1], language:match[2] as 'en'|'da'|undefined };
}

let pending:ReturnType<typeof accountLink> = null;

let invitation:RegExpExecArray|null = null;
export function takeInvitation() {
  const match=invitation;
  invitation=null;
  return match ? {token:match[1], language:match[2] as 'en'|'da'} : null;
}

export function readAccountLink() {
  if (location.pathname === '/match-day/invitation') {
    invitation = /^#([A-F0-9]{64})\.(da|en)$/.exec(location.hash);
    history.replaceState(history.state,'',location.pathname);
    return;
  }
  if (!location.hash || !/^\/account\/(verify|reset|confirm-email)$/.test(location.pathname)) return;
  pending = accountLink(location.pathname, location.hash);
  history.replaceState(history.state,'',location.pathname);
}

export function takeAccountLink(action:string) {
  const value = pending;
  pending = null;
  return value?.path === '/account/'+action ? value : null;
}

export function stagingLogin() {
  if (invitation && location.pathname === '/match-day/invitation')
    return '/staging-login.aspx?ReturnUrl=' + encodeURIComponent(location.pathname) + invitation[0];
  if (typeof location !== 'undefined' && /^\/t\/[1-9][0-9]{0,9}$/.test(location.pathname))
    return '/staging-login.aspx?ReturnUrl=' + encodeURIComponent(location.pathname);
  if (typeof location !== 'undefined' && /^\/payment\/[a-f0-9]{32}\/(return|cancel)$/.test(location.pathname))
    return '/staging-login.aspx?ReturnUrl=' + encodeURIComponent(location.pathname);
  return '/staging-login.aspx' + (pending
    ? '?ReturnUrl='+encodeURIComponent(pending.path)+'#'+pending.token+(pending.language ? '.'+pending.language : '')
    : '');
}
