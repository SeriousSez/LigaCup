"""All remote file operations are relative to one attested application directory."""
import ftplib
import hashlib
import io
import posixpath
import re
import ssl
import time
import uuid

from bundle import ReleaseError, artifact_name, require, safe_name


class Target:
    def __init__(self, env, production_root=None):
        require(env in ("Staging", "Production"), "Unknown target")
        self.env = env
        staging = env == "Staging"
        self.host = ("staging." if staging else "") + "ligacupfodbold.dk"
        self.api = ("staging." if staging else "") + "api.ligacupfodbold.dk"
        self.database = "ligacupfodbold_dk_db" + ("_staging" if staging else "")
        if not staging:
            require(production_root == "/" or (isinstance(production_root, str)
                    and re.fullmatch(r"/[a-zA-Z0-9_-]+", production_root)
                    and production_root.lower() not in {"/api", "/staging", "/ligacup", "/uploads", "/logs", "/app_data"}),
                    "Confirm the exact isolated production frontend directory")
        self.roots = {"web": "/staging" if staging else production_root, "api": "/staging.api" if staging else "/api"}

    def marker(self, part):
        return f"{self.env}/{part}/{self.api if part == 'api' else self.host}"


class Remote:
    def __init__(self, settings):
        host = settings["FTP_SERVER"]
        require(host == settings["CONFIRMED_FTP_HOST"] and re.fullmatch(r"[a-z0-9.-]+", host)
                and "." in host, "Unexpected FTPS server")
        self.ftp = ftplib.FTP_TLS(context=ssl.create_default_context(), timeout=60)
        self.list_command = None
        phase = "connect"
        try:
            self.ftp.connect(host, 21)
            phase = "verify control-channel TLS"
            self.ftp.auth()
            phase = "authenticate"
            self.ftp.login(settings["FTP_USERNAME"], settings["FTP_PASSWORD"])
            phase = "protect data channel"
            self.ftp.prot_p()
        except ftplib.all_errors as exc:
            self.ftp.close()
            raise self.failure(phase, exc) from None

    @staticmethod
    def failure(phase, exc):
        # Never include the server's reply text, which may contain a login or path.
        match = re.match(r"^([1-5][0-9]{2})(?:\s|$)", str(exc)) if isinstance(exc, ftplib.Error) else None
        code = match[1] if match else type(exc).__name__
        return ReleaseError(f"FTPS could not {phase} ({code})")

    def entries(self, path):
        try:
            if self.list_command is None:
                try:
                    entries = {}
                    for name, facts in self.ftp.mlsd(path):
                        if name not in (".", ".."):
                            require("type" in facts and name not in entries, "Incomplete FTPS directory metadata")
                            entries[name] = facts["type"]
                    return entries
                except ftplib.error_perm as exc:
                    if str(exc)[:3] not in ("500", "501", "502", "504"):
                        raise
                    windows = "WINDOWS_NT" in self.ftp.sendcmd("SYST").upper()
                    self.list_command = "LIST " if windows else "LIST -a "
            lines = []
            # IIS uses DOS listings by default. UNIX servers need -a for dotfiles.
            self.ftp.retrlines(self.list_command + path, lines.append)
            return listing_entries(lines)
        except ftplib.all_errors as exc:
            raise self.failure("list directory metadata", exc) from None

    def read(self, path, output):
        self.ftp.retrbinary("RETR " + path, output.write)

    def store(self, path, stream):
        self.ftp.storbinary("STOR " + path, stream)

    def mkdir(self, path):
        self.ftp.mkd(path)

    def rename(self, old, new):
        self.ftp.rename(old, new)

    def remove(self, path):
        self.ftp.delete(path)

    def close(self):
        self.ftp.close()


class StagingRemote(Remote):
    """Retry transient FTPS reads on a fresh protected connection. Never replay a mutation."""

    def __init__(self, settings):
        self._connection = {key: settings[key] for key in
                            ("FTP_SERVER", "CONFIRMED_FTP_HOST", "FTP_USERNAME", "FTP_PASSWORD")}
        super().__init__(self._connection)

    def _retry_read(self, operation, path):
        for attempt in range(3):
            try:
                return operation(path)
            except (ReleaseError, *ftplib.all_errors) as exc:
                # entries() sanitizes the server reply. Only retry transport errors,
                # never a rejected path, unexpected metadata, permission or certificate.
                cause = exc.__context__ if isinstance(exc, ReleaseError) else exc
                if (attempt == 2 or isinstance(cause, ssl.SSLCertVerificationError)
                        or not isinstance(cause, (OSError, EOFError, ftplib.error_temp))):
                    raise
                self.close()
                time.sleep(2 + attempt)
                super().__init__(self._connection)

    def entries(self, path):
        return self._retry_read(super().entries, path)

    def read(self, path, output):
        # The consumer can be a streaming hash. Never append a partial read to its retry.
        def fetch(name):
            buf = io.BytesIO()
            Remote.read(self, name, buf)
            return buf.getvalue()
        output.write(self._retry_read(fetch, path))


def listing_entries(lines):
    entries = {}
    for line in lines:
        if re.fullmatch(r"total \d+", line):
            continue
        dos = re.fullmatch(r"\d{2}-\d{2}-\d{2,4}\s+\d{1,2}:\d{2}(?:AM|PM)?\s+(<DIR>|[0-9]+)\s+(.+)", line, re.I)
        if dos:
            name = dos[2]
            kind = "dir" if dos[1].upper() == "<DIR>" else "file"
        else:
            unix = re.fullmatch(r"([dl-])[rwxstST-]{9}[+@.]?\s+\d+\s+\S+\s+\S+\s+\d+\s+"
                                r"[A-Za-z]{3}\s+\d{1,2}\s+(?:\d{4}|\d{1,2}:\d{2})\s+(.+)", line)
            require(unix is not None, "Unrecognized FTPS listing format")
            name = unix[2]
            kind = {"d": "dir", "-": "file", "l": "link"}[unix[1]]
            if kind == "link":
                name = name.split(" -> ", 1)[0]
        if name in (".", ".."):
            continue
        require(name == name.strip() and "/" not in name and "\\" not in name and name not in entries,
                "Ambiguous FTPS directory entry")
        entries[name] = kind
    return entries


def initialize_staging_markers(remote, target, initial):
    require(target.env == "Staging" and target.roots == {"web": "/staging", "api": "/staging.api"},
            "Marker initialization is restricted to staging")
    roots = remote.entries("/")
    missing = []
    for part, root in target.roots.items():
        require(roots.get(root[1:]) == "dir", "Staging directory is missing or linked")
        entries = remote.entries(root)
        name = "ligacup-target.txt"
        require(all(p == name or p.casefold() != name for p in entries), "Conflicting marker spelling")
        if name in entries:
            Directory(remote, target, part)
        else:
            require(not (set(entries) - {"logs"} - set(initial.get(part, {}))),
                    "Unmarked staging directory contains unreviewed files")
            missing.append((part, root))
    for part, root in missing:
        remote.store(root + "/ligacup-target.txt", io.BytesIO(target.marker(part).encode("ascii")))
        Directory(remote, target, part)


def remote_digest(remote, path):
    class HashWriter:
        def __init__(self):
            self.hash = hashlib.sha256()

        def write(self, data):
            self.hash.update(data)
    output = HashWriter()
    remote.read(path, output)
    return output.hash.hexdigest()


def replace_staging_file(remote, temp, path, previous, checksum):
    parent = posixpath.dirname(path)
    require(posixpath.dirname(temp) == parent and parent.split("/")[1] in ("staging", "staging.api"),
            "Invalid staging replacement paths")
    require(remote_digest(remote, temp) == checksum and remote_digest(remote, path) == previous,
            "Staging transfer or prior ownership checksum changed")
    saved = posixpath.join(parent, "ligacup-" + uuid.uuid4().hex + ".config")
    remote.rename(path, saved)
    try:
        remote.rename(temp, path)
    except Exception:
        if posixpath.basename(path) not in remote.entries(parent) and remote_digest(remote, saved) == previous:
            remote.rename(saved, path)
        raise
    require(remote_digest(remote, path) == checksum and remote_digest(remote, saved) == previous,
            "Staging replacement readback failed; prior file retained")
    remote.remove(saved)


def verify_staging_replace(remote, target):
    require(target.env == "Staging", "Replacement probe requires staging")
    for root in target.roots.values():
        prefix = root + "/ligacup-check-" + uuid.uuid4().hex
        old, new = prefix + "-old.config", prefix + "-new.config"
        token = uuid.uuid4().bytes
        try:
            remote.store(old, io.BytesIO(token + b"old"))
            remote.store(new, io.BytesIO(token + b"new"))
            replace_staging_file(remote, new, old, hashlib.sha256(token + b"old").hexdigest(),
                                 hashlib.sha256(token + b"new").hexdigest())
            actual = io.BytesIO()
            remote.read(old, actual)
            require(actual.getvalue() == token + b"new", "FTPS replacement probe failed")
        finally:
            entries = remote.entries(root)
            for path in (old, new):
                if entries.get(posixpath.basename(path)) == "file":
                    contents = io.BytesIO()
                    remote.read(path, contents)
                    if contents.getvalue() in (token + b"old", token + b"new"):
                        remote.remove(path)


class Directory:
    def __init__(self, remote, target, part):
        self.remote, self.root, self.part = remote, target.roots[part], part
        self.staging = target.env == "Staging"
        if self.root != "/":
            require(self.entry("/", self.root[1:]) == "dir", "Target root is absent or not a directory")
        require(self.read("ligacup-target.txt").decode().strip() == target.marker(part), "FTPS target marker mismatch")

    def entry(self, parent, component):
        entries = self.remote.entries(parent)
        # A differently spelled IIS path may refer to an existing unmanaged file.
        folded = component.casefold()
        require(all(name == component or name.casefold() != folded for name in entries),
                "Remote path has a conflicting spelling")
        return entries.get(component)

    def check(self, name, write=False):
        require(safe_name(name), "Unsafe target path")
        if name == "ligacup-target.txt":
            require(not write, "Target marker is read-only")
        elif name == "ligacup-files.json" or self.part == "api" and name in {"app_offline.htm", "release-readonly.flag"}:
            return
        elif self.staging and self.part == "web" and name in {"ligacup-deployment.config", "ligacup-operation.config"}:
            return
        elif self.staging and self.part == "api" and name in ("ligacup-mail.config", "ligacup-stripe.config"):
            return
        elif self.staging and self.part == "api" and name in (
                "App_Data/staging-mail/limits.json", "App_Data/staging-mail/limits.lock"):
            require(not write, "SMTP accounting is read-only")
        elif self.part == "web" and name == "runtime-config.json":
            return
        elif self.staging and self.part == "web" and name in ("staging-login.aspx", "ligacup-maintenance.aspx"):
            return
        elif self.part == "api" and (name == "wwwroot/uploads" or name.startswith("wwwroot/uploads/")):
            require(not write, "Uploaded media is read-only")
        else:
            artifact_name(self.part, name)

    def path(self, name, create=False):
        self.check(name, write=create)
        base = self.root
        for component in name.split("/")[:-1]:
            kind = self.entry(base, component)
            base = posixpath.join(base, component)
            if kind is None and create:
                self.remote.mkdir(base)
            else:
                require(kind == "dir", "Missing or linked directory")
        return posixpath.join(self.root, name)

    def kind(self, name):
        self.check(name)
        base = self.root
        for component in name.split("/"):
            kind = self.entry(base, component)
            if kind is None:
                return None
            base = posixpath.join(base, component)
            if base != posixpath.join(self.root, name):
                require(kind == "dir", "Unsafe remote ancestor")
        return kind

    def read(self, name):
        output = io.BytesIO()
        self.download(name, output)
        return output.getvalue()

    def download(self, name, output):
        require(self.kind(name) == "file", "Expected regular remote file")
        self.remote.read(self.path(name), output)

    def upload(self, name, stream, previous=None, checksum=None, first_policy=False):
        path = self.path(name, create=True)
        kind = self.kind(name)
        require(kind in (None, "file"), "Unsafe remote destination")
        replace = self.staging and kind == "file"
        if self.staging:
            require((previous is not None) == (kind == "file"), "Staging file ownership changed before transfer")
        if replace:
            require(checksum and previous, "Missing staging transfer hashes")
            if previous == checksum:
                require(remote_digest(self.remote, path) == checksum, "Unchanged staging file differs from its inventory")
                return
            require(name != "web.config" or first_policy, "Refusing to move an installed IIS access policy")
        # IIS denies .config downloads, including the temporary configuration overlay.
        temp = posixpath.join(posixpath.dirname(path), "ligacup-" + uuid.uuid4().hex + ".config")
        self.remote.store(temp, stream)
        if replace:
            replace_staging_file(self.remote, temp, path, previous, checksum)
        else:
            self.remote.rename(temp, path)

    def put(self, name, data, previous=None):
        self.upload(name, io.BytesIO(data), previous, hashlib.sha256(data).hexdigest())

    def remove_marker(self, name, expected):
        require(self.part == "api" and name in {"app_offline.htm", "release-readonly.flag"}
                and self.read(name) == expected, "Unexpected maintenance marker")
        self.remote.remove(self.path(name))

    def backup_media(self, destination, name="wwwroot/uploads"):
        kind = self.kind(name)
        if kind is None:
            return
        require(kind == "dir", "Unsafe upload directory")
        for child, kind in self.remote.entries(self.path(name)).items():
            require(safe_name(child) and "/" not in child, "Unsafe media name")
            relative = name + "/" + child
            if kind == "dir":
                self.backup_media(destination, relative)
            else:
                require(kind == "file", "Linked media cannot be archived")
                local = destination / relative
                local.parent.mkdir(parents=True, exist_ok=True)
                with local.open("xb") as output:
                    self.download(relative, output)
