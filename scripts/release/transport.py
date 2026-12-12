"""All remote file operations are relative to one attested application directory."""
import ftplib
import io
import posixpath
import re
import ssl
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
            # Request the server's default MLSD facts. Some gateways reject OPTS MLST.
            entries = {}
            for name, facts in self.ftp.mlsd(path):
                if name not in (".", ".."):
                    require("type" in facts and name not in entries, "Incomplete FTPS directory metadata")
                    entries[name] = facts["type"]
            return entries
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


def initialize_staging_markers(remote, target):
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
            require(not (set(entries) - {"logs"}), "Unmarked staging directory contains existing files")
            missing.append((part, root))
    for part, root in missing:
        remote.store(root + "/ligacup-target.txt", io.BytesIO(target.marker(part).encode("ascii")))
        Directory(remote, target, part)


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
        elif self.part == "web" and name == "runtime-config.json":
            return
        elif self.staging and self.part == "web" and name == "staging-login.aspx":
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

    def upload(self, name, stream):
        path = self.path(name, create=True)
        require(self.kind(name) in (None, "file"), "Unsafe remote destination")
        # IIS denies .config downloads, including the temporary configuration overlay.
        temp = posixpath.join(posixpath.dirname(path), "ligacup-" + uuid.uuid4().hex + ".config")
        self.remote.store(temp, stream)
        self.remote.rename(temp, path)

    def put(self, name, data):
        self.upload(name, io.BytesIO(data))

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
