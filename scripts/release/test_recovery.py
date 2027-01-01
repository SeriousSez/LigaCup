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
    def test_current_schema_snapshot_rejects_migration_or_target_drift(self):
        from staging_registration_ops import DATABASE, HISTORY, require_current_schema
        plan = dict(database=DATABASE, applied=HISTORY, pending=[])
        require_current_schema(plan)
        for change in (dict(database="other"), dict(pending=["extra"]), dict(applied=HISTORY[:-1]),
                       dict(applied=list(reversed(HISTORY))), dict(applied=HISTORY + ["extra"])):
            with self.assertRaises(ValueError):
                require_current_schema(plan | change)

    def test_frozen_inventory_includes_runtime_and_identity_columns(self):
        from unittest.mock import patch
        import rollout
        tables = {"Users": ["PasswordHash", "LastLoginUtc"], "RefreshTokens": ["Id"], "JobLease": ["Owner"]}
        with patch.object(rollout, "mysql_session") as session, \
                patch.object(rollout.rehearsal, "catalog", return_value=tables), \
                patch.object(rollout.rehearsal, "inventory", return_value={}) as inventory:
            rollout.businesses("test")
            query = session.return_value.__enter__.return_value
            query.assert_called_once_with("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY")
            inventory.assert_called_once_with(query, tables)
            self.assertIn("LastLoginUtc", tables["Users"])
            self.assertIn("RefreshTokens", tables)
            self.assertIn("Owner", tables["JobLease"])

    def test_snapshot_uses_verified_native_restore_without_an_upgrade_bundle(self):
        import hashlib
        import staging_registration_ops as ops
        from unittest.mock import patch
        rows = [{"id": 8}]
        baseline = {"ids": [8], "digest": hashlib.sha256(json.dumps(rows).encode()).hexdigest()}
        env = dict(REGISTRATION_OPERATION="snapshot", AGE_RECIPIENT="age1test", RUNNER_TEMP="test",
                   REGISTRATION_BASELINE=json.dumps(baseline))
        plan = dict(database=ops.DATABASE, applied=ops.HISTORY, pending=[], charset="utf8mb4", collation="test")
        with tempfile.TemporaryDirectory() as tmp, patch.object(ops, "verify_ready") as ready, \
                patch.object(ops, "db_command", return_value=plan), \
                patch.object(ops.subprocess, "check_output", return_value=json.dumps(dict(target=ops.DATABASE, tournaments=rows))), \
                patch.object(ops.recovery, "snapshot", return_value="verified") as snapshot, \
                patch.object(ops.subprocess, "run") as encrypt, patch.object(ops, "digest", return_value="encrypted"):
            proof = ops.preflight("target", env, "release", Path(tmp))
            ready.assert_called_with("target", env, "release", ops.HISTORY[-1])
            self.assertEqual(ready.call_count, 2)
            self.assertIsNone(snapshot.call_args.args[-1])
            self.assertEqual(encrypt.call_args.args[0][:3], ["age", "-r", env["AGE_RECIPIENT"]])
            self.assertEqual(proof["restore"], {"history": ops.HISTORY, "pending": []})
            self.assertEqual(proof["dumpSha256"], "verified")
            plan["pending"] = ["unexpected"]
            with self.assertRaises(ValueError):
                ops.preflight("target", env, "release", Path(tmp))
            snapshot.assert_called_once()

    def test_mail_outcomes_are_read_only_scoped_and_redacted(self):
        from unittest.mock import Mock
        from staging_registration_ops import MAIL_LIMITS, submission_results
        from transport import Directory
        site = Mock(staging=True, part="api")
        site.read.return_value = json.dumps([
            dict(Id="a"*32, Result="Accepted", User="private"),
            dict(Id="b"*32, Result="provider private response"),
            dict(Id="c"*32, Result="Timeout")
        ]).encode()
        self.assertEqual(["Accepted", "Unconfirmed"], submission_results(site, "a"*32 + "," + "b"*32))
        site.read.assert_called_once_with(MAIL_LIMITS)
        with self.assertRaises(ValueError):
            submission_results(site, "*")
        with self.assertRaises(ValueError):
            Directory.check(site, MAIL_LIMITS, write=True)
        site.staging = False
        with self.assertRaises(ValueError):
            submission_results(site, "a"*32)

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
        from staging_registration_ops import CONFIG
        from transport import Directory
        scope = Mock(staging=True, part="api", root="/staging.api")
        with self.assertRaises(ValueError):
            Directory.check(scope, CONFIG, write=True)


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
                state = api / "App_Data/staging-mail"
                state.mkdir(parents=True)
                (state / "limits.json").write_text("[]")
                (state / "limits.lock").write_bytes(b"1")
                self.assertEqual(before["owners"], file_inventory(target, {}, release)["owners"])
                (state / "owner.txt").write_text("protected")
                self.assertNotEqual(before["owners"], file_inventory(target, {}, release)["owners"])
                (state / "owner.txt").unlink()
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
                with self.assertRaisesRegex(ValueError, "no staging maintenance files"):
                    file_inventory(target, {}, release)


class ParticipationUpgradeTests(unittest.TestCase):
    def test_payment_indexes_foreign_keys_and_enforced_checks(self):
        from registration_rehearsal import check_financial_schema, INDEXES, FOREIGN_KEYS, CHECKS
        from unittest.mock import Mock
        groups = [s.strip().encode("ascii") for s in (INDEXES, FOREIGN_KEYS, CHECKS, "DeliveryAttempt NotificationId Notification Id")]
        self.assertEqual(check_financial_schema(Mock(side_effect=groups)),
                         dict(indexes=54, restrictForeignKeys=18, enforcedChecks=7))
        for i, (old, new) in enumerate([(b"UQ OpenRegistrationId", b"IX OpenRegistrationId"), (b"Id,RegistrationId", b"Id"),
                                        (b"1440", b"1441"), (b"NotificationId", b"Other")]):
            broken = groups.copy()
            broken[i] = broken[i].replace(old, new)
            with self.subTest(group=i), self.assertRaises(ValueError):
                check_financial_schema(Mock(side_effect=broken))

    def test_only_account_management_and_pending_appearance_migration_are_accepted(self):
        from registration_rehearsal import DATABASE, PREFIX, MIGRATIONS, validate_plan
        self.assertEqual(len(PREFIX), 19)
        self.assertEqual(PREFIX[-1], "20261231184403_AccountManagement")
        self.assertEqual(MIGRATIONS, ["20270101000011_PersonalAppearance"])
        plan = dict(database=DATABASE, applied=PREFIX, pending=MIGRATIONS)
        validate_plan(plan)
        for override in (dict(database="other"), dict(applied=PREFIX[1:]), dict(pending=MIGRATIONS + MIGRATIONS),
                         dict(pending=MIGRATIONS[1:]), dict(applied=PREFIX + ["extra"])):
            with self.assertRaises(ValueError):
                validate_plan(dict(plan, **override))

    def test_migration_pin_and_drain_match_the_installed_mail_worker(self):
        from registration_rehearsal import MIGRATIONS, PREFIX, HISTORY
        from rollout import drain
        from unittest.mock import Mock, patch
        workflow = (Path(__file__).resolve().parents[2] / ".github/workflows/release.yml").read_text(encoding="utf-8")
        self.assertIn(f"""test "$MIGRATION" = '{MIGRATIONS[-1]}'""", workflow)
        for history in (PREFIX, HISTORY):
            api = Mock()
            api.read.return_value = b"freeze"
            with patch("rollout.time.sleep") as sleep:
                drain(api, b"freeze", history)
                sleep.assert_called_once_with(55)
                api.put.assert_called_once_with("release-readonly.flag", b"freeze")

    def test_website_evidence_is_read_only_scoped_and_rejects_bad_inputs(self):
        from staging_registration_ops import website_evidence
        from unittest.mock import Mock, patch
        refs = ["LCQ-AAAA-" + n * 4 for n in "2345"]
        release = "a" * 40 + "-123456789-1"
        query = Mock(side_effect=[b"1", b"0"] * 4)
        with patch("registration_rehearsal.business_inventory", return_value={"digest": "post"}):
            self.assertEqual(website_evidence(query, release, refs)["synthetic"], 4)
        for call in query.call_args_list:
            self.assertTrue(call.args[0].startswith("SELECT COUNT(*)"))
        self.assertIn("liga6e-123456789-4@example.test", query.call_args_list[6].args[0])
        for bad in [refs[:3], [refs[0]] * 4, ["'"] + refs[1:]]:
            with self.assertRaises(ValueError):
                website_evidence(query, release, bad)
        with self.assertRaises(ValueError):
            website_evidence(Mock(return_value=b"0"), release, refs)

    def test_only_heartbeat_fields_vary_between_pump_runs(self):
        from registration_rehearsal import business_inventory
        from unittest.mock import patch
        for polling in (True, False):
            tables = {"RefreshTokens": [], "Users": ["LastLoginUtc", "PasswordHash"],
                      "JobLease": "Job Owner UntilUtc StartedUtc FinishedUtc LastTrigger Failures".split()}
            with patch("registration_rehearsal.catalog", return_value=tables), \
                 patch("registration_rehearsal.inventory", return_value={}):
                business_inventory(None, polling=polling)
                self.assertEqual(tables["Users"], ["PasswordHash"])
                self.assertTrue({"Job", "LastTrigger", "Failures"} <= set(tables["JobLease"]))
                self.assertEqual(len(tables["JobLease"]), 3 if polling else 7)

    def test_history_and_every_business_check_must_pass(self):
        from registration_rehearsal import check_upgrade, HISTORY, APPEARANCE_COLUMNS, ENQUIRY_COLUMNS, NULLABLE
        from registration_rehearsal import DUTY_INDEXES, DUTY_KEYS
        def verify(failure=None):
            def query(sql):
                if "MigrationId" in sql:
                    return "\n".join(HISTORY if failure != "history" else HISTORY[1:]).encode()
                if "STATISTICS" in sql:
                    return (DUTY_INDEXES if failure != "index" else DUTY_INDEXES.replace("UQ Digest", "IX Digest")).encode()
                if "REFERENTIAL_CONSTRAINTS" in sql:
                    return (DUTY_KEYS if failure != "fk" else DUTY_KEYS.replace("CASCADE", "RESTRICT")).encode()
                if "COLUMN_NAME,COLUMN_TYPE" in sql:
                    nullable = NULLABLE - {"Club"} if failure == "club" else NULLABLE
                    return "\n".join(f"{n}\t{t}\t{'YES' if n in nullable else 'NO'}\t"
                                     + ("utf8mb4_0900_bin" if t.startswith("varchar") else "-")
                                     for n, t in ENQUIRY_COLUMNS.items()).encode()
                if "Notification" in sql:
                    return b"" if failure == "reference" else b"varchar(24)\tYES\tutf8mb4_0900_bin"
                if "COLUMN_TYPE" in sql:
                    for column, size in APPEARANCE_COLUMNS.items():
                        if column in sql:
                            return b"" if column == failure else f"varchar({size})\tYES\tutf8mb4_0900_bin".encode()
                    return b"varchar(2)\tYES\tutf8mb4_0900_bin" if failure != "language" else b"varchar(2)\tNO\tutf8mb4_0900_bin"
                return b"1" if failure and f"FROM `{failure}`" in sql else b"0"
            check_upgrade(query)
        verify()
        for name in ("history", "language", "club", "reference", "index", "fk", "Users", *APPEARANCE_COLUMNS):
            with self.subTest(name=name), self.assertRaises(ValueError):
                verify(name)


class StagingMaintenanceTests(unittest.TestCase):
    def test_retired_window_operations_cannot_rewrite_staging_settings(self):
        from unittest.mock import patch
        from staging_registration_ops import main
        for operation in ("open", "close", "management-open", "management-close", "participants-open", "participants-close"):
            with self.subTest(operation=operation), tempfile.TemporaryDirectory() as tmp:
                env = dict(RUNNER_TEMP=tmp, REGISTRATION_OPERATION=operation)
                with patch("staging_registration_ops.setup", return_value=(None, env, "release")), \
                     patch("staging_registration_ops.Remote") as transport:
                    with self.assertRaisesRegex(ValueError, "Invalid maintenance operation"):
                        main()
                    transport.assert_not_called()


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
