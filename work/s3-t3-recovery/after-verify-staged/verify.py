#!/usr/bin/env python3
"""Frozen recovery after: узкий played-time delta; SQL только по explicit root opt-in."""
import argparse
import copy
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import stat
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
ACTOR = '18ac99cf-fb30-499c-b57b-d2c651a3bc76'
COMPLETE = '8f649b83-0524-519c-8096-7222f4b96f89'
PLAYED = '1d628c39-e281-42a0-aa5b-d75ae4444797'
CHECKS = []
QUERY = """SELECT json_build_object(
'default_read_only',current_setting('default_transaction_read_only'),
'transaction_read_only',current_setting('transaction_read_only'),'database',current_database(),
'table',(SELECT json_build_object('rows',count(*),'sha256',encode(sha256(convert_to(coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex'))
 FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM devgame_world.operations t) hashes),
'data',(SELECT coalesce(jsonb_object_agg(operation_id::text,encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex')),'{}'::jsonb)
 FROM devgame_world.operations t WHERE server_id=:'server'::uuid AND character_id=:'actor'::uuid),
'played',(SELECT json_build_object('result',convert_from(result,'UTF8')::jsonb,'world_receipt_present',world_receipt IS NOT NULL)
 FROM devgame_world.operations WHERE server_id=:'server'::uuid AND character_id=:'actor'::uuid AND operation_id=:'played'::uuid));"""


def need(value, code):
    if not value:
        raise ValueError(code)
    CHECKS.append(code)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    info = path.lstat()
    need(not any(p.is_symlink() for p in (path, *path.parents)) and stat.S_ISREG(info.st_mode)
         and stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid()
         and info.st_nlink == 1 and 0 < info.st_size <= 67108864, 'PRIVATE_FROZEN_FILE')
    return json.loads(path.read_text())


def save(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)
        stream.write('\n')


def pins(bundle):
    need(all(sha(ROOT / p) == h for p, h in bundle['input_sha256'].items()), 'ALL_FROZEN_INPUT_SHA256')


def ledger(module, values, until):
    need(time.monotonic() < until, 'TOTAL_DEADLINE_BEFORE_SELECT')
    env = module.iso.pg_environment(55432, values['world_database'], values['world_database'], values['world'])
    env['PGOPTIONS'] = '-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000'
    args = [str(module.iso.PG_BIN / 'psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-Atq',
            '-v', 'server=' + values['server'], '-v', 'actor=' + ACTOR, '-v', 'played=' + PLAYED]
    result = subprocess.run(args, input=QUERY, capture_output=True, text=True, env=env, timeout=min(30, until-time.monotonic()))
    need(time.monotonic() < until and result.returncode == 0, 'BOUNDED_READONLY_SELECT_SUCCESS')
    value = json.loads(result.stdout)
    need(value['default_read_only'] == value['transaction_read_only'] == 'on'
         and value['database'] == values['world_database'], 'ACTUAL_BOTH_READONLY_FLAGS_AND_DATABASE')
    return value


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    mode = cli.add_mutually_exclusive_group(required=True)
    mode.add_argument('--offline', action='store_true', help='Только frozen JSON; ledger остаётся pending')
    mode.add_argument('--execute-owned-read-only', action='store_true', help='Root: два constant SELECT, без нового typed capture')
    args = cli.parse_args()
    until = time.monotonic() + 100
    bundle = json.loads((HERE / 'manifest.json').read_text())
    pins(bundle)
    files = {k: ROOT / v for k, v in bundle['files'].items()}
    before, after, backup = (read(files[k]) for k in ('before', 'after', 'backup'))
    native, replay = (read(files[k]) for k in ('native', 'replay'))
    target_config, source_config = (read(files[k]) for k in ('target_config', 'source_config'))
    need(backup['complete'] is True and backup['summary'] == before['summary'], 'COMPLETE_BACKUP_TYPED_BINDING')
    need(native['route_complete'] is True and native['failure'] is None and native['ordinal'] == 8
         and native['client']['native_exit_code'] == 0 and native['client']['lease_cleanup_confirmed'] is True
         and all(s['passed'] is True for s in native['steps']) and len(native['steps']) == 15, 'ACTUAL_NATIVE_15_STEPS_CLEAN')
    need(native['run_id'] == target_config['run_id'] and native['server_id'] == target_config['server']
         and native['server_id'] == source_config['server'], 'NATIVE_CAPTURE_NAMESPACE')
    response = replay['response']
    need(response['operation'] == COMPLETE and response['replayed'] is True and not response.get('error'), 'OLD_COMPLETE_ACTUAL_SAVED_REPLAY')
    elapsed = native['elapsed_seconds']
    need(type(elapsed) in (int, float) and math.isfinite(elapsed) and 0 < elapsed < 120, 'BOUNDED_NATIVE_ELAPSED')
    old_rows = {r['account_id']: r for r in before['characters']}
    new_rows = {r['account_id']: r for r in after['characters']}
    need(len(before['characters']) == len(after['characters']) == len(old_rows) == len(new_rows) == 50
         and old_rows.keys() == new_rows.keys() and ACTOR in old_rows, 'EXACT_FIFTY_CHARACTERS')
    need(all(r['readonly_inspection'] is True and r['foreign_namespace_character_missing'] is True
             for r in before['characters'] + after['characters']), 'CAPTURE_READONLY_FOREIGN_GUARDS')
    need(all(r['account_id'] == r['snapshot']['character_id'] for r in before['characters'] + after['characters']), 'ALL_CAPTURE_ACCOUNT_CHARACTER_BINDINGS')
    old, new = old_rows[ACTOR]['snapshot'], new_rows[ACTOR]['snapshot']
    need(old.keys() == new.keys() and new['money'] == 10401 and len(new['items']) == 22
         and new['public_id'] == native['owner_public_id'], 'FINAL_NATIVE_PUBLIC_ID_10401_22_UID')
    volatile = {'position', 'hunger', 'thirst', 'fatigue'}
    for key in old:
        if key == 'items':
            x, y = ({i['uid']: i for i in v['items']} for v in (old, new))
            need(len(x) == len(y) == 22 and x == y, 'ALL_22_UID_COMPLETE_TYPED_FIELDS_EXACT')
        elif key not in volatile:
            need(old[key] == new[key], 'EXACT_CHARACTER_' + key.upper())
    need(all(old_rows[k]['snapshot'] == new_rows[k]['snapshot'] for k in old_rows if k != ACTOR), 'OTHER_49_FULL_SNAPSHOTS_EXACT')
    od, nd = ({d['name']: d for d in v['documents']} for v in (before, after))
    need(len(before['documents']) == len(after['documents']) == len(od) == len(nd) == 7
         and od.keys() == nd.keys() == {'economy', 'auction', 'society', 'storage', 'progress', 'administration', 'spawn'}, 'EXACT_SEVEN_DOCUMENT_NAMES')
    need(all(od[k] == nd[k] for k in od if k != 'progress'), 'OTHER_SIX_ENTIRE_DOCUMENTS_EXACT')
    op, np = od['progress'], nd['progress']
    os_, ns = op['typed_state'], copy.deepcopy(np['typed_state'])
    old_ops, new_ops = os_['ProcessedOperations'], ns['ProcessedOperations']
    need(len(set(old_ops)) == len(old_ops) and len(set(new_ops)) == len(new_ops)
         and PLAYED not in old_ops and new_ops == old_ops + [PLAYED], 'ONLY_ONE_EXACT_PLAYED_OPERATION_APPENDED')
    delta = ns['Characters'][ACTOR]['PlayedSeconds'] - os_['Characters'][ACTOR]['PlayedSeconds']
    need(type(delta) is int and 0 < delta <= math.ceil(elapsed), 'ONLY_ACTOR8_BOUNDED_PLAYED_SECONDS')
    ns['Characters'][ACTOR]['PlayedSeconds'] = os_['Characters'][ACTOR]['PlayedSeconds']
    ns['ProcessedOperations'] = old_ops
    need(ns == os_, 'ALL_OTHER_PROGRESS_FIELDS_EXACT_INCLUDING_C2_C3_EVENTS_COST_XP')
    normalized = dict(np, Version=op['Version'], payload_sha256=op['payload_sha256'], typed_state=os_)
    need(np['Version'] == op['Version'] + 1 and normalized == op, 'PROGRESS_ENVELOPE_EXACT_VERSION_PLUS_ONE')
    output_parent = HERE / 'runs'
    if not output_parent.exists():
        output_parent.mkdir(mode=0o700)
    need(not output_parent.is_symlink() and stat.S_IMODE(output_parent.stat().st_mode) == 0o700
         and output_parent.stat().st_uid == os.getuid(), 'PRIVATE_OUTPUT_PARENT')
    output = output_parent / ('after-' + uuid.uuid4().hex)
    output.mkdir(mode=0o700)
    status = 'OFFLINE_TYPED_DELTA_EXACT_LEDGER_PENDING'
    if args.execute_owned_read_only:
        spec = importlib.util.spec_from_file_location('scoped_recovery', files['helper'])
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        target, source = module.load_recovery('t3-recovery-native-r2')
        need(target == target_config and source == source_config, 'CANONICAL_OWNED_RECOVERY_CONFIGS')
        a, b = ledger(module, source, until), ledger(module, target, until)
        save(output / 'ledger-private.json', {'source': a, 'restored': b})
        need(a['table'] == before['tables']['world']['devgame_world.operations']
             and b['table'] == after['tables']['world']['devgame_world.operations'], 'LEDGERS_BOUND_TO_BOTH_FROZEN_TABLE_DIGESTS')
        need(COMPLETE in a['data'] and all(b['data'].get(k) == v for k, v in a['data'].items()), 'ALL_HISTORICAL_ACTOR_ROWS_EXACT_INCLUDING_COMPLETE_FINGERPRINT_RESULT_WORLD_RECEIPT')
        need(PLAYED not in a['data'] and PLAYED in b['data'] and a['played'] is None
             and b['played'] == {'result': {'kind': 'S3_INTENT_1', 'intent': 'played-time:' + PLAYED,
                                           'message': 'Наигранное время сохранено'}, 'world_receipt_present': True}, 'EXACT_ADDED_PLAYED_RECEIPT_NO_GENERIC_WHITELIST')
        status = 'SCOPED_RECOVERY_AFTER_PLAYTIME_AND_LEDGER_PASS'
    pins(bundle)
    need(time.monotonic() < until, 'TOTAL_DEADLINE_AFTER_ALL_WORK')
    report = {'status': status, 'checks': len(CHECKS), 'check_names': CHECKS, 'characters': 50, 'item_count': 22,
              'documents_exact': 6, 'played_operations': 1, 'played_seconds_delta': delta, 'native_elapsed_seconds': elapsed,
              'character_observed_exceptions': sorted(volatile), 'input_sha256': bundle['input_sha256'],
              'fresh_typed_capture': False, 'full_historical_world_transaction_rehash': False, 't3_go': False}
    save(output / 'summary.json', report)
    print(json.dumps({'status': status, 'checks': len(CHECKS), 'summary': str(output / 'summary.json'), 'sha256': sha(output / 'summary.json')}))


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print('Recovery scoped verification failed: ' + (str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
