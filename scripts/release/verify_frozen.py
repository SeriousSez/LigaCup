"""Finish only the interrupted LIGA6B3 verification. Never install files or run migrations."""
import base64
import json
import tempfile
import time
import zlib
from datetime import datetime, timezone
from pathlib import Path

import deploy
import installed
import registration_rehearsal as rehearsal
import rollout
import staging_registration_ops as maintenance
import transfer
from bundle import digest, require, verify
from installed import LOCK, PARTS, RECEIPT, RECORD, canonical, sha

SOURCE = "ece4030921b06eea3583cf91ff6968a8bf994681"
RELEASE = SOURCE + "-52166757994-1"
ATTESTATION = "e735e2dcee5ccefe8c2d4ecc8f85da529d2fb6cbb99803ce928fb657fa66a4c3"


def main(folder):
    start = time.monotonic()
    target, env, release = maintenance.setup()
    installed.guard(env)
    require(release == RELEASE and env["GITHUB_EVENT_NAME"] == "workflow_dispatch", "Unexpected operation")
    raw = zlib.decompress(base64.b64decode(env.pop("VERIFIED_RECOVERY"), validate=True))
    require(sha(raw) == ATTESTATION, "Independent restore approval mismatch")
    approved = json.loads(raw)
    receipt = approved["receipt"]
    plan = receipt["baseline"]
    failed = json.loads(Path("incident/evidence.json").read_bytes())
    require(failed["phase"] == "verifying" and failed["smoke"] == "not certified"
            and failed["candidate"] == SOURCE and failed["baseline"] == plan and plan["mode"] == "full"
            and receipt["environment"] == "Staging" and receipt["database"] == target.database
            and receipt["release"] == release and receipt["previous"] == rehearsal.PREFIX
            and receipt["pending"] == rehearsal.MIGRATIONS, "Wrong failure or receipt")
    require(digest(Path("incident/recovery.age")) == receipt["encryptedSha256"], "Wrong recovery point")
    proof = receipt["registrationRehearsal"]
    require(proof["afterMigration"]["digest"] == env["REGISTRATION_DATA_DIGEST"], "Data approval mismatch")
    tree = folder / "payload"
    manifest = verify(Path("candidate"), receipt["manifest"], SOURCE, tree, "full")
    require(manifest["release"] == release and manifest["contract"] == plan["contract"]
            and manifest["migrations"] == rehearsal.HISTORY, "Wrong candidate")
    lock = canonical(dict(plan=sha(canonical(plan)), run="52166757994", attempt="1"))
    marker = deploy.marker(release)
    job = rollout.Rollout(dict(env, DEPLOY_MODE="full", PLAN_SHA=sha(canonical(plan))))

    def frozen(dirs):
        web, api = dirs["web"], dirs["api"]
        require(web.read(LOCK) == lock and api.read("release-readonly.flag") == marker
                and not api.kind("app_offline.htm") and not api.kind(rollout.STRIPE_FILE)
                and api.entry(api.root, maintenance.CONFIG) is None, "Wrong maintenance state")
        previous = web.read(RECEIPT)
        require(sha(previous) == plan["receipt"], "Prior receipt superseded")
        prior = installed.decode(previous, env)
        require(prior["components"] == plan["previous"] and prior["history"] == rehearsal.PREFIX
                and prior.get("retained", {}) == plan["retained"], "Prior pair mismatch")
        return {part: dirs[part].read(RECORD) for part in PARTS}

    def verify_database():
        cnf = folder / "db.cnf"
        db = deploy.db_command("plan", dict(env, MYSQL_OPTION_FILE=str(cnf)), target, manifest, tree)
        require(db["database"] == target.database and db["applied"] == rehearsal.HISTORY
                and not db["pending"], "Unexpected migration history")
        rehearsal.verify_live(cnf, proof, upgraded=True)
        require(rollout.businesses(cnf) == proof["afterMigration"], "Business comparison failed")
        cnf.unlink()

    with rollout.connections(env, target) as dirs:
        records = frozen(dirs)
    verify_database()
    print("Verified original lock, predecessor, migration history, schema and all rows", flush=True)
    components = {}
    retained = {**plan["retained"], **approved["bundles"]}
    for part in PARTS:
        info = json.loads(records[part])
        require(info["target"] == target.marker(part) and info["release"] == release, "Wrong file inventory")
        expected = deploy.files(tree / part)
        expected["web.config"] = approved["config"][part]
        if part == "api":
            # Mail is sealed per release. The API authenticates it on startup.
            expected[rollout.MAIL_FILE] = info["files"][rollout.MAIL_FILE]
        else:
            login = Path(deploy.__file__).with_name("staging-login.aspx").read_bytes().decode("utf-8-sig")
            expected["staging-login.aspx"] = sha(login.encode("utf-8-sig"))
            config = dict(apiBaseUrl="https://" + target.api, release=release)
            if env.get("MAPS_BROWSER_KEY"):
                config["mapsBrowserKey"] = env["MAPS_BROWSER_KEY"]
            expected["runtime-config.json"] = sha(json.dumps(config).encode())
            retained = {k: v for k, v in retained.items() if k not in expected}
        require(info["files"] == expected, "Installed file list differs from verified release")
        transfer.archive(env, target, part, folder / part, records[part])
        components[part] = dict(release=release, contract=manifest["contract"], inventory=sha(records[part]),
                                archive=manifest["archives"][part], manifest=receipt["manifest"], artifact="17999172151")
    job.verify_pair(folder, components, rehearsal.HISTORY)
    verify_database()
    with rollout.connections(env, target) as dirs:
        require(rollout.media(dirs["api"], folder / "media") == receipt["media"], "Media changed")
        require(frozen(dirs) == records, "Frozen installation changed")
        timing = {**failed["seconds"], "verification": round(time.monotonic() - start, 2)}
        doc = dict(receipt, candidate=SOURCE, components=components, history=rehearsal.HISTORY,
                   contract=manifest["contract"], retained=retained, smoke="passed", seconds=timing,
                   verifiedAt=datetime.now(timezone.utc).isoformat(), backupArtifact="18000160185",
                   resumedVerification=dict(run=env["GITHUB_RUN_ID"], commit=env["GITHUB_SHA"]))
        web = dirs["web"]
        web.put(RECEIPT, installed.sign(doc, env), plan["receipt"])
        require(installed.decode(web.read(RECEIPT), env) == doc and web.read(LOCK) == lock, "Readback failed")
        dirs["api"].remove_marker("release-readonly.flag", marker)
        require(web.read(LOCK) == lock, "Wrong operation lock")
        web.remote.remove(web.path(LOCK))
        require(not web.kind(LOCK) and not dirs["api"].kind("release-readonly.flag"), "Maintenance still active")
    work = Path(env["RUNNER_TEMP"]) / "registration-evidence"
    work.mkdir(exist_ok=True)
    (work / "evidence.json").write_bytes(canonical(doc))
    print("Verified signed receipt and released the original write freeze")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        main(Path(tmp))
