"""Exercise the release dump verifier with two independent local MySQL 8.4 instances."""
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
