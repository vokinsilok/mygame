#!/usr/bin/env python3
"""Один scoped readonly after восстановленного r2; никаких исправлений данных."""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
CHECKS = []


def need(value, code):
    if not value:
        raise ValueError(code)
    CHECKS.append(code)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')


def ledger(module, values, actor):
    iso = module.iso
    env = iso.pg_environment(55432, values['world_database'], values['world_database'], values['world'])
    env['PGOPTIONS'] = '-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000'
    # Только точное равенство настоящих persisted rows; raw receipts наружу не выводятся.
    query = ("SELECT json_build_object('default_read_only',current_setting('default_transaction_read_only'),"
             "'transaction_read_only',current_setting('transaction_read_only'),'data',"
             "(SELECT coalesce(jsonb_object_agg(operation_id::text,encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex')),'{}'::jsonb) "
             "FROM devgame_world.operations t WHERE server_id='" + values['server'] + "' AND character_id='" + actor + "'))")
    result = subprocess.run([str(iso.PG_BIN / 'psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'],
                            input=query, capture_output=True, text=True, env=env, timeout=30)
    need(result.returncode == 0, 'READONLY_LEDGER_SELECT_SUCCESS')
    value = json.loads(result.stdout)
    need(value['default_read_only'] == value['transaction_read_only'] == 'on', 'LEDGER_ACTUAL_BOTH_READONLY_FLAGS')
    return value


def main():
    need(sys.argv[1:] == ['--execute-owned-read-only'], 'EXPLICIT_OWNED_READONLY_REQUIRED')
    helper = ROOT / 'tools/s3/backup-restore.py'
    need(sha(helper) == 'e050c1b499af1c570048c87f08e119b8232a467a207829ed3e8e82fb77b3d695', 'REVIEWED_HELPER_SHA')
    spec = importlib.util.spec_from_file_location('recovery_readonly_after', helper)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    target, source = module.load_recovery('t3-recovery-native-r2')
    stand = module.iso.run_path(target['run'])
    module.source_stopped(source)  # source lock/free ports + actual graceful source log; never starts/stops anything.
    world_log = max((stand / 'logs').glob('*world.log'), key=lambda p: p.stat().st_mtime)
    tail = world_log.read_bytes()[-1048576:]
    need(b'S1_SERVER_STOPPED' in tail and tail.rfind(b'S1_SERVER_STOPPED') > tail.rfind(b'S1_SERVER_READY'), 'RECOVERY_WORLD_GRACEFULLY_STOPPED')
    backup = module.backup_path('t3-r1', 'frozen-candidate24-r1')
    manifest = module.iso.read_json(backup / 'backup.json', private=True)
    need(manifest['complete'] is True, 'COMPLETE_FROZEN_BACKUP')
    before = module.read_typed(backup / 'typed-source.json')
    need(before['summary'] == manifest['summary'], 'BACKUP_TYPED_SUMMARY_BINDING')
    native = stand / 'private/native-6f8e961aab624846859219f3c2fc3638'
    summary = module.iso.read_json(native / 'summary.json', private=True)
    need(summary['route_complete'] is True and summary['failure'] is None and summary['ordinal'] == 8
         and summary['client']['native_exit_code'] == 0 and summary['client']['lease_cleanup_confirmed'] is True, 'AUTHENTIC_NATIVE_REPLAY_COMPLETE_CLEAN')
    response = module.iso.read_json(native / 'step-0013.json', private=True)['response']
    need(response['operation'] == '8f649b83-0524-519c-8096-7222f4b96f89' and response['replayed'] is True
         and not response.get('error'), 'EXACT_OLD_COMPLETE_SAVED_REPLAY')
    population = module.iso.read_json(stand / 'private/population.json', private=True)
    actor = next(row['account_id'] for row in population['accounts'] if row['ordinal'] == 8)
    need(actor == '18ac99cf-fb30-499c-b57b-d2c651a3bc76', 'OLD_ACTOR8_EXACT_ID')
    inputs = {str(path.relative_to(ROOT)): sha(path) for path in
              (helper, module.iso.FIXTURE, backup / 'backup.json', backup / 'typed-source.json', native / 'summary.json', native / 'step-0013.json')}
    output = stand / 'private' / ('recovery-after-' + uuid.uuid4().hex)
    output.mkdir(mode=0o700)
    after = module.capture(target, population)
    save(output / 'typed-after.json', after)
    need(all(row.get('readonly_inspection') is True for row in after['characters']), 'ALL_FIFTY_TYPED_READONLY_INSPECTIONS')
    old = next(row for row in before['characters'] if row['account_id'] == actor)
    new = next(row for row in after['characters'] if row['account_id'] == actor)
    excluded = {'position', 'hunger', 'thirst', 'fatigue'}
    need(set(old['snapshot']) == set(new['snapshot']), 'EXACT_CHARACTER_TYPED_SCHEMA')
    for key in old['snapshot']:
        if key == 'items':
            need({i['uid']: i for i in old['snapshot'][key]} == {i['uid']: i for i in new['snapshot'][key]}, 'ALL_EXACT_TYPED_ITEM_FIELDS')
        elif key not in excluded:
            need(old['snapshot'][key] == new['snapshot'][key], 'EXACT_' + key.upper())
    need(new['snapshot']['money'] == 10401 and len(new['snapshot']['items']) == 22, 'FINAL_10401_AND_22_UID')
    need(before['documents'] == after['documents'], 'ALL_SEVEN_TYPED_DOCUMENTS_BYTE_VERSION_AND_STATE_UNCHANGED')
    old_others = {r['account_id']: r['snapshot'] for r in before['characters'] if r['account_id'] != actor}
    new_others = {r['account_id']: r['snapshot'] for r in after['characters'] if r['account_id'] != actor}
    need(old_others == new_others, 'OTHER_FORTY_NINE_CHARACTER_SNAPSHOTS_UNCHANGED')
    old_ledger, new_ledger = ledger(module, source, actor), ledger(module, target, actor)
    need(all(new_ledger['data'].get(op) == value for op, value in old_ledger['data'].items()), 'ALL_ORIGINAL_ACTOR_LEDGER_ROWS_EXACT')
    need('8f649b83-0524-519c-8096-7222f4b96f89' in old_ledger['data'], 'ORIGINAL_COMPLETE_ROW_INCLUDED')
    need(all(sha(ROOT / name) == value for name, value in inputs.items()), 'INPUTS_UNCHANGED')
    save(output / 'ledger-hashes.json', {'source': old_ledger, 'recovered': new_ledger})
    result = {'status': 'SCOPED_RESTORED_NATIVE_AND_TYPED_PASS', 'checks': len(CHECKS), 'check_names': CHECKS,
              'money': 10401, 'item_count': 22, 'characters': 50, 'named_documents': 7,
              'original_ledger_rows_exact': len(old_ledger['data']),
              'additional_runtime_rows': len(set(new_ledger['data']) - set(old_ledger['data'])),
              'legitimate_observed_deltas': {k: {'before': old['snapshot'][k], 'after': new['snapshot'][k]} for k in excluded},
              'input_sha256': inputs, 'global_db_equal_after_runtime': False, 'windows_verified': False, 't3_go': False}
    save(output / 'summary.json', result)
    print(json.dumps({'status': result['status'], 'checks': result['checks'], 'summary': str(output / 'summary.json'), 'sha256': sha(output / 'summary.json')}))


if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) else type(error).__name__
        print('Recovery readonly after failed: ' + code, file=sys.stderr)
        raise SystemExit(1)
