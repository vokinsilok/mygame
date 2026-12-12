#!/usr/bin/env python3
"""Применяется только provenance runner после review; копия offline planner остаётся staged."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

sys.dont_write_bytecode = True
BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--apply', action='store_true')
    args = parser.parse_args()
    manifest = json.loads((BASE / 'manifest.json').read_text())
    for name, row in manifest['files'].items():
        if sha(ROOT / name) != row['before_sha256'] or sha(BASE / 'before' / name) != row['before_sha256']:
            raise SystemExit('PREIMAGE_CHANGED_REBASE_REQUIRED: ' + name)
        if sha(BASE / 'after' / name) != row['after_sha256']:
            raise SystemExit('STAGED_SHA_MISMATCH: ' + name)
    if args.apply:
        for name in manifest['apply_files']:
            (ROOT / name).write_bytes((BASE / 'after' / name).read_bytes())
        if any(sha(ROOT / name) != manifest['files'][name]['after_sha256'] for name in manifest['apply_files']):
            raise SystemExit('APPLIED_SHA_MISMATCH')
    print(json.dumps({'status': 'APPLIED_PROVENANCE_ONLY' if args.apply else 'SOUTH_PREIMAGES_AND_AFTER_MATCH',
                      'active_writes': len(manifest['apply_files']) if args.apply else 0,
                      'planner_active_writes': 0, 'apps_started': 0, 'database_connections': 0}, ensure_ascii=False))


if __name__ == '__main__':
    main()
