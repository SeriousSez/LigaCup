<%@ Page Language="C#" ResponseEncoding="utf-8" EnableViewState="false" EnableSessionState="false" %>
<%@ Import Namespace="System.Configuration" %>
<%@ Import Namespace="System.Security.Cryptography" %>
<%@ Import Namespace="System.Web.Security" %>
<script runat="server">
protected void Page_Load(object sender, EventArgs e)
{
    Request.ContentEncoding = System.Text.Encoding.UTF8;
    Response.Cache.SetCacheability(HttpCacheability.NoCache);
    Response.Cache.SetNoStore();
    if (Request.HttpMethod != "POST") return;
    if (Request.Headers["Origin"] == "https://staging.ligacupfodbold.dk" && Request.ContentLength <= 1024)
    {
        using (var sha = SHA256.Create())
        {
            var input = System.Text.Encoding.UTF8.GetBytes(Request.Form["password"] ?? "");
            var digest = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
            if (String.Equals(digest, ConfigurationManager.AppSettings["TesterPasswordHash"], StringComparison.OrdinalIgnoreCase))
            {
                FormsAuthentication.SetAuthCookie("tester", false);
                Response.Redirect("/", false);
                return;
            }
        }
    }
    Response.StatusCode = 403;
    Response.TrySkipIisCustomErrors = true;
}
</script>
<!doctype html>
<html lang="da"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="robots" content="noindex,nofollow"><title>LIGA CUP staging</title>
<style>body{font:1.1rem system-ui;max-width:24rem;margin:10vh auto;padding:1rem}input,button{box-sizing:border-box;font:inherit;width:100%;margin:.5rem 0;padding:.6rem}</style>
</head><body>
<h1>LIGA CUP staging</h1>
<form accept-charset="UTF-8" method="post" action="/staging-login.aspx">
<label for="password">Adgangskode til staging</label>
<input id="password" name="password" type="password" required autocomplete="current-password">
<button>Åbn staging</button><p role="alert"></p>
</form>
<script>
const form = document.querySelector('form');
// IIS redirects the path to ReturnUrl. The browser carries the fragment, never the server.
function destination() {
    // A gate challenge during startup carries the entire return path in memory/fragment only.
    let raw = new URLSearchParams(location.search).get('ReturnUrl');
    if (!raw && location.hash.startsWith('#resume=')) {
        try { raw = decodeURIComponent(location.hash.slice(8)); } catch { return null; }
    } else if (raw) {
        if (/^\/t\/[1-9]\d{0,9}$/.test(raw)) return raw;
        if (location.hash && !/^\/(?:account\/(?:verify|reset|confirm-email)|match-day\/invitation|registration\/place-offer|checkout\/recover)$/.test(raw)) return null;
        raw += location.hash;
    }
    if (!raw || !/^\/(?!\/)/.test(raw) || /[\\\s]/.test(raw) || raw.length > 4096) return null;
    const url = new URL(raw, location.origin);
    if (url.origin !== location.origin || url.pathname + url.search + url.hash !== raw) return null;
    const route = url.pathname;
    if (route === '/match-day/invitation')
        return /^#[A-F0-9]{64}\.(da|en)$/.test(url.hash) ? route + url.hash : null;
    if (/^\/account\/(verify|reset|confirm-email)$/.test(route) || route === '/registration/place-offer')
        return /^#[A-F0-9]{64}(?:\.(da|en))?$/.test(url.hash) ? route + url.hash : null;
    if (route === '/checkout/recover')
        return /^#LC-[A-Z2-9]{4}-[A-Z2-9]{4}\.[A-F0-9]{64}$/.test(url.hash) ? route + url.hash : null;
    if (/^\/payment\/[a-f0-9]{32}\/(return|cancel)$/.test(route)) return route;
    if ([...url.searchParams.keys()].some(key => /token|secret|proof|credential|password|access/i.test(key))) return null;
    // Restrict ordinary returns to application routes, excluding files and encoded separators.
    return /^\/(?:[a-z0-9-]+(?:\/(?:matches\/\d+|registration))?|admin(?:\/[a-z0-9-]+)*|match-day\/matches|staevner\/oversigt|t\/[1-9]\d{0,9}|checkout\/LC-[A-Z2-9]{4}-[A-Z2-9]{4})?$/i.test(route)
        ? raw : null;
}
const resume = destination();
if (location.hash || location.search) history.replaceState(null, '', location.pathname);
form.addEventListener('submit', async event => {
    event.preventDefault();
    const button = form.querySelector('button');
    button.disabled = true;
    try {
        const response = await fetch('https://staging.api.ligacupfodbold.dk/staging-access', {
            method: 'POST', credentials: 'include', redirect: 'error',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: new URLSearchParams(new FormData(form))
        });
        if (response.status !== 204) throw new Error();
        if (!resume) return form.submit();
        const login = await fetch('/staging-login.aspx', {
            method: 'POST', credentials: 'same-origin',
            body: new URLSearchParams(new FormData(form))
        });
        if (!login.ok || !login.redirected || login.url !== location.origin + '/') throw new Error();
        location.replace(resume);
    } catch {
        form.querySelector('[role=alert]').textContent = 'Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.';
        button.disabled = false;
    }
});
</script></body></html>
