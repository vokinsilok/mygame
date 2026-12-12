#!/usr/bin/env python3
"""Readonly durable readback ровно10 fresh load-metrics accounts; без admission/seed/native/services."""
import argparse
import asyncio
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import secrets
import stat
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s2_readback_gameplay', ROOT / 'tools/s2/gameplay-probe.py')
gameplay = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gameplay)
isolated = gameplay.isolated


def check(condition, code):
    if not condition:
        raise ValueError(code)


def secure_directory(path):
    isolated.private_directory(path)


def read_private(path, limit=4 * 1024 * 1024):
    secure_directory(path.parent)
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, 'rb') as stream:
        info = os.fstat(stream.fileno())
        check(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
            and info.st_uid == os.getuid() and info.st_nlink == 1 and 0 < info.st_size <= limit, 'PRIVATE_FILE')
        raw = stream.read(limit+1)
    check(len(raw) <= limit, 'PRIVATE_SIZE')
    def unique(pairs):
        result = {}
        for key, value in pairs:
            check(key not in result, 'JSON_DUPLICATE')
            result[key] = value
        return result
    return json.loads(raw, object_pairs_hook=unique)


TOTAL_KEYS = ('starters', 'pose_saves', 'stock_clock_saves', 'gather_cloth', 'gather_metal',
    'craft_reserved', 'craft_completed', 'craft_cancelled', 'hands_completed', 'food_uses', 'water_uses',
    'arrival_choices', 'final_bandages', 'final_cloth', 'final_metal', 'final_food', 'final_water_ml',
    'final_general_xp', 'final_crafting_xp', 'final_money', 'final_ammo', 'final_loaded_ammo',
    'final_weight_grams', 'max_cloth_stock_version', 'max_metal_stock_version')


def public_report(report):
    def only(row, keys):
        return {key: row[key] for key in keys if key in row}
    result = only(report, ('schema', 'purpose', 'profile', 'passed', 'failures', 'accounts',
        'server_binding_sha256', 'readonly_repeatable_read_both_databases', 'actual_format4_decode_validate',
        'receipt_amounts_encoded', 'fixed_catalog_final_balance_verified', 'historical_full_state_replay_claimed',
        'cross_actor_active_uid_uniqueness', 'active_uid_set_sha256', 'limitations'))
    result['totals'] = only(report.get('totals', {}), TOTAL_KEYS)
    result['actors'] = []
    for actor in report.get('actors', []):
        row = only(actor, ('ordinal', 'passed', 'failure', 'typed_format', 'typed_validate', 'version',
            'state_sha256', 'body_id_sha256', 'item_uid_set_sha256', 'active_items', 'health', 'money',
            'life', 'bleeding_total', 'active_craft',
            'ammunition', 'loaded_ammo', 'bandages', 'cloth', 'metal', 'food', 'water_ml', 'weight_grams',
            'deterministic_starter_roles_preserved', 'random_rifle_detector_baseline_uid_equality_claimed'))
        if 'skills' in actor:
            row['skills'] = only(actor['skills'], ('general_xp', 'crafting_xp', 'medicine_xp', 'repair_xp'))
        if 'completed_receipts' in actor:
            row['completed_receipts'] = only(actor['completed_receipts'], TOTAL_KEYS)
        result['actors'].append(row)
    result['stocks'] = [only(stock, ('source', 'count', 'elapsed_working_seconds', 'version', 'implicit_default',
        'npc_template', 'kind', 'capacity', 'required_minimum_version', 'receipt_dependency_verified',
        'successful_load_gathers_from_receipts', 'gathers_inferred_from_remaining_stock')) for stock in report.get('stocks', [])]
    return result


async def run(args):
    started = time.monotonic()
    values = isolated.load(args.run)
    directory = args.load_private
    check(directory.is_absolute() and directory.parent == isolated.run_path(args.run)
        and re.fullmatch(r'load-metrics-[0-9]{8}-[0-9]{6}-[0-9a-f]{12}', directory.name), 'LOAD_PRIVATE_BINDING')
    secure_directory(directory)
    clients = directory / 'clients'
    secure_directory(clients)
    config = read_private(directory / 'worker-config.json', 65536)
    check(config.get('profile') == 's2.0.2-dev' and config.get('count') == 10
        and config.get('target_seconds') == 300 and config.get('helper_seconds') == 340
        and config.get('server_id') == values['server'], 'LOAD_CONFIG_BINDING')
    check({p.name for p in clients.glob('client-*.json')} == {'client-' + str(i).zfill(2) + '.json' for i in range(10)}, 'TEN_CREDENTIAL_FILES')
    helper = read_private(directory / 'helper-summary.json')
    native = helper.get('clients', [])
    check(helper.get('requested_clients') == 10 and helper.get('requested_seconds') == 340
        and helper.get('scenario') is None and len(native) == 10
        and sorted(row.get('index') for row in native) == list(range(10)), 'LOAD_HELPER_BINDING')
    check(all(row.get('lease_cleanup_confirmed') is True and not row.get('cleanup_error')
        and not row.get('logout_error') for row in native), 'LOAD_LEASE_CLEANUP_UNCONFIRMED')
    load_public = read_private(directory / 'public-summary.json')
    check(load_public.get('schema') == 'devgame-s2-load-metrics-v1'
        and load_public.get('requested_clients') == 10 and load_public.get('target_steady_seconds') == 300,
        'LOAD_PUBLIC_BINDING')
    private = isolated.run_path(args.run) / ('load-readback-' + secrets.token_hex(6))
    isolated.private_directory(private, True)
    result = {'schema': 'devgame-s2-load-readback-wrapper-v1', 'purpose': isolated.PURPOSE,
        'profile': 's2.0.2-dev', 'passed': False, 'failure': None, 'accounts_bound': 0,
        'normal_login_logout_only': True, 'native_runtime_claimed': False,
        'load_metrics_passed': load_public.get('passed') is True, 'login_logout_cleanup': [],
        'load_evidence_sha256': hashlib.sha256((directory / 'public-summary.json').read_bytes()).hexdigest()}
    records = []
    try:
        await asyncio.to_thread(gameplay.owned_common_preflight, values)
        for index in range(10):
            credential = gameplay.load.read_credentials(clients, index)
            token = None
            logout = False
            try:
                login = await asyncio.to_thread(gameplay.qa_api, 'http://127.0.0.1:5180', 'login', None,
                    {'login': credential['login'], 'password': credential['password']})
                token = login['access_token']
                account = str(uuid.UUID(login['account_id']))
                check(account == login['account_id'] and uuid.UUID(account).int != 0, 'LOGIN_ACCOUNT_ID')
                current = await asyncio.to_thread(gameplay.qa_api, 'http://127.0.0.1:5180', 'sessions/current', token)
                check(current and current.get('state') == 'stopped' and current.get('account_id') == account
                    and current.get('server_id') == values['server'] and current.get('generation') == 1,
                    'LOGIN_STOPPED_OWN_LEASE_BINDING')
                records.append({'ordinal': index+1, 'account_id': account, 'login': credential['login']})
            finally:
                if token:
                    try:
                        await asyncio.to_thread(gameplay.qa_api, 'http://127.0.0.1:5180', 'logout', token, {})
                        logout = True
                    except Exception:
                        result['login_logout_cleanup'].append({'ordinal': index+1, 'logout_confirmed': False})
                        raise ValueError('NORMAL_LOGOUT_UNCONFIRMED')
                result['login_logout_cleanup'].append({'ordinal': index+1, 'logout_confirmed': logout})
        check(len(records) == 10 and len({r['account_id'] for r in records}) == 10
            and len({r['login'] for r in records}) == 10, 'TEN_DISTINCT_ACCOUNTS')
        result['accounts_bound'] = 10
        input_path = private / 'accounts.json'
        gameplay.write_json(input_path, {'purpose': isolated.PURPOSE, 'run_id': values['run_id'],
            'server_id': values['server'], 'accounts': records})
        process = await asyncio.create_subprocess_exec('dotnet', str(args.readback_dll), '--input', str(input_path),
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.PIPE,
            env=isolated.child_environment(values), limit=1024 * 1024)
        try:
            stdout, stderr = await asyncio.wait_for(process.communicate(), 95)
        except BaseException:
            if process.returncode is None:
                process.kill()
            await asyncio.wait_for(process.wait(), 5)
            raise ValueError('READBACK_CHILD_DEADLINE_OR_INTERRUPTED')
        check(len(stdout) <= 1024*1024 and len(stderr) <= 4096, 'READBACK_OUTPUT_LIMIT')
        if not stdout:
            error = stderr.decode(errors='replace').strip()
            raise ValueError(error if re.fullmatch(r'S2_LOAD_READBACK_[A-Z_]+', error) else 'READBACK_CHILD_FAILED')
        report = json.loads(stdout)
        check(report.get('schema') == 'devgame-s2-load-readback-v1' and report.get('purpose') == isolated.PURPOSE
            and report.get('profile') == 's2.0.2-dev' and report.get('accounts') == 10
            and report.get('server_binding_sha256') == hashlib.sha256(uuid.UUID(values['server']).bytes_le).hexdigest()
            and report.get('readonly_repeatable_read_both_databases') is True
            and [actor.get('ordinal') for actor in report.get('actors', [])] == list(range(1, 11)),
            'READBACK_REPORT_BINDING')
        gameplay.write_json(private / 'readback.json', report)
        result['readback'] = report
        result['passed'] = (process.returncode == 0 and report.get('passed') is True
            and len(result['login_logout_cleanup']) == 10
            and all(row['logout_confirmed'] for row in result['login_logout_cleanup']))
        if not result['passed']:
            result['failure'] = 'DURABLE_READBACK_FAILED'
    except Exception as error:
        code = str(error)
        result['failure'] = code if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]+', code) else type(error).__name__
    result['elapsed_seconds'] = round(time.monotonic()-started, 3)
    gameplay.write_json(private / 'summary.json', result)
    # C# report содержит только ordinal/counts/hashsets/фиксированные коды, без raw identity/UID.
    public = {key: result[key] for key in ('schema', 'purpose', 'profile', 'passed', 'failure', 'accounts_bound',
        'normal_login_logout_only', 'native_runtime_claimed', 'load_metrics_passed',
        'login_logout_cleanup', 'load_evidence_sha256', 'elapsed_seconds')}
    if 'readback' in result:
        public['readback'] = public_report(result['readback'])
    gameplay.write_json(private / 'public-summary.json', public)
    print('S2 load readonly evidence: ' + str(private / 'summary.json'))
    print('S2 load readonly sanitized evidence: ' + str(private / 'public-summary.json'))
    return 0 if result['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--load-private', required=True, type=Path)
    parser.add_argument('--readback-dll', required=True, type=Path)
    args = parser.parse_args()
    if not args.readback_dll.is_absolute() or args.readback_dll.is_symlink() or not args.readback_dll.is_file():
        parser.error('Нужен полный путь к отдельно собранному LoadReadback.dll')
    return asyncio.run(run(args))


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, ValueError, KeyError):
        print('S2 load readback: конфигурация/инструмент не подтверждены', file=sys.stderr)
        raise SystemExit(1)
