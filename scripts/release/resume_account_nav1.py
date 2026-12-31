"""One-off forward recovery. Only the interrupted staging operation can be completed."""
import base64
import ftplib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import traceback
import zlib
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from datetime import datetime, timezone
from functools import lru_cache
from pathlib import Path

import bundle
import deploy
import installed
import maintenance
import planner
import registration_rehearsal as rr
import rollout
from bundle import ReleaseError, digest, require
from installed import LOCK, PARTS, RECEIPT, RECORD, canonical, sha
from transport import Directory, Remote, Target

CANDIDATE = "1254b29b7050445572a4f75e7b989bacffbf7453"
RUN = "53023357055"
RELEASE = CANDIDATE + "-" + RUN + "-1"
PLAN = "26e46e75a9832ab234ac90eece43b5f1be18fc8fccb788bc7461e06b0ddb18d6"
MANIFEST = "81ff99ac607361b2fbd2f191f33ef0043faacf4861724c4495fd17da93158930"
BACKUP = "f166f249a2a3498124097c350587110436ea7a6862774bd684ffd2e996b6726f"
DUMP = "c0ad43892b1c086e0bd0f1e0cffb58f445e52efca17695823542effaf45ec7a0"
# Canonical receipt independently verified from the encrypted archive on disconnected MySQL.
PROOF = "0f3c4c65135995d54a8da36cfc698e2d81fe1310e83e6b8ca264526c5311abee"
OPERATION = canonical(dict(plan=PLAN, run=RUN, attempt="1"))
MARKER = deploy.marker(RELEASE)
TARGET = Target("Staging")
MAIL = rollout.MAIL_FILE


class Reader(Remote):
    """Retry only idempotent FTPS reads, on a fresh TLS connection, never a write."""
    def __init__(self, env):
        self.env = env
        super().__init__(env)

    def retry(self, read, path):
        for attempt in range(3):
            try:
                return read(path)
            except (ReleaseError, *ftplib.all_errors) as exc:
                cause = exc.__context__ if isinstance(exc, ReleaseError) else exc
                if attempt == 2 or not isinstance(cause, (OSError, EOFError, ftplib.error_temp)):
                    raise
                self.close()
                time.sleep(2 + attempt)
                super().__init__(self.env)

    def entries(self, path):
        return self.retry(super().entries, path)

    def read(self, path, output):
        def fetch(name):
            buf = io.BytesIO()
            Remote.read(self, name, buf)
            return buf.getvalue()
        output.write(self.retry(fetch, path))


def checked_pair(dirs, plan, offline=True):
    web, api = dirs["web"], dirs["api"]
    maintenance.verify(web, OPERATION, RELEASE)
    require(sha(web.read(RECEIPT)) == plan["receipt"], "Prior receipt changed")
    require(api.read("release-readonly.flag") == MARKER, "Write freeze changed")
    if offline:
        require(api.read("app_offline.htm") == MARKER, "Offline owner changed")
    else:
        require(api.kind("app_offline.htm") is None, "API still offline")


@contextmanager
def pair(env, plan, offline=True):
    r = Reader(env)
    try:
        dirs = {p: Directory(r, TARGET, p) for p in PARTS}
        checked_pair(dirs, plan, offline)
        yield dirs
    finally:
        r.close()


def frozen_receipt(dirs, env, plan, manifest, tree):
    with tempfile.TemporaryDirectory() as temp:
        cnf = Path(temp) / "mysql.cnf"
        db = deploy.db_command("plan", dict(env, MYSQL_OPTION_FILE=str(cnf)), TARGET, manifest, tree)
        require(db["database"] == TARGET.database and db["existing"] and db["applied"] == rr.HISTORY
                and not db["pending"] and not db.get("bootstrapOwnerId") and not db.get("bootstrapPlatformId"),
                "Expected unchanged staging database")
        doc = dict(environment="Staging", database=TARGET.database, release=RELEASE,
                   previous=rr.HISTORY, pending=[], baseline=plan, manifest=MANIFEST, mode="full",
                   verifiedDump=DUMP, business=rollout.businesses(cnf), quota=rollout.quota(dirs["api"])[0],
                   media=rollout.media(dirs["api"], Path(temp) / "snapshot"))
        require(sha(canonical(doc)) == PROOF, "Mismatch against verified frozen backup")
        return dict(doc, encryptedSha256=BACKUP)


def originals(binding, plan):
    previous = {}
    for part in PARTS:
        raw = zlib.decompress(base64.b64decode(binding[part], validate=True))
        meta = plan["previous"][part]
        require(sha(raw) == meta["inventory"], "Wrong previous file inventory")
        info = json.loads(raw)
        require(info["target"] == TARGET.marker(part) and info["release"] == meta["release"],
                "Wrong previous component")
        previous[part] = info["files"]
    return previous


def sealed_mail(env, tree, current, previous, prior_release):
    # Keep the protected configuration on the runner. Authenticate the existing
    # envelope, rebinding only an exact predecessor to the new release identity.
    path = tree / "api" / MAIL
    secret = {k: v for k, v in env.items() if k in {"JWT_KEY", "PATH", "HOME", "DOTNET_ROOT"}}
    source = prior_release if sha(current) == previous else RELEASE
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        (root / "current").write_bytes(current)
        shutil.copyfile("LigaCup.Infrastructure/Configuration/StagingMailSettings.cs", root / "Settings.cs")
        (root / "check.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
            '<Nullable>enable</Nullable><OutputType>Exe</OutputType></PropertyGroup></Project>')
        (root / "Program.cs").write_text("""
using LigaCup.Infrastructure.Configuration;
using System.Text.Json;
var key = Environment.GetEnvironmentVariable("JWT_KEY")!;
var current = File.ReadAllBytes("current");
var settings = StagingMailSettings.Open(current, key, args[1]);
if (settings.Mode != "StagingSmtp" || settings.ExternalOnly) return 1;
var result = args[1] == args[2] ? current : settings.Seal(key, args[2]);
var check = StagingMailSettings.Open(result, key, args[2]);
if (JsonSerializer.Serialize(check) != JsonSerializer.Serialize(settings)) return 1;
File.WriteAllBytes(args[0], result);
return 0;
""")
        subprocess.run(["dotnet", "run", "--", str(path.resolve()), source, RELEASE], cwd=temp,
                       env=secret, check=True, capture_output=True)


def admissible(part, name, actual, previous, desired, retained):
    deploy.allowed(part, name)
    if part == "web" and name.endswith((".js", ".css")):
        require(previous.get(name, desired) == desired == retained.get(name, desired), "Asset collision")
        if name in retained:
            require(actual == desired, "Retained browser asset changed")
    require(actual == desired or actual == previous.get(name), "Unknown or missing deployed bytes")
    if name == "web.config":
        require(actual == desired == previous[name], "IIS policy change prohibited")


def check_files(env, part, expected, old, plan, final=False):
    remote = Reader(env)
    try:
        # Metadata cache is scoped to one immutable pass and discarded before writing.
        remote.entries = lru_cache(maxsize=128)(remote.entries)
        site = Directory(remote, TARGET, part)
        result = {}
        for name, desired in expected.items():
            kind = site.kind(name)
            require(kind in (None, "file"), "Unsafe target")
            actual = sha(site.read(name)) if kind else None
            admissible(part, name, actual, old, desired, plan["retained"])
            if final:
                require(actual == desired, "Final file verification failed")
            result[name] = actual
        return result
    finally:
        remote.close()


def check_record(part, raw, expected, plan, mail_rolled_back=False):
    if sha(raw) == plan["previous"][part]["inventory"]:
        return
    info = json.loads(raw)
    require(set(info) == {"target","release","files"} and info["target"] == TARGET.marker(part)
            and info["release"] == RELEASE, "Unrecognized file inventory")
    # Sealed mail has a random nonce. A rollback can have restored the old envelope
    # before the candidate inventory was replaced. Both actual versions are checked separately.
    recorded = info["files"].copy()
    if part == "api" and mail_rolled_back:
        require(MAIL in recorded and len(recorded[MAIL]) == 64, "Missing sealed mail entry")
        recorded[MAIL] = expected[MAIL]
    require(recorded == expected, "Unexpected candidate inventory")


def scan(env, desired, old, plan, final=False):
    with ThreadPoolExecutor(max_workers=2) as pool:
        tasks = {p: pool.submit(check_files, env, p, desired[p], old[p], plan, final) for p in PARTS}
        return {p: task.result() for p, task in tasks.items()}


def resume(env, tree):
    binding = json.loads(env.pop("RESUME_BINDING"))
    require(env["GITHUB_REPOSITORY"] == "SeriousSez/LigaCup"
            and env["GITHUB_REF"] == "refs/heads/feature/ligacup-2.0"
            and env["GITHUB_EVENT_NAME"] == "workflow_dispatch"
            and env["PRODUCTION_ENABLED"] == "false" and env["STAGING_ENABLED"] == "true"
            and env["APPROVED_STAGING_COMMIT"] == CANDIDATE and env["GITHUB_SHA"] == binding["control"]
            and env["REQUESTED"] == RELEASE and env["GITHUB_RUN_ATTEMPT"] == "1", "Unexpected authorization")
    failure = json.loads(Path("incident/evidence.json").read_bytes())
    plan = failure["baseline"]
    require(failure["phase"] == "verifying" and failure["candidate"] == CANDIDATE and
            failure["smoke"] == "not certified" and sha(canonical(plan)) == PLAN and
            plan["candidate"] == CANDIDATE and plan["mode"] == "full" and not plan["pending"] and
            not plan["externalJobsOnly"] and plan["history"] == rr.HISTORY, "Wrong failure evidence")
    require(digest(Path("incident/recovery.age")) == BACKUP, "Wrong encrypted recovery material")
    manifest = bundle.verify(Path("candidate"), MANIFEST, CANDIDATE, tree, "full")
    require(manifest["release"] == RELEASE and manifest["contract"] == plan["contract"] and
            manifest["migrations"] == rr.HISTORY, "Unexpected package")
    deploy.validate(env, TARGET, manifest)
    deploy.overlays(tree, TARGET, env, RELEASE)
    old = originals(binding, plan)
    gate = env["STAGING_GATE_KEY"]
    print("Checking original lock, signed pair, markers, database, quotas and uploads", flush=True)
    with pair(env, plan) as dirs:
        prior = installed.decode(dirs["web"].read(RECEIPT), env)
        require(prior["components"] == plan["previous"] and prior["retained"] == plan["retained"]
                and prior["history"] == rr.HISTORY, "Signed predecessor changed")
        require(dirs["api"].entry(dirs["api"].root, "appsettings.Staging.json") is None, "Unexpected configuration")
        maintenance.probe(TARGET, gate, RELEASE)
        code, body, _ = deploy.get(TARGET.api, "/api/ready")
        require(code == 503 and MARKER in body, "Unexpected API maintenance response")
        proof = frozen_receipt(dirs, env, plan, manifest, tree)
        current_mail = dirs["api"].read(MAIL)
        sealed_mail(env, tree, current_mail, old["api"][MAIL], plan["previous"]["api"]["release"])
        records, desired = {}, {}
        for p in PARTS:
            config = dirs[p].read("web.config")
            require(sha(config) == old[p]["web.config"], "Configuration changed")
            deploy.keep_compilation_settings(tree, p, config)
            desired[p] = deploy.files(tree / p)
            require(set(old[p]) - set(desired[p]) == {n for n in old[p] if p == "web"
                    and n.endswith((".js",".css")) and n not in desired[p]}, "Unexpected retired file")
            records[p] = dirs[p].read(RECORD)
            check_record(p, records[p], desired[p], plan, sha(current_mail) == old["api"][MAIL])
    print("Checking mixed files against exactly two known versions", flush=True)
    observed = scan(env, desired, old, plan)
    components = {}
    for p in PARTS:
        with pair(env, plan) as dirs:
            site = dirs[p]
            require(site.read(RECORD) == records[p], "Inventory changed during verification")
            changes = [n for n in desired[p] if observed[p][n] != desired[p][n]]
            print("Verified", p, len(desired[p]), "files. Resuming", len(changes), flush=True)
            for name in sorted(changes, key=lambda n: (n == "index.html", n)):
                checked_pair(dirs, plan)
                require(name != "web.config", "IIS policy is immutable")
                with (tree / p / name).open("rb") as stream:
                    site.upload(name, stream, observed[p][name], desired[p][name])
                require(sha(site.read(name)) == desired[p][name], "Published bytes differ")
            checked_pair(dirs, plan)
            new = dict(target=TARGET.marker(p), release=RELEASE, files=desired[p])
            raw = records[p] if json.loads(records[p]) == new else json.dumps(new).encode()
            if raw != records[p]:
                site.put(RECORD, raw, sha(records[p]))
            require(site.read(RECORD) == raw, "Inventory readback failed")
            components[p] = dict(release=RELEASE, contract=manifest["contract"], inventory=sha(raw),
                                 archive=manifest["archives"][p], manifest=MANIFEST, artifact="18354834357")
    scan(env, desired, old, plan, True)
    retained = {**plan["retained"], **{n:h for n,h in old["web"].items() if n.endswith((".js",".css"))}}
    retained = {n:h for n,h in retained.items() if n not in desired["web"]}
    print("All deployed files verified. Checking frozen restart", flush=True)
    with pair(env, plan) as dirs:
        require(frozen_receipt(dirs, env, plan, manifest, tree) == proof, "Frozen state changed")
        checked_pair(dirs, plan)
        dirs["api"].remove_marker("app_offline.htm", MARKER)
    deploy.browser.cache_clear()
    deploy.smoke(TARGET, dict(manifest, verifyContract=True), tree, gate, api_only=True)
    rollout.verify_job_freeze(TARGET, gate)
    # Use the same application, anonymous access and browser contract probes as normal release.
    class Probes:
        target = TARGET
    probes = Probes()
    probes.env = env
    rollout.Rollout.verify_pair(probes, tree, components, rr.HISTORY)
    maintenance.probe(TARGET, gate, RELEASE)
    with pair(env, plan, offline=False) as dirs:
        require(frozen_receipt(dirs, env, plan, manifest, tree) == proof, "Frozen state changed after restart")
        for p in PARTS:
            require(sha(dirs[p].read(RECORD)) == components[p]["inventory"], "Component changed")
        checked_pair(dirs, plan, offline=False)
        doc = dict(proof, candidate=CANDIDATE, components=components, history=rr.HISTORY,
                   externalJobsOnly=False, contract=manifest["contract"], retained=retained,
                   smoke="passed", seconds=failure["seconds"], verifiedAt=datetime.now(timezone.utc).isoformat(),
                   backupArtifact="18355298133", recoveryControl=env["GITHUB_SHA"], recoveryRun=env["GITHUB_RUN_ID"])
        web = dirs["web"]
        web.put(RECEIPT, installed.sign(doc, env), plan["receipt"])
        require(installed.decode(web.read(RECEIPT), env) == doc, "Signed receipt mismatch")
        maintenance.verify(web, OPERATION, RELEASE)
        dirs["api"].remove_marker("release-readonly.flag", MARKER)
        maintenance.finish(web, OPERATION, RELEASE)
        maintenance.check_idle(TARGET, gate)
        require(web.read(LOCK) == OPERATION, "Unexpected operation")
        web.remote.remove(web.path(LOCK))
        require(web.kind(LOCK) is None, "Lock still present")
        require(installed.decode(web.read(RECEIPT), env) == doc, "Final receipt mismatch")
        Path("verified.json").write_bytes(canonical(doc))
        print("Recovered and verified", RELEASE, flush=True)


if __name__ == "__main__":
    try:
        with tempfile.TemporaryDirectory() as work:
            resume(dict(os.environ), Path(work) / "payload")
    except Exception as exc:
        frames = traceback.extract_tb(exc.__traceback__)
        where = " > ".join(f.name + " " + str(f.lineno) for f in frames if Path(f.filename).parent == Path(__file__).parent)
        reason = str(exc) if isinstance(exc, ReleaseError) else type(exc).__name__
        sys.exit(f"Recovery stopped at {where}: {reason}")
