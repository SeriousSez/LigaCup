"""One temporary gated file per staging API interruption. No IIS policy changes."""
import urllib.parse
from pathlib import Path

import deploy
from bundle import ROOT, embed_crest, require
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


def probe(target, gate, release):
    code, _, headers = deploy.get(target.host, "/" + PAGE)
    location = urllib.parse.urljoin("https://" + target.host, headers.get("Location", ""))
    require(code == 302 and location.split("?")[0] == "https://" + target.host + "/staging-login.aspx",
            "Holding page is not protected")
    code, body, headers = deploy.get(target.host, "/" + PAGE, gate)
    require(code == 503 and headers.get("Retry-After") == "30" and headers.get("X-LigaCup-Maintenance") == "planned"
            and "no-store" in headers.get("Cache-Control", "") and "noindex" in headers.get("X-Robots-Tag", "")
            and body.strip() == standalone(release).strip(), "Gated maintenance response changed")
    code, _, headers = deploy.get(target.host, "/" + PAGE, gate, method="HEAD")
    require(code == 503 and headers.get("X-LigaCup-Maintenance") == "planned" and
            "no-store" in headers.get("Cache-Control", ""), "Missing browser maintenance signal")


def check_idle(target, gate):
    # Validate the actual rewrite used by the browser before any visitor-facing change.
    code, _, headers = deploy.get(target.host, "/" + PAGE, gate, method="HEAD")
    require(code == 200 and headers.get("Content-Type", "").startswith("text/html")
            and "no-store" in headers.get("Cache-Control", "") and not headers.get("X-LigaCup-Maintenance"),
            "Unexpected staging maintenance fallback")


def verify(web, lock, release):
    require(web.read(LOCK) == lock and web.read(PAGE) == marker(release), "Lost visitor maintenance marker")


def begin(web, lock, release, target, gate, bridge, prior):
    require(web.read(LOCK) == lock and web.kind(PAGE) is None, "Conflicting visitor maintenance operation")
    web.put(PAGE, marker(release))
    verify(web, lock, release)
    probe(target, gate, release)
    if bridge:
        # First transition only. Pre-POLISH1 browsers cannot recognize the new marker.
        web.put("index.html", bridge, sha(prior))
        require(web.read("index.html") == bridge, "Holding entrypoint mismatch")


def finish(web, lock, release):
    verify(web, lock, release)
    web.remote.remove(web.path(PAGE))
    require(web.kind(PAGE) is None, "Visitor maintenance marker remains")
