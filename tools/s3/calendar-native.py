#!/usr/bin/env python3
"""Один ограниченный native шаг календарного T3 через существующий stand/owner IPC; без seed/reset."""
import argparse
import asyncio
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import time

ROOT = Path(__file__).resolve().parents[2]


def module(name, file):
    spec = importlib.util.spec_from_file_location(name, ROOT / 'tools/s3' / file)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', choices=['t3-calendar-r1', 't3-calendar-r2'], required=True)
    parser.add_argument('--index', type=Path, required=True, help='Private calendar index.json')
    parser.add_argument('--route', required=True, help='Точное имя JSON из index.routes')
    parser.add_argument('--client', type=Path, required=True)
    parser.add_argument('--client-sha256', required=True)
    args = parser.parse_args()
    # --help выходит до импорта helpers; никакого сервиса на import не запускается.
    require = lambda value, code: value or fail(code)
    require(re.fullmatch(r'[0-9a-f]{64}', args.client_sha256), 'CLIENT_SHA_SCHEMA')
    require(args.client.is_file() and not args.client.is_symlink(), 'CLIENT_FILE')
    with args.client.open('rb') as stream:
        require(hashlib.file_digest(stream, 'sha256').hexdigest() == args.client_sha256, 'CLIENT_SHA_MISMATCH')
    native = module('calendar_gameplay_native', 'gameplay-probe.py')
    economy = module('calendar_existing_economy', 'economic-route.py')
    # Тот же production-facing NativeClient, но issue защищён existing lease preflight.
    class CalendarNative(economy.GuardedNative):
        async def tick(self):
            await super().tick()
            status = self.directory / 'status.json'
            if status.exists():
                require(native.read_private(status).get('protocol') == 204, 'NATIVE_PROTOCOL_MISMATCH')
    native.NativeClient = CalendarNative
    values = native.isolated.load(args.run)
    require(values.get('initial_profile') == 'calendar-offline-v1', 'INITIAL_PROFILE')
    stand = native.isolated.run_path(args.run)
    index = native.read_private(args.index)
    require(index.get('purpose') == native.PURPOSE and index.get('run_id') == values['run_id'], 'INDEX_IDENTITY')
    require(args.index.absolute().parent.parent == stand / 'private', 'INDEX_LOCATION')
    routes = [r for r in index.get('routes', []) if r.get('file') == args.route]
    require(len(routes) == 1 and Path(args.route).name == args.route, 'ROUTE_NOT_INDEXED')
    route = routes[0]
    seed = native.read_private(stand / 'evidence/population-seed.json', 1048576)
    require(seed.get('run_id') == values['run_id'] and seed.get('server_id') == values['server'], 'SEED_IDENTITY')
    calendar = seed['result']['calendar']
    require(calendar.get('profile') == 'calendar-offline-v1' and calendar.get('clock_override') is False, 'SEED_PROFILE')
    remaining = calendar['captured_real_unix_seconds'] + 900 - time.time()
    require(65 <= remaining <= 900, 'TOTAL_CALENDAR_DEADLINE')
    seconds = min(180, int(remaining - 35))
    lock = os.open(stand / '.calendar-native.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        before = economy.source_hashes()
        before['tools/s3/calendar-native.py'] = hashlib.sha256(Path(__file__).read_bytes()).hexdigest()
        native_args = argparse.Namespace(run=args.run, ordinal=route['ordinal'], client=args.client,
            route=args.index.absolute().parent / args.route, seconds=seconds,
            headless=not route['rendered_required'], expected_owner=route['expected_owner'])
        result = asyncio.run(native.run(native_args))
        after = {name: hashlib.sha256((ROOT / name).read_bytes()).hexdigest() for name in before}
        # Сводка без account IDs/credentials. Native подробности — в existing private directories.
        evidence = stand / 'private' / ('calendar-native-' + str(time.time_ns()) + '.json')
        native.write_private(evidence, {'purpose': native.PURPOSE, 'run_id': values['run_id'], 'route': args.route,
            'client_sha256': args.client_sha256, 'sources_before': before, 'sources_after': after,
            'native_exit': result, 'seconds_budget': seconds, 'full_t3_complete': False,
            'warning_actualRepaint_verified': False})
        require(before == after, 'SOURCE_CHANGED')
        return result
    finally:
        os.close(lock)


def fail(code):
    raise ValueError(code)


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        reason = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z_]{3,80}', str(error)) else 'CALENDAR_NATIVE_REJECTED'
        raise SystemExit(reason + '; evidence сохранены, reset не выполнен')
