"""Verified staging transfers. Parallelism is limited to immutable reads."""
import json
from concurrent.futures import ThreadPoolExecutor
from functools import lru_cache

from bundle import digest, require
from deploy import allowed, files, keep_compilation_settings
from installed import RECORD, sha
from transport import Directory, StagingRemote as Remote


def read_batch(env, target, part, folder, batch):
    remote = Remote(env)
    try:
        # A fresh metadata snapshot per reader. Never reuse for a write.
        remote.entries = lru_cache(maxsize=128)(remote.entries)
        directory = Directory(remote, target, part)
        for name, checksum in batch:
            allowed(part, name)
            path = folder / name
            path.parent.mkdir(parents=True, exist_ok=True)
            with path.open("xb") as stream:
                directory.download(name, stream)
            require(digest(path) == checksum, "Remote release differs from its record")
    finally:
        remote.close()


def archive(env, target, part, folder, record):
    folder.mkdir()
    (folder / RECORD).write_bytes(record)
    inventory = list(json.loads(record)["files"].items())
    with ThreadPoolExecutor(max_workers=3) as pool:
        futures = [pool.submit(read_batch, env, target, part, folder, inventory[i::3]) for i in range(3)]
        for future in futures:
            future.result()
    print(f"Verified {len(inventory)} installed {part} files", flush=True)


def owned(backup, part, plan):
    record = (backup / part / RECORD).read_bytes()
    require(sha(record) == plan["previous"][part]["inventory"], "Recovery inventory changed")
    hashes = json.loads(record)["files"]
    require(all(digest(backup / part / name) == checksum for name, checksum in hashes.items()),
            "Recovery copy changed")
    return hashes


def preflight(site, tree, backup, plan):
    part = site.part
    prior = owned(backup, part, plan)
    keep_compilation_settings(tree, part, (backup / part / "web.config").read_bytes())
    require(digest(tree / part / "web.config") == prior["web.config"],
            "Changing installed staging IIS policy requires a separate maintenance operation")
    inventory = files(tree / part)
    if part == "web":
        require(all(prior[n] == inventory[n] for n in prior.keys() & inventory.keys()
                    if n.endswith((".js", ".css"))), "Content hash collision in browser assets")
    for name in inventory.keys() - prior.keys():
        if part == "web" and name in plan["retained"]:
            require(plan["retained"][name] == inventory[name] == sha(site.read(name)),
                    "Retained asset mismatch")
        else:
            require(site.kind(name) is None, "Refusing to overwrite an unmanaged file")
    return inventory


def publish(site, target, tree, backup, plan, release, inventory, bridge=None):
    part = site.part
    prior = owned(backup, part, plan)
    if part == "web" and bridge:
        prior["index.html"] = sha(bridge)
    extras = plan["retained"] if part == "web" else {}
    require(inventory == files(tree / part), "Prepared files changed")
    # Files verified in the prior snapshot need no STOR. Recheck every changed
    # destination at replacement and read back before switching the entrypoint.
    for name in sorted(inventory, key=lambda n: (n == "index.html", n)):
        allowed(part, name)
        checksum = inventory[name]
        if checksum == prior.get(name) or name in extras:
            continue
        if part == "web" and name in prior and name.endswith((".js", ".css")):
            require(False, "Refusing to replace a content-addressed asset")
        with (tree / part / name).open("rb") as stream:
            site.upload(name, stream, prior.get(name), checksum)
        require(sha(site.read(name)) == checksum, "Staging file readback mismatch")
    record = json.dumps(dict(target=target.marker(part), release=release, files=inventory)).encode()
    site.put(RECORD, record, plan["previous"][part]["inventory"])
    require(site.read(RECORD) == record, "Installed inventory readback failed")
    return sha(record)


def restore(site, target, backup, plan, release, attempted, bridge=None):
    """Only undo our own bytes. Never delete earlier assets or restore SQL."""
    part = site.part
    prior = owned(backup, part, plan)
    if part == "web" and bridge:
        prior["index.html"] = sha(bridge)
    old = (backup / part / RECORD).read_bytes()
    new = json.dumps(dict(target=target.marker(part), release=release, files=attempted)).encode()
    record = site.read(RECORD)
    require(record in (old, new), "Inventory changed during recovery")
    retained = {}
    for name in sorted(attempted, key=lambda n: (n == "index.html", n)):
        allowed(part, name)
        if prior.get(name) == attempted[name] or part == "web" and name in plan["retained"]:
            continue
        actual = sha(site.read(name)) if site.kind(name) else None
        if actual == prior.get(name):
            continue
        require(actual == attempted[name], "Unknown bytes during recovery")
        if name in prior:
            value = bridge if bridge and part == "web" and name == "index.html" else (backup / part / name).read_bytes()
            site.put(name, value, actual)
            require(sha(site.read(name)) == prior[name], "Rollback verification failed")
        elif part == "web" and name.endswith((".js", ".css")):
            retained[name] = actual
        else:
            # The journal binds this absent-at-preflight path to the exact candidate bytes.
            require(name != "web.config", "Cannot remove IIS configuration")
            site.remote.remove(site.path(name))
            require(site.kind(name) is None, "Unexpected file after rollback")
    if record != old:
        site.put(RECORD, old, sha(record))
    require(site.read(RECORD) == old, "Prior inventory not restored")
    return retained
