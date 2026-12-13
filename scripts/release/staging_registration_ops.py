"""Operate the protected staging registration window for a single attested release."""
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
from functools import partial
from pathlib import Path
from xml.etree import ElementTree

import recovery
from bundle import RELEASE, digest, require
from deploy import db_command, get, marker, wait_for
from registration_rehearsal import BASELINE, DATABASE, MIGRATIONS, rehearse
from transport import Directory, Remote, Target


CONFIG = "appsettings.Staging.json"


class RegistrationSettings(Directory):
    """The maintenance operation owns exactly its new private staging settings file."""
    def check(self, name, write=False):
        if self.staging and self.part == "api" and self.root == "/staging.api" and name == CONFIG:
            return
        super().check(name, write)


def document(release, event_id):
    return json.dumps({"StagingRegistration": {"Enabled": True, "ApprovedRelease": release,
                                               "TournamentIds": [event_id]}}, indent=2).encode()


def status(target, gate):
    code, body, _ = get(target.api, "/api/ready", gate)
    require(code == 200, "Staging readiness failed")
    return json.loads(body)


def verify_ready(target, env, release, migration):
    require(status(target, env["STAGING_GATE_KEY"]) == {
        "release": release, "environment": "Staging", "migration": migration}, "Staging identity mismatch")


def listing(target, env, slug):
    code, body, _ = get(target.api, "/api/listings/" + slug, env["STAGING_GATE_KEY"])
    require(code == 200, "Synthetic event is missing or unpublished")
    return json.loads(body)


def setup():
    env = dict(os.environ)
    target = Target("Staging")
    release = env["INSTALLED_RELEASE"]
    require(env["GITHUB_REPOSITORY"] == "SeriousSez/LigaCup" and
            env["GITHUB_REF"] == "refs/heads/feature/ligacup-2.0" and
            env["APPROVED_STAGING_COMMIT"] == env["GITHUB_SHA"] and
            env["APPROVED_MIGRATION"] == MIGRATIONS[-1] and RELEASE.fullmatch(release),
            "Unapproved staging maintenance identity")
    return target, env, release


def preflight(target, env, release, work):
    verify_ready(target, env, release, BASELINE)
    tree = Path(env["RUNNER_TEMP"]) / "registration-tools"
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        env["MYSQL_OPTION_FILE"] = str(folder / "client.cnf")
        plan = db_command("plan", env, target, {"migrations": MIGRATIONS}, tree)
        require(plan["database"] == DATABASE and plan["applied"][-1:] == [BASELINE] and
                plan["pending"] == MIGRATIONS, "Unexpected preflight migration range")
        utility = tree / "db/LigaCup.ReleaseDb.dll"
        inventory = json.loads(subprocess.check_output(["dotnet", str(utility), "inventory", "Staging"], env=env))
        require(inventory["target"] == DATABASE, "Inventory target mismatch")
        rows = sorted(inventory["tournaments"], key=lambda r: r["id"])
        invhash = hashlib.sha256(json.dumps(rows, sort_keys=True, ensure_ascii=False).encode()).hexdigest()
        baseline = json.loads(env["REGISTRATION_BASELINE"])
        require(invhash == baseline["digest"] and [r["id"] for r in rows] == baseline["ids"], "Candidate publication inventory differs from the approved baseline")
        encrypted = work / "staging-before.sql.age"
        recipient = env["AGE_RECIPIENT"]
        require(recipient.startswith("age1"), "Missing staging recovery recipient")
        bundle = Path(env["RUNNER_TEMP"]) / "ligacup-registration-migrate"
        native = recovery.snapshot(Path(env["MYSQL_OPTION_FILE"]), DATABASE, folder, plan["charset"], plan["collation"],
                                   partial(rehearse, executable=bundle))
        subprocess.run(["age", "-r", recipient, "-o", str(encrypted), str(folder / "database.sql")], check=True)
        proof = json.loads((folder / "registration-rehearsal.json").read_text())
        return {"sourceRelease": release, "inventoryDigest": invhash, "tournaments": len(rows),
                "dumpSha256": native, "encryptedSha256": digest(encrypted), "restore": proof}


def change_window(api, target, env, payload, opening):
    offline = marker("registration-" + env["GITHUB_RUN_ID"])
    api.put("app_offline.htm", offline)
    try:
        def stopped():
            code, body, _ = get(target.api, "/api/ready")
            return code == 503 and offline in body
        wait_for(stopped)
        if opening:
            api.put(CONFIG, payload)
            require(api.read(CONFIG) == payload, "Staging configuration readback mismatch")
        else:
            require(api.read(CONFIG) == payload, "Staging registration file changed")
            api.remote.remove(api.path(CONFIG))
            require(api.kind(CONFIG) is None, "Staging registration file still present")
    finally:
        api.remove_marker("app_offline.htm", offline)


def set_window(target, env, release, opening):
    require(release.split("-")[0] == env["GITHUB_SHA"], "Installed release does not match the approved source")
    run_id = release.split("-")[1]
    event_id = int(env["FIXTURE_ID"])
    baseline = json.loads(env["REGISTRATION_BASELINE"])
    require(isinstance(baseline["ids"], list) and event_id > max(baseline["ids"], default=0), "Existing tournament is excluded")
    require(0 < event_id <= 2147483647, "Invalid synthetic tournament ID")
    slug = "liga5-int-" + run_id + "-cup"
    # The closed listing must resolve to the recorded synthetic ID. Other existing events are never selectable.
    if opening:
        observed = listing(target, env, slug)
        require(observed["id"] == event_id and observed["slug"] == slug, "Synthetic event identity mismatch")
        verify_ready(target, env, release, MIGRATIONS[-1])
    payload = document(release, event_id)
    remote = Remote(env)
    try:
        api = RegistrationSettings(remote, target, "api")
        record = json.loads(api.read("ligacup-files.json"))
        require(record["target"] == target.marker("api") and record["release"] == release and
                api.read("release-id.txt").decode().strip() == release and CONFIG not in record["files"],
                "Managed staging files identify a different deployment")
        require(api.kind("release-readonly.flag") is None and api.kind("app_offline.htm") is None,
                "Another maintenance operation is active")
        kind = api.kind(CONFIG)
        require(kind is None or kind == "file" and api.read(CONFIG) == payload,
                "An operator-managed configuration already exists")
        changed = opening != (kind == "file")
        try:
            if changed:
                change_window(api, target, env, payload, opening)
            wait_for(lambda: listing(target, env, slug)["registrationEnabled"] is opening)
            verify_ready(target, env, release, MIGRATIONS[-1])
        except Exception:
            if opening and api.kind(CONFIG) == "file" and api.read(CONFIG) == payload and api.kind("app_offline.htm") is None:
                change_window(api, target, env, payload, False)
            raise
        return {"release": release, "event": event_id, "enabled": opening}
    finally:
        remote.close()


def file_inventory(target, env, release):
    verify_ready(target, env, release, MIGRATIONS[-1])
    remote = Remote(env)
    try:
        summaries = {}
        stdout_enabled = None
        for part in ("api", "web"):
            site = RegistrationSettings(remote, target, part)
            if part == "api":
                require(all(site.kind(name) is None for name in (CONFIG, "app_offline.htm", "release-readonly.flag")),
                        "File verification requires a closed staging window")
            document = site.read("ligacup-files.json")
            record = json.loads(document)
            require(record["target"] == target.marker(part) and record["release"] == release and
                    site.read("release-id.txt").decode().strip() == release, "Installed file inventory mismatch")
            if part == "api":
                runtime = ElementTree.fromstring(site.read("web.config")).find(".//aspNetCore")
                require(runtime is not None, "Missing staging application host settings")
                stdout_enabled = runtime.get("stdoutLogEnabled", "").lower() == "true"
            for name, expected in record["files"].items():
                require(re.fullmatch("[0-9a-f]{64}", expected), "Invalid managed checksum")
                require(hashlib.sha256(site.read(name)).hexdigest() == expected, "Managed file checksum mismatch")
            summaries[part] = {"files": len(record["files"]), "inventorySha256": hashlib.sha256(document).hexdigest()}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            RegistrationSettings(remote, target, "api").backup_media(root)
            media = {"/" + path.relative_to(root / "wwwroot").as_posix(): digest(path)
                     for path in root.rglob("*") if path.is_file()}
        fingerprint = hashlib.sha256(json.dumps(media, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
        verify_ready(target, env, release, MIGRATIONS[-1])
        return {"release": release, "managed": summaries, "uploads": len(media), "mediaSha256": fingerprint,
                "applicationStdoutEnabled": stdout_enabled}
    finally:
        remote.close()


def database_checks(target, env, release, work, cleanup_requested):
    from registration_fixture_cleanup import cleanup, mysql_session, verify_inventory
    verify_ready(target, env, release, MIGRATIONS[-1])
    require(release.split("-")[0] == env["GITHUB_SHA"], "Wrong release for fixture verification")
    protected = json.loads(env["REGISTRATION_BASELINE"])["ids"]
    expected = env["REGISTRATION_DATA_DIGEST"]
    with tempfile.TemporaryDirectory() as tmp:
        env["MYSQL_OPTION_FILE"] = str(Path(tmp) / "client.cnf")
        plan = db_command("plan", env, target, {"migrations": MIGRATIONS}, Path(env["RUNNER_TEMP"]) / "registration-tools")
        require(plan["database"] == DATABASE and not plan["pending"] and plan["applied"][-3:] == MIGRATIONS,
                "Unexpected schema for fixture verification")
        with mysql_session(Path(env["MYSQL_OPTION_FILE"])) as query:
            if cleanup_requested:
                ledger = json.loads(env["FIXTURE_LEDGER"])
                slug = "liga5-int-" + release.split("-")[1] + "-cup"
                event = listing(target, env, slug)
                require(event["registrationEnabled"] is False and event["id"] in ledger["events"],
                        "Fixture cleanup requires a closed registration window")
                return cleanup(query, release, ledger, protected, expected)
            query("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY")
            return verify_inventory(query, expected)


def main():
    target, env, release = setup()
    op = env["REGISTRATION_OPERATION"]
    work = Path(env["RUNNER_TEMP"]) / "registration-evidence"
    work.mkdir(mode=0o700)
    if op == "preflight":
        proof = preflight(target, env, release, work)
    elif op == "files":
        proof = file_inventory(target, env, release)
    elif op in ("compare", "cleanup"):
        proof = database_checks(target, env, release, work, op == "cleanup")
    elif op in ("open", "close"):
        proof = set_window(target, env, release, op == "open")
    else:
        raise ValueError("Invalid maintenance operation")
    (work / "evidence.json").write_text(json.dumps(proof, indent=2) + "\n")


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        # Keep server replies, private rows, connection strings and SQL out of hosted logs.
        from bundle import ReleaseError
        raise SystemExit(str(exc) if isinstance(exc, ReleaseError) else
                         "Staging registration operation failed (" + type(exc).__name__ + ")")
