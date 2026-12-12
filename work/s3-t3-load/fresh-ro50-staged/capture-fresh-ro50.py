#!/usr/bin/env python3
"""Root: bounded RO/RR capture только двух fresh load/soak стендов; без изменений данных."""
from pathlib import Path
import argparse
import base64
import hashlib
import importlib.util
import json
import os
import re
import signal
import subprocess
import sys
import time
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
sys.dont_write_bytecode = True

def need(ok, code):
    if not ok:
        raise ValueError(code)

def sha(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def save(path, value):
    data = (json.dumps(value, ensure_ascii=False, indent=2) + '\n').encode()
    need(len(data) <= 2 * 1024 * 1024, 'OUTPUT2M')
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(data)

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute-owned-readonly', action='store_true', required=True)
    parser.add_argument('--run', choices=('t3-load-meshy-r1', 't3-soak-meshy-r1'), required=True)
    parser.add_argument('--expected-run-id', metavar='32LOWERHEX', required=True)
    parser.add_argument('--expected-server', metavar='UUID-D', required=True)
    parser.add_argument('--population-sha256', metavar='64LOWERHEX', required=True)
    args = parser.parse_args()
    RUN, RUN_ID, SERVER = args.run, args.expected_run_id, args.expected_server
    need(args.execute_owned_readonly, 'EXPLICIT_ROOT_RO')
    need(re.fullmatch(r'[0-9a-f]{32}', RUN_ID) is not None and RUN_ID != '0' * 32, 'EXPECTED_RUN_ID32')
    need(re.fullmatch(r'[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}', SERVER) is not None and uuid.UUID(SERVER).int != 0, 'EXPECTED_SERVER_UUID')
    need(re.fullmatch(r'[0-9a-f]{64}', args.population_sha256) is not None, 'EXPECTED_POPULATION_SHA256')
    signal.signal(signal.SIGALRM, lambda *_: (_ for _ in ()).throw(TimeoutError()))
    signal.alarm(60)
    tool = ROOT / 'tools/s3/isolated-world.py'
    need(sha(tool) == '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3', 'PINNED_ISOLATION_HELPER')
    spec = importlib.util.spec_from_file_location('retake_ro_iso', tool)
    iso = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(iso)
    values = iso.load(RUN)
    need(values['run_id'] == RUN_ID and values['server'] == SERVER, 'FIXED_NAMESPACE')
    base = iso.run_path(RUN)
    population = base / 'private/population.json'
    need(sha(population) == args.population_sha256, 'SEALED_SAVED_POPULATION')
    plan = iso.read_json(population, private=True)
    ids = {row['account_id'] for row in plan['accounts']}
    need(plan['seeded'] is True and len(ids) == 50, 'SAVED50_NOT_RESEEDED')
    out = base / 'private' / ('retake-capture-' + uuid.uuid4().hex)
    out.mkdir(mode=0o700)
    started = time.time()
    query_hashes = {}
    def capture(kind, extra):
        marker = "'marker',(SELECT row_to_json(m) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)m)"
        query = "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;SET LOCAL statement_timeout='5000ms';SELECT json_build_object('default_transaction_read_only',current_setting('default_transaction_read_only'),'transaction_read_only',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,'captured_at',current_timestamp," + marker + ',' + extra + ');ROLLBACK;'
        query_hashes[kind] = hashlib.sha256(query.encode()).hexdigest()
        db = values[kind + '_database']
        env = iso.pg_environment(55432, db, db, values[kind])
        env['PGOPTIONS'] = '-c default_transaction_read_only=on -c statement_timeout=5000'
        result = subprocess.run([str(iso.PG_BIN / 'psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'], input=query, text=True, capture_output=True, timeout=15, env=env)
        need(result.returncode == 0 and len(result.stdout.encode()) <= 2 * 1024 * 1024, 'BOUNDED_RO_CAPTURE')
        row = json.loads(result.stdout)
        need(row['default_transaction_read_only'] == row['transaction_read_only'] == 'on' and row['isolation'] == 'repeatable read', 'ACTUAL_RO_RR')
        need(row['database'] == row['role'] == 's3qa_' + RUN_ID + '_' + kind and row['marker'] == {'purpose': iso.PURPOSE, 'run_id': str(uuid.UUID(RUN_ID)), 'server_id': SERVER, 'database_kind': kind}, 'ACTUAL_OWNED_ROLE_MARKER')
        return row
    common = capture('common', "'account_count',(SELECT count(*) FROM platform_accounts),'accounts',(SELECT json_agg(r) FROM (SELECT id::text,generation FROM platform_accounts ORDER BY id LIMIT 51)r),'leases',(SELECT json_agg(r) FROM (SELECT account_id::text,server_id,session_id::text,generation,state,expires_at,expires_at<=current_timestamp AS expired FROM platform_leases ORDER BY account_id LIMIT 51)r),'snapshot_metadata',(SELECT json_agg(r) FROM (SELECT account_id::text,server_id,character_id::text,revision,captured_at FROM platform_snapshots ORDER BY account_id LIMIT 51)r)")
    need(common['account_count'] == 50 and {r['id'] for r in common['accounts']} == ids, 'CURRENT_ALL50_ACCOUNT_IDENTITIES')
    need(all(r['account_id'] in ids and r['server_id'] == SERVER and (r['state'] == 'stopped' or r['expired']) for r in (common['leases'] or [])), 'NO_CURRENT_LIVE_ADMISSIONS')
    world = capture('world', "'character_count',(SELECT count(*) FROM devgame_world.characters),'characters',(SELECT json_agg(r) FROM (SELECT server_id::text,character_id::text,version,format_version,encode(state,'hex') state_hex FROM devgame_world.characters ORDER BY character_id LIMIT 51)r),'progress_rows',(SELECT json_agg(r) FROM (SELECT server_id::text,entity_id::text,kind,version,format_version,tombstone,encode(payload,'hex') payload_hex FROM devgame_world.entities WHERE kind='s3-progress' ORDER BY entity_id LIMIT 2)r),'entity_count',(SELECT count(*) FROM devgame_world.entities),'operation_count',(SELECT count(*) FROM devgame_world.operations),'identity_count',(SELECT count(*) FROM devgame_world.identities),'resource_generation_count',(SELECT count(*) FROM devgame_world.resource_generations)")
    need(world['character_count'] == 50 and len(world['characters']) == 50 and {r['character_id'] for r in world['characters']} == ids and all(r['server_id'] == SERVER for r in world['characters']), 'CURRENT_ALL50_WORLD_IDENTITIES')
    need(len(world['progress_rows']) == 1, 'ONE_CURRENT_PROGRESS')
    world['progress'] = world.pop('progress_rows')[0]
    save(out / 'current-common-readonly.json', common)
    payload = {'purpose': 'devgame-s3-load-retake-decoder-input-v1', 'run_id': RUN_ID, 'server_id': SERVER, 'population_base64': base64.b64encode(population.read_bytes()).decode(), 'world_capture': world}
    save(out / 'decoder-input.json', payload)
    proof = {'purpose': 'devgame-s3-root-current-retake-raw-capture-v1', 'source_sha256': sha(Path(__file__)), 'started_unix_seconds': started, 'ended_unix_seconds': time.time(), 'query_sha256': query_hashes, 'current_common_sha256': sha(out / 'current-common-readonly.json'), 'decoder_input_sha256': sha(out / 'decoder-input.json'), 'all50_identity_count': 50, 'world_character_count': world['character_count'], 'world_entity_count': world['entity_count'], 'world_operation_count': world['operation_count'], 'actual_both_startup_and_transaction_RO_RR': True, 'generation0_or_seed1_required': False, 'mutations_or_reseed': False}
    save(out / 'capture-proof.json', proof)
    print(json.dumps({'output': str(out), 'capture_proof_sha256': sha(out / 'capture-proof.json'), 'decoder_input_sha256': proof['decoder_input_sha256'], 'common_sha256': proof['current_common_sha256'], 'counts': {k: world[k] for k in ('character_count', 'entity_count', 'operation_count', 'identity_count', 'resource_generation_count')}}))

if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print(json.dumps({'status': 'RO_CAPTURE_REFUSED', 'code': str(error) if type(error) is ValueError else type(error).__name__}))
        raise SystemExit(1)
