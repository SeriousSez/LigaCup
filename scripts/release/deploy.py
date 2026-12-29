"""Staging-first deployment. prepare and apply are separated by durable backup upload."""
import argparse
import hashlib
import http.cookiejar
import json
import os
import re
import ssl
import subprocess
import tarfile
import tempfile
import time
import traceback
import urllib.error
import urllib.parse
import urllib.request
import xml.etree.ElementTree as ET
from html.parser import HTMLParser
from functools import lru_cache
from pathlib import Path

import recovery
import registration_rehearsal
from bundle import RELEASE, ReleaseError, artifact_name, digest, require, verify
from transport import Directory, Remote, Target, initialize_staging_markers, verify_staging_replace


def validate(env, target, manifest):
    keys = ("FTP_SERVER", "CONFIRMED_FTP_HOST", "FTP_USERNAME", "FTP_PASSWORD", "DB_CONNECTION",
            "JWT_KEY", "ADMIN_USERNAME", "ADMIN_EMAIL", "ADMIN_PASSWORD", "AGE_RECIPIENT", "APPROVED_MIGRATION")
    require(all(env.get(k, "").strip() for k in keys), "Required environment settings are missing")
    require(len(env["JWT_KEY"]) >= 32 and re.fullmatch(r"age1(?:[0-9a-z]{58}|pq1[0-9a-z]{1952})", env["AGE_RECIPIENT"]),
            "Invalid signing key or backup recipient")
    require(env["APPROVED_MIGRATION"] == manifest["migrations"][-1], "Latest migration has not been approved")
    if target.env == "Staging":
        require(re.fullmatch(r"[a-f0-9]{64}", env.get("STAGING_GATE_KEY", "")), "Missing staging access gate")


def staging_web_access(root, server, password_hash):
    defaults = ET.SubElement(ET.SubElement(server, "defaultDocument", enabled="true"), "files")
    ET.SubElement(defaults, "clear")
    ET.SubElement(defaults, "add", value="index.html")
    settings = ET.SubElement(root, "appSettings")
    ET.SubElement(settings, "add", key="TesterPasswordHash", value=password_hash)
    web = ET.SubElement(root, "system.web")
    ET.SubElement(web, "httpCookies", httpOnlyCookies="true", requireSSL="true", sameSite="Strict")
    auth = ET.SubElement(web, "authentication", mode="Forms")
    ET.SubElement(auth, "forms", name="__Host-LigaCupStageWeb", loginUrl="/staging-login.aspx",
                  path="/", timeout="480", slidingExpiration="false", requireSSL="true",
                  cookieless="UseCookies", cookieSameSite="Strict", protection="All")
    ET.SubElement(ET.SubElement(web, "authorization"), "deny", users="?")
    login = ET.SubElement(root, "location", path="staging-login.aspx")
    ET.SubElement(ET.SubElement(ET.SubElement(login, "system.web"), "authorization"), "allow", users="*")
    modules = ET.SubElement(server, "modules")
    for name in ("FormsAuthentication", "UrlAuthorization"):
        ET.SubElement(modules, "remove", name=name)
        ET.SubElement(modules, "add", name=name, type="System.Web.Security." + name + "Module",
                      preCondition="integratedMode")


def overlays(tree, target, env, release):
    stage = target.env == "Staging"
    if stage:
        password_hash = hashlib.sha256(env["STAGING_GATE_KEY"].encode()).hexdigest()
        # Classic ASP.NET detects the source encoding from its BOM. Set it in
        # the generated overlay even when an editor saves the template without one.
        template = Path(__file__).with_name("staging-login.aspx").read_bytes().decode("utf-8-sig")
        if (tree / "web").is_dir():
            (tree / "web/staging-login.aspx").write_bytes(template.encode("utf-8-sig"))
    for part in ("api", "web"):
        path = tree / part / "web.config"
        if not (tree / part).is_dir():
            continue
        root = ET.parse(path).getroot()
        server = root.find("system.webServer")
        require(server is not None, "IIS template missing")
        root.remove(server)
        ET.SubElement(root, "location", path=".", inheritInChildApplications="false").append(server)
        rewrite = server.find("rewrite")
        if rewrite is None:
            rewrite = ET.SubElement(server, "rewrite")
        rules = rewrite.find("rules")
        if rules is None:
            rules = ET.SubElement(rewrite, "rules")
        def deny(name, variable, pattern):
            rule = ET.Element("rule", name=name, stopProcessing="true")
            rules.insert(0, rule)
            ET.SubElement(rule, "match", url=".*")
            ET.SubElement(ET.SubElement(rule, "conditions"), "add", input=variable, pattern=pattern, negate="true", ignoreCase="false")
            ET.SubElement(rule, "action", type="CustomResponse", statusCode="403", statusReason="Forbidden")
        deny("LigaCup hostname", "{HTTP_HOST}", "^" + re.escape(target.api if part == "api" else target.host) + "(:443)?$")
        deny("Require origin TLS", "{HTTPS}", "^(?:ON|on)$")
        if stage:
            if part == "web":
                staging_web_access(root, server, password_hash)
            headers = server.find("httpProtocol/customHeaders")
            if headers is None:
                headers = ET.SubElement(ET.SubElement(server, "httpProtocol"), "customHeaders")
            ET.SubElement(headers, "remove", name="X-Robots-Tag")
            ET.SubElement(headers, "add", name="X-Robots-Tag", value="noindex, nofollow")
        if part == "api":
            runtime = server.find("aspNetCore")
            require(runtime is not None and runtime.get("hostingModel", "").lower() == "outofprocess", "Unexpected IIS API template")
            runtime.set("stdoutLogEnabled", "false")
            values = ET.SubElement(runtime, "environmentVariables")
            config = {"ASPNETCORE_ENVIRONMENT": target.env, "AllowedHosts": target.api,
                      "Release__Id": release, "Database__Provider": "MySql", "Database__ExpectedName": target.database,
                      "ConnectionStrings__LigaCupMySql": env["DB_CONNECTION"], "Jwt__Issuer": "LigaCup." + target.env,
                      "Jwt__Audience": "LigaCup.Clients." + target.env, "Jwt__Key": env["JWT_KEY"],
                      "Admin__Username": env["ADMIN_USERNAME"], "Admin__Email": env["ADMIN_EMAIL"],
                      "Admin__Password": env["ADMIN_PASSWORD"], "Cors__AllowedOrigins__0": "https://" + target.host}
            if stage:
                # The staging binary attests its own release. Keep the IIS access policy stable across releases.
                del config["Release__Id"]
                config["StagingAccess__PasswordHash"] = password_hash
                if env.get("STAGING_REVIEW_MEDIA_ROOT"):
                    config["ReviewMedia__Root"] = env["STAGING_REVIEW_MEDIA_ROOT"]
            for key, value in config.items():
                ET.SubElement(values, "environmentVariable", name=key, value=value)
        ET.ElementTree(root).write(path, encoding="utf-8", xml_declaration=True)
    if not (tree / "web").is_dir():
        return
    browser = {"apiBaseUrl": "https://" + target.api, "release": release}
    if stage and env.get("MAPS_BROWSER_KEY"):
        browser["mapsBrowserKey"] = env["MAPS_BROWSER_KEY"]
    (tree / "web/runtime-config.json").write_text(json.dumps(browser))


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None


@lru_cache(maxsize=3)
def browser(host, gate):
    opener = urllib.request.build_opener(NoRedirect(), urllib.request.HTTPSHandler(context=ssl.create_default_context()),
                                         urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
    if gate:
        stage = Target("Staging")
        require(host in (stage.host, stage.api), "Unexpected staging login host")
        api = host == stage.api
        url = "https://" + host + ("/staging-access" if api else "/staging-login.aspx")
        login = urllib.request.Request(url, data=urllib.parse.urlencode({"password": gate}).encode(),
                                       headers={"Origin": "https://" + stage.host})
        try:
            response = opener.open(login, timeout=15)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            require(response.status == (204 if api else 302), "Staging browser sign-in failed")
            cookies = response.headers.get_all("Set-Cookie", [])
            name = "__Host-LigaCupStage" + ("Api" if api else "Web") + "="
            require(any(c.startswith(name) and all(a in c.lower() for a in ("secure", "httponly", "samesite=strict", "path=/"))
                        and "domain=" not in c.lower() for c in cookies), "Missing protected host-only staging cookie")
    return opener


def get(host, path, gate=None, *, method="GET"):
    opener = browser(host, gate)
    headers = {"Cache-Control": "no-cache", "User-Agent": "LigaCup-release"}
    require(method in ("GET", "HEAD"), "Invalid probe method")
    request = urllib.request.Request("https://" + host + path, headers=headers, method=method)
    try:
        response = opener.open(request, timeout=15)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, response.read(2_000_000), response.headers


def wait_for(check, attempts=20):
    for attempt in range(attempts):
        try:
            if check():
                return
        except (OSError, ValueError):
            pass
        if attempt + 1 < attempts:
            time.sleep(3)
    raise ReleaseError("Hosted status check timed out")


def smoke(target, manifest, tree, gate, api_only=False, holding=None):
    stage = target.env == "Staging"
    def ready():
        code, data, headers = get(target.api, "/api/ready", gate)
        if manifest.get("verifyContract") and headers.get("X-LigaCup-Contract") != manifest["contract"]:
            return False
        return code == 200 and (not stage or "noindex" in headers.get("X-Robots-Tag", "")) and json.loads(data) == {
            "environment": target.env, "migration": manifest["migrations"][-1], "release": manifest["release"]}
    wait_for(ready)
    if stage:
        require(get(target.api, "/api/ready")[0] == 403, "Staging API allowed an ungated request")
        availability = "/api/account/availability"
        require(get(target.api, availability)[0] == 403, "Staging account gate missing")
        code, data, _ = get(target.api, availability, gate)
        flags = json.loads(data) if code == 200 else {}
        require(isinstance(flags, dict) and set(flags) == {"enabled", "staging", "guestRecovery"}
                and flags["enabled"] is True and flags["staging"] is True and flags["guestRecovery"] is False,
                "Protected staging participant access unavailable")
        if "20261228074949_TransactionalMail" in manifest["migrations"]:
            path = "/api/notifications/availability"
            require(get(target.api, path)[0] == 403, "Staging notification gate missing")
            code, data, _ = get(target.api, path, gate)
            status = json.loads(data) if code == 200 else {}
            require(isinstance(status, dict) and set(status) == {"version", "guestRecovery"}
                    and type(status["version"]) is int and status["version"] == 1
                    and status["guestRecovery"] is False, "Unexpected notification contract")
    if api_only:
        return
    if stage:
        code, data, headers = get(target.host, "/staging-login.aspx")
        require(code == 200 and re.search(r'charset\s*=\s*"?utf-8\b', headers.get("Content-Type", ""), re.I),
                "Staging access page did not return UTF-8")
        page = data.decode("utf-8-sig")
        require(all(text in page for text in ('<meta charset="utf-8">', '<button>Åbn staging</button>',
                    'Adgangen kunne ikke åbnes. Kontrollér koden og prøv igen.')),
                "Staging access page has incorrect Danish text or charset")
        for path in ("/index.html", "/runtime-config.json"):
            code, _, headers = get(target.host, path)
            login = urllib.parse.urljoin("https://" + target.host, headers.get("Location", ""))
            require(code == 302 and login.split("?")[0] == "https://" + target.host + "/staging-login.aspx",
                    "Staging frontend did not require browser sign-in")
        code, data, _ = get(target.host, "/", gate)
        require(code == 200 and data == (holding or (tree / "web/index.html").read_bytes()),
                "Staging root did not serve the release entrypoint")
    class Entrypoints(HTMLParser):
        def __init__(self):
            super().__init__()
            self.paths = []

        def handle_starttag(self, tag, attrs):
            values = dict(attrs)
            if tag == "script" and "src" in values:
                self.paths.append(values["src"])
            if tag == "link" and values.get("rel") == "stylesheet":
                self.paths.append(values["href"])

    entry = Entrypoints()
    entry.feed((tree / "web/index.html").read_text(encoding="utf-8"))
    require(any(p.endswith(".js") for p in entry.paths), "Missing browser entrypoint")
    for path in ["index.html", "runtime-config.json", "release-id.txt", *entry.paths]:
        allowed("web", path)
        code, data, headers = get(target.host, "/" + path, gate)
        expected = holding if holding and path == "index.html" else (tree / "web" / path).read_bytes()
        require(code == 200 and data == expected, "Frontend release smoke failed")
        if stage:
            require("noindex" in headers.get("X-Robots-Tag", ""), "Missing staging indexing restriction")
    code, body, _ = get(target.api, "/api/tournaments", gate)
    require(code == 200 and isinstance(json.loads(body), list), "Tournament list smoke failed")


def allowed(part, name):
    if part == "api" and name in ("ligacup-mail.config", "ligacup-stripe.config"):
        return  # Directory.check also requires the staging API target.
    if part == "web" and name in ("runtime-config.json", "staging-login.aspx"):
        return
    artifact_name(part, name)


def files(tree):
    return {f.relative_to(tree).as_posix(): digest(f) for f in tree.rglob("*") if f.is_file()}


def keep_compilation_settings(tree, part, prior):
    setting = ET.fromstring(prior).find("system.web/compilation")
    if setting is None:
        return
    require(not list(setting), "Unexpected nested IIS compilation configuration")
    path = tree / part / "web.config"
    xml = ET.parse(path)
    web = xml.getroot().find("system.web")
    if web is None:
        web = ET.SubElement(xml.getroot(), "system.web")
    web.append(setting)
    xml.write(path, encoding="utf-8", xml_declaration=True)


def previous(directory, part, target, backup, candidates, initial=None):
    record = "ligacup-files.json"
    exists = directory.kind(record)
    old = {}
    if exists:
        data = directory.read(record)
        info = json.loads(data)
        require(info["target"] == target.marker(part) and RELEASE.fullmatch(info["release"]), "Previous release identity mismatch")
        old = info["files"]
        (backup / record).write_bytes(data)
        for count, (name, checksum) in enumerate(old.items(), 1):
            allowed(part, name)
            require(re.fullmatch("[0-9a-f]{64}", checksum), "Invalid previous checksum")
            path = backup / name
            path.parent.mkdir(parents=True, exist_ok=True)
            with path.open("xb") as output:
                directory.download(name, output)
            require(digest(path) == checksum, "Remote release differs from its record")
            if count % 25 == 0 or count == len(old):
                print(f"{target.env} {part} prior files archived: {count}/{len(old)}", flush=True)
    elif initial:
        require(target.env == "Staging" and set(initial) == {"index.html", "web.config"},
                "Unexpected initial staging file inventory")
        for name, checksum in initial.items():
            path = backup / name
            with path.open("xb") as output:
                directory.download(name, output)
            require(digest(path) == checksum, "Initial staging file differs from its verified fingerprint")
        old = initial
    for name in candidates:
        require(name in old or directory.kind(name) is None, "Refusing to overwrite an unmanaged file")
    return bool(exists)


def deploy_files(directory, part, target, folder, release, owned=None, first_policy=False):
    owned = owned or {}
    inventory = files(folder)
    # Install the access policy before static files and switch the entrypoint last.
    order = sorted(inventory, key=lambda n: (0 if n == "web.config" else 2 if n == "index.html" else 1, n))
    for count, name in enumerate(order, 1):
        allowed(part, name)
        if target.env != "Staging" or owned.get(name) != inventory[name]:
            with (folder / name).open("rb") as stream:
                directory.upload(name, stream, owned.get(name), inventory[name], first_policy=first_policy)
        require(hashlib.sha256(directory.read(name)).hexdigest() == inventory[name], "FTPS readback checksum mismatch")
        if count % 25 == 0 or count == len(order):
            print(f"{target.env} {part} candidate files verified: {count}/{len(order)}", flush=True)
    record = json.dumps(dict(target=target.marker(part), release=release, files=inventory)).encode()
    directory.put("ligacup-files.json", record, owned.get("ligacup-files.json"))


def db_command(mode, env, target, manifest, tree):
    cmd = ["dotnet", str(tree / "db/LigaCup.ReleaseDb.dll"), mode, target.env, manifest["migrations"][-1]]
    run = subprocess.run(cmd, env=env, capture_output=True)
    if run.returncode:
        code = re.search(rb"Release database check failed \(MySQL (\d{1,5})\)", run.stderr)
        suffix = " (MySQL " + code[1].decode("ascii") + ")" if code else ""
        raise ReleaseError("Database identity, TLS, history or migration check failed" + suffix)
    return json.loads(run.stdout)


def marker(release):
    return ("<html><body>LigaCup maintenance " + release + "</body></html>").encode()


def bootstrap_staging(remote, target, env):
    initial = json.loads(env.get("INITIAL_STAGING_FILES") or "{}")
    require(target.env == "Staging" and (not initial or set(initial) == {"web", "api"}),
            "Unexpected bootstrap file inventory")
    for entries in initial.values():
        require(set(entries) == {"index.html", "web.config"} and
                all(re.fullmatch(r"[a-f0-9]{64}", v) for v in entries.values()), "Invalid bootstrap fingerprints")
    initialize_staging_markers(remote, target, initial)
    for part, host in (("web", target.host), ("api", target.api)):
        code, data, _ = get(host, "/ligacup-target.txt")
        require(code == 200 and data.strip() == target.marker(part).encode(),
                "HTTPS origin does not serve the expected staging directory")
    verify_staging_replace(remote, target)
    return initial


def prepare(dirs, env, target, manifest, tree, work, initial):
    recovery.run(["age", "-r", env["AGE_RECIPIENT"]], input=b"recipient preflight", stdout=subprocess.DEVNULL)
    backup = tree.parent / "restore"
    backup.mkdir()
    plan = db_command("plan", env, target, manifest, tree)
    prior_configs = {}
    prior_inventories = {}
    for part in ("api", "web"):
        folder = backup / part
        folder.mkdir()
        managed = previous(dirs[part], part, target, folder, files(tree / part), initial.get(part))
        if managed and target.env == "Staging":
            require(not initial, "First-install mode cannot replace a managed staging site")
            prior_inventories[part] = digest(folder / "ligacup-files.json")
        if target.env == "Staging" and (folder / "web.config").is_file():
            prior_configs[part] = digest(folder / "web.config")
            keep_compilation_settings(tree, part, (folder / "web.config").read_bytes())
            if managed:
                require(digest(tree / part / "web.config") == prior_configs[part],
                        "Changing installed staging IIS policy requires a separate maintenance operation")
        if part == "api":
            had_api = managed
            if not managed:
                # With no ANCM configuration there is no worker to acknowledge an offline page.
                require(set(dirs["api"].remote.entries(dirs["api"].root)) <=
                        {"ligacup-target.txt", "wwwroot", "logs", *initial.get("api", {})},
                        "Initial API target contains unmanaged application files")
    rehearsal = None
    if target.env == "Staging":
        require(dirs["api"].entry(dirs["api"].root, "appsettings.Staging.json") is None,
                "Close staging maintenance before deployment")
    if target.env == "Staging" and plan["pending"]:
        registration_rehearsal.validate_plan(plan)
        require(manifest["migrations"] == registration_rehearsal.HISTORY and
                re.fullmatch("[0-9a-f]{64}", env.get("REGISTRATION_DATA_DIGEST", "")),
                "Missing approved staging rehearsal")
        source = env["REHEARSED_RELEASE"]
        require(RELEASE.fullmatch(source) and all((backup / p / "release-id.txt").read_text().strip() == source
                                                 for p in ("api", "web")), "Rehearsed release changed")
        executable = Path(env["RUNNER_TEMP"]) / "ligacup-registration-migrate"
        require(executable.is_file(), "Missing registration migration bundle")
        from functools import partial
        rehearsal = partial(registration_rehearsal.rehearse, executable=executable)
    offline = marker(manifest["release"])
    require(all(dirs["api"].kind(n) is None for n in ("app_offline.htm", "release-readonly.flag")),
            "A release operation is already in progress")
    dirs["api"].put("app_offline.htm", offline)
    dirs["api"].put("release-readonly.flag", offline)
    if had_api:
        def stopped():
            code, data, _ = get(target.api, "/api/ready")
            return code == 503 and offline in data
        wait_for(stopped)
    dirs["api"].backup_media(backup / "api")
    # Also back up an empty database. The same restore check applies at first install.
    sql_hash = recovery.snapshot(Path(env["MYSQL_OPTION_FILE"]), target.database, backup, plan["charset"], plan["collation"], **({"on_restore": rehearsal} if rehearsal else {}))
    receipt = dict(environment=target.env, release=manifest["release"], manifest=env["MANIFEST_SHA"], initialFiles=initial,
                   priorStagingConfigs=prior_configs, priorStagingInventories=prior_inventories,
                   publicationDigest=plan.get("publicationDigest"), bootstrapOwnerId=plan.get("bootstrapOwnerId"), bootstrapPlatformId=plan.get("bootstrapPlatformId"),
                   database=plan["database"], previous=plan["applied"], pending=plan["pending"], verifiedDump=sql_hash)
    if rehearsal:
        proof = json.loads((backup / "registration-rehearsal.json").read_text())
        require(proof["afterMigration"]["digest"] == env["REGISTRATION_DATA_DIGEST"],
                "Frozen data differs from approved rehearsal")
        receipt["registrationRehearsal"] = proof
    seal(backup, work, receipt, env)


def seal(backup, work, receipt, env):
    (backup / "recovery.json").write_text(json.dumps(receipt))
    tar = backup.parent / "recovery.tar.gz"
    with tarfile.open(tar, "w:gz") as archive:
        archive.add(backup, arcname="recovery")
    encrypted = work / "recovery.age"
    subprocess.run(["age", "-r", env["AGE_RECIPIENT"], "-o", str(encrypted), str(tar)], check=True)
    receipt["encryptedSha256"] = digest(encrypted)
    (work / "receipt.json").write_text(json.dumps(receipt))
    tar.unlink()


def execute(mode, stage):
    env = dict(os.environ)
    target = Target(stage, env.get("PRODUCTION_WEB_ROOT"))
    work = Path(env["RUNNER_TEMP"]) / ("ligacup-" + stage)
    if mode == "prepare":
        work.mkdir(mode=0o700)
    with tempfile.TemporaryDirectory(dir=work) as private:
        run_step(mode, target, env, work, Path(private))


def run_step(mode, target, env, work, private):
    stage = target.env
    env["MYSQL_OPTION_FILE"] = str(private / "client.cnf")
    # Re-verify the immutable archives on both sides of the recovery upload.
    tree = private / "payload"
    manifest = verify(Path("candidate"), env["MANIFEST_SHA"], env["GITHUB_SHA"], tree)
    validate(env, target, manifest)
    overlays(tree, target, env, manifest["release"])
    remote = Remote(env)
    try:
        initial = {}
        if mode == "prepare" and env.get("INITIALIZE_STAGING_MARKERS") == "true":
            initial = bootstrap_staging(remote, target, env)
        dirs = {part: Directory(remote, target, part) for part in ("api", "web")}
        if mode == "prepare":
            prepare(dirs, env, target, manifest, tree, work, initial)
            return
        receipt = json.loads((work / "receipt.json").read_text())
        require(env.get("RECOVERY_ARTIFACT_ID", "").isdigit() and receipt["environment"] == stage
                and receipt["manifest"] == env["MANIFEST_SHA"] and receipt["encryptedSha256"] == digest(work / "recovery.age"),
                "Durable recovery point missing")
        offline = marker(manifest["release"])
        require(all(dirs["api"].read(n) == offline for n in ("app_offline.htm", "release-readonly.flag")), "Maintenance window lost")
        for part, entries in receipt.get("initialFiles", {}).items():
            require(stage == "Staging" and part in ("api", "web") and set(entries) == {"index.html", "web.config"},
                    "Unexpected first-install recovery inventory")
            for name, expected in entries.items():
                require(hashlib.sha256(dirs[part].read(name)).hexdigest() == expected,
                        "A staging holding file changed after backup")
        for part, expected in receipt.get("priorStagingConfigs", {}).items():
            require(stage == "Staging" and part in ("api", "web"), "Unexpected staging configuration inventory")
            prior = dirs[part].read("web.config")
            require(hashlib.sha256(prior).hexdigest() == expected, "Prior staging configuration changed after backup")
            keep_compilation_settings(tree, part, prior)
        owned = dict(receipt.get("initialFiles", {}))
        for part, expected in receipt.get("priorStagingInventories", {}).items():
            require(stage == "Staging" and part in ("api", "web"), "Unexpected staging ownership inventory")
            record = dirs[part].read("ligacup-files.json")
            require(hashlib.sha256(record).hexdigest() == expected, "Managed staging inventory changed after backup")
            owned[part] = dict(json.loads(record)["files"], **{"ligacup-files.json": expected})
        if receipt.get("publicationDigest"):
            env["BACKED_UP_PUBLICATION_DIGEST"] = receipt["publicationDigest"]
        env["BACKED_UP_MIGRATIONS"] = json.dumps(receipt["previous"])
        for key, setting in (("bootstrapOwnerId", "BOOTSTRAP_OWNER_USER_ID"), ("bootstrapPlatformId", "BOOTSTRAP_PLATFORM_ADMIN_USER_ID")):
            if receipt.get(key) is not None:
                require(receipt[key] == env.get(setting), "Bootstrap designation changed after backup")
        if stage == "Staging" and receipt["pending"]:
            proof = receipt["registrationRehearsal"]
            require(proof["afterMigration"]["digest"] == env["REGISTRATION_DATA_DIGEST"],
                    "Staging rehearsal approval changed")
            plan = db_command("plan", env, target, manifest, tree)
            registration_rehearsal.validate_plan(plan)
            registration_rehearsal.verify_live(Path(env["MYSQL_OPTION_FILE"]), proof, upgraded=False)
        db_command("apply", env, target, manifest, tree)
        if stage == "Staging" and receipt["pending"]:
            registration_rehearsal.verify_live(Path(env["MYSQL_OPTION_FILE"]), proof, upgraded=True)
            receipt["verifiedHistory"] = registration_rehearsal.HISTORY
        deploy_files(dirs["api"], "api", target, tree / "api", manifest["release"], owned.get("api"),
                     first_policy="api" in receipt.get("initialFiles", {}))
        dirs["api"].remove_marker("app_offline.htm", offline)
        gate = env.get("STAGING_GATE_KEY")
        smoke(target, manifest, tree, gate, api_only=True)
        deploy_files(dirs["web"], "web", target, tree / "web", manifest["release"], owned.get("web"),
                     first_policy="web" in receipt.get("initialFiles", {}))
        smoke(target, manifest, tree, gate)
        dirs["api"].remove_marker("release-readonly.flag", offline)
        evidence = dict(receipt, smoke="passed", backupArtifact=env["RECOVERY_ARTIFACT_ID"])
        (work / "evidence.json").write_text(json.dumps(evidence, indent=2))
        with open(env["GITHUB_STEP_SUMMARY"], "a") as summary:
            summary.write(f"### {stage} verified\n\nRelease `{manifest['release']}` at https://{target.host}.\n\n")
            summary.write(f"Manifest SHA-256 `{env['MANIFEST_SHA']}`. Verified recovery artifact {evidence['backupArtifact']}.\n\n")
            summary.write(f"Applied migrations: {', '.join(receipt['pending']) or 'none'}. Readiness, public reads and release bytes passed.\n")
    finally:
        remote.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["prepare", "apply"])
    parser.add_argument("environment", choices=["Staging", "Production"])
    args = parser.parse_args()
    if args.environment == "Staging":
        raise SystemExit("Managed staging requires a verified plan and rollout.py")
    try:
        execute(args.mode, args.environment)
    except ReleaseError as error:
        raise SystemExit(str(error))
    except Exception as error:
        frames = [frame for frame in traceback.extract_tb(error.__traceback__)
                  if Path(frame.filename).name in {"deploy.py", "transport.py", "recovery.py", "bundle.py"}]
        where = frames[-1].name if frames else args.mode
        raise SystemExit(f"Release operation failed at {where} ({type(error).__name__}). Inspect maintenance and recovery state.")
