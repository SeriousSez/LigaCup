"""Read the native GitHub environment settings and the actual approval for this run."""
import json
import os
import sys
import urllib.request

from bundle import require


def reviewers(environment):
    require(environment["name"] == "production" and environment.get("deployment_branch_policy"),
            "Production environment branch protection is missing")
    ids = {int(r["reviewer"]["id"]) for rule in environment["protection_rules"] if rule["type"] == "required_reviewers"
           for r in rule["reviewers"] if r["type"] == "User"}
    require(ids, "Production requires a configured human environment reviewer")
    return ids


def approved(environment, reviews):
    allowed = reviewers(environment)
    relevant = [r for r in reviews if any(e["id"] == environment["id"] and e["name"] == "production" for e in r["environments"])]
    require(relevant and all(r["state"].lower() == "approved" for r in relevant)
            and any(r["user"]["type"] == "User" and r["user"]["id"] in allowed for r in relevant),
            "No matching human approval for this production environment and run")


def check(mode):
    env = os.environ
    require(env["GITHUB_REPOSITORY"] == "SeriousSez/LigaCup", "Unexpected repository")
    def get(path):
        url = "https://api.github.com/repos/SeriousSez/LigaCup/" + path
        req = urllib.request.Request(url, headers={"Authorization": "Bearer " + env["GH_TOKEN"],
                                                   "Accept": "application/vnd.github+json"})
        with urllib.request.urlopen(req, timeout=20) as response:
            return json.load(response)
    if mode == "bootstrap":
        run_id = str(int(env["STAGING_BOOTSTRAP_RUN_ID"]))
        run = get("actions/runs/" + run_id)
        require(run["path"] == ".github/workflows/release.yml" and run["event"] == "workflow_dispatch"
                and run["conclusion"] == "success" and run["head_branch"] in {"main", "feature/ligacup-2.0"},
                "A successful manually initiated staging run is required")
        jobs = get(f"actions/runs/{run_id}/jobs?per_page=100")["jobs"]
        require(any(j["name"] == "staging" and j["conclusion"] == "success" for j in jobs),
                "The bootstrap run did not deploy staging")
        return
    require(env["GITHUB_REF"] == "refs/heads/main" and env["GITHUB_REF_PROTECTED"] == "true"
            and env["GITHUB_RUN_ATTEMPT"] == "1" and env["GITHUB_EVENT_NAME"] == "workflow_dispatch",
            "Production requires a fresh protected-main dispatch")
    environment = get("environments/production")
    reviewers(environment)
    if mode == "approved":
        approved(environment, get("actions/runs/" + str(int(env["GITHUB_RUN_ID"])) + "/approvals"))
    else:
        require(mode == "rules", "Invalid approval mode")


if __name__ == "__main__":
    check(sys.argv[1])
