#!/usr/bin/env python3
"""R8: все три preimage проверяются до записи. По умолчанию только readonly guard."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.dont_write_bytecode = True
BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    manifest = json.loads((BASE / 'manifest.json').read_text())
    for name, row in manifest['files'].items():
        if sha(ROOT / name) != row['before_sha256']:
            raise SystemExit('ACTIVE_CHANGED_REBASE_REQUIRED: ' + name)
        if sha(BASE / 'before' / name) != row['before_sha256'] or sha(BASE / 'after' / name) != row['after_sha256']:
            raise SystemExit('STAGED_SHA_MISMATCH: ' + name)
    for name, expected in manifest['required_docsnav_v2_runtime_sha256'].items():
        if sha(ROOT / name) != expected:
            raise SystemExit('DOCSNAV_CONTEXT_DEPENDENCY_CHANGED: ' + name)
    if args.apply:
        for name in manifest['files']:
            (ROOT / name).write_bytes((BASE / 'after' / name).read_bytes())
        if any(sha(ROOT / name) != row['after_sha256'] for name, row in manifest['files'].items()):
            raise SystemExit('APPLIED_SHA_MISMATCH')
    print(json.dumps({'status': 'APPLIED' if args.apply else 'R8_PREIMAGES_AND_DEPENDENCIES_MATCH', 'files': len(manifest['files']),
                      'active_writes': len(manifest['files']) if args.apply else 0, 'apps_started': 0, 'database_connections': 0}, ensure_ascii=False))


if __name__ == '__main__':
    main()
