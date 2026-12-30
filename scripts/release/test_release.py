import json
import os
import shutil
import subprocess
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch
from xml.etree import ElementTree as ET

import bundle
import deploy
import policy
import registration_rehearsal as rehearsal
from transport import Directory, Target, listing_entries, replace_staging_file, verify_staging_replace


class LocalFiles:
    """FTPS operations backed by one test directory. Both environments share this account."""
    def __init__(self, path):
        self.base = path

    def local(self, path):
        result = self.base / path.lstrip("/")
        assert result.resolve().is_relative_to(self.base)
        return result

    def entries(self, path):
        with os.scandir(self.local(path)) as items:
            return {p.name: "dir" if p.is_dir(follow_symlinks=False) else "file" for p in items}

    def read(self, path, output):
        with self.local(path).open("rb") as source:
            shutil.copyfileobj(source, output)

    def store(self, path, stream):
        with self.local(path).open("xb") as dest:
            shutil.copyfileobj(stream, dest)

    def mkdir(self, path):
        self.local(path).mkdir()

    def rename(self, old, new):
        self.local(old).replace(self.local(new))

    def remove(self, path):
        self.local(path).unlink()

    def close(self):
        pass


class ProtectionTests(unittest.TestCase):
    def test_angular_chunk_hash_alphabet_is_limited_to_generated_scripts(self):
        for name in ("chunk-2CXUKPBR.js", "chunk--tkYCWDe.js", "chunk-CrbEbQ_P.js",
                     "chunk-B-CYuE-3.js", "main-NCSND6HT.js", "styles-JTTZROJS.css"):
            with self.subTest(name=name):
                bundle.artifact_name("web", name)
        for name in ("chunk-a_b.js", "chunk-1234567_9.js", "chunk-CrbEbQ_P.css",
                     "chunk-CrbEbQ_P.js.map", "chunk-CrbEbQ_P/other.js", "chunk-1234.567.js",
                     "main-CrbEbQ_P.js", "other-CrbEbQ_P.js", "node_modules/chunk-CrbEbQ_P.js"):
            with self.subTest(name=name), self.assertRaises(bundle.ReleaseError):
                bundle.artifact_name("web", name)

    def test_staging_smoke_requires_participants_and_disabled_guest_recovery(self):
        target = Target("Staging")
        flags = dict(enabled=True, staging=True, guestRecovery=False)
        manifest = dict(release="test", migrations=rehearsal.HISTORY)
        ready = dict(environment="Staging", release="test", migration=rehearsal.HISTORY[-1])

        def check(body, code=200, notifications=None):
            def http(host, path, gate=None):
                if not gate:
                    return 403, b"", {}
                if path == "/api/ready":
                    return 200, json.dumps(ready).encode(), {"X-Robots-Tag": "noindex"}
                if path == "/api/notifications/availability":
                    return 200, json.dumps(notifications or dict(version=1, guestRecovery=False)).encode(), {}
                self.assertEqual(path, "/api/account/availability")
                return code, json.dumps(body).encode(), {}
            with patch.object(deploy, "get", side_effect=http):
                deploy.smoke(target, manifest, None, "test", api_only=True)

        check(flags)
        for invalid in [dict(version=True, guestRecovery=False), dict(version=1), dict(version=1, guestRecovery=True)]:
            with self.assertRaises(bundle.ReleaseError):
                check(flags, notifications=invalid)
        for invalid in (dict(enabled=True, staging=True), dict(flags, enabled=False), dict(flags, staging=False),
                        dict(flags, guestRecovery=True), dict(flags, guestRecovery=0), dict(flags, extra=True)):
            with self.subTest(invalid=invalid), self.assertRaises(bundle.ReleaseError):
                check(invalid)
        with self.assertRaises(bundle.ReleaseError):
            check(flags, 403)

    def test_stripe_keys_are_excluded_from_release_and_non_staging_targets(self):
        from unittest.mock import Mock
        from rollout import STRIPE_FILE
        for part in bundle.PARTS:
            for name in (STRIPE_FILE, STRIPE_FILE.upper(), "assets/" + STRIPE_FILE):
                with self.assertRaises(bundle.ReleaseError):
                    bundle.artifact_name(part, name)
        for stage, part in ((False, "api"), (False, "web"), (True, "web")):
            with self.assertRaises(bundle.ReleaseError):
                Directory.check(Mock(staging=stage, part=part), STRIPE_FILE, write=True)
        Directory.check(Mock(staging=True, part="api"), STRIPE_FILE, write=True)
        workflow = (bundle.ROOT / ".github/workflows/release.yml").read_text()
        action = (bundle.ROOT / ".github/actions/deploy/action.yml").read_text()
        for marker in ("STRIPE_TEST", "stripe-test"):
            self.assertNotIn(marker, workflow + action)

    def test_mail_is_an_encrypted_staging_api_overlay_only(self):
        from unittest.mock import Mock
        from rollout import MAIL_FILE
        for part in bundle.PARTS:
            for name in (MAIL_FILE, MAIL_FILE.upper(), "assets/" + MAIL_FILE):
                with self.assertRaises(bundle.ReleaseError):
                    bundle.artifact_name(part, name)
        for stage, part in ((False, "api"), (False, "web"), (True, "web")):
            with self.assertRaises(bundle.ReleaseError):
                Directory.check(Mock(staging=stage, part=part), MAIL_FILE, write=True)
        Directory.check(Mock(staging=True, part="api"), MAIL_FILE, write=True)
        workflow = (bundle.ROOT / ".github/workflows/release.yml").read_text()
        before, staging = workflow.split("\n  staging:\n")
        before, header_job = before.split("\n  mail-headers-staging:\n")
        header_job, rest = header_job.split("\n  inspect-staging:\n")
        self.assertIn("github.event_name == 'workflow_dispatch'", header_job)
        self.assertIn("environment: staging", header_job)
        self.assertEqual(header_job.count("secrets."), 1)
        self.assertIn("secrets.SMTP_PASSWORD_STAGING", header_job)
        staging, after = staging.split("\n  review:\n")
        for old in ("SMTP_SIGNUP_STAGING", "SMTP_CHANGE_STAGING"):
            self.assertNotIn(old, workflow)
        self.assertNotIn("SMTP_PASSWORD_STAGING", before + rest + after)
        self.assertEqual(staging.count("secrets.SMTP_PASSWORD_STAGING"), 1)
        for name in ("MAIL_PROOF_KEY_STAGING", "MAIL_PREVIOUS_KEY_STAGING", "NOTIFICATION_TRIGGER_KEY_STAGING"):
            self.assertNotIn(name, before + rest + after)
            self.assertEqual(staging.count("secrets." + name), 1)

    def test_browser_runtime_and_local_maps_configuration_are_excluded_from_candidates(self):
        for part in bundle.PARTS:
            for path in ("maps.local.json", "runtime-config.json"):
                with self.subTest(part=part, path=path), self.assertRaises(bundle.ReleaseError):
                    bundle.artifact_name(part, path)

    def test_staging_gate_template_and_generated_overlay_use_utf8(self):
        template = Path(deploy.__file__).with_name("staging-login.aspx").read_bytes()
        self.assertTrue(template.startswith(b"\xef\xbb\xbf"))
        page = template.decode("utf-8-sig")
        for literal in ('Request.ContentEncoding = System.Text.Encoding.UTF8', 'ResponseEncoding="utf-8"', '<meta charset="utf-8">',
                        'Åbn staging', 'Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.'):
            self.assertIn(literal, page)
        with tempfile.TemporaryDirectory() as temp:
            tree = Path(temp)
            for part in ("web", "api"):
                (tree / part).mkdir()
                (tree / part / "web.config").write_bytes(
                    b'<configuration><system.webServer><aspNetCore hostingModel="outofprocess"/></system.webServer></configuration>')
            env = dict.fromkeys(("DB_CONNECTION", "JWT_KEY", "ADMIN_USERNAME", "ADMIN_EMAIL", "ADMIN_PASSWORD", "STAGING_GATE_KEY"), "fixture")
            deploy.overlays(tree, Target("Staging"), env, "local")
            self.assertEqual((tree / "web/staging-login.aspx").read_bytes(), template)

    def test_internal_review_media_is_excluded_from_all_archives(self):
        for part in bundle.PARTS:
            for path in ("assets/June.MP4", "assets/August.m4v", "assets/private-media/poster.png", "media/renamed-thumbnail.webp", "assets/hero.jpg", "assets/review.webm"):
                with self.subTest(part=part, path=path), self.assertRaises(bundle.ReleaseError):
                    bundle.artifact_name(part, path)

    def test_failed_install_restores_the_verified_file_and_keeps_iis_policy_in_place(self):
        with tempfile.TemporaryDirectory() as temp:
            fs = LocalFiles(Path(temp).resolve())
            root = fs.local("/staging")
            root.mkdir()
            old, new = root / "index.html", root / "ligacup-new.config"
            old.write_bytes(b"old index")
            new.write_bytes(b"new index")
            rename = fs.rename
            def refuse_install(source, destination):
                if source == "/staging/ligacup-new.config":
                    raise OSError("synthetic transfer failure")
                rename(source, destination)
            with patch.object(fs, "rename", side_effect=refuse_install), self.assertRaises(OSError):
                replace_staging_file(fs, "/staging/ligacup-new.config", "/staging/index.html", bundle.digest(old), bundle.digest(new))
            self.assertEqual(old.read_bytes(), b"old index")
            site = Target("Staging")
            (root / "ligacup-target.txt").write_text(site.marker("web"))
            config = root / "web.config"
            config.write_bytes(b"installed gate")
            with self.assertRaisesRegex(ValueError, "installed IIS access policy"):
                Directory(fs, site, "web").put("web.config", b"changed gate", bundle.digest(config))
            self.assertEqual(config.read_bytes(), b"installed gate")

    def test_only_reviewed_staging_holding_files_can_be_replaced_and_recovered(self):
        site = Target("Staging")
        with tempfile.TemporaryDirectory() as temp:
            fs = LocalFiles(Path(temp).resolve())
            for part, root in site.roots.items():
                folder = fs.local(root)
                folder.mkdir()
                (folder / "ligacup-target.txt").write_text(site.marker(part))
                (folder / "index.html").write_bytes(b"holding")
                (folder / "web.config").write_bytes(b"<configuration/>")
                allowed = {name: bundle.digest(folder / name) for name in ("index.html", "web.config")}
                backup = fs.base / part
                backup.mkdir()
                directory = Directory(fs, site, part)
                self.assertFalse(deploy.previous(directory, part, site, backup, allowed, allowed))
                self.assertEqual((backup / "web.config").read_bytes(), b"<configuration/>")
                (folder / "web.config").write_bytes(b"changed")
                second = fs.base / (part + "-changed")
                second.mkdir()
                with self.assertRaises(ValueError):
                    deploy.previous(directory, part, site, second, allowed, allowed)
            verify_staging_replace(fs, site)
            self.assertFalse(list(fs.base.rglob("ligacup-check-*.config")))

    def test_list_fallback_preserves_file_types_and_rejects_ambiguous_metadata(self):
        dos = "12-12-26  08:15AM       <DIR>          staging.api"
        self.assertEqual(listing_entries([dos, "12-12-2026  08:16AM               42 ligacup-target.txt"]),
                         {"staging.api": "dir", "ligacup-target.txt": "file"})
        self.assertEqual(listing_entries(["lrwxrwxrwx 1 ftp ftp 9 Dec 12 08:10 staging -> elsewhere"]),
                         {"staging": "link"})
        for unsafe in ([dos, dos], ["unrecognized directory metadata"], [dos.replace("staging.api", "../api")],
                       [dos.replace("<DIR>", "<JUNCTION>")]):
            with self.assertRaises(ValueError):
                listing_entries(unsafe)

    def test_selected_targets_and_cross_environment_paths(self):
        for root in ("", None, "/staging", "/staging.api", "/api", "/ligacup", "/ligacup.api", "/a/../staging"):
            with self.subTest(root=root), self.assertRaises(ValueError):
                Target("Production", root)
        with tempfile.TemporaryDirectory() as temp:
            fs = LocalFiles(Path(temp).resolve())
            stage, prod = Target("Staging"), Target("Production", "/")
            for site in (stage, prod):
                for part, root in site.roots.items():
                    fs.local(root).mkdir(exist_ok=True)
                    (fs.local(root) / "ligacup-target.txt").write_text(site.marker(part))
                    directory = Directory(fs, site, part)
                    original = fs.local(root) / "Web.Config"
                    original.write_bytes(b"existing IIS rules")
                    with self.assertRaises(ValueError):
                        directory.put("web.config", b"replacement")
                    self.assertEqual(original.read_bytes(), b"existing IIS rules")
                    for name in ("../index.html", "/api/web.config", "staging/index.html", "staging.api/web.config",
                                 "wwwroot/uploads/keep.png", "ligacup-target.txt"):
                        with self.subTest(site=site.env, part=part, name=name), self.assertRaises(ValueError):
                            directory.put(name, b"wrong")
            fs.local("/staging/ligacup-target.txt").write_text(prod.marker("web"))
            with self.assertRaises(ValueError):
                Directory(fs, stage, "web")

    def test_approval_is_specific_to_user_environment_and_run(self):
        env = dict(name="production", id=2, deployment_branch_policy={"protected_branches": True},
                   protection_rules=[dict(type="required_reviewers", reviewers=[dict(type="User", reviewer={"id": 13})])])
        def review(who=13, environment=2, state="approved", kind="User"):
            return dict(state=state, environments=[dict(id=environment, name="production")], user=dict(id=who, type=kind))
        policy.approved(env, [review()])
        for bad in ([], [review(12)], [review(environment=1)], [review(state="rejected")], [review(kind="Bot")]):
            with self.assertRaises(ValueError):
                policy.approved(env, bad)
        with self.assertRaises(ValueError):
            policy.reviewers(dict(env, protection_rules=[]))
        with patch.dict(os.environ, {"GITHUB_REPOSITORY": "SeriousSez/LigaCup", "GITHUB_REF": "refs/heads/feature/ligacup-2.0"}):
            with self.assertRaises(ValueError):
                policy.check("approved")

    def test_missing_auth_migration_or_backup_configuration_fails(self):
        env = {k: "synthetic" for k in ("FTP_SERVER", "CONFIRMED_FTP_HOST", "FTP_USERNAME", "FTP_PASSWORD", "DB_CONNECTION",
                                         "ADMIN_USERNAME", "ADMIN_EMAIL", "ADMIN_PASSWORD")}
        env.update(JWT_KEY="x"*40, AGE_RECIPIENT="age1"+"a"*58, STAGING_GATE_KEY="a"*64, APPROVED_MIGRATION="approved")
        site, manifest = Target("Staging"), {"migrations": ["approved"]}
        deploy.validate(env, site, manifest)
        for key in env:
            with self.subTest(key=key), self.assertRaises(ValueError):
                deploy.validate(dict(env, **{key: ""}), site, manifest)
        with self.assertRaises(ValueError):
            deploy.validate(dict(env, APPROVED_MIGRATION="previous"), site, manifest)


@unittest.skipUnless(os.environ.get("TEST_CANDIDATE"), "Set TEST_CANDIDATE to a built release directory")
class CandidateTests(unittest.TestCase):
    def test_stripe_test_seal_rejects_live_and_keeps_keys_out_of_payload(self):
        from rollout import STRIPE_FILE
        tree = self.root / "tree"
        bundle.verify(self.candidate, self.sha, self.manifest["commit"], tree)
        self.assertFalse(any(tree.rglob(STRIPE_FILE)))
        output = self.root / STRIPE_FILE
        command = ["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"), "seal-staging-stripe",
                   self.manifest["release"], str(output)]
        for valid in (False, True):
            key = ("sk_test_" if valid else "sk_live_") + "z" * 24
            signing = "whsec_" + "w" * 24
            settings = json.dumps([dict(Organization=1, Version=1, Account="acct_fixture1",
                                        SecretKey=key, SigningSecret=signing)])
            run = subprocess.run(command, env=dict(os.environ, JWT_KEY="s" * 48, STRIPE_TEST=settings),
                                 capture_output=True)
            self.assertEqual(valid, run.returncode == 0)
            self.assertEqual(valid, output.exists())
            for value in (key, signing):
                self.assertNotIn(value.encode(), run.stdout + run.stderr + (output.read_bytes() if valid else b""))

    def test_release_tool_seals_mail_before_transfer(self):
        from rollout import MAIL_FILE
        tree = self.root / "tree"
        bundle.verify(self.candidate, self.sha, self.manifest["commit"], tree)
        self.assertFalse(any(tree.rglob(MAIL_FILE)))
        output = self.root / MAIL_FILE
        command = ["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"), "seal-staging-mail",
                   self.manifest["release"], str(output)]
        env = dict(os.environ, JWT_KEY="s" * 48, Email__Mode="StagingSmtp", Email__Password="fixture-only-do-not-log",
                   MailKeys__Current="p"*64, Notifications__TriggerKey="t"*64, Notifications__ExternalOnly="true")
        for override in (dict(Email__Password=""), dict(MailKeys__Current=""), dict(Notifications__TriggerKey="p"*64), {}):
            valid = not override
            run = subprocess.run(command, env=dict(env, **override), capture_output=True)
            self.assertEqual(valid, run.returncode == 0)
            self.assertEqual(valid, output.exists())
            for name in ("Email__Password", "MailKeys__Current", "Notifications__TriggerKey"):
                self.assertNotIn(env[name].encode(), run.stdout + run.stderr + (output.read_bytes() if valid else b""))

    def setUp(self):
        self.candidate = Path(os.environ["TEST_CANDIDATE"]).resolve()
        self.manifest = json.loads((self.candidate / "manifest.json").read_text())
        self.sha = bundle.digest(self.candidate / "manifest.json")
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()

    def test_candidate_has_the_reviewed_mysql_history(self):
        self.assertEqual(self.manifest["migrations"], rehearsal.HISTORY)

    def test_modified_archives_manifest_commit_and_affected_runtime_are_rejected(self):
        bad = self.root / "candidate"
        bad.mkdir()
        shutil.copy(self.candidate / "manifest.json", bad)
        (bad / "api.zip").write_bytes(b"changed")
        for checksum, commit in ((self.sha, self.manifest["commit"]), ("0"*64, self.manifest["commit"]), (self.sha, "0"*40)):
            with self.assertRaises(ValueError):
                bundle.verify(bad, checksum, commit, self.root / "out")
        tree = self.root / "good"
        bundle.verify(self.candidate, self.sha, self.manifest["commit"], tree)
        path = tree / "api/LigaCup.API.runtimeconfig.json"
        config = json.loads(path.read_text())
        config["runtimeOptions"]["includedFrameworks"][0]["version"] = "10.0.14"
        path.write_text(json.dumps(config))
        with self.assertRaises(ValueError):
            bundle.check_runtime(tree / "api")

    def test_promote_same_bytes_recover_previous_files_and_keep_media(self):
        fsroot = self.root / "ftp"
        fsroot.mkdir()
        fs = LocalFiles(fsroot)
        target_sites = [Target("Staging"), Target("Production", "/")]
        key = self.root / "recovery.key"
        subprocess.run(["age-keygen", "-o", str(key)], check=True, capture_output=True)
        recipient = subprocess.check_output(["age-keygen", "-y", str(key)], text=True).strip()
        for target in target_sites:
            for part, root in target.roots.items():
                folder = fs.local(root)
                folder.mkdir(exist_ok=True)
                (folder / "ligacup-target.txt").write_text(target.marker(part))
                # A verified previous release and an unrelated, unmanaged file.
                prior = self.root / (target.env + part)
                prior.mkdir()
                (prior / "release-id.txt").write_text("a"*40 + "-1-1")
                deploy.deploy_files(Directory(fs, target, part), part, target, prior, "a"*40 + "-1-1")
                (folder / "owner.txt").write_text("preserve")
            media = fs.local(target.roots["api"]) / "wwwroot/uploads/rules"
            media.mkdir(parents=True)
            (media / "map.png").write_bytes(b"historical image")

        for target in target_sites:
            env = dict(os.environ, FTP_SERVER="ftp.example.test", CONFIRMED_FTP_HOST="ftp.example.test", FTP_USERNAME="test",
                       MAPS_BROWSER_KEY="synthetic-browser-only", FTP_PASSWORD="synthetic", DB_CONNECTION=target.database, JWT_KEY=target.env*8, ADMIN_USERNAME="user",
                       ADMIN_PASSWORD="synthetic", ADMIN_EMAIL="user@example.test", AGE_RECIPIENT=recipient,
                       APPROVED_MIGRATION=self.manifest["migrations"][-1], PRODUCTION_WEB_ROOT="/",
                       GITHUB_SHA=self.manifest["commit"], MANIFEST_SHA=self.sha, RUNNER_TEMP=str(self.root),
                       GITHUB_STEP_SUMMARY=str(self.root / "summary"))
            if target.env == "Staging":
                env["STAGING_GATE_KEY"] = "b"*64
                env["REGISTRATION_DATA_DIGEST"] = "b"*64
                env["REHEARSED_RELEASE"] = "a"*40 + "-1-1"
                (self.root / "ligacup-registration-migrate").touch()
            api = fs.local(target.roots["api"])
            web = fs.local(target.roots["web"])
            changes = []
            def database(mode, values, site, manifest, tree):
                changes.append(mode)
                self.assertEqual(site.database, values["DB_CONNECTION"])
                if mode == "apply":
                    self.assertTrue((api / "app_offline.htm").exists())
                    self.assertTrue((api / "release-readonly.flag").exists())
                    self.assertEqual("C"*64 if target.env=="Staging" else None,values.get("BACKED_UP_PUBLICATION_DIGEST"))
                return dict(database=site.database, existing=True, applied=rehearsal.PREFIX if site.env == "Staging" else [],
                            pending=rehearsal.MIGRATIONS if site.env == "Staging" else manifest["migrations"],
                            publicationDigest="C"*64 if target.env=="Staging" else None,
                            charset="utf8mb4", collation="utf8mb4_0900_bin")
            def snapshot(cnf, name, directory, charset, collation, on_restore=None):
                if target.env == "Staging":
                    self.assertIs(on_restore.func, rehearsal.rehearse)
                    (directory / "registration-rehearsal.json").write_text(json.dumps({
                        "afterMigration": {"digest": env["REGISTRATION_DATA_DIGEST"]}}))
                self.assertEqual(target.database, name)
                path = directory / "database.sql"
                path.write_bytes(b"synthetic database snapshot")
                return bundle.digest(path)
            def http(host, path, gate=None):
                self.assertIn(host, (target.api, target.host))
                if host == target.api and (api / "app_offline.htm").exists():
                    return 503, (api / "app_offline.htm").read_bytes(), {}
                if target.env == "Staging" and host == target.host and path == "/staging-login.aspx":
                    # IIS renders the page markup after the server-side declarations.
                    rendered = (web / "staging-login.aspx").read_text(encoding="utf-8-sig").split("</script>", 1)[1]
                    return 200, rendered.encode("utf-8"), {"Content-Type": "text/html; charset=utf-8"}
                if target.env == "Staging" and gate != env["STAGING_GATE_KEY"]:
                    if host == target.host:
                        return 302, b"", {"Location": "/staging-login.aspx"}
                    return 403, b"", {}
                headers = {"X-Robots-Tag": "noindex, nofollow"} if target.env == "Staging" else {}
                if host == target.api:
                    if (api / "app_offline.htm").exists():
                        return 503, (api / "app_offline.htm").read_bytes(), headers
                    if path == "/api/ready":
                        self.assertTrue((api / "release-readonly.flag").exists())
                        return 200, json.dumps(dict(environment=target.env, migration=env["APPROVED_MIGRATION"],
                                                    release=(api / "release-id.txt").read_text())).encode(), headers
                    if path == "/api/notifications/availability" and target.env == "Staging":
                        return 200, b'{"version":1,"guestRecovery":false}', headers
                    if path == "/api/account/availability" and target.env == "Staging":
                        return 200, b'{"enabled":true,"staging":true,"guestRecovery":false}', headers
                    self.assertEqual(path, "/api/tournaments")
                    return 200, b"[]", headers
                return 200, (web / (path.lstrip("/") or "index.html")).read_bytes(), headers
            # The normal workflow extracts candidate/ under its working directory.
            def verified(path, checksum, commit, dest):
                return original(self.candidate, checksum, commit, dest)
            original = bundle.verify
            with patch.object(rehearsal, "verify_live") as verify_live, \
                 patch.dict(os.environ, env, clear=True), patch.object(deploy, "Remote", return_value=fs), \
                 patch.object(deploy, "verify", side_effect=verified), patch.object(deploy, "db_command", side_effect=database), \
                 patch.object(deploy.recovery, "snapshot", side_effect=snapshot), patch.object(deploy, "get", side_effect=http):
                deploy.execute("prepare", target.env)
                with self.assertRaises(ValueError):
                    deploy.execute("apply", target.env)
                os.environ["RECOVERY_ARTIFACT_ID"] = "101"
                deploy.execute("apply", target.env)
            if target.env == "Staging":
                self.assertEqual(changes, ["plan", "plan", "apply"])
                self.assertEqual([call.kwargs["upgraded"] for call in verify_live.call_args_list], [False, True])
            else:
                self.assertEqual(changes, ["plan", "apply"])
                verify_live.assert_not_called()
            work = self.root / ("ligacup-" + target.env)
            archive = work / "test-recovered.tar.gz"
            subprocess.run(["age", "-d", "-i", str(key), "-o", str(archive), str(work / "recovery.age")], check=True)
            with tarfile.open(archive, "r:gz") as backup:
                self.assertEqual(backup.extractfile("recovery/api/wwwroot/uploads/rules/map.png").read(), b"historical image")
                self.assertEqual(backup.extractfile("recovery/web/release-id.txt").read().decode(), "a"*40 + "-1-1")
            evidence = json.loads((work / "evidence.json").read_text())
            self.assertEqual(evidence["manifest"], self.sha)
            self.assertFalse((api / "release-readonly.flag").exists())
            self.assertEqual((api / "wwwroot/uploads/rules/map.png").read_bytes(), b"historical image")
            self.assertEqual((web / "owner.txt").read_text(), "preserve")
            config = json.loads((web / "runtime-config.json").read_text())
            self.assertEqual(set(config), {"apiBaseUrl", "release", "mapsBrowserKey"} if target.env == "Staging" else {"apiBaseUrl", "release"})
            if target.env == "Staging":
                self.assertEqual(config["mapsBrowserKey"], "synthetic-browser-only")
            variables = {v.get("name"): v.get("value") for v in ET.parse(api / "web.config").iter("environmentVariable")}
            self.assertEqual(variables["Database__ExpectedName"], target.database)
            self.assertEqual(variables["Jwt__Issuer"], "LigaCup." + target.env)
            self.assertEqual(variables["Jwt__Audience"], "LigaCup.Clients." + target.env)
        for part, name in (("web", "index.html"), ("api", "LigaCup.API.dll")):
            self.assertEqual(*(bundle.digest(fs.local(site.roots[part]) / name) for site in target_sites))
