"""Exercise the release dump verifier with two independent local MySQL 8.4 instances."""
import json
import os
import subprocess
import tempfile
import unittest
import uuid
from pathlib import Path

from recovery import DUMP, logical_digest, verify_dump


class RegistrationFixtureTests(unittest.TestCase):
    def test_existing_tournament_cannot_be_cleaned(self):
        from registration_fixture_cleanup import cleanup
        with self.assertRaisesRegex(ValueError, "Protected tournament"):
            cleanup(lambda _: self.fail("SQL was reached"), "a"*40+"-12-1",
                    {"org": 1, "events": [2], "users": []}, [2], "0"*64)

    def test_invalid_or_duplicate_fixture_ids_are_rejected(self):
        from registration_fixture_cleanup import ids
        for supplied in ([0], [-1], [True], [1, 1], ["9"], [2147483648]):
            with self.assertRaises(ValueError):
                ids(supplied)

    def test_ordinary_release_transport_cannot_manage_registration_settings(self):
        from unittest.mock import Mock
        from staging_registration_ops import CONFIG, RegistrationSettings
        from transport import Directory
        scope = Mock(staging=True, part="api", root="/staging.api")
        with self.assertRaises(ValueError):
            Directory.check(scope, CONFIG, write=True)
        RegistrationSettings.check(scope, CONFIG, write=True)


    def test_closed_staging_file_inventory_includes_unreferenced_media(self):
        import hashlib
        import json
        from unittest.mock import patch
        from bundle import digest
        from staging_registration_ops import CONFIG, file_inventory
        from test_release import LocalFiles
        from transport import Target

        target = Target("Staging")
        release = "a" * 40 + "-42-1"
        with tempfile.TemporaryDirectory() as folder:
            remote = LocalFiles(Path(folder))
            for part in ("api", "web"):
                root = remote.local(target.roots[part])
                root.mkdir()
                (root / "ligacup-target.txt").write_text(target.marker(part))
                (root / "release-id.txt").write_text(release)
                (root / "web.config").write_text('<configuration><aspNetCore stdoutLogEnabled="false"/></configuration>')
                record = {name: digest(root / name) for name in ("web.config", "release-id.txt")}
                (root / "ligacup-files.json").write_text(json.dumps({"target": target.marker(part),
                                                                  "release": release, "files": record}))
            api = remote.local(target.roots["api"])
            upload = api / "wwwroot/uploads/rules/legacy.png"
            upload.parent.mkdir(parents=True)
            upload.write_bytes(b"synthetic upload")
            hashes = {"/uploads/rules/legacy.png": digest(upload)}
            expected = hashlib.sha256(json.dumps(hashes, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
            with patch("staging_registration_ops.Remote", return_value=remote), patch("staging_registration_ops.verify_ready"):
                (api / "owner.txt").write_text("private")
                before = file_inventory(target, {}, release, source=True)
                self.assertEqual(before["owners"]["api"]["count"], 1)
                self.assertNotIn("owner.txt", json.dumps(before))
                proof = file_inventory(target, {}, release)
                self.assertEqual(before["owners"], proof["owners"])
                (api / "owner.txt").write_text("different")
                self.assertNotEqual(before, file_inventory(target, {}, release, source=True))
                self.assertEqual((proof["uploads"], proof["mediaSha256"]), (1, expected))
                self.assertEqual(proof["managed"]["api"]["files"], 2)
                self.assertFalse(proof["applicationStdoutEnabled"])
                changed = remote.local(target.roots["web"]) / "web.config"
                changed.write_text("changed")
                with self.assertRaisesRegex(ValueError, "Managed file checksum mismatch"):
                    file_inventory(target, {}, release)
                (api / CONFIG).write_text("{}")
                with self.assertRaisesRegex(ValueError, "closed staging window"):
                    file_inventory(target, {}, release)


class ParticipationUpgradeTests(unittest.TestCase):
    def test_only_r2b_and_pending_accounts_migration_are_accepted(self):
        from registration_rehearsal import DATABASE, PREFIX, MIGRATIONS, validate_plan
        plan = dict(database=DATABASE, applied=PREFIX, pending=MIGRATIONS)
        validate_plan(plan)
        for override in (dict(database="other"), dict(applied=PREFIX[1:]), dict(pending=MIGRATIONS + MIGRATIONS),
                         dict(pending=MIGRATIONS[1:]), dict(applied=PREFIX + ["extra"])):
            with self.assertRaises(ValueError):
                validate_plan(dict(plan, **override))

    def test_history_and_every_business_check_must_pass(self):
        from registration_rehearsal import check_upgrade, HISTORY
        def verify(failure=None):
            def query(sql):
                if "MigrationId" in sql:
                    return "\n".join(HISTORY if failure != "history" else HISTORY[1:]).encode()
                return b"1" if failure and f"FROM `{failure}`" in sql else b"0"
            check_upgrade(query)
        verify()
        for name in ("history", "Users", "RegisteredTeams", "AccountTokens", "TeamMemberships", "ManagedTeams", "ProfileRevisions"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                verify(name)


class ManagementTests(unittest.TestCase):
    def setUp(self):
        self.release = "a"*40 + "-42-1"
        self.approval = dict(release=self.release, ids=[33, 35], operator="operator",
                             startUtc="2020-01-01T00:00:00Z", endUtc="2099-01-01T00:00:00Z")
        self.env = dict(GITHUB_SHA="a"*40, FIXTURE_ID="[33,35]", REGISTRATION_BASELINE='{"ids":[18,25]}',
                        GITHUB_ACTOR="operator", GITHUB_TRIGGERING_ACTOR="operator", GITHUB_RUN_ID="42",
                        MANAGEMENT_APPROVAL=json.dumps(self.approval))

    def test_participant_window_requires_its_own_scope_and_credentials(self):
        from datetime import datetime, timezone, timedelta
        from staging_registration_ops import participant_policy
        def stamp(minutes):
            return (datetime.now(timezone.utc) + timedelta(minutes=minutes)).strftime("%Y-%m-%dT%H:%M:%SZ")
        data = dict(self.approval, ids=[33], organization=7, slug="liga5-int-42-cup",
                    startUtc=stamp(-1), endUtc=stamp(90), testerSha256="a"*64, readerSha256="b"*64,
                    publicKey="A"*734+"==")
        def policy(opening=True, **changes):
            approved = dict(data, **changes)
            return participant_policy(dict(self.env, FIXTURE_ID=json.dumps(approved["ids"]),
                                      PARTICIPANT_APPROVAL=json.dumps(approved)), self.release, opening)
        events, payload = policy()
        self.assertEqual(events, [33])
        self.assertEqual(json.loads(payload)["Accounts"]["Acceptance"]["Recipients"],
                         ["lc-42-coach@example.test", "lc-42-other@example.test", "lc-42-changed@example.test"])
        for override in (dict(ids=[26]), dict(ids=[33, 35]), dict(operator="other"), dict(slug="liga5-int-40-cup"),
                         dict(endUtc=stamp(121)), dict(organization=1), dict(readerSha256="a"*64),
                         dict(publicKey="invalid"), dict(startUtc=stamp(-90), endUtc=stamp(-5))):
            with self.assertRaises(ValueError):
                policy(**override)
        self.assertEqual(policy(False, startUtc=stamp(-90), endUtc=stamp(-5))[0], [33])

    def test_separate_approval_cannot_be_replayed_or_widened(self):
        from staging_registration_ops import management_policy
        for override in (dict(operator="other"), dict(release="a"*40+"-42-2"), dict(ids=[33]),
                         dict(endUtc="2020-01-02T00:00:00Z")):
            env = dict(self.env, MANAGEMENT_APPROVAL=json.dumps(dict(self.approval, **override)))
            with self.assertRaises(ValueError):
                management_policy(env, self.release, True)
        for ids in ([18], [25], [0], [], [33, 33]):
            env = dict(self.env, FIXTURE_ID=json.dumps(ids),
                       MANAGEMENT_APPROVAL=json.dumps(dict(self.approval, ids=ids)))
            with self.assertRaises(ValueError):
                management_policy(env, self.release, True)

    def test_window_opens_both_sections_rolls_back_failure_and_preserves_unowned_files(self):
        from unittest.mock import patch
        from staging_registration_ops import management_window, CONFIG
        from test_release import LocalFiles
        from transport import Target
        target = Target("Staging")
        with tempfile.TemporaryDirectory() as tmp:
            remote = LocalFiles(Path(tmp))
            for part in ("web", "api"):
                folder = remote.local(target.roots[part])
                folder.mkdir()
                (folder / "ligacup-target.txt").write_text(target.marker(part))
                (folder / "release-id.txt").write_text(self.release)
                (folder / "ligacup-files.json").write_text(json.dumps(dict(target=target.marker(part),
                                                                          release=self.release, files={})))
            settings = folder / CONFIG
            def offline(*args):
                return 503, (folder / "app_offline.htm").read_bytes(), {}
            with patch("staging_registration_ops.Remote", return_value=remote), \
                 patch("staging_registration_ops.verify_parents", return_value=["liga5-int-42-cup"]), \
                 patch("staging_registration_ops.get", side_effect=offline), \
                 patch("staging_registration_ops.wait_for", side_effect=lambda check: self.assertTrue(check())), \
                 patch("staging_registration_ops.check_management", return_value=True) as boundary:
                def window(opening):
                    return management_window(target, self.env, self.release, opening)
                window(True)
                doc = json.loads(settings.read_bytes())
                self.assertEqual(doc["Registration"], {"Public": False, "Offers": False})
                self.assertEqual(doc["StagingRegistration"]["TournamentIds"], [33, 35])
                window(False)
                self.assertFalse(settings.exists())
                boundary.side_effect = [True, ValueError("unexpected route"), True]
                with self.assertRaisesRegex(ValueError, "unexpected route"):
                    window(True)
                self.assertFalse(settings.exists())
                self.assertFalse((folder / "app_offline.htm").exists())
                boundary.side_effect = None
                settings.write_text("owner")
                for opening in (True, False):
                    with self.assertRaises(ValueError):
                        window(opening)
                    self.assertEqual(settings.read_text(), "owner")


class DumpComparisonTests(unittest.TestCase):
    def test_only_redundant_text_column_charset_is_equivalent(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp) / "dump.sql"
            def identify(content):
                path.write_bytes(content)
                return logical_digest(path)
            sql = (b"CREATE TABLE `Scores` (\n  `Name` varchar(50) COLLATE utf8mb4_0900_bin DEFAULT NULL\n"
                   b") ENGINE=InnoDB;\nINSERT INTO `Scores` VALUES ('example');\n")
            full = sql.replace(b" COLLATE", b" CHARACTER SET utf8mb4 COLLATE")
            self.assertEqual(identify(sql), identify(full))
            for change in (full.replace(b"0900_bin", b"0900_ai_ci"), full.replace(b"example", b"different"),
                           full.replace(b"varchar(50)", b"varchar(20)"), full.replace(b"DEFAULT NULL", b"NOT NULL")):
                self.assertNotEqual(identify(sql), identify(change))


@unittest.skipUnless(os.environ.get("TEST_RECOVERY_DATABASE") == "1", "Requires disposable Compose integration container")
class RestoreTests(unittest.TestCase):
    def test_native_dump_restores_and_matches_canonical_redump(self):
        container = os.environ["LIGACUP_TEST_CONTAINER"]
        name = "ligacup_it_" + uuid.uuid4().hex
        env = dict(os.environ, MYSQL_PWD=os.environ["LIGACUP_MYSQL_TEST_PASSWORD"])
        base = ["docker", "exec", "-i", "-e", "MYSQL_PWD", container]
        def sql(statement):
            subprocess.run(base + ["mysql", "-uligacup_test", "--default-character-set=utf8mb4"],
                           env=env, input=statement.encode(), check=True, capture_output=True)
        sql("CREATE DATABASE " + name)
        try:
            sql(f"USE {name}; CREATE TABLE Scores (Id INT PRIMARY KEY, Name VARCHAR(50)); INSERT INTO Scores VALUES (42,'Øresund');")
            with tempfile.TemporaryDirectory() as temp:
                dump = Path(temp) / "database.sql"
                with dump.open("wb") as file:
                    subprocess.run(base + ["mysqldump", "-uligacup_test", *DUMP, name], env=env, stdout=file, check=True)
                verify_dump(dump, name, Path(temp), "utf8mb4", "utf8mb4_0900_bin")
        finally:
            sql("DROP DATABASE " + name)
