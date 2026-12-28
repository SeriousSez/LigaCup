"""Classify complete Git trees, independently of event history and rename detection."""
import hashlib
import json
import re
import subprocess
from functools import lru_cache

from bundle import RELEASE, ROOT, require

PARTS = ("api", "web")
BOTH = frozenset(PARTS)
MODES = {"full": PARTS, "coordinated": PARTS, "frontend": ("web",), "backend": ("api",), "none": ()}
WEB = "ligacup-web/"
CORE = WEB + "src/app/core/"
CREST = WEB + "src/app/assets/liga-cup-logo.png"
SHARED = (
    "LigaCup.API/Notifications/", CREST,
    "LigaCup.API/Payments/", "LigaCup.ApplicationService/Payments/",
    "LigaCup.ApplicationService/Contracts/", "LigaCup.ApplicationService/Mapping/",
    "LigaCup.ApplicationService/Services/ParticipationPricing.", "LigaCup.ApplicationService/Services/RequestValidation.",
    "LigaCup.ApplicationService/Services/ILiveUpdateBroadcaster.", "LigaCup.ApplicationService/Security/NewPasswordPolicy.",
    "LigaCup.ApplicationService/Security/AuthService.", "LigaCup.API/Endpoints/", "LigaCup.API/Hubs/",
    "LigaCup.API/Program.", "LigaCup.API/Staging", "LigaCup.API/AccountDelivery.", "LigaCup.API/RegistrationLaunch.",
    "LigaCup.API/AuthorizationPolicies.", "LigaCup.Domain/Entities/", "LigaCup.Domain/Enums/",
    WEB + "src/environments/", WEB + "src/app/app.config.", WEB + "src/app/generated/",
    WEB + "src/app/pages/tournament/registration.", WEB + "src/app/pages/tournament/registration-fees.",
    WEB + "src/app/pages/account/", WEB + "src/app/pages/home/directory.",
)
# Shared includes *both* resources embedded by LigaCup.API.csproj. New core clients
# and catalogues default to shared. Presentation translations are web inputs.
def classify(path, direct_client=False):
    if (path.startswith(("docs/", "artifacts/", ".code-assistant/", "LigaCup.Domain.Tests/",
                         "ligacup-web/tests/", "ligacup-web/scripts/", "ligacup-web/.vscode/"))
            or path in (".gitignore", "compose.mysql.yml", ".github/copilot-instructions.md")
            or path.startswith("scripts/release/test_") or path in ("README.md", WEB + "README.md")):
        return "ignore"
    if path.startswith(SHARED) or (path.startswith(CORE) and not path.startswith(CORE + "i18n/")) or direct_client:
        return "contract"
    if path.startswith((WEB + "src/web.config", ".github/", "scripts/release/")):
        return "full"
    if path.startswith(WEB):
        return "web"
    if path.startswith(("LigaCup.Infrastructure/", "LigaCup.ReleaseDb/")):
        return "database"
    if path.startswith(("LigaCup.API/", "LigaCup.Domain/", "LigaCup.ApplicationService/")) or path in (
            "global.json", "Directory.Build.props", "Directory.Packages.props", "LigaCup.slnx"):
        return "api"
    if path.startswith(("LigaCup.Migration/", "scripts/review-", "scripts/prepare-review-")) or (
            path.startswith("scripts/") and path.endswith((".ps1", "-test-grants.sql"))):
        return "ignore"  # retired importer, local test/review scripts
    return "full"  # unknown build or operational input


def sha(data):
    return hashlib.sha256(data).hexdigest()


def canonical(obj):
    return json.dumps(obj, sort_keys=True, separators=(",", ":")).encode()


@lru_cache(maxsize=6)
def inputs(commit):
    require(re.fullmatch("[a-f0-9]{40}", commit), "Invalid installed commit")
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=ROOT, stderr=subprocess.DEVNULL)
    require(git("rev-parse", "--verify", commit + "^{commit}").decode().strip() == commit, "Unknown commit")
    # Include transport code even if a page bypasses the common Angular services.
    search = subprocess.run(["git", "grep", "-lzE", r"HttpClient|apiBaseUrl|/api/|/hubs/|fetch\(|HubConnection",
                             commit, "--", "ligacup-web/src/*.ts"], cwd=ROOT, capture_output=True)
    require(search.returncode == 0, "Could not identify browser API inputs")
    direct = {s.split(":", 1)[1] for s in search.stdout.decode().split("\0") if s}
    tree = {}
    for entry in git("ls-tree", "-rz", commit).decode().split("\0"):
        if entry:
            value, path = entry.split("\t", 1)
            kind = classify(path, path in direct)
            # Reproduce the installed fingerprint using that revision's resource
            # bindings. Before TransactionalMail the crest belonged only to Angular.
            if path == CREST and CREST.encode() not in git("show", commit + ":LigaCup.API/LigaCup.API.csproj"):
                kind = "web"
            if kind != "ignore":
                tree[path] = (kind, value)
    return tree


def fingerprint(tree):
    return sha(canonical({path: value for path, (kind, value) in tree.items() if kind == "contract"}))


def compatible(components, contract):
    return bool(re.fullmatch("[a-f0-9]{64}", contract or "") and set(components) == BOTH and
                all(x.get("contract") == contract for x in components.values()))


def calculate(candidate, installed, pending, force=False, maps_changed=False, pump_changed=False):
    current = inputs(candidate)
    contract = fingerprint(current)
    require(set(installed) == BOTH, "Missing component")
    reasons = {p: [] for p in PARTS}
    full = force
    for part in PARTS:
        record = installed[part]
        require(RELEASE.fullmatch(record["release"]), "Bad installed release")
        previous = inputs(record["release"][:40])
        require(fingerprint(previous) == record["contract"], "Unverified installed contract")
        changed = sorted(k for k in current.keys() | previous.keys() if current.get(k) != previous.get(k))
        for name in changed:
            kinds = {t[name][0] for t in (previous, current) if name in t}
            if "full" in kinds:
                full = True
            if kinds & {"full", "contract", part} or part == "api" and "database" in kinds:
                reasons[part].append(name)
    require(compatible(installed, installed["api"]["contract"]), "Incompatible installed components")
    if pending:
        reasons["api"].append("pending reviewed migration")
    if maps_changed:
        reasons["web"].append("browser configuration changed")
    if pump_changed:
        reasons["api"].append("notification polling configuration changed")
    if force:
        for part in PARTS:
            reasons[part].append("protected full deployment")
    mode = "full" if full else "coordinated" if all(reasons.values()) else (
        "backend" if reasons["api"] else "frontend" if reasons["web"] else "none")
    proposed = {p: {"contract": contract} if p in MODES[mode] else installed[p] for p in PARTS}
    require(compatible(proposed, contract), "Candidate and retained component are incompatible")
    return dict(candidate=candidate, mode=mode, reasons=reasons, contract=contract, pending=pending)
