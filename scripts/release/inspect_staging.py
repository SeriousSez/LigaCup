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
    finally:
        remote.close()


if __name__ == "__main__":
    try:
        inspect()
    except ReleaseError as error:
        raise SystemExit(str(error))
    except Exception as error:
        raise SystemExit("Staging directory check failed (" + type(error).__name__ + ")")
