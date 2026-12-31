"""Managed staging only. Prepare, durable encrypted upload, apply or recover."""
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import traceback
import urllib.request
from contextlib import contextmanager
from datetime import datetime, timezone
from functools import partial
from pathlib import Path

import deploy
import installed
import maintenance
import planner
import recovery
import registration_rehearsal as rehearsal
import report
import transfer
from bundle import ReleaseError, digest, require, verify
from installed import LOCK, RECEIPT, RECORD, PARTS, canonical, sha
from registration_fixture_cleanup import mysql_session
from transport import Directory, StagingRemote as Remote, Target

MAIL_FILE = "ligacup-mail.config"
STRIPE_FILE = "ligacup-stripe.config"
LEDGER = "App_Data/staging-mail/limits.json"
SENTINEL = "App_Data/staging-mail/limits.lock"


def quota(api, backup=None):
    # Never publish these files. The sentinel distinguishes a fresh store from ledger loss.
    state = {}
    for path in (SENTINEL, LEDGER):
        if api.kind(path):
            data = api.read(path)
            require(len(data) <= 65536, "Oversize staging quota file")
            state[path] = data
    require(state.get(SENTINEL, b"") in (b"", b"\x01") and
            (not state.get(SENTINEL) or LEDGER in state), "Missing or invalid staging quota state")
    rows = json.loads(state.get(LEDGER, b"[]"))
    require(isinstance(rows, list) and len(rows) <= 60 and
            all(isinstance(row, dict) and isinstance(row.get("Result"), str) for row in rows),
            "Invalid staging quota ledger")
    if backup is not None:
        for path, data in state.items():
            saved = backup / "runtime" / path
            saved.parent.mkdir(parents=True, exist_ok=True)
            saved.write_bytes(data)
    return {path: sha(data) for path, data in state.items()}, any(row["Result"] == "Queued" for row in rows)


def drain(api, marker, history):
    # Freeze new requests before app_offline shuts down the old in-memory consumer.
    api.put("release-readonly.flag", marker)
    require(api.read("release-readonly.flag") == marker, "Missing write freeze")
    if history == rehearsal.KNOWN_BEFORE_MAIL:
        time.sleep(5)
        deploy.wait_for(lambda: not quota(api)[1], attempts=40)
    elif history in (rehearsal.PREFIX, rehearsal.HISTORY):
        time.sleep(55)  # Current bounded job plus final bookkeeping.
    require(api.read("release-readonly.flag") == marker, "Write freeze changed")


@contextmanager
def connections(env, target):
    remote = Remote(env)
    try:
        yield {p: Directory(remote, target, p) for p in PARTS}
    finally:
        remote.close()


def frozen(api, value):
    for name in ("app_offline.htm", "release-readonly.flag"):
        require(api.read(name) == value, "Lost API maintenance marker")


def verify_job_freeze(target, gate):
    client = deploy.browser(target.api, gate)
    for job in ("mail", "finance"):
        request = urllib.request.Request("https://" + target.api + "/api/internal/jobs/" + job, data=b"")
        try:
            response = client.open(request, timeout=15)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            require(response.status == 503, "Job endpoint missed the write freeze")


def stop(api, target, value):
    if not api.kind("app_offline.htm"):
        api.put("app_offline.htm", value)
    if not api.kind("release-readonly.flag"):
        api.put("release-readonly.flag", value)
    frozen(api, value)
    def stopped():
        code, data, _ = deploy.get(target.api, "/api/ready")
        return code == 503 and value in data
    deploy.wait_for(stopped)


def businesses(cnf):
    with mysql_session(cnf) as query:
        query("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY")
        # While frozen even session, last-login and worker lease columns must remain identical.
        tables = rehearsal.inventory(query, rehearsal.catalog(query))
        return {"tables": tables, "digest": sha(canonical(tables))}


def media(api, folder):
    api.backup_media(folder)
    inventory = deploy.files(folder / "wwwroot/uploads")
    return dict(count=len(inventory), sha256=sha(canonical(inventory)))


def policy(plan):
    if plan["pending"]:
        return "coordinated recovery required"
    require(planner.compatible(plan["previous"], plan["previous"]["api"]["contract"]),
            "Prior pair is incompatible")
    return "restore " + " and ".join(planner.MODES[plan["mode"]])


class Rollout:
    def __init__(self, env, mail=None, stripe=None):
        installed.guard(env)
        self.env = env
        self.mail = mail or {}
        self.stripe = stripe
        self.target = Target("Staging")
        self.work = Path(env["RUNNER_TEMP"]) / "ligacup-Staging"
        self.backup = self.work / "restore"
        self.journal = self.work / "operation.json"
        self.selected = planner.MODES[env["DEPLOY_MODE"]]
        self.api = "api" in self.selected
        self.state = {"phase": "checking baseline", "seconds": dict(recovery=0, transfer=0, restart=0, migration=0, verification=0)}
        self.lock = canonical(dict(plan=env["PLAN_SHA"], run=env["GITHUB_RUN_ID"], attempt=env["GITHUB_RUN_ATTEMPT"]))
        self.release = "-".join(env[k] for k in ("GITHUB_SHA", "GITHUB_RUN_ID", "GITHUB_RUN_ATTEMPT"))
        self.marker = deploy.marker(self.release)

    def save(self, phase):
        self.state["phase"] = phase
        temp = self.journal.with_suffix(".tmp")
        temp.write_bytes(canonical(self.state))
        temp.replace(self.journal)

    @contextmanager
    def timer(self, step):
        start = time.monotonic()
        try:
            yield
        finally:
            self.state["seconds"][step] += round(time.monotonic() - start, 2)

    def payload(self, tree):
        e = self.env
        manifest = verify(Path("candidate"), e["MANIFEST_SHA"], e["GITHUB_SHA"], tree, e["DEPLOY_MODE"])
        require(manifest["release"] == self.release and e["CANDIDATE_ARTIFACT"].isdigit(),
                "Wrong workflow artifact")
        deploy.validate(e, self.target, manifest)
        deploy.overlays(tree, self.target, e, self.release)
        if self.api:
            # Reuse the exact sealed bytes for prepare, apply and any recovery.
            sealed = self.work / MAIL_FILE
            if not self.journal.exists():
                require(self.mail.get("Email__Mode") in ("Capture", "StagingSmtp"),
                        "Missing staging delivery mode")
                subprocess.run(["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"),
                                "seal-staging-mail", self.release, str(sealed)],
                               env={**self.mail, "Notifications__ExternalOnly": e.get("EXTERNAL_JOBS_ONLY", "false"),
                                    "JWT_KEY": e["JWT_KEY"], "PATH": e["PATH"],
                                    "HOME": e["HOME"]}, check=True, stdout=subprocess.DEVNULL)
            shutil.copyfile(sealed, tree / "api" / MAIL_FILE)
            stripe_file = self.work / STRIPE_FILE
            if not self.journal.exists() and self.stripe:
                subprocess.run(["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"),
                                "seal-staging-stripe", self.release, str(stripe_file)],
                               env={"STRIPE_TEST": self.stripe, "JWT_KEY": e["JWT_KEY"],
                                    "PATH": e["PATH"], "HOME": e["HOME"]},
                               check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if stripe_file.exists():
                shutil.copyfile(stripe_file, tree / "api" / STRIPE_FILE)
        return manifest

    def inspect(self, dirs, manifest, tree, locked=False, offline=False):
        db = installed.database(self.env, self.target, manifest, tree)
        bridge = None
        if offline:
            maintenance.verify(dirs["web"], self.lock, self.release)
            if self.bridge:
                bridge = (self.bridge, self.original)
        plan = installed.read_state(dirs, self.env, self.target, db, self.lock if locked else None, offline, bridge)
        installed.check(plan, self.env)
        require(plan["contract"] == manifest["contract"], "Candidate contract mismatch")
        if offline:
            frozen(dirs["api"], self.marker)
        return plan

    @property
    def original(self):
        return (self.backup / "web/index.html").read_bytes()

    @property
    def bridge(self):
        if self.state.get("bridge"):
            return maintenance.standalone(self.release)
        return None

    def snapshot(self, dirs, manifest, tree, receipt):
        env, backup = self.env, self.backup
        with tempfile.TemporaryDirectory() as tmp:
            cnf = Path(tmp) / "mysql.cnf"
            db = deploy.db_command("plan", dict(env, MYSQL_OPTION_FILE=str(cnf)), self.target, manifest, tree)
            require(db["applied"] == receipt["previous"] and db["pending"] == receipt["pending"],
                    "Migration baseline changed during freeze")
            callback = None
            if db["pending"]:
                rehearsal.validate_plan(db)
                require(manifest["migrations"] == rehearsal.HISTORY and
                        env["REHEARSED_RELEASE"] == self.state["plan"]["previous"]["api"]["release"] and
                        re.fullmatch("[a-f0-9]{64}", env.get("REGISTRATION_DATA_DIGEST", "")),
                        "Missing approved rehearsal for this API and history")
                executable = Path(env["RUNNER_TEMP"]) / "ligacup-registration-migrate"
                require(executable.is_file(), "Missing migration bundle")
                callback = partial(rehearsal.rehearse, executable=executable)
            receipt["media"] = media(dirs["api"], backup / "api")
            receipt["quota"], queued = quota(dirs["api"], backup)
            require(not (db["pending"] and queued), "Legacy submission still queued")
            receipt["verifiedDump"] = recovery.snapshot(cnf, self.target.database, backup, db["charset"],
                                                        db["collation"], on_restore=callback)
            if callback:
                proof = json.loads((backup / "registration-rehearsal.json").read_text())
                require(proof["afterMigration"]["digest"] == env["REGISTRATION_DATA_DIGEST"],
                        "Frozen data differs from approved rehearsal")
                receipt["registrationRehearsal"] = proof
            else:
                receipt["business"] = businesses(cnf)

    def prepare(self, tree, manifest):
        env, target = self.env, self.target
        recovery.run(["age", "-r", env["AGE_RECIPIENT"]], input=b"recipient preflight", stdout=subprocess.DEVNULL)
        self.backup.mkdir()
        with connections(env, target) as dirs:
            plan = self.inspect(dirs, manifest, tree)
            if plan["pending"]:
                rehearsal.validate_plan(dict(database=target.database, applied=plan["history"], pending=plan["pending"]))
                require(env["REHEARSED_RELEASE"] == plan["previous"]["api"]["release"] and
                        re.fullmatch("[a-f0-9]{64}", env.get("REGISTRATION_DATA_DIGEST", "")),
                        "A reviewed migration and rehearsal baseline are required")
            records = {p: dirs[p].read(RECORD) for p in PARTS}
            if plan["receipt"]:
                raw = dirs["web"].read(RECEIPT)
                require(sha(raw) == plan["receipt"], "Prior receipt changed")
                (self.backup / RECEIPT).write_bytes(raw)
            self.state.update(plan=plan, attempted={}, manifest=env["MANIFEST_SHA"])
        for p in PARTS:
            require(sha(records[p]) == plan["previous"][p]["inventory"], "Stale file inventory")
            transfer.archive(env, target, p, self.backup / p, records[p])
        if not self.api:
            # Hash the unchanged API, but do not retain its secrets in a web-only backup.
            shutil.rmtree(self.backup / "api")
        with connections(env, target) as dirs:
            for p in self.selected:
                self.state["attempted"][p] = transfer.preflight(dirs[p], tree, self.backup, plan)
            self.inspect(dirs, manifest, tree)
            maintenance.check_idle(target, env["STAGING_GATE_KEY"])
            self.state["bridge"] = self.api and "web" in self.selected and b"window.ligaStartup" not in self.original
            self.save("acquiring lock")
            dirs["web"].put(LOCK, self.lock)
            require(dirs["web"].read(LOCK) == self.lock, "Operation lock mismatch")
            self.save("preparing recovery")
            receipt = dict(environment=target.env, database=target.database, release=self.release,
                           previous=plan["history"], pending=plan["pending"], baseline=plan,
                           manifest=env["MANIFEST_SHA"], mode=plan["mode"])
            if self.api:
                maintenance.begin(dirs["web"], self.lock, self.release, target, env["STAGING_GATE_KEY"],
                                  self.bridge, self.original)
                self.state["freezeStarted"] = time.time()
                self.save("preparing recovery")
                print("::notice title=Staging maintenance::Freezing writes. Verify completion and check the operation lock if interrupted.", flush=True)
                drain(dirs["api"], self.marker, plan["history"])
                stop(dirs["api"], target, self.marker)
                self.snapshot(dirs, manifest, tree, receipt)
        deploy.seal(self.backup, self.work, receipt, env)
        self.save("waiting for durable backup")

    def migrate(self, tree, manifest, receipt):
        env = self.env
        proof = receipt["registrationRehearsal"]
        require(proof["afterMigration"]["digest"] == env["REGISTRATION_DATA_DIGEST"], "Rehearsal approval changed")
        with tempfile.TemporaryDirectory() as tmp:
            cnf = Path(tmp) / "mysql.cnf"
            values = dict(env, MYSQL_OPTION_FILE=str(cnf), BACKED_UP_MIGRATIONS=json.dumps(receipt["previous"]))
            rehearsal.validate_plan(deploy.db_command("plan", values, self.target, manifest, tree))
            rehearsal.verify_live(cnf, proof, upgraded=False)
            self.save("migration started")
            deploy.db_command("apply", values, self.target, manifest, tree)
            rehearsal.verify_live(cnf, proof, upgraded=True)

    def verify_pair(self, tree, components, history):
        gate, target = self.env["STAGING_GATE_KEY"], self.target
        api, web = components["api"], components["web"]
        require(planner.compatible(components, api["contract"]), "Incompatible release pair")
        config = json.loads((tree / "web/runtime-config.json").read_bytes())
        require(config["release"] == web["release"] and config["apiBaseUrl"] == "https://" + target.api,
                "Invalid browser deployment identity")
        deploy.browser.cache_clear()
        deploy.smoke(target, dict(release=api["release"], migrations=history, contract=api["contract"],
                                  verifyContract=api["release"] != installed.LEGACY), tree, gate)
        for path, code in (("/api/listings", 200), ("/api/account/teams", 401), ("/api/admin/organization/context", 401)):
            require(deploy.get(target.api, path, gate)[0] == code, "Public, participant or organizer probe failed")
        if api["release"] != installed.LEGACY:
            request = urllib.request.Request("https://" + target.api + "/api/health",
                      headers={"Origin": "https://" + target.host, "X-LigaCup-Contract": web["contract"]})
            with deploy.browser(target.api, gate).open(request, timeout=15) as result:
                require(result.status == 200 and result.headers.get("Access-Control-Allow-Origin") == "https://" + target.host,
                        "API browser contract probe failed")

    def apply(self, tree, manifest):
        e, target, plan = self.env, self.target, self.state["plan"]
        receipt = json.loads((self.work / "receipt.json").read_bytes())
        require(self.state["phase"] == "waiting for durable backup" and
                e.get("RECOVERY_ARTIFACT_ID", "").isdigit() and receipt["environment"] == target.env and
                receipt["manifest"] == e["MANIFEST_SHA"] == self.state["manifest"] and receipt["baseline"] == plan and
                receipt["encryptedSha256"] == digest(self.work / "recovery.age"), "Missing durable recovery proof")
        components = plan["previous"].copy()
        retained = plan["retained"].copy()
        with connections(e, target) as dirs:
            self.inspect(dirs, manifest, tree, True, self.api)
            for p in self.selected:
                require(transfer.preflight(dirs[p], tree, self.backup, plan) == self.state["attempted"][p],
                        "Prepared inventory changed")
            if plan["pending"]:
                with self.timer("migration"):
                    self.migrate(tree, manifest, receipt)
            self.save("publishing files")
            with self.timer("transfer"):
                for p in self.selected:
                    inventory = self.state["attempted"][p]
                    identity = transfer.publish(dirs[p], target, tree, self.backup, plan, self.release, inventory, self.bridge)
                    components[p] = dict(release=self.release, contract=manifest["contract"], inventory=identity,
                                         archive=manifest["archives"][p], manifest=e["MANIFEST_SHA"],
                                         artifact=e["CANDIDATE_ARTIFACT"])
                    if p == "web":
                        retained.update({n: h for n, h in transfer.owned(self.backup, p, plan).items()
                                         if n.endswith((".js", ".css"))})
                        retained = {n: h for n, h in retained.items() if n not in inventory}
        # Never bring up a new backend with the old browser entrypoint during a joint cutover.
        with connections(e, target) as dirs:
            self.save("verifying")
            if self.api:
                with self.timer("restart"):
                    maintenance.verify(dirs["web"], self.lock, self.release)
                    frozen(dirs["api"], self.marker)
                    dirs["api"].remove_marker("app_offline.htm", self.marker)
                    deploy.browser.cache_clear()
                    deploy.smoke(target, dict(manifest, verifyContract=True), tree, e["STAGING_GATE_KEY"], api_only=True)
                    if manifest["migrations"] == rehearsal.HISTORY:
                        verify_job_freeze(target, e["STAGING_GATE_KEY"])
            with self.timer("verification"):
                self.verify_pair(tree if "web" in self.selected else self.backup, components, manifest["migrations"])
                if plan.get("worker"):
                    code, _, headers = deploy.get(target.api, "/api/ready", e["STAGING_GATE_KEY"])
                    require(code == 200 and headers.get("X-LigaCup-Worker") == plan["worker"],
                            "Staging API worker changed during frontend cutover")
                cnf = tree.parent / "post.cnf"
                db = deploy.db_command("plan", dict(e, MYSQL_OPTION_FILE=str(cnf)), target, manifest, tree)
                require(db["applied"] == manifest["migrations"] and not db["pending"] and db["database"] == target.database,
                        "Final database history mismatch")
                if self.api:
                    maintenance.verify(dirs["web"], self.lock, self.release)
                    maintenance.probe(target, e["STAGING_GATE_KEY"], self.release)
                    if plan["pending"]:
                        rehearsal.verify_live(cnf, receipt["registrationRehearsal"], upgraded=True)
                    else:
                        require(businesses(cnf) == receipt["business"], "Frozen business data changed")
                    require(quota(dirs["api"])[0] == receipt["quota"], "Quota ledger changed during freeze")
                    require(media(dirs["api"], tree.parent / "post") == receipt["media"], "Media changed during freeze")
                for p in PARTS:
                    require(sha(dirs[p].read(RECORD)) == components[p]["inventory"], "Final inventory changed")
                require(dirs["web"].read(LOCK) == self.lock, "Operation lock lost")
            doc = dict(receipt, candidate=e["GITHUB_SHA"], components=components, history=db["applied"],
                       externalJobsOnly=plan["externalJobsOnly"],
                       contract=manifest["contract"], retained=retained, smoke="passed", seconds=self.state["seconds"],
                       verifiedAt=datetime.now(timezone.utc).isoformat(), backupArtifact=e["RECOVERY_ARTIFACT_ID"])
            # Bound history to a single predecessor. No cookies, connection strings or file contents.
            self.save("committing verified receipt")
            signed = installed.sign(doc, e)
            dirs["web"].put(RECEIPT, signed, plan["receipt"])
            require(installed.decode(dirs["web"].read(RECEIPT), e) == doc, "Receipt readback failed")
            if self.api:
                maintenance.verify(dirs["web"], self.lock, self.release)
                dirs["api"].remove_marker("release-readonly.flag", self.marker)
                print(f"Staging write freeze ended after {time.time() - self.state['freezeStarted']:.2f} s.", flush=True)
                maintenance.finish(dirs["web"], self.lock, self.release)
                maintenance.check_idle(target, e["STAGING_GATE_KEY"])
            self.unlock(dirs)
            self.save("verified")
            (self.work / "evidence.json").write_text(json.dumps(doc, indent=2))

    def unlock(self, dirs):
        web = dirs["web"]
        require(web.read(LOCK) == self.lock, "Wrong release lock")
        web.remote.remove(web.path(LOCK))

    def recover(self):
        plan = self.state["plan"]
        phase = self.state["phase"]
        # A migration may have committed even if the command failed. Do not guess or restore SQL.
        if phase in ("committing verified receipt", "verified", "acquiring lock") or (
                policy(plan) == "coordinated recovery required" and
                phase not in ("waiting for durable backup", "preparing recovery")):
            return
        with connections(self.env, self.target) as dirs, tempfile.TemporaryDirectory() as tmp:
            web, api = dirs["web"], dirs["api"]
            require(web.read(LOCK) == self.lock and
                    (sha(web.read(RECEIPT)) if web.kind(RECEIPT) else None) == plan["receipt"],
                    "Cannot recover a different operation")
            tree = Path(tmp) / "payload"
            manifest = self.payload(tree)
            installed.check(plan, self.env)
            db = installed.database(self.env, self.target, manifest, tree)
            require(db["applied"] == plan["history"] and planner.compatible(plan["previous"],
                    plan["previous"]["api"]["contract"]), "Prior state is no longer compatible")
            for p in set(PARTS) - set(self.selected):
                require(sha(dirs[p].read(RECORD)) == plan["previous"][p]["inventory"], "Retained component changed")
            retained = {}
            if self.api:
                maintenance.verify(web, self.lock, self.release)
            if phase in ("publishing files", "verifying"):
                if self.api:
                    stop(api, self.target, self.marker)
                for p in self.selected:
                    retained.update(transfer.restore(dirs[p], self.target, self.backup, plan, self.release,
                                                     self.state["attempted"][p], self.bridge))
            if self.api and api.kind("app_offline.htm"):
                api.remove_marker("app_offline.htm", self.marker)
            if self.bridge:
                # Exercise the prior API and all prior entry assets under the holding
                # page first. Then repeat ordinary smoke on the exact restored pair.
                prior = transfer.owned(self.backup, "web", plan)
                if web.read("index.html") == self.bridge:
                    api_release = plan["previous"]["api"]
                    deploy.smoke(self.target, dict(release=api_release["release"], migrations=plan["history"],
                                 contract=api_release["contract"], verifyContract=True), self.backup,
                                 self.env["STAGING_GATE_KEY"], holding=self.bridge)
                    web.put("index.html", self.original, sha(self.bridge))
                require(sha(web.read("index.html")) == prior["index.html"], "Previous entrypoint changed")
            try:
                self.verify_pair(self.backup, plan["previous"], plan["history"])
            except Exception:
                if self.bridge:
                    web.put("index.html", self.bridge, sha(self.original))
                raise
            if retained:
                # Preserve chunks requested by tabs that saw the failed entrypoint.
                # Only this exact operation may add their verified hashes to the old receipt.
                prior = (installed.decode((self.backup / RECEIPT).read_bytes(), self.env) if plan["receipt"]
                         else dict(installed.legacy(), database=self.target.database, environment=self.target.env,
                                   release=installed.LEGACY, candidate=installed.LEGACY[:40], smoke="passed"))
                prior.update(retained={**plan["retained"], **retained}, failedAttempt=self.release,
                             recoveredAt=datetime.now(timezone.utc).isoformat())
                web.put(RECEIPT, installed.sign(prior, self.env), plan["receipt"])
                require(installed.decode(web.read(RECEIPT), self.env) == prior, "Rollback receipt mismatch")
            if self.api and api.kind("release-readonly.flag"):
                api.remove_marker("release-readonly.flag", self.marker)
            if self.api:
                maintenance.finish(web, self.lock, self.release)
                maintenance.check_idle(self.target, self.env["STAGING_GATE_KEY"])
            self.unlock(dirs)
            self.save("verified previous pair restored")


def execute(action):
    mail = {k: os.environ.pop(k) for k in list(os.environ)
            if k.startswith(("Email__", "MailKeys__", "Notifications__")) and os.environ[k]}
    stripe = os.environ.pop("STRIPE_TEST", None)
    job = Rollout(dict(os.environ), mail, stripe)
    if action == "prepare":
        job.work.mkdir(mode=0o700)
    elif not job.journal.exists() and action == "recover":
        return
    else:
        job.state = json.loads(job.journal.read_bytes())
    if action == "recover":
        job.recover()
        return
    with tempfile.TemporaryDirectory(dir=job.work) as tmp:
        tree = Path(tmp) / "payload"
        manifest = job.payload(tree)
        if action == "prepare":
            with job.timer("recovery"):
                job.prepare(tree, manifest)
            job.save("waiting for durable backup")
        elif action == "apply":
            job.apply(tree, manifest)
        else:
            raise ReleaseError("Unknown staging operation")


if __name__ == "__main__":
    try:
        execute(sys.argv[1])
    except Exception as exc:
        if isinstance(exc, maintenance.ResponseError):
            report.maintenance_failure(sys.argv[1], exc.detail)
        frames = traceback.extract_tb(exc.__traceback__)
        where = " > ".join(f.name for f in frames if Path(f.filename).parent == Path(__file__).parent)
        reason = str(exc) if isinstance(exc, ReleaseError) else type(exc).__name__
        raise SystemExit(f"Staging failed at {where}: {reason}")
