#!/usr/bin/env python3
"""Проверка preimage/postimage пакета. --apply выполняет только явно выбранное применение трёх файлов."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import tempfile


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true', help='Только root после того же независимого review и освобождения active файлов')
    args = parser.parse_args()
    staged = Path(__file__).resolve().parent
    root = next(p for p in staged.parents if (p / 'CURRENT.md').is_file())
    manifest = json.loads((staged / 'manifest.json').read_text())
    files = manifest['files']
    expected = {
        'apps/unity/DevGame/Assets/DevGame/S2/Communication/S2Communication.cs',
        'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs',
        'tools/s3/comms-isolation-route.py',
    }
    if {r['path'] for r in files} != expected or len(files) != 3:
        raise SystemExit('PACKAGE_SCOPE_REJECTED')
    pending = []
    for row in files:
        relative = row['path']
        before, after, target = staged / 'before' / relative, staged / 'after' / relative, root / relative
        if after.is_symlink() or not after.is_file() or sha(after) != row['after_sha256']:
            raise SystemExit('POSTIMAGE_REJECTED: ' + relative)
        if row['before_sha256'] is not None and (before.is_symlink() or sha(before) != row['before_sha256']):
            raise SystemExit('PRESERVED_PREIMAGE_REJECTED: ' + relative)
        if any(p.is_symlink() for p in (target, *target.parents)):
            raise SystemExit('TARGET_SYMLINK_REJECTED: ' + relative)
        actual = sha(target) if target.exists() else None
        if actual == row['after_sha256']:
            continue
        if actual != row['before_sha256']:
            raise SystemExit('ACTIVE_CHANGED_REBASE_REQUIRED: ' + relative)
        pending.append((after, target))
    if args.apply:
        for source, target in pending:
            # Все3 preimage проверены до первой записи. Никаких БД/процессов/сборок.
            descriptor, temporary = tempfile.mkstemp(prefix='.comms-staged-', dir=target.parent)
            try:
                with os.fdopen(descriptor, 'wb') as stream:
                    stream.write(source.read_bytes())
                    stream.flush()
                    os.fsync(stream.fileno())
                os.chmod(temporary, target.stat().st_mode & 0o777 if target.exists() else 0o644)
                os.replace(temporary, target)
            finally:
                if os.path.exists(temporary):
                    os.unlink(temporary)
    print(('APPLIED' if args.apply else 'CHECK_ONLY_OK') + ': ' + str(len(pending)) + ' files')


if __name__ == '__main__':
    main()
