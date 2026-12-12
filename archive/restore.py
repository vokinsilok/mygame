#!/usr/bin/env python3
"""Restore the public DevGame archive. Python 3.10+, zstd on PATH."""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import tarfile
import tempfile
import time
import urllib.request

ROOT = Path(__file__).resolve().parent.parent
HEX = re.compile(r"[0-9a-f]{64}\Z")
PREFIX = "https://github.com/vokinsilok/mygame/releases/download/archive-2026-12-12/"

def digest(path):
    h = hashlib.sha256()
    with path.open("rb") as f:
        while data := f.read(4 * 1024 * 1024):
            h.update(data)
    return h.hexdigest()

def target(relative):
    p = PurePosixPath(relative)
    if p.is_absolute() or not p.parts or any(x in ("..", ".git") for x in p.parts):
        raise ValueError(f"Unsafe path: {relative}")
    out = ROOT.joinpath(*p.parts)
    for ancestor in [out, *out.parents]:
        if ancestor == ROOT.parent:
            break
        if ancestor.is_symlink():
            raise ValueError(f"Symlink in destination: {relative}")
    return out

def download(pack, destination):
    if pack["url"] != PREFIX + pack["name"]:
        raise ValueError("Unexpected download URL")
    for attempt in range(3):
        try:
            # Native curl uses the operating system's certificate store on macOS/Windows.
            # Keep TLS verification enabled; Python's own trust store is the fallback.
            curl = "/usr/bin/curl" if Path("/usr/bin/curl").is_file() else shutil.which("curl")
            if curl:
                subprocess.run([curl, "--fail", "--location", "--silent", "--show-error",
                                "--connect-timeout", "30", "--max-time", "3600",
                                "--output", str(destination), pack["url"]], check=True)
            else:
                request = urllib.request.Request(pack["url"], headers={"User-Agent": "DevGameArchive/1"})
                with urllib.request.urlopen(request, timeout=120) as response, destination.open("wb") as out:
                    shutil.copyfileobj(response, out, 4 * 1024 * 1024)
            if destination.stat().st_size != pack["size"] or digest(destination) != pack["sha256"]:
                raise ValueError("Release pack checksum mismatch: " + pack["name"])
            return
        except Exception:
            destination.unlink(missing_ok=True)
            if attempt == 2:
                raise
            time.sleep(2 * (attempt + 1))

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--with-runtime", action="store_true", help="Also restore the archived QA43 binaries")
    parser.add_argument("--verify-only", action="store_true", help="Check the restored files; do not download/write")
    parser.add_argument("--verify-git", action="store_true", help="Check only source files stored directly in Git")
    args = parser.parse_args()
    manifest = json.loads((ROOT / "archive/files.json").read_text(encoding="utf-8"))
    release = json.loads((ROOT / "archive/packs.json").read_text(encoding="utf-8"))
    selected = [x for x in manifest["files"] if (args.with_runtime or not x["runtime"]) and (not args.verify_git or x["storage"] == "git")]
    pending = []
    for row in selected:
        if not HEX.fullmatch(row["sha256"]) or not 0 <= row["mode"] <= 0o777:
            raise ValueError("Invalid file metadata")
        p = target(row["path"])
        if p.exists():
            if not p.is_file() or p.stat().st_size != row["size"] or digest(p) != row["sha256"]:
                raise ValueError("Existing file differs; move it aside before restoring: " + row["path"])
        elif args.verify_only or args.verify_git or row["storage"] == "git":
            raise FileNotFoundError(row["path"])
        else:
            pending.append(row)
    if args.verify_only or args.verify_git:
        print(f"Verified {len(selected):,} files.")
        return
    if pending and not shutil.which("zstd"):
        raise RuntimeError("Install zstd, then run this script again.")
    needed = {x["sha256"] for row in pending for x in row["chunks"]}
    for key in needed:
        if not HEX.fullmatch(key) or key not in release["objects"]:
            raise ValueError("Missing or invalid object")
    packs = [x for x in release["packs"] if any(release["objects"][key]["pack"] == x["name"] for key in needed)]
    print(f"Restore {len(pending):,} files; download {len(packs)} packs ({sum(x['size'] for x in packs) / 1024**3:.2f} GiB).")
    print("Temporary object storage is removed on exit. Allow space for restored files plus about 35 GiB of temporary data.")
    with tempfile.TemporaryDirectory(prefix="devgame-restore-") as temp:
        cache = Path(temp)
        for number, pack in enumerate(packs, 1):
            print(f"Downloading {number}/{len(packs)}: {pack['name']}", flush=True)
            archive = cache / "pack.tar.zst"
            download(pack, archive)
            proc = subprocess.Popen(["zstd", "-q", "-d", "-c", str(archive)], stdout=subprocess.PIPE)
            try:
                with tarfile.open(fileobj=proc.stdout, mode="r|") as tar:
                    for entry in tar:
                        if not entry.isfile() or not HEX.fullmatch(entry.name):
                            raise ValueError("Unsafe archive entry")
                        obj = release["objects"].get(entry.name)
                        if obj is None or obj["pack"] != pack["name"] or entry.size != obj["size"]:
                            raise ValueError("Unexpected archive object")
                        if entry.name in needed:
                            out = cache / entry.name
                            with tar.extractfile(entry) as src, out.open("xb") as dst:
                                shutil.copyfileobj(src, dst, 4 * 1024 * 1024)
                            if digest(out) != entry.name:
                                raise ValueError("Object checksum mismatch")
                while proc.stdout.read(4 * 1024 * 1024):
                    pass
                if proc.wait() != 0:
                    raise RuntimeError("zstd decompression failed")
            finally:
                proc.stdout.close()
                if proc.poll() is None:
                    proc.kill()
                    proc.wait()
            archive.unlink()
        for number, row in enumerate(pending, 1):
            out = target(row["path"])
            out.parent.mkdir(parents=True, exist_ok=True)
            partial = out.with_name(out.name + ".devgame-restoring")
            if partial.exists():
                raise FileExistsError(partial)
            try:
                with partial.open("xb") as dst:
                    for chunk in row["chunks"]:
                        with (cache / chunk["sha256"]).open("rb") as src:
                            shutil.copyfileobj(src, dst, 4 * 1024 * 1024)
                if partial.stat().st_size != row["size"] or digest(partial) != row["sha256"]:
                    raise ValueError("Restored file checksum mismatch: " + row["path"])
                os.chmod(partial, row["mode"])
                os.replace(partial, out)
            finally:
                partial.unlink(missing_ok=True)
            if number % 2000 == 0:
                print(f"Restored {number:,}/{len(pending):,}", flush=True)
    for row in selected:
        os.chmod(target(row["path"]), row["mode"])
    print(f"Restored and verified {len(selected):,} files. Unity editor: {manifest['unityVersion']}.")

if __name__ == "__main__":
    main()
