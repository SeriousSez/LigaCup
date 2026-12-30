"""Build a credential-free release and verify its contents before either deployment."""
import argparse
import base64
import hashlib
import json
import re
import shutil
import stat
import struct
import subprocess
import zipfile
from xml.etree import ElementTree as ET
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PARTS = ("api", "web", "db")
RELEASE = re.compile(r"[0-9a-f]{40}-[0-9]+-[0-9]+")
MIN_RUNTIME = (10, 0, 16)


class ReleaseError(ValueError):
    """A fixed diagnostic safe for a deployment log."""


def require(condition, message):
    if not condition:
        raise ReleaseError(message)


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def safe_name(name):
    parts = name.split("/")
    return all(re.fullmatch(r"[a-zA-Z0-9_@+-][a-zA-Z0-9_.@+~-]*", p) and not p.endswith(".")
               and not re.fullmatch(r"(?i)(con|nul|prn|aux|com[1-9]|lpt[1-9])(\..*)?", p) for p in parts)


def artifact_name(part, name):
    require(safe_name(name), "Invalid artifact member")
    pieces = name.lower().split("/")
    require(pieces[-1] not in ("ligacup-mail.config", "ligacup-stripe.config"), "Private configuration in artifact")
    require(not set(pieces).intersection({"uploads", "logs", "app_data", "node_modules", "private-media", "staging", "staging.api"})
            and not pieces[-1].endswith((".db", ".db-shm", ".db-wal", ".sql", ".env", ".pem", ".pfx", ".key", ".cnf", ".mp4", ".m4v", ".webm", ".mov", ".ogv"))
            and not (pieces[-1].startswith("appsettings.") and pieces[-1] != "appsettings.json")
            and pieces[-1] not in {"hero.jpg", "june.jpg", "august.jpg"}
            and pieces[-1] not in {"maps.local.json", "runtime-config.json", "app_offline.htm", "release-readonly.flag", "ligacup-target.txt", "ligacup-files.json", "ligacup-deployment.config", "ligacup-operation.config", "ligacup-maintenance.aspx"},
            "Private or environment-specific file in artifact")
    if pieces[-1].endswith((".png", ".jpg", ".jpeg", ".gif", ".webp", ".avif", ".heic", ".bmp")):
        require(part == "web" and name in {"assets/liga-cup-logo.png", "assets/parking.png"},
                "Unreviewed raster asset in release")
    if part == "web":
        # Angular 22 also emits lazy JS chunks with eight URL-safe base64 characters.
        angular_chunk = re.fullmatch(r"chunk-[a-z0-9_-]{8}\.js", pieces[0])
        allowed_root = angular_chunk or pieces[0] in {"index.html", "web.config", "favicon.ico", "release-id.txt"} or re.fullmatch(
            r"(?:chunk|main|styles|polyfills|scripts)-[a-z0-9]+\.(?:js|css)", pieces[0])
        require((len(pieces) == 1 and allowed_root) or (len(pieces) > 1 and pieces[0] in {"assets", "media"}),
                "Unexpected frontend path")


def check_runtime(api):
    settings = json.loads((api / "appsettings.json").read_text(encoding="utf-8-sig"))
    require(set(settings) <= {"Jwt", "Cors", "Logging", "AllowedHosts"} and not settings["Jwt"].get("Key")
            and set(settings["Jwt"]) <= {"Key", "Issuer", "Audience", "ExpiryMinutes", "RefreshExpiryDays"},
            "Published base settings contain environment-specific configuration")
    require(not list(ET.parse(api / "web.config").iter("environmentVariable")), "Preconfigured IIS environment in release")
    exe = (api / "LigaCup.API.exe").read_bytes()
    pe = struct.unpack_from("<I", exe, 60)[0]
    require(exe[:2] == b"MZ" and exe[pe:pe+4] == b"PE\0\0" and struct.unpack_from("<H", exe, pe+4)[0] == 0x14c,
            "API apphost must be win-x86")
    cfg = json.loads((api / "LigaCup.API.runtimeconfig.json").read_text())["runtimeOptions"]
    frameworks = {f["name"]: f["version"] for f in cfg["includedFrameworks"]}
    deps = json.loads((api / "LigaCup.API.deps.json").read_text())
    require(deps["runtimeTarget"]["name"].endswith("/win-x86"), "Wrong runtime identifier")
    for framework in ("Microsoft.NETCore.App", "Microsoft.AspNetCore.App"):
        version = frameworks[framework]
        require(re.fullmatch(r"10\.0\.\d+", version) and tuple(map(int, version.split("."))) >= MIN_RUNTIME,
                "Unpatched self-contained runtime")
        require(f"runtimepack.{framework}.Runtime.win-x86/{version}" in deps["libraries"], "Missing runtime pack")
    require((api / "coreclr.dll").is_file() and (api / "System.Private.CoreLib.dll").is_file(), "Missing runtime binaries")
    return frameworks


def embed_crest(html, path):
    source = 'src="assets/liga-cup-logo.png"'
    require(html.count(source) == 1 and 'id="recovery"' in html, "Missing recovery branding")
    return html.replace(source, 'src="data:image/png;base64,' + base64.b64encode(path.read_bytes()).decode() + '"')


def build(out, release, mode="full"):
    require(RELEASE.fullmatch(release), "Invalid release ID")
    out.mkdir(parents=True, exist_ok=False)
    work = out.parent / ("build-" + release)
    work.mkdir()
    api, web, db = (work / p for p in PARTS)
    def run(*cmd):
        subprocess.run(cmd, check=True, cwd=ROOT)
    from planner import MODES, fingerprint, inputs
    require(mode in MODES and mode != "none", "Unexpected package mode")
    contract = fingerprint(inputs(release[:40]))
    selected = MODES[mode]
    run("dotnet", "publish", "LigaCup.ReleaseDb", "-c", "Release", "--no-self-contained", "-p:UseAppHost=false", "-o", str(db))
    if "web" in selected:
        shutil.copytree(ROOT / "ligacup-web/dist/ligacup-web/browser", web)
        shutil.copyfile(ROOT / "ligacup-web/src/web.config", web / "web.config")
        (web / "release-id.txt").write_text(release)
        index = web / "index.html"
        html = index.read_text(encoding="utf-8")
        # Only the recovery reader may mention the contract before packaging.
        require(html.count("<head>") == 1 and "ligacup-contract" not in html.replace("meta('ligacup-contract')", ""),
                "Invalid Angular entrypoint")
        html = embed_crest(html, web / "assets/liga-cup-logo.png")
        html = html.replace("__LIGACUP_WEB_RELEASE__", release)
        index.write_text(html.replace("<head>", f'<head><meta name="ligacup-contract" content="{contract}">'), encoding="utf-8")
    runtime = None
    if "api" in selected:
        run("dotnet", "publish", "LigaCup.API", "-c", "Release", "-r", "win-x86", "--self-contained", "true",
            "-p:TargetLatestRuntimePatch=true", "-p:LigaCupRelease=" + release, "-p:LigaCupContract=" + contract, "-o", str(api))
        (api / "release-id.txt").write_text(release)
        runtime = check_runtime(api)
        cache = subprocess.check_output(["dotnet", "nuget", "locals", "global-packages", "--list"], text=True).strip().split(": ", 1)[1]
        pack = Path(cache) / "microsoft.netcore.app.runtime.win-x86" / runtime["Microsoft.NETCore.App"] / "runtimes/win-x86/native/coreclr.dll"
        require(digest(pack) == digest(api / "coreclr.dll"), "Published coreclr differs from restored pack")
        kestrel = "Microsoft.AspNetCore.Server.Kestrel.Core.dll"
        aspnet = Path(cache) / "microsoft.aspnetcore.app.runtime.win-x86" / runtime["Microsoft.AspNetCore.App"]
        require(digest(aspnet / "runtimes/win-x86/lib/net10.0" / kestrel) == digest(api / kestrel),
                "Published Kestrel differs from restored ASP.NET runtime pack")
    migrations = json.loads(subprocess.check_output(["dotnet", str(db / "LigaCup.ReleaseDb.dll"), "manifest"]))
    archives = {}
    for part in (*selected, "db"):
        path = out / (part + ".zip")
        with zipfile.ZipFile(path, "x", zipfile.ZIP_DEFLATED, compresslevel=5) as archive:
            for file in sorted((work / part).rglob("*")):
                if file.is_file():
                    name = file.relative_to(work / part).as_posix()
                    artifact_name(part, name)
                    archive.write(file, name)
        archives[part] = digest(path)
    manifest = dict(release=release, commit=release[:40], built=datetime.now(timezone.utc).isoformat(),
                    mode=mode, contract=contract, runtime=runtime, migrations=migrations, archives=archives)
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    print(digest(out / "manifest.json"))


def verify(bundle, expected, commit, dest, mode=None):
    require(re.fullmatch("[0-9a-f]{64}", expected) and digest(bundle / "manifest.json") == expected, "Manifest digest mismatch")
    manifest = json.loads((bundle / "manifest.json").read_text())
    require(RELEASE.fullmatch(manifest["release"]) and manifest["commit"] == commit == manifest["release"][:40],
            "Unexpected release commit")
    from planner import MODES
    if mode is None:
        mode = "coordinated" if manifest["mode"] == "coordinated" else "full"
    require(mode in MODES and mode != "none" and manifest["mode"] == mode and
            re.fullmatch("[0-9a-f]{64}", manifest["contract"]), "Incorrect component selection")
    selected = MODES[mode]
    require(set(manifest["archives"]) == {*selected, "db"} and manifest["migrations"], "Incomplete manifest")
    dest.mkdir(parents=True, exist_ok=False)
    for part in (*selected, "db"):
        path = bundle / (part + ".zip")
        require(digest(path) == manifest["archives"][part], "Archive digest mismatch")
        with zipfile.ZipFile(path) as archive:
            names = set()
            for item in archive.infolist():
                artifact_name(part, item.filename)
                require(not stat.S_ISLNK(item.external_attr >> 16) and item.filename.casefold() not in names,
                        "Ambiguous archive member")
                names.add(item.filename.casefold())
                archive.extract(item, dest / part)
    if "api" in selected:
        require(check_runtime(dest / "api") == manifest["runtime"], "Manifest runtime mismatch")
    if "web" in selected:
        require(f'<meta name="ligacup-contract" content="{manifest["contract"]}">' in
                (dest / "web/index.html").read_text(encoding="utf-8"), "Browser contract mismatch")
    for part in selected:
        require((dest / part / "release-id.txt").read_text() == manifest["release"], "Embedded release mismatch")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("out", type=Path)
    parser.add_argument("release")
    parser.add_argument("--mode", default="full")
    args = parser.parse_args()
    build(args.out.resolve(), args.release, args.mode)
