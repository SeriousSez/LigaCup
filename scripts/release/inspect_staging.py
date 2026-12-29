"""Read staging FTP metadata without downloading application files or changing the host."""
import os
import hashlib
import io
import xml.etree.ElementTree as ET
from transport import Directory, Remote, Target
from bundle import ReleaseError, require
from deploy import bootstrap_staging, get


def inspect():
    site = Target("Staging")
    remote = Remote(os.environ)
    try:
        if os.environ.get("MARK_STAGING") == "true":
            bootstrap_staging(remote, site, os.environ)
            print("Both staging bindings, markers and FTPS replacement probes verified")
        roots = remote.entries("/")
        for part, root in site.roots.items():
            require(roots.get(root[1:]) == "dir", "Expected staging directory is missing or linked")
            entries = remote.entries(root)
            if "ligacup-target.txt" in entries:
                Directory(remote, site, part)
                state = "matching marker"
            else:
                state = "unmarked, empty" if not entries else "unmarked, contains existing entries"
            print(f"Verified staging {part} directory: {state}")
            known = {"default.asp", "default.aspx", "default.htm", "default.html", "index.asp", "index.aspx",
                     "index.htm", "index.html", "iisstart.htm", "web.config", "default.php", "index.php",
                     ".well-known", "logs", "wwwroot", "robots.txt", "favicon.ico", "ligacup-target.txt",
                     "ligacup-files.json", "app_offline.htm", "release-readonly.flag",
                     "ligacup-operation.config", "ligacup-maintenance.aspx"}
            recognized = {name: kind for name, kind in entries.items() if name.lower() in known}
            print(f"Staging {part} recognized entries: {recognized}; other entries: {len(entries) - len(recognized)}")
            if entries == {"index.html": "file", "web.config": "file"}:
                host = site.host if part == "web" else site.api
                for name in ("index.html", "web.config"):
                    raw = io.BytesIO()
                    remote.read(root + "/" + name, raw)
                    data = raw.getvalue()
                    require(len(data) <= 128 * 1024, "Unexpected holding-page file size")
                    if name == "index.html":
                        status, page, _ = get(host, "/index.html")
                        require(status == 200 and page == data and (host + " is hosted by Simply.com").encode() in page,
                                "Existing index is not the verified staging holding page")
                    else:
                        xml = ET.fromstring(data)
                        known = {"configuration", "location", "system.webServer", "system.web", "system.web.extensions",
                                 "compilation", "customErrors", "httpRuntime", "defaultDocument", "files", "clear",
                                 "rewrite", "rules", "rule", "match", "conditions", "action", "add", "remove",
                                 "httpProtocol", "customHeaders", "staticContent", "mimeMap", "httpErrors",
                                 "handlers", "modules", "security", "requestFiltering", "directoryBrowse", "asp"}
                        tags = [element.tag if element.tag in known else "(other)" for element in xml.iter()]
                        print(f"Staging {part} existing IIS elements: {tags}")
                    print(f"Staging {part} {name} SHA-256: {hashlib.sha256(data).hexdigest()}")
    finally:
        remote.close()


if __name__ == "__main__":
    try:
        inspect()
    except ReleaseError as error:
        raise SystemExit(str(error))
    except Exception as error:
        raise SystemExit("Staging directory check failed (" + type(error).__name__ + ")")
