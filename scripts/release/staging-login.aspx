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
const path = new URLSearchParams(location.search).get('ReturnUrl');
const action = path === "/match-day/invitation" && /^#[A-F0-9]{64}\.(da|en)$/.test(location.hash)
    ? path + location.hash
    : (/^\/account\/(verify|reset|confirm-email)$/.test(path) || path === "/registration/place-offer") && /^#[A-F0-9]{64}(?:\.(da|en))?$/.test(location.hash)
    ? path + location.hash : /^\/t\/[1-9][0-9]{0,9}$/.test(path) ? path
    : /^\/payment\/[a-f0-9]{32}\/(return|cancel)$/.test(path) ? path : null;
if (location.hash) history.replaceState(null, '', location.pathname);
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
        if (!action) return form.submit();
        const login = await fetch('/staging-login.aspx', {
            method: 'POST', credentials: 'same-origin',
            body: new URLSearchParams(new FormData(form))
        });
        if (!login.ok || !login.redirected || login.url !== location.origin + '/') throw new Error();
        location.replace(action);
    } catch {
        form.querySelector('[role=alert]').textContent = 'Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.';
        button.disabled = false;
    }
});
</script></body></html>
