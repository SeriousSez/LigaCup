"""Verify staging inventories and rehearse migrations for an attested release."""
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
from deploy import db_command, get
from installed import RECEIPT, LOCK, decode
from registration_rehearsal import BASELINE, DATABASE, HISTORY, MIGRATIONS, PREFIX, rehearse, validate_plan
from transport import Directory, StagingRemote as Remote, Target


CONFIG = "appsettings.Staging.json"
MAIL_LIMITS = "App_Data/staging-mail/limits.json"


def submission_results(site, requests):
    """Return bounded outcomes only for supplied opaque request IDs. Never export the ledger."""
    require(re.fullmatch(r"[a-f0-9]{32}(,[a-f0-9]{32}){0,2}", requests), "Invalid mail request IDs")
    require(site.staging and site.part == "api", "Wrong mail receipt target")
    data = site.read(MAIL_LIMITS)
    require(len(data) <= 65536, "Mail accounting size exceeded")
    entries = json.loads(data)
    allowed = {"Accepted", "Queued", "Busy", "AuthenticationFailed", "ConnectionFailed", "Timeout",
               "TemporaryRejection", "RecipientRejected", "PermanentRejection", "Failed", "Uncertain"}
    require(isinstance(entries, list) and len(entries) <= 60, "Invalid mail accounting")
    results = {item["Id"]: item["Result"] for item in entries if item["Result"] in allowed}
    return [results.get(i, "Unconfirmed") for i in requests.split(",")]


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


def require_current_schema(plan):
    require(plan["database"] == DATABASE and plan["pending"] == [] and plan["applied"] == HISTORY,
            "Expected the exact current staging schema with no pending migration")


def preflight(target, env, release, work):
    current = env["REGISTRATION_OPERATION"] == "snapshot"
    verify_ready(target, env, release, HISTORY[-1] if current else BASELINE)
    tree = Path(env["RUNNER_TEMP"]) / "registration-tools"
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        env["MYSQL_OPTION_FILE"] = str(folder / "client.cnf")
        plan = db_command("plan", env, target, {"migrations": MIGRATIONS}, tree)
        if current:
            require_current_schema(plan)
        else:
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
                                   None if current else partial(rehearse, executable=bundle))
        subprocess.run(["age", "-r", recipient, "-o", str(encrypted), str(folder / "database.sql")], check=True)
        if current:
            # The normal native verifier has already restored and re-dumped the database.
            # No EF bundle is built or invoked for a current-schema candidate.
            verify_ready(target, env, release, HISTORY[-1])
            proof = {"history": plan["applied"], "pending": plan["pending"]}
        else:
            proof = json.loads((folder / "registration-rehearsal.json").read_text())
        return {"sourceRelease": release, "inventoryDigest": invhash, "tournaments": len(rows),
                "dumpSha256": native, "encryptedSha256": digest(encrypted), "restore": proof}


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
            elif path not in managed and path not in ("ligacup-target.txt", "ligacup-files.json", RECEIPT):
                if site.part == "api" and path in (MAIL_LIMITS, MAIL_LIMITS + ".new", "App_Data/staging-mail/limits.lock"):
                    continue  # Mutable host runtime state, never transferred or replaced by release tools.
                hashes[path] = remote_digest(site.remote, directory + "/" + name)
    visit(site.root, "")
    return {"count": len(hashes), "sha256": hashlib.sha256(json.dumps(hashes, sort_keys=True).encode()).hexdigest()}


def file_inventory(target, env, release, source=False):
    verify_ready(target, env, release, BASELINE if source else MIGRATIONS[-1])
    remote = Remote(env)
    try:
        summaries, owners = {}, {}
        stdout_enabled = None
        web = Directory(remote, target, "web")
        require(not web.kind(LOCK) and not web.kind("ligacup-maintenance.aspx"),
                "File verification requires no staging maintenance files")
        doc = decode(web.read(RECEIPT), env) if web.kind(RECEIPT) else None
        if doc:
            require(doc["components"]["api"]["release"] == release and doc["history"] == (PREFIX if source else HISTORY),
                    "Wrong API or database baseline")
        for part in ("api", "web"):
            site = Directory(remote, target, part)
            if part == "api":
                require(all(site.entry(site.root, name) is None for name in (CONFIG, "app_offline.htm", "release-readonly.flag")),
                        "File verification requires no staging maintenance files")
            document = site.read("ligacup-files.json")
            record = json.loads(document)
            expected_release = doc["components"][part]["release"] if doc else release
            require(record["target"] == target.marker(part) and record["release"] == expected_release and
                    site.read("release-id.txt").decode().strip() == expected_release and
                    (not doc or hashlib.sha256(document).hexdigest() == doc["components"][part]["inventory"]),
                    "Installed file inventory mismatch")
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
            Directory(remote, target, "api").backup_media(root)
            media = {"/" + path.relative_to(root / "wwwroot").as_posix(): digest(path)
                     for path in root.rglob("*") if path.is_file()}
        fingerprint = hashlib.sha256(json.dumps(media, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
        verify_ready(target, env, release, MIGRATIONS[-1])
        evidence = {"release": release, "managed": summaries, "owners": owners, "uploads": len(media),
                    "mediaSha256": fingerprint, "applicationStdoutEnabled": stdout_enabled}
        if env.get("REVIEW_IDS"):
            evidence["submissions"] = submission_results(Directory(remote, target, "api"), env["REVIEW_IDS"])
        return evidence
    finally:
        remote.close()


def website_evidence(query, release, references):
    """Read-only post-test evidence. Never return contact data or change the approved baseline."""
    from registration_rehearsal import business_inventory
    block = "[23456789ABCDEFGHJKMNPQRSTUVWXYZ]{4}"
    require(RELEASE.fullmatch(release) and isinstance(references, list) and len(references) == 4 and
            all(isinstance(r, str) and re.fullmatch(f"LCQ-{block}-{block}", r) for r in references) and
            len(set(references)) == 4, "Expected four distinct synthetic enquiries")
    run = release.split("-")[1]
    for i, (reference, topic) in enumerate(zip(references, ["Tournament", "Tournament", "General", "Other"]), 1):
        fields = ("Club IS NOT NULL" if i <= 2 else
                  "Club IS NULL AND Message IS NOT NULL AND PreferredDate IS NULL AND Teams IS NULL "
                  "AND Ages IS NULL AND Format IS NULL")
        count = query(f"SELECT COUNT(*) FROM Enquiries WHERE Reference='{reference}' AND OrganizationId=1 "
                      f"AND Email='liga6e-{run}-{i}@example.test' AND Type='{topic}' AND {fields} "
                      "AND Status=0 AND Version=0")
        require(count.strip() == b"1", "Unexpected synthetic enquiry state")
        require(query(f"SELECT COUNT(*) FROM Notification WHERE EnquiryReference='{reference}'").strip() == b"0",
                "Unexpected notification without a website subscription")
    return {"synthetic": len(references), "inventory": business_inventory(query, polling=True)}


def database_checks(target, env, release, work, cleanup_requested):
    from registration_fixture_cleanup import cleanup, mysql_session, verify_inventory
    verify_ready(target, env, release, MIGRATIONS[-1])
    require(release.split("-")[0] == env["GITHUB_SHA"], "Wrong release for fixture verification")
    protected = json.loads(env["REGISTRATION_BASELINE"])["ids"]
    expected = env["REGISTRATION_DATA_DIGEST"]
    with tempfile.TemporaryDirectory() as tmp:
        env["MYSQL_OPTION_FILE"] = str(Path(tmp) / "client.cnf")
        plan = db_command("plan", env, target, {"migrations": MIGRATIONS}, Path(env["RUNNER_TEMP"]) / "registration-tools")
        require_current_schema(plan)
        with mysql_session(Path(env["MYSQL_OPTION_FILE"])) as query:
            if cleanup_requested:
                ledger = json.loads(env["FIXTURE_LEDGER"])
                slug = "liga5-int-" + release.split("-")[1] + "-cup"
                event = listing(target, env, slug)
                require(event["registrationEnabled"] is False and event["id"] in ledger["events"],
                        "Fixture cleanup requires a closed registration window")
                return cleanup(query, release, ledger, protected, expected)
            query("START TRANSACTION WITH CONSISTENT SNAPSHOT, READ ONLY")
            if env["REGISTRATION_OPERATION"] == "records":
                from registration_rehearsal import business_inventory
                return business_inventory(query, polling=True)
            if env["REGISTRATION_OPERATION"] == "enquiries":
                return website_evidence(query, release, json.loads(env["FIXTURE_LEDGER"]))
            return verify_inventory(query, expected)


def main():
    target, env, release = setup()
    op = env["REGISTRATION_OPERATION"]
    work = Path(env["RUNNER_TEMP"]) / "registration-evidence"
    work.mkdir(mode=0o700)
    if op in ("preflight", "snapshot"):
        proof = preflight(target, env, release, work)
    elif op in ("files", "source-owner"):
        proof = file_inventory(target, env, release, op == "source-owner")
    elif op in ("records", "compare", "enquiries", "cleanup"):
        proof = database_checks(target, env, release, work, op == "cleanup")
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
