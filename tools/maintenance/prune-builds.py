#!/usr/bin/env python3
"""Удаляет устаревшие binaries; исходники и факты проверок остаются на месте."""
from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[2]
BUILDS = ROOT / "work/s3-t3-integration"
STATE = ROOT / "work/maintenance/build-retention.json"
REPORT = ROOT / "work/maintenance/last-build-prune.json"
HISTORY = ROOT / "work/maintenance/build-prune-history.jsonl"
PRESERVE = {".json", ".meta"}


def free_bytes() -> int:
    stats = os.statvfs(ROOT)
    return stats.f_bavail * stats.f_frsize


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--keep-candidate", type=int, action="append",
                        help="Номера текущей и незавершённой сборки; заменяют сохранённый список.")
    parser.add_argument("--execute", action="store_true", help="Без этого флага только план.")
    args = parser.parse_args()
    previous = json.loads(STATE.read_text()) if STATE.exists() else {}
    keep = set(args.keep_candidate or previous.get("keep_candidates", []))
    if not keep or any(value < 1 for value in keep):
        parser.error("Нужен явный список текущих --keep-candidate; пустой список запрещён.")
    if len(keep) > 2:
        parser.error("Разрешены текущая версия и одна незавершённая замена.")
    if args.execute and not args.keep_candidate:
        parser.error("Для удаления явно укажите --keep-candidate текущей версии.")

    targets = []
    retained_roots = []
    for candidate in sorted(BUILDS.iterdir()):
        match = re.match(r"^candidate-(\d+)(?:-|$)", candidate.name)
        if not match:
            continue
        frozen = candidate / "FrozenBuilds"
        if int(match[1]) in keep:
            retained_roots.append(frozen)
            continue
        if frozen.is_dir() and not frozen.is_symlink():
            targets.append(frozen)

    # Удалять используемую программу либо мешать сборке нельзя.
    processes = subprocess.run(["ps", "-axo", "args="], check=True,
                               capture_output=True, text=True).stdout.splitlines()
    if args.execute:
        entries = {"DevGameS1.exe", "DevGameS1Server", "DevGameS3",
                   "DevGameS4", "DevGameS4.exe", "DevGameS4Server"}
        if targets and not any(path.name in entries for root in retained_roots
                               if root.is_dir() for path in root.rglob("*") if path.is_file()):
            raise SystemExit("В сохраняемых версиях нет executable; удаление отменено.")
        for command in processes:
            if "/Unity.app/Contents/MacOS/Unity" in command:
                raise SystemExit("Сначала штатно завершите Unity Editor/build.")
            if any(str(target) in command for target in targets):
                raise SystemExit("Одна из удаляемых версий ещё используется процессом.")
        if shutil.which("docker"):
            containers = subprocess.run(["docker", "ps", "-q"], capture_output=True,
                                        text=True, timeout=15)
            if containers.returncode and any("Docker.app/" in row for row in processes):
                raise SystemExit("Не удалось проверить mounts работающего Docker; удаление отменено.")
            for container in containers.stdout.splitlines() if containers.returncode == 0 else []:
                mounts = subprocess.run(["docker", "inspect", "--format", "{{json .Mounts}}", container],
                                        check=True, capture_output=True, text=True, timeout=15)
                for mount in json.loads(mounts.stdout):
                    source = Path(mount["Source"]).resolve()
                    if any(target.resolve().is_relative_to(source) or source.is_relative_to(target.resolve())
                           for target in targets):
                        raise SystemExit("Удаляемая версия смонтирована в работающий контейнер.")

    before_free = free_bytes()
    retained_hashes = {}
    rows = []
    for target in targets:
        if not target.resolve().is_relative_to(BUILDS.resolve()):
            raise SystemExit("Выход за область build outputs запрещён.")
        count = size = 0
        for directory, dirs, files in os.walk(target, topdown=False, followlinks=False):
            parent = Path(directory)
            for name in files:
                path = parent / name
                if not path.is_symlink() and path.suffix.lower() in PRESERVE:
                    retained_hashes[path] = hashlib.sha256(path.read_bytes()).hexdigest()
                    continue
                size += path.lstat().st_size
                count += 1
                if args.execute:
                    path.unlink()
            for name in dirs:
                path = parent / name
                if path.is_symlink():
                    if args.execute:
                        path.unlink()
                elif args.execute and not any(path.iterdir()):
                    path.rmdir()
        rows.append({"path": str(target.relative_to(ROOT)), "removed_files": count,
                     "logical_bytes": size})

    if args.execute:
        for path, expected in retained_hashes.items():
            if hashlib.sha256(path.read_bytes()).hexdigest() != expected:
                raise SystemExit("Нарушена сохранность metadata: " + str(path.relative_to(ROOT)))
    report = {"at_utc": datetime.now(timezone.utc).isoformat(), "executed": args.execute,
              "keep_candidates": sorted(keep), "groups": rows,
              "removed_files": sum(row["removed_files"] for row in rows),
              "logical_bytes": sum(row["logical_bytes"] for row in rows),
              "retained_metadata_files": len(retained_hashes),
              "free_bytes_delta": free_bytes() - before_free}
    if args.execute:
        STATE.parent.mkdir(parents=True, exist_ok=True)
        STATE.write_text(json.dumps({"keep_candidates": sorted(keep)}, indent=2) + "\n")
        REPORT.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
        with HISTORY.open("a") as stream:
            stream.write(json.dumps(report, ensure_ascii=False) + "\n")
    print(json.dumps({key: value for key, value in report.items() if key != "groups"},
                     ensure_ascii=False))


if __name__ == "__main__":
    main()
