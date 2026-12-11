"""Reject new findings while reporting the reviewed LIGA3B dev-only remainder."""
import json
import sys
from pathlib import Path

report = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
baseline = json.loads(Path(__file__).with_name("reviewed-npm.json").read_text())
counts = report["metadata"]["vulnerabilities"]
print("Full npm audit:", counts)
rank = ["info", "low", "moderate", "high", "critical"]
for package, finding in report["vulnerabilities"].items():
    reviewed = baseline.get(package)
    if not reviewed or rank.index(finding["severity"]) > rank.index(reviewed["severity"]):
        raise SystemExit("Unreviewed npm finding: " + package)
    for via in finding["via"]:
        key = via if isinstance(via, str) else via["url"] + " " + via["range"]
        if key not in reviewed["via"]:
            raise SystemExit("Unreviewed npm dependency or advisory: " + package)
