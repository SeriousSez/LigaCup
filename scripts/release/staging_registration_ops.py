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
from registration_rehearsal import BASELINE, DATABASE, HISTORY, MIGRATIONS, rehearse, validate_plan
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
        validate_plan(plan)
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


def management_policy(env, release, opening):
    from datetime import datetime, timezone
    from registration_fixture_cleanup import ids
    approval = json.loads(env["MANAGEMENT_APPROVAL"])
    events = json.loads(env["FIXTURE_ID"])
    protected = json.loads(env["REGISTRATION_BASELINE"])["ids"]
    require(ids(events) and ids(protected) and min(events) > max(protected) and 18 not in events,
            "Only new synthetic parent IDs are permitted")
    require(release.split("-")[0] == env["GITHUB_SHA"] and approval["release"] == release and
            ids(approval["ids"]) == ids(events) and approval["operator"] == env["GITHUB_ACTOR"] ==
            env["GITHUB_TRIGGERING_ACTOR"] and approval["operator"], "Management approval mismatch")
    start, end = [datetime.strptime(approval[k], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                  for k in ("startUtc", "endUtc")]
    require(start < end and (not opening or start <= datetime.now(timezone.utc) < end),
            "Outside approved management interval")
    payload = {"StagingRegistration": {"Enabled": True, "ManagementOnly": True,
               "ApprovedRelease": release, "TournamentIds": sorted(events), "ExpiresUtc": approval["endUtc"]},
               "Registration": {"Public": False, "Offers": False}}
    return sorted(events), json.dumps(payload, indent=2).encode()


def participant_policy(env, release, opening):
    from datetime import datetime, timedelta
    approval = json.loads(env["PARTICIPANT_APPROVAL"])
    events, _ = management_policy(dict(env, MANAGEMENT_APPROVAL=env["PARTICIPANT_APPROVAL"]), release, opening)
    start, end = [datetime.strptime(approval[k], "%Y-%m-%dT%H:%M:%SZ") for k in ("startUtc", "endUtc")]
    tester, reader = approval["testerSha256"], approval["readerSha256"]
    require(len(events) == 1 and events[0] > 26 and end - start <= timedelta(hours=2) and
            approval["organization"] == 7 and approval["slug"] == "liga5-int-" + release.split("-")[1] + "-cup" and
            all(re.fullmatch("[0-9a-f]{64}", v) for v in (tester, reader)) and tester != reader and
            re.fullmatch("[A-Za-z0-9+/]{734}==", approval["publicKey"]),
            "Invalid participant approval")
    recipients = [f"lc-{release.split('-')[1]}-{role}@example.test" for role in ("coach", "other", "changed")]
    payload = {"Accounts": {"Enabled": True, "ApprovedRelease": release, "ExpiresUtc": approval["endUtc"],
               "ResetMinutes": 2, "Acceptance": {"StartsUtc": approval["startUtc"], "TournamentId": events[0],
               "TesterSha256": tester, "ReaderSha256": reader, "Recipients": recipients,
               "Capture": "EncryptedMemory", "PublicKey": approval["publicKey"]}}}
    return events, json.dumps(payload, indent=2).encode()


def check_participants(target, env, release, slugs, opening):
    gate = env["STAGING_GATE_KEY"]
    verify_ready(target, env, release, MIGRATIONS[-1])
    path = "/api/account/availability"
    require(get(target.api, path)[0] == 403, "Missing tester gate")
    code, body, _ = get(target.api, path, gate)
    require(code == 200 and json.loads(body) == {"enabled": False}, "Unexpected ordinary tester access")
    require(get(target.api, "/api/staging/participant-capture", gate)[0] == (405 if opening else 404),
            "Unexpected capture route state")
    for slug in slugs:
        require(listing(target, env, slug)["registrationEnabled"] is False, "Registration exposed")
    return True


def verify_parents(target, env, release, events, participant=False):
    from registration_fixture_cleanup import ids, mysql_session
    with tempfile.TemporaryDirectory() as tmp:
        env["MYSQL_OPTION_FILE"] = str(Path(tmp) / "client.cnf")
        plan = db_command("plan", env, target, {"migrations": HISTORY}, Path(env["RUNNER_TEMP"]) / "registration-tools")
        require(plan["database"] == DATABASE and not plan["pending"] and plan["applied"] == HISTORY,
                "Unexpected management database")
        with mysql_session(Path(env["MYSQL_OPTION_FILE"])) as query:
            # Reject retained events and child competitions, including a child with its own listing.
            tag = "liga5-int-" + release.split("-")[1]
            rows = query("SELECT t.Id,t.Slug FROM Tournaments t JOIN Listings l ON t.Id=l.TournamentId "
                         f"WHERE t.Id IN ({ids(events)}) AND NOT EXISTS (SELECT 1 FROM ParticipationOffering p "
                         "WHERE p.CompetitionId=t.Id AND p.ListingId<>l.Id) ORDER BY t.Id")
            parents = [line.split("\t") for line in rows.decode("ascii").splitlines()]
            require([int(i) for i, _ in parents] == events and
                    all(re.fullmatch(tag + "-[a-z0-9-]+", slug) for _, slug in parents),
                    "Synthetic parent tournament mismatch")
            if participant:
                require(len(parents) == 1 and parents[0][1] == tag + "-cup" and
                        query(f"SELECT OrganizationId FROM Tournaments WHERE Id IN ({ids(events)})").strip() == b"7",
                        "Unapproved participant fixture")
            return [slug for _, slug in parents]


def check_management(target, env, release, slugs, opening):
    gate = env["STAGING_GATE_KEY"]
    verify_ready(target, env, release, MIGRATIONS[-1])
    require(get(target.api, "/api/ready")[0] == 403, "Missing tester gate")
    for slug in slugs:
        manual = "/api/admin/registrations/" + slug + "/manual/"
        require(get(target.api, manual)[0] == 403 and
                get(target.api, manual, gate)[0] == (401 if opening else 404),
                "Unexpected management authorization boundary")
        # A registered POST route would return 405 for GET. No participant request is submitted.
        for path in ("/api/listings/" + slug + "/registration/review", "/api/place-offers",
                     "/api/admin/registrations/" + slug + "/teams/1/offer-access"):
            require(get(target.api, path, gate)[0] == 404, "Participant or offer route present")
    return True


def management_window(target, env, release, opening, participant=False):
    policy = participant_policy if participant else management_policy
    check = check_participants if participant else check_management
    events, payload = policy(env, release, opening)
    slugs = verify_parents(target, env, release, events, participant) if opening else ([] if participant else ["closed-window-check"])
    if opening:
        check(target, env, release, slugs, False)
    remote = Remote(env)
    try:
        for part in ("web", "api"):
            site = RegistrationSettings(remote, target, part)
            record = json.loads(site.read("ligacup-files.json"))
            require(record["target"] == target.marker(part) and record["release"] == release and
                    site.read("release-id.txt").decode().strip() == release and CONFIG not in record["files"],
                    "Installed management release mismatch")
        api = site
        require(all(api.kind(name) is None for name in ("app_offline.htm", "release-readonly.flag")),
                "Maintenance already active")
        kind = api.kind(CONFIG)
        require(kind is None or (not opening and kind == "file" and api.read(CONFIG) == payload),
                "Unowned staging configuration")
        try:
            if opening or kind is not None:
                change_window(api, target, env, payload, opening)
            wait_for(lambda: check(target, env, release, slugs, opening))
            if opening:
                policy(env, release, True)
        except Exception:
            if opening and api.kind(CONFIG) == "file" and api.read(CONFIG) == payload and api.kind("app_offline.htm") is None:
                change_window(api, target, env, payload, False)
                wait_for(lambda: check(target, env, release, slugs, False))
            raise
        if participant:
            return {"release": release, "parents": events, "participants": opening, "operator": env["GITHUB_ACTOR"]}
        return {"release": release, "parents": events, "managementOnly": opening,
                "public": False, "offers": False, "operator": env["GITHUB_ACTOR"]}
    finally:
        remote.close()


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


def owner_inventory(site, managed):
    """Hash only unmanaged files in the two marker-verified staging roots. Never persist their names or bytes."""
    from bundle import safe_name
    from transport import remote_digest
    require(site.staging and site.root in ("/staging", "/staging.api"), "Unexpected inventory root")
    hashes = {}
    def visit(directory, prefix):
        for name, kind in site.remote.entries(directory).items():
            require(safe_name(name) and "/" not in name and kind in ("file", "dir"), "Unsafe owner entry")
            path = prefix + name
            if kind == "dir":
                if path == "logs" or (site.part == "api" and path == "wwwroot/uploads"):
                    continue
                visit(directory + "/" + name, path + "/")
            elif path not in managed and path not in ("ligacup-target.txt", "ligacup-files.json"):
                hashes[path] = remote_digest(site.remote, directory + "/" + name)
    visit(site.root, "")
    return {"count": len(hashes), "sha256": hashlib.sha256(json.dumps(hashes, sort_keys=True).encode()).hexdigest()}


def file_inventory(target, env, release, source=False):
    verify_ready(target, env, release, BASELINE if source else MIGRATIONS[-1])
    remote = Remote(env)
    try:
        summaries, owners = {}, {}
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
            owners[part] = owner_inventory(site, record["files"])
            if source:
                continue
            if part == "api":
                runtime = ElementTree.fromstring(site.read("web.config")).find(".//aspNetCore")
                require(runtime is not None, "Missing staging application host settings")
                stdout_enabled = runtime.get("stdoutLogEnabled", "").lower() == "true"
            for name, expected in record["files"].items():
                require(re.fullmatch("[0-9a-f]{64}", expected), "Invalid managed checksum")
                require(hashlib.sha256(site.read(name)).hexdigest() == expected, "Managed file checksum mismatch")
            summaries[part] = {"files": len(record["files"]), "inventorySha256": hashlib.sha256(document).hexdigest()}
        if source:
            verify_ready(target, env, release, BASELINE)
            return {"release": release, "owners": owners}
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            RegistrationSettings(remote, target, "api").backup_media(root)
            media = {"/" + path.relative_to(root / "wwwroot").as_posix(): digest(path)
                     for path in root.rglob("*") if path.is_file()}
        fingerprint = hashlib.sha256(json.dumps(media, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
        verify_ready(target, env, release, MIGRATIONS[-1])
        return {"release": release, "managed": summaries, "owners": owners, "uploads": len(media), "mediaSha256": fingerprint,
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
        require(plan["database"] == DATABASE and not plan["pending"] and plan["applied"] == HISTORY,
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
    elif op in ("files", "source-owner"):
        proof = file_inventory(target, env, release, op == "source-owner")
    elif op in ("participants-open", "participants-close"):
        proof = management_window(target, env, release, op == "participants-open", participant=True)
    elif op in ("compare", "cleanup"):
        proof = database_checks(target, env, release, work, op == "cleanup")
    elif op in ("management-open", "management-close"):
        proof = management_window(target, env, release, op == "management-open")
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
