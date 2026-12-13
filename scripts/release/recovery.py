"""Create a logical snapshot and prove that the same client can restore and re-dump it."""
import hashlib
import os
import re
import secrets
import subprocess
import time
import uuid

from bundle import digest, require

IMAGE = "mysql:8.4@sha256:76f0358884cb92d9a086d24e5671c38048d3fef40f2588703d73eb55392d6b69"
DUMP = ["--single-transaction", "--skip-lock-tables", "--no-tablespaces", "--set-gtid-purged=OFF",
        "--skip-comments", "--skip-dump-date", "--order-by-primary", "--hex-blob", "--routines", "--events", "--triggers",
        "--databases"]

# SHOW CREATE TABLE can spell the charset implied by an explicit collation
# differently after a restore. Only the leading declaration of a text column
# in top-level table DDL may lose this redundant clause. Keep data verbatim.
TABLE = re.compile(rb"CREATE TABLE `(?:``|[^`\r\n])+` \(\r?\n$")
COLUMN = re.compile(rb"^(  `(?:``|[^`\r\n])+` (?:var)?char\([0-9]+\)|"
                    rb"  `(?:``|[^`\r\n])+` (?:tiny|medium|long)?text)"
                    rb" CHARACTER SET ([a-z0-9_]+) COLLATE ([a-z0-9_]+)\b")


def logical_digest(path):
    h = hashlib.sha256()
    table = routine = False
    with path.open("rb") as stream:
        for line in stream:
            if line.startswith(b"DELIMITER "):
                routine = line.strip() != b"DELIMITER ;"
            if not routine and TABLE.fullmatch(line):
                table = True
            elif table and line.startswith(b")"):
                table = False
            elif table:
                match = COLUMN.match(line)
                if match and match[3].startswith(match[2] + b"_"):
                    line = match[1] + b" COLLATE " + match[3] + line[match.end():]
            h.update(line)
    return h.hexdigest()


def run(cmd, **kwargs):
    # Client errors can contain identifiers or SQL fragments. Return just the step on failure.
    result = subprocess.run(cmd, stderr=subprocess.PIPE, **kwargs)
    if result.returncode:
        phase = "dump" if "mysqldump" in cmd else "restore" if "mysql" in cmd else "container or encryption"
        codes = re.findall(rb"(?i)(?:error[: ]+|errno[: ]+)([0-9]{3,5})\b", result.stderr)
        code = codes[0].decode("ascii") if codes else str(result.returncode)
        require(False, f"Backup {phase} operation failed (code {code})")
    return result


def verify_dump(source, database, work, charset, collation, on_restore=None):
    name = "ligacup-restore-" + uuid.uuid4().hex
    require(database.isidentifier(), "Invalid restore database name")
    require(all(re.fullmatch(r"[a-z0-9_]+", v) for v in (charset, collation)), "Invalid server character settings")
    password = secrets.token_hex(32)
    env = dict(os.environ, MYSQL_ROOT_PASSWORD=password, MYSQL_PWD=password)
    run(["docker", "run", "--detach", "--name", name, "--network", "none", "-e", "MYSQL_ROOT_PASSWORD",
         IMAGE, "--event-scheduler=OFF", "--character-set-server=" + charset, "--collation-server=" + collation],
        env=env, stdout=subprocess.DEVNULL)
    try:
        base = ["docker", "exec", "-i", "-e", "MYSQL_PWD", name]
        for _ in range(90):
            probe = subprocess.run(base + ["mysql", "--protocol=socket", "-uroot", "-Nse", "SELECT 1"],
                                   env=env, capture_output=True)
            if probe.returncode == 0 and probe.stdout.strip() == b"1":
                # Wait until the temporary initialization server has exited.
                pid = subprocess.run(["docker", "exec", name, "cat", "/proc/1/comm"], capture_output=True)
                if pid.stdout.strip() == b"mysqld":
                    break
            time.sleep(2)
        else:
            raise ValueError("Restore verifier did not start")
        with source.open("rb") as sql:
            run(base + ["mysql", "-uroot"], env=env, stdin=sql, stdout=subprocess.DEVNULL)
        restored = work / "restored.sql"
        with restored.open("xb") as sql:
            run(base + ["mysqldump", "-uroot", *DUMP, database], env=env, stdout=sql)
        require(logical_digest(source) == logical_digest(restored), "Restore verification digest mismatch")
        restored.unlink()
        if on_restore is not None:
            on_restore(name, base, env, database, work)
    finally:
        subprocess.run(["docker", "rm", "-f", "-v", name], check=True, stdout=subprocess.DEVNULL)


def snapshot(cnf, database, destination, charset, collation, on_restore=None):
    sql = destination / "database.sql"
    with sql.open("xb") as output:
        run(["docker", "run", "--rm", "-v", f"{cnf.resolve()}:/run/ligacup.cnf:ro",
             "-v", "/etc/ssl/certs/ca-certificates.crt:/etc/ssl/certs/ca-certificates.crt:ro",
             IMAGE, "mysqldump", "--defaults-file=/run/ligacup.cnf", *DUMP, database], stdout=output)
    verify_dump(sql, database, destination, charset, collation, on_restore)
    return digest(sql)
