"""Read staging FTP metadata without downloading application files or changing the host."""
import os
from transport import Directory, Remote, Target
from bundle import ReleaseError, require


def inspect():
    site = Target("Staging")
    remote = Remote(os.environ)
    try:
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
                     "ligacup-files.json", "app_offline.htm", "release-readonly.flag"}
            recognized = {name: kind for name, kind in entries.items() if name.lower() in known}
            print(f"Staging {part} recognized entries: {recognized}; other entries: {len(entries) - len(recognized)}")
    finally:
        remote.close()


if __name__ == "__main__":
    try:
        inspect()
    except ReleaseError as error:
        raise SystemExit(str(error))
    except Exception as error:
        raise SystemExit("Staging directory check failed (" + type(error).__name__ + ")")
