#!/usr/bin/env python3
"""Один bounded вызов existing Fixture inspect-world; source-only до Root actual."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import selectors
import signal
import stat
import subprocess
import sys
import time
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
HERE = ROOT / 'work/s3-t3-load/typed-world-readback-staged'
FIXTURE = 'debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507'
COMPILE = '4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff'
NAMES = {'economy', 'auction', 'society', 'storage', 'progress', 'administration', 'spawn'}
RAW_CAP, REPORT_CAP = 14 * 1024 * 1024, 2 * 1024 * 1024
DEFAULT_SERVER = '75e6925e-44e7-4786-9a25-6cb21ff6f904'


def need(ok, code):
    if not ok:
        raise ValueError(code)


def ident(value):
    need(type(value) is str, 'UUID_STRING')
    parsed = uuid.UUID(value)
    need(parsed.int != 0 and str(parsed) == value, 'CANONICAL_NONZERO_UUID')
    return value


def safe_path(value):
    need(type(value) is str, 'PATH_STRING')
    p = Path(value)
    need(p.is_absolute() and str(p) == value and '..' not in p.parts
         and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_NO_SYMLINK')
    return p


def pinned(ref, private=False):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'} and type(ref['sha256']) is str
         and re.fullmatch('[0-9a-f]{64}', ref['sha256']), 'EXPLICIT_REF_SHA')
    p = safe_path(ref['path'])
    fd = os.open(p, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, 'rb') as stream:
        st = os.fstat(stream.fileno())
        need(stat.S_ISREG(st.st_mode) and st.st_nlink == 1 and 0 < st.st_size <= 16 * 1024 * 1024
             and st.st_uid in (0, os.getuid()) and not (st.st_mode & 0o022), 'OWN_BOUNDED_INPUT')
        if private:
            need(st.st_uid == os.getuid() and stat.S_IMODE(st.st_mode) == 0o600, 'PRIVATE600')
        raw = stream.read(16 * 1024 * 1024 + 1)
        after = os.fstat(stream.fileno())
        need((st.st_dev, st.st_ino, st.st_size, st.st_mtime_ns) ==
             (after.st_dev, after.st_ino, after.st_size, after.st_mtime_ns), 'INPUT_CHANGED_DURING_READ')
    need(len(raw) == st.st_size and hashlib.sha256(raw).hexdigest() == ref['sha256'], 'INPUT_PIN_DRIFT')
    return raw


def unique_pairs(pairs):
    result = {}
    for key, value in pairs:
        need(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def parse(raw):
    def reject(_):
        raise ValueError('NONFINITE_JSON')
    return json.loads(raw, object_pairs_hook=unique_pairs, parse_constant=reject)


def read(ref, private=False):
    return parse(pinned(ref, private))


def save(p, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= REPORT_CAP, 'REPORT2M_NO_TRUNCATION')
    fd = os.open(p, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)
    return hashlib.sha256(raw).hexdigest()


def connection(v, kind):
    # URL-safe password проверен до интерполяции; credentials существуют только в памяти/env.
    db = 's3qa_' + v['run_id'] + '_' + kind
    return ('Host=127.0.0.1;Port=55432;Database=' + db + ';Username=' + db + ';Password=' + v[kind]
            + ';Pooling=false;Timeout=3;Command Timeout=5;Application Name=devgame-s3-typed-ro;'
            'Options=-c default_transaction_read_only=on -c statement_timeout=5000')


def capture(dotnet, cache, v, out, deadline):
    need(time.monotonic() + 16 <= deadline, 'WHOLE_BUDGET_RESERVES_OWN_CHILD15')
    # Никакого наследования DEVGAME/PG/DOTNET_STARTUP_HOOKS/profiler/connection env.
    env = {k: os.environ[k] for k in ('HOME', 'TMPDIR') if k in os.environ}
    env.update(DOTNET_ROOT=str(Path(dotnet).parent), DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='1',
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1', DEVGAME_S3_QA_PURPOSE='devgame-s3-qa-v1',
               DEVGAME_S3_QA_RUN_ID=v['run_id'], DEVGAME_S3_QA_SERVER_ID=v['server'],
               DEVGAME_S3_QA_FOREIGN_SERVER_ID=v['foreign_server'], DEVGAME_SERVER_ID=v['server'],
               DEVGAME_WORLD_ID=v['server'], DEVGAME_PLATFORM_DB=connection(v, 'common'),
               DEVGAME_WORLD_DATABASE=connection(v, 'world'))
    argv = [dotnet, 'exec', '--runtimeconfig', str(cache / 'FreshBaselineDecoder.runtimeconfig.json'),
            '--depsfile', str(cache / 'FreshBaselineDecoder.deps.json'), str(cache / 'ScenarioFixture.dll'), 'inspect-world']
    raw_file = out / 'typed-world-private.json'
    fd = os.open(raw_file, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    process, size, digest = None, 0, hashlib.sha256()
    began = time.monotonic()
    try:
        with os.fdopen(fd, 'wb') as stream:
            process = subprocess.Popen(argv, env=env, cwd=cache, stdin=subprocess.DEVNULL,
                                       stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
            end = min(deadline, began + 13)  # Ещё≤2s внутри15s на own-child terminate/kill/reap.
            with selectors.DefaultSelector() as selector:
                selector.register(process.stdout, selectors.EVENT_READ)
                while selector.get_map():
                    left = end - time.monotonic()
                    need(left > 0, 'OWN_FIXTURE15_DEADLINE')
                    for key, _ in selector.select(min(left, .25)):
                        chunk = os.read(key.fd, 65536)
                        if not chunk:
                            selector.unregister(key.fileobj)
                            continue
                        size += len(chunk)
                        need(size <= RAW_CAP, 'TYPED_STDOUT14M_NO_TRUNCATION')
                        digest.update(chunk)
                        stream.write(chunk)
            left = end - time.monotonic()
            need(left > 0, 'OWN_FIXTURE15_DEADLINE')
            need(process.wait(timeout=left) == 0, 'FIXTURE_INSPECT_NONZERO')
        return parse(raw_file.read_bytes()), digest.hexdigest(), size, {
            'owned_child_pid': process.pid, 'owned_child_exited': True,
            'elapsed_seconds': time.monotonic() - began, 'action': 'inspect-world',
            'arguments_contain_no_credentials': True, 'stderr_retained': False}
    finally:
        # Только ещё не reaped собственный Popen child; PID list/pgrep/group/broad kill отсутствуют.
        if process is not None:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=.5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait(timeout=1.5)
            if process.stdout is not None:
                process.stdout.close()


def owned_namespace(c, config_ref):
    v = read(c['namespace_config'], True)
    need(v['purpose'] == 'devgame-s3-qa-v1' and v['root'] == str(ROOT) and v['ready'] is True
         and v['run'] == c['run'] and v['run'] in ('t3-load-meshy-r1', 't3-soak-meshy-r1')
         and type(v['run_id']) is str and re.fullmatch('[0-9a-f]{32}', v['run_id'])
         and uuid.UUID(v['run_id']).int != 0 and v['run_id'] == c['expected_run_id']
         and ident(v['server']) == c['expected_server'] and ident(v['foreign_server']) != v['server']
         and v['server'] != DEFAULT_SERVER and v['foreign_server'] != DEFAULT_SERVER and v['port'] == 55432,
         'OWN_READY_LOAD_SOAK_NAMESPACE')
    for kind in ('common', 'world'):
        need(v[kind + '_database'] == 's3qa_' + v['run_id'] + '_' + kind
             and type(v[kind]) is str and re.fullmatch('[A-Za-z0-9_-]{40,80}', v[kind]), 'EXACT_OWN_DB_ROLE_SECRET')
    private = safe_path(str(ROOT / 'work/s3-t3-stand/stands' / v['run'] / 'private'))
    st = private.stat()
    need(stat.S_ISDIR(st.st_mode) and st.st_uid == os.getuid() and stat.S_IMODE(st.st_mode) == 0o700
         and safe_path(c['namespace_config']['path']) == private / 'config.json'
         and safe_path(config_ref['path']).parent == private, 'OWN_PRIVATE_BINDING')
    q = read(c['quiescence'], True)
    need(q['run_id'] == v['run_id'] and q['server_id'] == v['server']
         and all(q[k] is True for k in ('world_stopped', 'common_stopped', 'native_cleanup_complete',
                                       'resource_collectors_final')), 'ROOT_QUIESCENCE_WITNESS')
    return v, private


def linked_metadata(c, v):
    pc = read(c['metadata_config'], True)
    need(pc['purpose'] == 'ROOT_POSTLOAD_DURABLE_METADATA_V1' and pc['source_review_accepted'] is True
         and pc['helper_source']['sha256'] == '77e0f5f8cb974ac71d5a10c02789efb68ba8bf528748ae3fc63e8f9224d456b3'
         and all(pc[k] == c[k] for k in ('namespace_config', 'quiescence', 'population', 'after_decoder')),
         'EXACT_EXISTING_METADATA_SIDECAR_INPUT_LINKS')
    assessment = read(c['metadata_assessment'], True)
    need(assessment['status'] == 'METADATA_CAPTURED_REVIEW_REQUIRED_NOT_DURABLE_PASS'
         and assessment['metadata_sha256'] == c['metadata_private']['sha256']
         and assessment['input_config_sha256'] == c['metadata_config']['sha256']
         and assessment['actual_owned_RO_RR'] is True
         and assessment['character_state_SHA_matches_after_decoder'] is True, 'EXISTING_RO_RR_ASSESSMENT_LINK')
    m = read(c['metadata_private'], True)
    need(m['default_transaction_read_only'] == m['transaction_read_only'] == 'on'
         and m['isolation'] == 'repeatable read' and m['database'] == m['role'] == v['world_database']
         and m['marker'] == {'purpose': 'devgame-s3-qa-v1', 'run_id': str(uuid.UUID(v['run_id'])),
                            'server_id': v['server'], 'database_kind': 'world'}, 'PINNED_METADATA_OWN_RO_RR')
    a, pop = read(c['after_decoder'], True), read(c['population'], True)
    need(a['purpose'] == 'devgame-s3-current-retake-offline-production-baseline-v1'
         and a['status'] == 'OFFLINE_CURRENT_TYPED_BASELINE_DECODED_NOT_GAMEPLAY_PASS'
         and a['run_id'] == v['run_id'] and a['server_id'] == v['server'] and a['loaded_fixture_sha256'] == FIXTURE
         and a['sealed_population_sha256'] == c['population']['sha256'] and a['SQL_executed_by_decoder'] is False
         and pop['run'] == v['run'] and pop['run_id'] == v['run_id'] and pop['server_id'] == v['server']
         and pop['seeded'] is True and len(pop['accounts']) == 50, 'PINNED_EXISTING_PRODUCTION50_DECODE')
    rows = a['characters']
    ids = {ident(r['character_id']) for r in rows}
    need(len(rows) == len(ids) == 50 and [r['ordinal'] for r in rows] == list(range(50))
         and {ident(r['account_id']) for r in pop['accounts']} == ids, 'EXACT50_CHARACTER_POPULATION')
    db_rows = m['characters']
    need(m['character_count'] == len(db_rows) == 50 and {r['character_id'] for r in db_rows} == ids,
         'METADATA50_CHARACTER_SET')
    by_id = {r['character_id']: r for r in db_rows}
    need(all(by_id[r['character_id']]['version'] == r['row_version']
             and by_id[r['character_id']]['format_version'] == r['format'] == 6
             and by_id[r['character_id']]['state_sha256'] == r['state_sha256'] for r in rows),
         'METADATA50_SHA_VERSION_MATCH_AFTER_DECODER')
    docs = m['documents']
    need(m['document_count'] == len(docs) == 7 and {d['kind'] for d in docs} == {'s3-' + n for n in NAMES}
         and all(d['tombstone'] is False and d['format_version'] == 1 and d['version'] > 0 for d in docs),
         'CANONICAL7_METADATA_REQUIRED')
    return m, a


def typed_documents(typed, m, a, v):
    need(typed['purpose'] == 'devgame-s3-qa-v1' and typed['action'] == 'inspect-world'
         and typed['run_id'] == v['run_id'] and typed['server_id'] == v['server']
         and typed['foreign_server_id'] == v['foreign_server'] and typed['gameplay_progress_claimed'] is False
         and typed['result']['readonly_inspection'] is True, 'ACTUAL_INSPECT_WORLD_ENVELOPE')
    docs = typed['result']['documents']
    need(len(docs) == 7 and {d['name'] for d in docs} == NAMES, 'ACTUAL_TYPED7_NAMES')
    meta = {d['kind']: d for d in m['documents']}
    result = {}
    for d in docs:
        x = meta['s3-' + d['name']]
        need(d['persisted'] is True and d['foreign_namespace_document_missing'] is True
             and d['EntityId'] == x['entity_id'] and d['Kind'] == x['kind']
             and d['Version'] == x['version'] and d['FormatVersion'] == x['format_version'] == 1
             and d['payload_sha256'] == x['payload_sha256'] and type(d['typed_state']) is dict
             and d['typed_state']['ServerId'] == v['server'], 'EVERY_TYPED_DOCUMENT_METADATA_SHA_VERSION_WORLD')
        result[d['name']] = d['typed_state']
    progress = meta['s3-progress']
    need(progress['version'] == a['progress_entity_version'] and progress['payload_sha256'] == a['progress_payload_sha256']
         and result['progress'] == a['whole_typed_progress'], 'PROGRESS_TYPED_AND_METADATA_EXACT_DECODER_MATCH')
    return result


def uid_projection(docs, after):
    # Только физические holdings известных typed schemas; не recursive GUID scan и не второй codec.
    seen, occurrences = set(), 0
    counts, duplicate_occurrences = {'characters50': 0, 'storage_all_containers': 0, 'auction_custody': 0}, 0

    def add(items, domain):
        nonlocal occurrences, duplicate_occurrences
        need(type(items) is list, 'TYPED_PHYSICAL_ITEM_ARRAY')
        for item in items:
            uid = ident(item['Id'])
            occurrences += 1
            need(occurrences <= 131072, 'UID131072_TOOL_BOUND')
            duplicate_occurrences += int(uid in seen)
            seen.add(uid)
            counts[domain] += 1

    for row in after['characters']:
        need(len(row['items']) <= 64, 'EXISTING_CHARACTER64_TOOL_BOUND')
        add(row['items'], 'characters50')
    for container in docs['storage']['Containers']:
        add(container['Items'], 'storage_all_containers')
    custody_lots = 0
    for lot in docs['auction']['Lots']:
        if lot['Item'] is not None:
            add(lot['Item']['Items'], 'auction_custody')
            custody_lots += 1
    return {'physical_item_occurrences': occurrences, 'distinct_current_physical_uids': len(seen),
            'duplicate_occurrences': duplicate_occurrences, 'counts_by_domain': counts,
            'storage_container_count': len(docs['storage']['Containers']), 'auction_item_custody_lots': custody_lots,
            'sorted_canonical_uid_set_sha256': hashlib.sha256(('\n'.join(sorted(seen)) + '\n').encode()).hexdigest(),
            'unique_within_explicit_scope': duplicate_occurrences == 0,
            'fixed_200_or_2200_assumed': False, 'conservation_from_before_plus_mints_minus_consumption_proved_here': False,
            'all_world_entities_or_historical_custody_claimed': False}


def main():
    need(len(sys.argv) == 4 and sys.argv[1] == '--execute-owned-readonly', 'EXPLICIT_ROOT_RO_CONFIG_SHA')
    signal.signal(signal.SIGALRM, lambda *_: (_ for _ in ()).throw(TimeoutError()))
    signal.alarm(58)  # До2s зарезервировано только на reap собственного child.
    started = time.monotonic()
    config_ref = {'path': sys.argv[2], 'sha256': sys.argv[3]}
    c = read(config_ref, True)
    need(c['purpose'] == 'ROOT_TYPED_WORLD_READBACK_V1' and c['source_review_accepted'] is True,
         'REVIEWED_EXPLICIT_ROOT_CONFIG')
    manifest = read(c['wrapper_manifest'])
    need(safe_path(c['wrapper_source']['path']) == Path(__file__).absolute() == HERE / 'capture_typed_world.py'
         and safe_path(c['wrapper_manifest']['path']) == HERE / 'manifest.json'
         and c['wrapper_source']['sha256'] == manifest['files_sha256']['capture_typed_world.py'], 'CURRENT_WRAPPER_PIN')
    refs = [config_ref] + [c[k] for k in ('namespace_config', 'quiescence', 'population', 'after_decoder',
            'metadata_config', 'metadata_private', 'metadata_assessment', 'wrapper_source', 'wrapper_manifest', 'dotnet', 'compile_proof')]
    private_paths = {config_ref['path']} | {c[k]['path'] for k in ('namespace_config', 'quiescence', 'population',
                    'after_decoder', 'metadata_config', 'metadata_private', 'metadata_assessment')}
    need(c['compile_proof']['sha256'] == COMPILE, 'EXACT_EXISTING_CACHE13_PROOF')
    proof = read(c['compile_proof'])
    need(proof['restore_exit_code'] == proof['build_exit_code'] == 0 and proof['errors'] == proof['warnings'] == 0
         and proof['full_cache_files'] == manifest['existing_cache13_files_sha256']
         and proof['full_cache_files']['ScenarioFixture.dll'] == FIXTURE, 'PINNED_EXISTING_COMPILED_CACHE13')
    cache = safe_path(c['cache_root'])
    need(str(cache) == proof['cache_root'] and stat.S_ISDIR(cache.stat().st_mode)
         and not (cache.stat().st_mode & 0o022), 'EXPLICIT_EXACT_CACHE_ROOT')
    refs += [{'path': str(cache / name), 'sha256': sha} for name, sha in proof['full_cache_files'].items()]
    need(1 <= len(manifest['source_refs']) <= 32, 'SOURCE_PIN_COUNT_BOUND')
    refs += manifest['source_refs']
    for ref in refs:
        pinned(ref, ref['path'] in private_paths)
    need(os.access(c['dotnet']['path'], os.X_OK), 'PINNED_DOTNET_EXECUTABLE')
    deps = parse((cache / 'FreshBaselineDecoder.deps.json').read_bytes())
    need('ScenarioFixture/1.0.0.0' in deps['libraries'] and 'Npgsql/10.0.3.0' in deps['libraries'],
         'EXISTING_DEPS_HAS_FIXTURE_NPGSQL')
    v, private = owned_namespace(c, config_ref)
    m, after = linked_metadata(c, v)
    out = private / ('typed-world-readback-' + uuid.uuid4().hex)
    out.mkdir(mode=0o700)
    try:
        typed, raw_sha, size, child = capture(c['dotnet']['path'], cache, v, out, started + 58)
        docs = typed_documents(typed, m, after, v)
        projection = uid_projection(docs, after)
        for ref in refs:
            pinned(ref, ref['path'] in private_paths)
        report = {'status': 'TYPED7_CAPTURED_REVIEW_REQUIRED_NOT_DURABLE_PASS',
            'config_sha256': config_ref['sha256'], 'typed_world_sha256': raw_sha, 'typed_world_bytes': size,
            'metadata_sha256': c['metadata_private']['sha256'], 'after_decoder_sha256': c['after_decoder']['sha256'],
            'source_and_cache_pins_before_after': True, 'owned_fixture': child,
            'elapsed_seconds': time.monotonic() - started, 'completed_at_utc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
            'typed_documents_sha_version_matches_metadata': 7, 'character_rows_sha_version_matches_metadata': 50,
            'character_validation_inherited_from_pinned_decoder_output': True,
            'fixture_production_Decode_used': True, 'administration_validation': 'existing Fixture structural checks only',
            'startup_readonly_and_statement_timeout_requested': True,
            'new_actual_transaction_settings_measured_by_wrapper': False,
            'linked_metadata_verified_RO_RR': True, 'quiescence_is_Root_supplied_witness': True,
            'same_transaction_across_fixture_connections_claimed': False,
            'physical_uid_projection': projection, 'whole_gameplay_or_T3_PASS': False,
            'full_business_journal_or_receipt_structure_proved': False,
            'limitations': ['dotnet exec borrowed runtimeconfig/deps invocation source-only before first Root actual.',
                'UID scope: current50 character inventories + every storage container + current auction item custody.',
                'NPC stock/reward definitions/provenance references are not additional physical copies.',
                'Corpse/ground/other entities outside typed7 and historical archive custody require separate scope review.',
                'No fixed count or item conservation claim; existing metadata business comparisons remain separate.']}
        report_sha = save(out / 'ASSESSMENT.json', report)
        print(json.dumps({'output': str(out), 'assessment_sha256': report_sha, 'typed_world_sha256': raw_sha,
                          'typed_docs': 7, 'uid_duplicate_occurrences': projection['duplicate_occurrences'],
                          'whole_gameplay_or_T3_PASS': False}))
        return 0 if projection['unique_within_explicit_scope'] else 2
    except Exception as error:
        if not (out / 'ASSESSMENT.json').exists():
            code = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__
            save(out / 'ASSESSMENT.json', {'status': 'REFUSED_OR_INCOMPLETE_NOT_PASS', 'code': code,
                 'whole_gameplay_or_T3_PASS': False, 'elapsed_seconds': time.monotonic() - started})
        raise
    finally:
        signal.alarm(0)


if __name__ == '__main__':
    try:
        sys.exit(main())
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__
        print(json.dumps({'status': 'REFUSED_OR_INCOMPLETE_NOT_PASS', 'code': code}))
        sys.exit(1)
