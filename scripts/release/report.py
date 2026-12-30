"""Print non-secret evidence even if apply or automatic recovery failed."""
import json
import os
import subprocess
import time
from pathlib import Path


def maintenance_failure(action, detail):
    # The existing evidence artifact is public. Keep each action's diagnosis
    # encrypted separately so recovery cannot overwrite the original failure.
    try:
        folder = Path(os.environ["RUNNER_TEMP"]) / "ligacup-Staging"
        sealed = subprocess.run(["age", "-a", "-r", os.environ["AGE_RECIPIENT"]],
                                input=json.dumps(detail).encode(), capture_output=True, check=True, timeout=10)
        (folder / f"maintenance-{action}.age").write_bytes(sealed.stdout)
    except (KeyError, OSError, subprocess.SubprocessError):
        print("::warning::Private maintenance diagnostics unavailable.")


def main():
    folder = Path(os.environ["RUNNER_TEMP"]) / "ligacup-Staging"
    folder.mkdir(exist_ok=True, mode=0o700)
    journal, evidence = folder / "operation.json", folder / "evidence.json"
    state = json.loads(journal.read_bytes()) if journal.exists() else {}
    if not evidence.exists():
        failure = dict(phase=state.get("phase", "before verified recovery preparation"),
                       candidate=os.environ["GITHUB_SHA"], mode=os.environ["DEPLOY_MODE"],
                       seconds=state.get("seconds"), smoke="not certified", baseline=state.get("plan"))
        for action in ("prepare", "apply", "recover"):
            sealed = folder / f"maintenance-{action}.age"
            if sealed.is_file():
                failure.setdefault("maintenanceAge", {})[action] = sealed.read_text(encoding="ascii")
        evidence.write_text(json.dumps(failure, indent=2))
    doc = json.loads(evidence.read_bytes())
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a") as out:
        print(f"### Staging · {doc['mode']}\n", file=out)
        if doc["smoke"] == "passed":
            for p in ("web", "api"):
                item = doc["components"][p]
                result = "deployed and verified" if item["release"] == doc["release"] else "unchanged and verified"
                print(f"- {p} · {item['release']} · {result}", file=out)
            print("- Database · " + (", ".join(doc["pending"]) or "unchanged at " + doc["history"][-1]),
                  "- API restart · " + ("not required" if doc["mode"] == "frontend" else "completed"),
                  "- Recovery · encrypted verified artifact " + doc["backupArtifact"],
                  "- Compatibility, readiness, file checks and gated browser probes passed.", sep="\n", file=out)
        else:
            print("Release not certified. Last phase · " + doc["phase"], file=out)
            print("::error title=Staging requires review::Release not certified. Verify write freeze and operation lock before further action.")
        if "freezeStarted" in state:
            elapsed = int(time.time() - state["freezeStarted"])
            print(f"- Time since maintenance started at report time · {elapsed} s", file=out)
            if elapsed >= 600:
                print("::warning title=Prolonged staging maintenance::Over ten minutes since freeze began. Check the release receipt and availability.")
        for key, seconds in (doc.get("seconds") or {}).items():
            print(f"- {key} · {seconds:.2f} s", file=out)


if __name__ == "__main__":
    main()
