import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import bundle
import deploy
import installed
import maintenance
import planner
import rollout
import transfer
from installed import RECORD, RECEIPT, LOCK, canonical, sha
from test_release import LocalFiles
from transport import Target, Directory

OLD = "1" * 40
NEW = "3" * 40
CONTRACT = planner.fingerprint({})
RELEASE = OLD + "-1-1"
NEXT = NEW + "-2-1"


def pair():
    return {p: dict(release=RELEASE, contract=CONTRACT) for p in planner.PARTS}


class PlanTests(unittest.TestCase):
    def test_build_graph(self):
        for mode, files in {
            "none": ["docs/screens/a.png", "artifacts/review.md", "README.md", "LigaCup.Domain.Tests/X.cs"],
            "frontend": ["ligacup-web/src/page.ts", "ligacup-web/src/styles.scss", "ligacup-web/src/index.html",
                         "ligacup-web/angular.json", "ligacup-web/package-lock.json", planner.CORE+"i18n/strings.ts"],
            "backend": ["LigaCup.API/ReadinessHeaders.cs", "LigaCup.Domain/Scheduling/Game.cs",
                        "LigaCup.ApplicationService/Services/MatchService.cs", "LigaCup.Infrastructure/Migrations/X.cs",
                        "LigaCup.API/LigaCup.API.csproj", "LigaCup.ReleaseDb/Program.cs"],
            "coordinated": [planner.CORE+n for n in ("playing-options.json", "iso-3166-alpha2.json", "accounts.ts",
                           "models.ts", "registration.ts", "live.service.ts", "auth.service.ts")] +
                           ["LigaCup.API/Notifications/NotificationEndpoints.cs", "ligacup-web/src/app/assets/liga-cup-logo.png",
                            "LigaCup.API/Endpoints/Discovery.cs", "LigaCup.ApplicationService/Contracts/Contracts.cs",
                            "LigaCup.ApplicationService/Services/ParticipationPricing.cs", "LigaCup.API/StagingAccess.cs",
                            "ligacup-web/src/environments/environment.production.ts"],
            "full": [".github/workflows/release.yml", "scripts/release/deploy.py", "unknown/build.config"],
        }.items():
            for path in files:
                tree = {} if mode == "none" and planner.classify(path) == "ignore" else {path: (planner.classify(path), "hash")}
                with self.subTest(path=path), patch("planner.inputs", side_effect={OLD: {}, NEW: tree}.get):
                    self.assertEqual(planner.calculate(NEW, pair(), [])["mode"], mode)

    def test_actual_git_trees_accumulation_failed_skips_reverts_renames_and_deletion(self):
        with tempfile.TemporaryDirectory() as tmp, patch("planner.ROOT", Path(tmp)):
            def git(*args):
                return subprocess.check_output(["git", "-c", "user.name=local", "-c", "user.email=t@example.invalid",
                                                *args], cwd=tmp, stderr=subprocess.DEVNULL).decode().strip()
            def commit():
                git("add", ".")
                git("commit", "-m", "fixture")
                return git("rev-parse", "HEAD")
            git("init")
            front = Path(tmp, "ligacup-web/src")
            front.mkdir(parents=True)
            (front / "api.ts").write_text("fetch('/api/ready')")
            web = front / "page.ts"
            web.write_text("first")
            api = Path(tmp, "LigaCup.API/Worker.cs")
            api.parent.mkdir()
            api.write_text("before")
            first = commit()
            installed_pair = pair()
            for item in installed_pair.values():
                item.update(release=first+"-1-1", contract=planner.fingerprint(planner.inputs(first)))
            def mode(rev):
                return planner.calculate(rev, installed_pair, [])["mode"]
            web.write_text("second")
            second = commit()
            self.assertEqual(mode(second), "frontend")
            api.write_text("changed")
            third = commit()
            self.assertEqual(mode(third), "coordinated")  # second never installed
            installed_pair["web"]["release"] = second+"-2-1"
            self.assertEqual(mode(third), "backend")
            api.write_text("before")
            self.assertEqual(mode(commit()), "none")
            web.rename(front/"renamed.ts")
            self.assertEqual(mode(commit()), "frontend")
            (front/"renamed.ts").unlink()
            self.assertEqual(mode(commit()), "frontend")
            (front/"api.ts").write_text("fetch('/api/new')")
            self.assertEqual(mode(commit()), "coordinated")

    def test_crest_first_embedded_on_upgrade(self):
        project = "LigaCup.API/LigaCup.API.csproj"
        def git(*args, **kwargs):
            cmd = args[0]
            if cmd[1] == "rev-parse":
                return cmd[-1][:40].encode()
            if cmd[1] == "ls-tree":
                return ("100644 blob same\t" + planner.CREST + "\0").encode()
            self.assertEqual(cmd[1], "show")
            return (planner.CREST if cmd[-1] == NEW + ":" + project else "").encode()
        self.addCleanup(planner.inputs.cache_clear)
        planner.inputs.cache_clear()
        with patch("planner.subprocess.check_output", side_effect=git), patch("planner.subprocess.run") as grep:
            grep.return_value.returncode = 0
            grep.return_value.stdout = b""
            self.assertEqual(planner.fingerprint(planner.inputs(OLD)), CONTRACT)
            self.assertEqual(planner.calculate(NEW, pair(), [])["mode"], "coordinated")
            bad = pair()
            bad["api"]["contract"] = planner.fingerprint(planner.inputs(NEW))
            with self.assertRaisesRegex(ValueError, "Unverified installed contract"):
                planner.calculate(NEW, bad, [])

    @patch("planner.inputs", return_value={})
    def test_pending_override_invalid_identity_and_rollback(self, _):
        prior = pair()
        self.assertEqual(planner.calculate(NEW, prior, ["X"])["mode"], "backend")
        self.assertEqual(planner.calculate(NEW, prior, [], force=True)["mode"], "full")
        self.assertEqual(planner.calculate(NEW, prior, [], maps_changed=True)["mode"], "frontend")
        self.assertEqual(planner.calculate(NEW, prior, [], pump_changed=True)["mode"], "backend")
        self.assertFalse(planner.compatible({}, ""))
        for bad in ({}, dict(api=prior["api"]), dict(prior, api=dict(release="invalid", contract=CONTRACT)),
                    dict(prior, web=dict(release=RELEASE, contract="a"*64))):
            with self.assertRaises(ValueError):
                planner.calculate(NEW, bad, [])
        self.assertEqual(rollout.policy(dict(pending=["X"])), "coordinated recovery required")
        self.assertEqual(rollout.policy(dict(previous=prior, pending=[], mode="backend")), "restore api")
        prior["web"]["contract"] = ""
        with self.assertRaises(ValueError):
            rollout.policy(dict(previous=prior, pending=[], mode="frontend"))

    def test_production_and_stale_plan_denial(self):
        env = dict(GITHUB_REPOSITORY="SeriousSez/LigaCup", GITHUB_REF="refs/heads/main", GITHUB_SHA=NEW,
                   STAGING_ENABLED="true", PRODUCTION_ENABLED="false", GITHUB_EVENT_NAME="push")
        installed.guard(env)
        for override in (dict(PRODUCTION_ENABLED="true"), dict(GITHUB_REF="refs/heads/topic"),
                         dict(APPROVED_STAGING_COMMIT=OLD), dict(FORCE_FULL="true")):
            with self.assertRaises(ValueError):
                installed.guard(dict(env, **override))
        with self.assertRaises(ValueError):
            installed.check({"mode": "frontend", "changed": True},
                            dict(PLAN_SHA=sha(canonical({"mode": "frontend"})), DEPLOY_MODE="frontend"))

    def test_tamper_and_wrong_destination(self):
        env = dict(JWT_KEY="test"*12)
        doc = dict(environment="Staging", database=Target("Staging").database, smoke="passed")
        signed = installed.sign(doc, env)
        self.assertEqual(installed.decode(signed, env), doc)
        for raw in (signed.replace(b"passed", b"failed"), installed.sign(dict(doc, database="other"), env)):
            with self.assertRaises(ValueError):
                installed.decode(raw, env)


class DisposableTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.target = Target("Staging")
        self.host = self.root / "host"
        self.host.mkdir()
        self.fs = LocalFiles(self.host)
        self.env = dict(os.environ, GITHUB_REPOSITORY="SeriousSez/LigaCup", GITHUB_REF="refs/heads/feature/ligacup-2.0",
                        GITHUB_SHA=NEW, APPROVED_STAGING_COMMIT=NEW, GITHUB_RUN_ID="2", GITHUB_RUN_ATTEMPT="1",
                        STAGING_ENABLED="true", PRODUCTION_ENABLED="false", FORCE_FULL="false", MANIFEST_SHA="f"*64,
                        RUNNER_TEMP=str(self.root), JWT_KEY="fake"*10, STAGING_GATE_KEY="b"*64,
                        APPROVED_MIGRATION="M", RECOVERY_ARTIFACT_ID="55", AGE_RECIPIENT="synthetic")
        self.db = dict(existing=True, database=self.target.database, applied=["M"], pending=[],
                       charset="utf8mb4", collation="utf8mb4_0900_ai_ci")
        self.previous = pair()
        self.dirs = {}
        for p in planner.PARTS:
            path = self.fs.local(self.target.roots[p])
            path.mkdir()
            (path/"ligacup-target.txt").write_text(self.target.marker(p))
            site = self.dirs[p] = Directory(self.fs, self.target, p)
            (path/"web.config").write_bytes(b"<configuration/>")
            (path/"release-id.txt").write_bytes(RELEASE.encode())
            if p == "web":
                (path/"index.html").write_bytes(b"old index")
                (path/"main-old.js").write_bytes(b"old app")
                (path/"runtime-config.json").write_bytes(canonical(dict(release=RELEASE, apiBaseUrl="https://"+self.target.api)))
            else:
                (path/"LigaCup.API.dll").write_bytes(b"old code")
                (path/"LigaCup.API.exe").write_bytes(b"old exe")
            hashes = {n:h for n,h in deploy.files(path).items() if n != "ligacup-target.txt"}
            record = canonical(dict(files=hashes, target=self.target.marker(p), release=RELEASE))
            site.put(RECORD, record)
            self.previous[p].update(archive="a"*64, manifest="b"*64, inventory=sha(record))
            (path/"owner.txt").write_bytes(b"owner")
        self.doc = dict(components=self.previous, environment="Staging", database=self.target.database,
                        history=["M"], smoke="passed")
        self.dirs["web"].put(RECEIPT, installed.sign(self.doc, self.env))
        self.web = self.fs.local("/staging")
        self.api = self.fs.local("/staging.api")
        self.tree = self.root/"payload"
        self.tree.mkdir()
        self.manifest = dict(release=NEXT, contract=CONTRACT, migrations=["M"], archives={"web":"c"*64,"api":"d"*64})
        self.env["CANDIDATE_ARTIFACT"] = "33"
        def http(host, path, gate=None, *, method="GET"):
            if host == self.target.host and path == "/" + maintenance.PAGE:
                if not gate:
                    return 302, b"", {"Location": "/staging-login.aspx"}
                if not (self.web/maintenance.PAGE).exists():
                    return 200, b"", {"Content-Type": "text/html", "Cache-Control":"no-store"}
                body = (self.web/maintenance.PAGE).read_bytes().split(b"</script>", 1)[1]
                return 503, body, {"Retry-After": "30", "X-LigaCup-Maintenance": "planned",
                                   "Cache-Control": "no-store", "X-Robots-Tag": "noindex"}
            if (self.api/"app_offline.htm").exists() and host == self.target.api:
                return 503, (self.api/"app_offline.htm").read_bytes(), {}
            body = canonical(dict(release=RELEASE, environment="Staging", migration="M")) if host == self.target.api else RELEASE.encode()
            return 200, body, {"X-LigaCup-Contract": CONTRACT, "X-Robots-Tag": "noindex"}
        def mock(name, **kwargs):
            m = patch(name, **kwargs)
            self.addCleanup(m.stop)
            return m.start()
        self.mock = mock
        mock("deploy.get", side_effect=http)
        mock("deploy.db_command", return_value=self.db)
        mock("rollout.Remote", side_effect=lambda e: LocalFiles(self.host))
        mock("transfer.Remote", side_effect=lambda e: LocalFiles(self.host))
        mock("recovery.run")
        mock("rollout.businesses", return_value={})
        mock("recovery.snapshot", return_value="verified")
        mock("deploy.smoke")
        mock("rollout.Rollout.payload", return_value=self.manifest)
        def seal(backup, work, receipt, env):
            (work/"recovery.age").write_bytes(b"archive")
            (work/"receipt.json").write_bytes(canonical(dict(receipt, encryptedSha256=sha(b"archive"))))
        mock("deploy.seal", side_effect=seal)

    def prepare(self, mode):
        kind = {"frontend":"web", "backend":"api", "full":"full"}[mode]
        self.mock("planner.inputs", side_effect={OLD:{}, NEW:{"input":(kind,"hash")}}.get)
        plan = installed.read_state(self.dirs, self.env, self.target, self.db)
        self.assertEqual(plan["mode"], mode)
        self.env.update(PLAN_SHA=sha(canonical(plan)), DEPLOY_MODE=mode)
        job = rollout.Rollout(self.env)
        job.work.mkdir()
        for p in job.selected:
            folder = self.tree/p
            folder.mkdir()
            (folder/"web.config").write_bytes(b"<configuration/>")
            (folder/"release-id.txt").write_bytes(NEXT.encode())
            if p == "web":
                (folder/"index.html").write_bytes(b"candidate")
                (folder/"main-new.js").write_bytes(b"new")
                (folder/"runtime-config.json").write_bytes(canonical(dict(release=NEXT, apiBaseUrl="https://"+self.target.api)))
            else:
                (folder/"LigaCup.API.dll").write_bytes(b"new")
                (folder/"LigaCup.API.exe").write_bytes(b"old exe")
                (folder/"new.dll").write_bytes(b"new")
                (folder/rollout.MAIL_FILE).write_bytes(b"sealed staging fixture")
                (folder/rollout.STRIPE_FILE).write_bytes(b"sealed sandbox fixture")
        job.prepare(self.tree, self.manifest)
        self.assertTrue((self.web/LOCK).is_file())
        self.assertEqual((self.web/maintenance.PAGE).is_file(), job.api)
        with self.assertRaises(ValueError):
            installed.read_state(self.dirs, self.env, self.target, self.db)
        return job

    def test_web_does_not_touch_api_or_database(self):
        prior = deploy.files(self.api)
        job = self.prepare("frontend")
        with patch.object(job, "verify_pair"), patch("rollout.stop") as stop:
            job.apply(self.tree, self.manifest)
            stop.assert_not_called()
        self.assertEqual(prior, deploy.files(self.api))
        self.assertTrue((self.web/"main-old.js").is_file())
        self.assertTrue(all(c.args[0] == "plan" for c in deploy.db_command.call_args_list))
        rollout.recovery.snapshot.assert_not_called()
        doc = installed.decode((self.web/RECEIPT).read_bytes(), self.env)
        self.assertEqual(doc["components"]["api"], self.previous["api"])
        self.assertEqual(doc["components"]["web"]["release"], NEXT)
        self.assertFalse((self.web/LOCK).exists())

    def test_backend_preserves_frontend_and_needs_durable_backup(self):
        prior = deploy.files(self.web)
        job = self.prepare("backend")
        del self.env["RECOVERY_ARTIFACT_ID"]
        with self.assertRaises(ValueError):
            job.apply(self.tree, self.manifest)
        self.env["RECOVERY_ARTIFACT_ID"] = "44"
        with patch.object(job, "verify_pair"):
            job.apply(self.tree, self.manifest)
        rollout.recovery.snapshot.assert_called_once()
        self.assertEqual({k:v for k,v in prior.items() if k != RECEIPT},
                         {k:v for k,v in deploy.files(self.web).items() if k != RECEIPT})

    def test_quota_saved_only_in_encrypted_recovery_and_drift_stops_cutover(self):
        lock, ledger = self.api/rollout.SENTINEL, self.api/rollout.LEDGER
        lock.parent.mkdir(parents=True)
        lock.write_bytes(b"\x01")
        with self.assertRaises(ValueError):
            rollout.quota(self.dirs["api"])
        ledger.write_bytes(b'[{"Result":"Queued"}]')
        self.assertTrue(rollout.quota(self.dirs["api"])[1])
        ledger.write_bytes(b'[{"Result":"Accepted"}]')
        job = self.prepare("backend")
        self.assertEqual((job.backup/"runtime"/rollout.LEDGER).read_bytes(), ledger.read_bytes())
        self.assertFalse((job.backup/"api"/rollout.LEDGER).exists())
        ledger.write_bytes(b"[]")
        with patch.object(job, "verify_pair"), self.assertRaisesRegex(ValueError, "Quota ledger changed"):
            job.apply(self.tree, self.manifest)
        self.assertTrue((self.api/"release-readonly.flag").exists())

    def rollback(self, mode):
        prior = {p:deploy.files(path) for p,path in [("web",self.web),("api",self.api)]}
        job = self.prepare(mode)
        with patch.object(job, "verify_pair", side_effect=[ValueError("injected failure"),None]):
            with self.assertRaisesRegex(ValueError, "injected failure"):
                job.apply(self.tree, self.manifest)
            job.recover()
        for p, path in [("web",self.web),("api",self.api)]:
            now = deploy.files(path)
            for name, checksum in prior[p].items():
                if name == RECEIPT and "web" in job.selected:
                    doc = installed.decode((self.web/RECEIPT).read_bytes(), self.env)
                    self.assertEqual(doc["components"], self.previous)
                    self.assertEqual(doc["failedAttempt"], NEXT)
                    self.assertEqual(doc["retained"], {"main-new.js": sha(b"new")})
                    continue
                self.assertEqual(now[name], checksum)
        if "web" in job.selected:
            retry = installed.read_state(self.dirs, self.env, self.target, self.db)
            self.assertEqual(retry["mode"], mode)
            transfer.preflight(self.dirs["web"], self.tree, job.backup, retry)
            (self.web/"main-new.js").write_bytes(b"tamper")
            with self.assertRaises(ValueError):
                transfer.preflight(self.dirs["web"], self.tree, job.backup, retry)
        self.assertFalse((self.api/"new.dll").exists())
        self.assertFalse((self.api/rollout.MAIL_FILE).exists())
        self.assertFalse((self.api/rollout.STRIPE_FILE).exists())
        self.assertFalse((self.web/LOCK).exists())
        self.assertTrue(all(c.args[0] == "plan" for c in deploy.db_command.call_args_list))

    def test_web_rollback(self):
        self.rollback("frontend")

    def test_api_rollback(self):
        self.rollback("backend")

    def test_coordinated_rollback(self):
        self.rollback("full")

    def test_migration_failure_stays_frozen(self):
        job = self.prepare("backend")
        job.state["plan"]["pending"] = ["X"]
        job.save("migration started")
        job.recover()
        self.assertTrue((self.api/"app_offline.htm").exists())
        self.assertEqual((self.web/maintenance.PAGE).read_bytes(), maintenance.marker(NEXT))
        self.assertEqual((self.web/"index.html").read_bytes(), b"old index")
        self.assertTrue((self.web/LOCK).exists())

    def test_interruption_keeps_gate_and_complete_holding_page_until_verified(self):
        job = self.prepare("full")
        page = (self.web/"index.html").read_bytes()
        self.assertIn(b"data:image/png;base64,", page)
        self.assertNotIn(b"<script src", page)
        self.assertNotIn(self.env["STAGING_GATE_KEY"].encode(), page)
        with patch.object(job, "verify_pair", side_effect=ValueError("injected")):
            with self.assertRaisesRegex(ValueError, "injected"):
                job.apply(self.tree, self.manifest)
            with self.assertRaisesRegex(ValueError, "injected"):
                job.recover()
        self.assertEqual((self.web/"index.html").read_bytes(), page)
        self.assertTrue((self.api/"release-readonly.flag").exists())
        self.assertTrue((self.web/LOCK).exists())
        maintenance.verify(self.dirs["web"], job.lock, NEXT)

    def test_unknown_visitor_marker_blocks_preflight_and_drift_stops_apply(self):
        job = self.prepare("full")
        (self.web/maintenance.PAGE).write_bytes(b"foreign")
        with self.assertRaisesRegex(ValueError, "maintenance marker"):
            job.apply(self.tree, self.manifest)
        with self.assertRaisesRegex(ValueError, "maintenance marker"):
            job.recover()
        self.assertTrue((self.api/"app_offline.htm").exists())

    def test_orphan_maintenance_file_blocks_planning(self):
        (self.web/maintenance.PAGE).write_bytes(b"unexpected")
        with self.assertRaisesRegex(ValueError, "Unresolved visitor maintenance"):
            installed.read_state(self.dirs, self.env, self.target, self.db)
        self.assertFalse((self.web/LOCK).exists())
        self.assertFalse((self.api/"release-readonly.flag").exists())

    def test_marker_cannot_be_packaged_or_written_to_api_or_production(self):
        from unittest.mock import Mock
        with self.assertRaises(ValueError):
            bundle.artifact_name("web", maintenance.PAGE)
        for stage, part in ((False,"web"), (False,"api"), (True,"api")):
            with self.assertRaises(ValueError):
                Directory.check(Mock(staging=stage, part=part), maintenance.PAGE, write=True)

    def test_holding_page_requires_login_and_precise_status(self):
        for reply in [(200, b"", {}), (503, maintenance.standalone(NEXT), {})]:
            with patch("deploy.get", side_effect=[(302,b"",{"Location":"/staging-login.aspx"}), reply]), \
                    self.assertRaisesRegex(ValueError, "maintenance response"):
                maintenance.probe(self.target, "test", NEXT)
        with patch("deploy.get", return_value=(503, b"", {})), self.assertRaisesRegex(ValueError, "not protected"):
            maintenance.probe(self.target, "test", NEXT)

    def test_success_only_reopens_after_smoke_and_verified_receipt(self):
        job = self.prepare("full")
        def verify(*args):
            maintenance.verify(self.dirs["web"], job.lock, NEXT)
            self.assertTrue((self.api/"release-readonly.flag").exists())
        with patch.object(job, "verify_pair", side_effect=verify):
            job.apply(self.tree, self.manifest)
        self.assertFalse((self.web/maintenance.PAGE).exists())
        self.assertFalse((self.web/LOCK).exists())
        self.assertEqual((self.web/"index.html").read_bytes(), b"candidate")
        self.assertEqual(installed.decode((self.web/RECEIPT).read_bytes(), self.env)["smoke"], "passed")

    def test_partial_transfer_and_recovery(self):
        job = self.prepare("frontend")
        with patch.object(transfer, "publish", side_effect=OSError("interrupted")):
            with self.assertRaises(OSError):
                job.apply(self.tree, self.manifest)
        (self.web/"runtime-config.json").write_bytes((self.tree/"web/runtime-config.json").read_bytes())
        with patch.object(job, "verify_pair"):
            job.recover()
        self.assertEqual(json.loads((self.web/"runtime-config.json").read_bytes())["release"], RELEASE)

    def test_broken_baseline_after_prepare(self):
        job = self.prepare("frontend")
        (self.api/"release-id.txt").write_bytes(b"foreign")
        with self.assertRaises(ValueError):
            job.apply(self.tree, self.manifest)
        self.assertEqual((self.web/"index.html").read_bytes(), b"old index")
