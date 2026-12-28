"""Check and remove one declared synthetic fixture in a single staging transaction."""
import json
import re
import secrets
import subprocess
from contextlib import contextmanager

from bundle import require
from recovery import IMAGE
from registration_rehearsal import DATABASE, business_inventory


@contextmanager
def mysql_session(cnf):
    args = ["docker", "run", "--rm", "-i", "-v", f"{cnf.resolve()}:/run/ligacup.cnf:ro",
            "-v", "/etc/ssl/certs/ca-certificates.crt:/etc/ssl/certs/ca-certificates.crt:ro",
            IMAGE, "mysql", "--defaults-file=/run/ligacup.cnf", "--batch", "--raw",
            "--skip-column-names", "--unbuffered", DATABASE]
    with subprocess.Popen(args, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL) as client:
        def query(statement):
            end = secrets.token_hex(16)
            client.stdin.write((statement + ";\nSELECT '" + end + "';\n").encode())
            client.stdin.flush()
            rows = []
            for line in client.stdout:
                if line.rstrip(b"\r\n") == end.encode():
                    return b"".join(rows)
                rows.append(line)
            raise ValueError("Verified MySQL operation failed")
        try:
            require(query("SELECT DATABASE()").strip() == DATABASE.encode(), "Unexpected live database")
            yield query
        finally:
            # Disconnect rolls back any uncommitted transaction, including a failed business comparison.
            client.stdin.close()
            client.wait(timeout=30)


def ids(values):
    require(isinstance(values, list) and len(values) <= 30 and len(set(values)) == len(values) and
            all(type(v) is int and 0 < v <= 2147483647 for v in values), "Invalid fixture IDs")
    return ",".join(str(v) for v in sorted(values))


def verify_inventory(query, expected):
    require(re.fullmatch("[0-9a-f]{64}", expected), "Missing approved restore fingerprint")
    info = business_inventory(query, polling=True)
    changed = info["digest"] != expected
    if changed:
        # Only sanitized table counts and digests can be logged.
        print("Observed business inventory", json.dumps(info, sort_keys=True), flush=True)
    require(not changed, "Business data differs from the migrated baseline")
    return info


def cleanup(query, release, ledger, protected, expected):
    tag = "liga5-int-" + release.split("-")[1]
    require(set(ledger) == {"org", "events", "users"} and type(ledger["org"]) is int and ledger["org"] > 0,
            "Incomplete fixture ledger")
    org = ledger["org"]
    events, users = ids(ledger["events"]), ids(ledger["users"])
    require(events and not set(ledger["events"]).intersection(protected), "Protected tournament in fixture ledger")
    query("SET TRANSACTION ISOLATION LEVEL SERIALIZABLE")
    query("START TRANSACTION")
    def count(table, where):
        return int(query(f"SELECT COUNT(*) FROM {table} WHERE {where}").strip())
    def remove(table, where):
        query(f"DELETE FROM {table} WHERE {where}")
    require(count("Organizations", f"Id={org} AND BINARY Slug='{tag}' AND BINARY Name='{tag}'") == 1,
            "Synthetic organization identity mismatch")
    require(count("Tournaments", f"OrganizationId={org}") == len(ledger["events"]) and
            count("Tournaments", f"OrganizationId={org} AND Id IN ({events}) AND BINARY Slug LIKE '{tag}-%'") ==
            len(ledger["events"]), "Synthetic tournament inventory mismatch")
    if users:
        require(count("Users", f"Id IN ({users}) AND BINARY Username LIKE '{tag}-%' AND (Email IS NULL OR Email LIKE '%@example.test')") ==
                len(ledger["users"]), "Synthetic account inventory mismatch")
        require(count("OrganizationMemberships", f"UserId IN ({users}) AND OrganizationId<>{org}") == 0,
                "Synthetic user has an unrelated membership")
    require(count("Registrations", f"OrganizationId={org} AND TournamentId NOT IN ({events})") == 0 and
            count("Registrations", f"TournamentId IN ({events}) AND OrganizationId<>{org}") == 0,
            "Cross-organization registration reference")
    require(count("Registrations", f"OrganizationId={org} AND Email NOT LIKE '%@example.test'") == 0,
            "Unexpected registration contact in fixture")
    require(count("Venues", f"OrganizationId={org}") == 0, "Unexpected shared venue in fixture")
    remove("Registrations", f"OrganizationId={org} AND TournamentId IN ({events})")
    remove("Matches", f"TournamentId IN ({events})")
    query(f"UPDATE Tournaments SET FirstHomeTeamId=NULL WHERE Id IN ({events})")
    remove("Listings", f"TournamentId IN ({events})")
    remove("Teams", f"TournamentId IN ({events})")
    remove("Groups", f"TournamentId IN ({events})")
    remove("Tournaments", f"Id IN ({events}) AND OrganizationId={org}")
    remove("Contacts", f"OrganizationId={org}")
    remove("CommandReceipts", f"OrganizationId={org}")
    remove("OrganizationMemberships", f"OrganizationId={org}")
    remove("Organizations", f"Id={org} AND BINARY Slug='{tag}'")
    if users:
        remove("Users", f"Id IN ({users})")
    info = verify_inventory(query, expected)
    query("COMMIT")
    return {"removed": ledger, "finalInventory": info}
