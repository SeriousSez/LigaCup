"""One temporary gated file per staging API interruption. No IIS policy changes."""
import secrets
import urllib.parse
import uuid
from pathlib import Path

import deploy
from bundle import ROOT, ReleaseError, embed_crest, require
from installed import LOCK, sha

PAGE = "ligacup-maintenance.aspx"


def standalone(release):
    # Use the same entry markup before Angular injects a single script, style or preload.
    src = ROOT / "ligacup-web/src"
    html = (src / "index.html").read_text(encoding="utf-8")
    html = embed_crest(html, src / "app/assets/liga-cup-logo.png")
    html = html.replace('__LIGACUP_WEB_RELEASE__', release).replace('<app-root></app-root>', '')
    html = html.replace('<link rel="icon" type="image/png" href="assets/liga-cup-logo.png">',
                        '<meta name="robots" content="noindex,nofollow">')
    require('<script src' not in html and '<link ' not in html and 'src="assets/' not in html,
            "Holding page must be self-contained")
    return html.encode()


def marker(release):
    header = Path(__file__).with_name(PAGE).read_text(encoding="utf-8-sig")
    return header.encode("utf-8-sig") + standalone(release)


class ResponseError(ReleaseError):
    """Only the fixed message goes to the public log."""

    def __init__(self, message, route, method, status, failures):
        super().__init__(message)
        self.detail = dict(route=route, method=method, status=status, failures=failures)


def fresh_path():
    # IIS can reuse a previous IsFile result across marker creation or removal,
    # even with Cache-Control: no-store. Never prime the bare URL while idle.
    return "/" + PAGE + "?probe=" + secrets.token_hex(16)


def login_redirect(target, headers):
    origin = "https://" + target.host
    try:
        location = urllib.parse.urljoin(origin, headers.get("Location", ""))
    except ValueError:
        return False
    return location.split("?")[0] == origin + "/staging-login.aspx"


def signals(headers, active):
    failures = []
    for name, value in (("Cache-Control", "no-store"), ("X-Robots-Tag", "noindex")):
        if value not in [item.strip().lower() for item in headers.get(name, "").split(",")]:
            failures.append(name + (" missing" if name not in headers else " lacks " + value))
    if headers.get("Content-Type", "").split(";")[0].strip().lower() != "text/html":
        failures.append("Content-Type missing or not HTML")
    if active:
        for name, value in (("Retry-After", "30"), ("X-LigaCup-Maintenance", "planned")):
            if headers.get(name) != value:
                failures.append(name + (" missing" if name not in headers else " incorrect"))
    elif "X-LigaCup-Maintenance" in headers:
        failures.append("unexpected maintenance signal")
    return failures


def probe(target, gate, release, prior=None):
    expected = standalone(release).strip()
    # Even unrelated idle traffic can pin the bare URL to index.html. Use
    # independent, single-probe URLs for the release check and the browser's
    # UUID format. Both must pass. Never retry a failed response on a new URL.
    browser_path = "/" + PAGE + "?probe=" + str(uuid.uuid4())
    for route, path in (("release", fresh_path()), ("browser", browser_path)):
        for method in ("GET", "HEAD"):
            code, _, headers = deploy.get(target.host, path, method=method)
            if code != 302 or not login_redirect(target, headers):
                raise ResponseError("Holding page is not protected", route, method, code,
                                    ["anonymous status" if code != 302 else "wrong login redirect"])
            code, body, headers = deploy.get(target.host, path, gate, method=method)
            failures = signals(headers, active=True)
            if code != 503:
                failures.append("login redirect" if 300 <= code < 400 and login_redirect(target, headers)
                                else "unexpected status")
            if method == "GET" and body.strip() != expected:
                failures.append("previous index" if body == prior else "standalone HTML mismatch")
            if method == "HEAD" and body:
                failures.append("unexpected HEAD body")
            if failures:
                raise ResponseError("Gated maintenance response changed", route, method, code, failures)


def check_idle(target, gate):
    code, _, headers = deploy.get(target.host, fresh_path(), gate, method="HEAD")
    failures = signals(headers, active=False)
    if code != 200:
        failures.append("unexpected idle status")
    if failures:
        raise ResponseError("Unexpected staging maintenance fallback", "idle", "HEAD", code, failures)


def verify(web, lock, release):
    require(web.read(LOCK) == lock and web.read(PAGE) == marker(release), "Lost visitor maintenance marker")


def begin(web, lock, release, target, gate, bridge, prior):
    require(web.read(LOCK) == lock and web.kind(PAGE) is None, "Conflicting visitor maintenance operation")
    web.put(PAGE, marker(release))
    verify(web, lock, release)
    probe(target, gate, release, prior)
    if bridge:
        # First transition only. Pre-POLISH1 browsers cannot recognize the new marker.
        web.put("index.html", bridge, sha(prior))
        require(web.read("index.html") == bridge, "Holding entrypoint mismatch")


def finish(web, lock, release):
    verify(web, lock, release)
    web.remote.remove(web.path(PAGE))
    require(web.kind(PAGE) is None, "Visitor maintenance marker remains")
