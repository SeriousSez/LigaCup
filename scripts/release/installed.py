"""Read the authenticated staging pair and bind a plan to that exact snapshot."""
import hmac
import json
import os
import re
import subprocess
import tempfile
import time
from pathlib import Path

import deploy
import planner
from bundle import RELEASE, require
from planner import PARTS, canonical, sha
from registration_rehearsal import KNOWN_BEFORE_MAIL
from transport import Directory, StagingRemote as Remote, Target

RECEIPT = "ligacup-deployment.config"
LOCK = "ligacup-operation.config"
RECORD = "ligacup-files.json"
LEGACY = "155db3613e077a0fc4d9b2084cdc42eecd6fbcff-50088753021-1"
# Exact FIX1 hashes from the accepted managed-files audit and immutable candidate.
ANCHOR = {
    "api": ("93f2f9693cb9c89a0344fb17ee49dd101c58e7cc87d1032d2c53e2d78499eae0",
            "1e5fc45e5e5fc067d6a499519f8f1d374d608a1bab0a81ee3e5eb7d7012cc77f"),
    "web": ("f813324de8e0f4ffa351a80d04a30101f71886a4c0a8e4d495795aa1dd895abd",
            "453d66bd1024332497a4a85675da5b054dcd1a79fca58e5f2ae1b566838b7d03"),
}


def sign(doc, env):
    key = hmac.digest(env["JWT_KEY"].encode(), b"LigaCup/Staging/deployment-receipts/v1", "sha256")
    return canonical(dict(receipt=doc, hmac=hmac.new(key, canonical(doc), "sha256").hexdigest()))


def decode(raw, env):
    doc = json.loads(raw)["receipt"]
    require(hmac.compare_digest(sign(doc, env), raw) and doc["environment"] == "Staging" and
            doc["database"] == Target("Staging").database and doc["smoke"] == "passed",
            "Unauthenticated or incomplete staging receipt")
    return doc


def legacy():
    contract = planner.fingerprint(planner.inputs(LEGACY[:40]))
    return dict(history=KNOWN_BEFORE_MAIL, components={
        p: dict(release=LEGACY, inventory=hashes[0], archive=hashes[1], contract=contract,
                manifest="bac54f3efa7853c718540d12de43e5a3e9327f4e9aa5bab7c81a857b2020ad9f",
                artifact="17133017417") for p, hashes in ANCHOR.items()})


def guard(env):
    require(env["GITHUB_REPOSITORY"] == "SeriousSez/LigaCup" and
            env["GITHUB_REF"] in ("refs/heads/feature/ligacup-2.0", "refs/heads/main") and
            env["PRODUCTION_ENABLED"] == "false" and env["STAGING_ENABLED"] == "true" and
            (not env.get("APPROVED_STAGING_COMMIT") or env["APPROVED_STAGING_COMMIT"] == env["GITHUB_SHA"]),
            "Unexpected staging authorization")
    if env.get("FORCE_FULL") == "true":
        require(env["GITHUB_EVENT_NAME"] == "workflow_dispatch", "Manual staging override required")


def read_state(dirs, env, target, db, lock=None, offline=False, bridge=None):
    worker = None
    require(target.env == "Staging" and db["database"] == target.database and db["existing"] and
            not db.get("bootstrapOwnerId") and not db.get("bootstrapPlatformId"), "Unverified staging baseline")
    web, api = dirs["web"], dirs["api"]
    require(api.entry(api.root, "appsettings.Staging.json") is None, "Close staging maintenance")
    require((web.read(LOCK) if web.kind(LOCK) else None) == lock, "Unresolved release operation")
    if not offline:
        require(web.kind("ligacup-maintenance.aspx") is None, "Unresolved visitor maintenance")
        require(all(api.kind(n) is None for n in ("app_offline.htm", "release-readonly.flag")),
                "API maintenance in progress")
    raw = web.read(RECEIPT) if web.kind(RECEIPT) else None
    doc = decode(raw, env) if raw else legacy()
    components = doc["components"]
    transition = components["api"]["release"] == LEGACY
    if transition:
        require(components == legacy()["components"], "Legacy trust anchor changed")
    require(doc["history"] == db["applied"] and db["applied"], "Migration history disagrees with receipt")
    for p in PARTS:
        record = dirs[p].read(RECORD)
        info = json.loads(record)
        item = components[p]
        require(sha(record) == item["inventory"] and info["target"] == target.marker(p) and
                RELEASE.fullmatch(info["release"]) and info["release"] == item["release"] and
                all(re.fullmatch("[0-9a-f]{64}", item[field]) for field in ("archive", "manifest", "contract")),
                "Component provenance mismatch")
        for name in ("web.config", "release-id.txt", *(("runtime-config.json", "index.html") if p == "web"
                                                        else ("LigaCup.API.dll", "LigaCup.API.exe"))):
            data = dirs[p].read(name)
            if p == "web" and name == "index.html" and bridge:
                # The signed original must still match the archive and the live substitute
                # must match this operation byte-for-byte, with both API markers in force.
                require(lock and offline and data == bridge[0], "Unexpected holding entrypoint")
                data = bridge[1]
            require(sha(data) == info["files"][name], "Installed file does not match signed inventory")
            if name == "release-id.txt":
                require(data.decode().strip() == item["release"], "Embedded component identity mismatch")
            if name == "runtime-config.json":
                config = json.loads(data)
                require(config["release"] == item["release"] and config["apiBaseUrl"] == "https://" + target.api,
                        "Wrong browser release or destination")
    if not offline:
        for host, path, component in ((target.api, "/api/ready", "api"), (target.host, "/release-id.txt", "web")):
            code, data, headers = deploy.get(host, path, env["STAGING_GATE_KEY"])
            require(code == 200 and "noindex" in headers.get("X-Robots-Tag", ""), "Protected staging unavailable")
            item = components[component]
            if component == "web":
                require(data.decode().strip() == item["release"], "Wrong live staging frontend")
            else:
                require(json.loads(data) == dict(environment="Staging", release=item["release"], migration=db["applied"][-1])
                        and (transition or headers.get("X-LigaCup-Contract") == item["contract"]), "Wrong live staging API")
                worker = headers.get("X-LigaCup-Worker")
    external_only = env.get("EXTERNAL_JOBS_ONLY") == "true"
    plan = planner.calculate(env["GITHUB_SHA"], components, db["pending"],
                             transition or env.get("FORCE_FULL") == "true",
                             config.get("mapsBrowserKey", "") != env.get("MAPS_BROWSER_KEY", ""),
                             doc.get("externalJobsOnly", False) != external_only)
    plan["externalJobsOnly"] = external_only
    plan.update(previous=components, history=db["applied"], receipt=sha(raw) if raw else None,
                retained=doc.get("retained", {}))
    if plan["mode"] == "frontend" and worker:
        require(re.fullmatch("[0-9a-f]{32}", worker), "Unexpected API worker identity")
        plan["worker"] = worker
    return plan


def database(env, target, manifest, tree):
    with tempfile.TemporaryDirectory() as tmp:
        values = dict(env, MYSQL_OPTION_FILE=str(Path(tmp) / "mysql.cnf"))
        db = deploy.db_command("plan", values, target, manifest, tree)
    require(db["applied"] + db["pending"] == manifest["migrations"] and
            manifest["migrations"][-1] == env["APPROVED_MIGRATION"], "Unapproved migration plan")
    return db


def check(plan, env):
    require(sha(canonical(plan)) == env["PLAN_SHA"] and plan["mode"] == env["DEPLOY_MODE"],
            "Installed state changed after planning")


def describe(plan):
    lines = ["### Staging deployment plan", "", f"Mode **{plan['mode']}** · candidate {plan['candidate']}", ""]
    for part in ("web", "api"):
        names = plan["reasons"][part]
        detail = ", ".join(re.sub(r"[^a-zA-Z0-9_/ .-]", "?", n) for n in names[:4])
        if len(names) > 4:
            detail += f" and {len(names)-4} more inputs"
        action = ("selected · " + (detail or "coordinated safety requirement") if part in planner.MODES[plan["mode"]]
                  else "unchanged · identical effective inputs and contract")
        lines.append(f"- {part} from {plan['previous'][part]['release']} · {action}")
    lines += [f"- Database {plan['history'][-1]} · " + (", ".join(plan["pending"]) or "no pending migrations"),
              f"- Verified compatibility for the proposed pair · {plan['contract']}"]
    if plan["mode"] == "none":
        lines.append("- No application deployment necessary. No file transfer, backup, restart or migration.")
    return "\n".join(lines) + "\n"


def main():
    start = time.monotonic()
    env = dict(os.environ)
    guard(env)
    target = Target("Staging")
    tree = Path(env["RUNNER_TEMP"]) / "planner"
    migrations = json.loads(subprocess.check_output(["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"), "manifest"]))
    db = database(env, target, dict(migrations=migrations), tree)
    remote = Remote(env)
    try:
        plan = read_state({p: Directory(remote, target, p) for p in PARTS}, env, target, db)
    finally:
        remote.close()
    with open(env["GITHUB_OUTPUT"], "a") as out:
        print("mode=" + plan["mode"], "digest=" + sha(canonical(plan)),
              "migrate=" + str(bool(plan["pending"])).lower(), sep="\n", file=out)
    with open(env["GITHUB_STEP_SUMMARY"], "a") as out:
        print(describe(plan), f"\nHosted planning took {time.monotonic()-start:.1f} s.", file=out)


if __name__ == "__main__":
    try:
        main()
    except Exception as err:
        from bundle import ReleaseError
        raise SystemExit(str(err) if isinstance(err, ReleaseError) else
                         "Cannot establish staging baseline (" + type(err).__name__ + ")")
