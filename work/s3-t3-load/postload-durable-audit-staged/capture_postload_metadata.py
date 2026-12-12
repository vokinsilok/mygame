#!/usr/bin/env python3
"""Bounded RO/RR metadata sidecar после Root quiesce; не production codec и не durable PASS."""
import datetime
from decimal import Decimal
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
RAW_CAP, REPORT_CAP = 14 * 1024 * 1024, 2 * 1024 * 1024
FIXTURE_SHA = 'debaf6f2753f4bd1b9ef03e52be45219b17182ea551624b88badc27e7cf32507'
OLD_CAP, PROBE_CAP, HISTORY_CAP, TRADE_CAP = 8192, 16384, 16384, 8192


def need(ok, code):
    if not ok:
        raise ValueError(code)


def ident(value):
    need(type(value) is str, 'UUID_STRING')
    parsed = uuid.UUID(value)
    need(parsed.int != 0 and str(parsed) == value, 'CANONICAL_NONZERO_UUID')
    return value


def number(value):
    need(type(value) in (int, float, str), 'INTEGER_METADATA')
    n = Decimal(str(value))
    need(n.is_finite() and n == n.to_integral_value(), 'EXACT_INTEGER_TOTAL_NOT_ROUNDED')
    return int(n)


def detid(namespace, role):
    # Только metadata lineage: буквальная функция S1InventoryCatalog.DeterministicId.
    raw = hashlib.sha256(('devgame-s1-inventory-v2:' + ident(namespace) + ':' + role).encode()).digest()[:16]
    return str(uuid.UUID(bytes_le=raw))


def path(value):
    p = Path(value)
    need(p.is_absolute() and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_NO_SYMLINK')
    return p


def pinned(ref, private=False):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'}
         and re.fullmatch('[0-9a-f]{64}', ref['sha256']), 'EXPLICIT_REF_SHA')
    p = path(ref['path'])
    st = p.stat()
    need(stat.S_ISREG(st.st_mode) and st.st_nlink == 1 and st.st_size <= 16 * 1024 * 1024
         and st.st_uid in (0, os.getuid()) and not (st.st_mode & 0o022), 'OWN_BOUNDED_INPUT')
    if private:
        need(st.st_uid == os.getuid() and stat.S_IMODE(st.st_mode) == 0o600, 'PRIVATE600')
    raw = p.read_bytes()
    need(len(raw) <= 16 * 1024 * 1024 and hashlib.sha256(raw).hexdigest() == ref['sha256'], 'INPUT_PIN_DRIFT')
    return raw


def read(ref, private=False):
    return json.loads(pinned(ref, private), parse_constant=lambda _: (_ for _ in ()).throw(ValueError('NONFINITE_JSON')))


def save(p, raw, cap):
    if not isinstance(raw, bytes):
        raw = (json.dumps(raw, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= cap, 'OUTPUT_BOUND_NO_TRUNCATION')
    fd = os.open(p, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)
    return hashlib.sha256(raw).hexdigest()


def uuid_array(values, byte_hex=False):
    values = sorted(values)
    for v in values:
        ident(v)
    return 'ARRAY[' + ','.join("'" + (uuid.UUID(v).bytes_le.hex() if byte_hex else v) + "'" for v in values) + ']'


def capture(c, v, query, deadline):
    env = {k: val for k, val in os.environ.items() if not k.startswith('PG')}
    db = 's3qa_' + v['run_id'] + '_world'
    env.update(PGHOST='127.0.0.1', PGPORT='55432', PGUSER=db, PGDATABASE=db, PGPASSWORD=v['world'],
               PGCONNECT_TIMEOUT='3', PGOPTIONS='-c default_transaction_read_only=on -c statement_timeout=5000')
    process = subprocess.Popen([c['psql']['path'], '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'],
                env=env, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    data, wire, sent = bytearray(), query.encode(), 0
    end = min(deadline, time.monotonic() + 15)
    try:
        os.set_blocking(process.stdin.fileno(), False)
        with selectors.DefaultSelector() as selector:
            selector.register(process.stdout, selectors.EVENT_READ)
            selector.register(process.stdin, selectors.EVENT_WRITE)
            while selector.get_map():
                left = end - time.monotonic()
                need(left > 0, 'OWN_PSQL15_DEADLINE')
                for key, _ in selector.select(min(left, .25)):
                    if key.fileobj is process.stdin:
                        sent += os.write(key.fd, wire[sent:sent + 65536])
                        if sent == len(wire):
                            selector.unregister(process.stdin)
                            process.stdin.close()
                        continue
                    chunk = os.read(key.fd, min(65536, RAW_CAP + 1 - len(data)))
                    if not chunk:
                        selector.unregister(key.fileobj)
                    else:
                        data.extend(chunk)
                        need(len(data) <= RAW_CAP, 'METADATA14M_NO_TRUNCATION')
            need(process.wait(timeout=max(.001, end - time.monotonic())) == 0, 'OWN_RO_QUERY_FAILED')
        return bytes(data)
    finally:
        if process.poll() is None:
            process.kill()  # Только собственный psql child; нет сигналов DB/game/services.
            process.wait(timeout=2)
        process.stdout.close()
        if not process.stdin.closed:
            process.stdin.close()


def rows(decoded, run_id, server, population_sha):
    need(decoded['purpose'] == 'devgame-s3-current-retake-offline-production-baseline-v1'
         and decoded['status'] == 'OFFLINE_CURRENT_TYPED_BASELINE_DECODED_NOT_GAMEPLAY_PASS'
         and decoded['run_id'] == run_id and decoded['server_id'] == server
         and decoded['sealed_population_sha256'] == population_sha and decoded['loaded_fixture_sha256'] == FIXTURE_SHA
         and decoded['SQL_executed_by_decoder'] is False, 'PINNED_PRODUCTION_TYPED_DECODER_OUTPUT')
    r = decoded['characters']
    need(len(r) == 50 and [x['ordinal'] for x in r] == list(range(50))
         and len({ident(x['character_id']) for x in r}) == 50, 'TYPED_WHOLE50_ORDINALS')
    return r


def operations(decoded):
    result = decoded['whole_typed_progress']['ProcessedOperations']
    need(type(result) is list and len(result) <= OLD_CAP and len(set(result)) == len(result), 'CACHE8192_TOOL_BOUND_NOT_GAME_MAX')
    return {ident(v) for v in result}


def raw_capture(raw, decoded, expected_ref, run_id, server):
    need(hashlib.sha256(raw).hexdigest() == decoded['input_sha256'] == expected_ref['sha256'], 'RAW_TYPED_INPUT_BINDING')
    data = json.loads(raw)
    need(data['purpose'] == 'devgame-s3-load-retake-decoder-input-v1'
         and data['run_id'] == run_id and data['server_id'] == server, 'RAW_CAPTURE_NAMESPACE')
    w = data['world_capture']
    need(w['default_transaction_read_only'] == w['transaction_read_only'] == 'on'
         and w['isolation'] == 'repeatable read'
         and w['database'] == w['role'] == 's3qa_' + run_id + '_world', 'SUPPLIED_RAW_RO_RR')
    at = datetime.datetime.fromisoformat(w['captured_at'].replace('Z', '+00:00'))
    need(at.tzinfo is not None and at.utcoffset() == datetime.timedelta(0), 'DB_CAPTURE_UTC')
    return at.isoformat()


def primary_ok(row, actors, actor_key='actor_id', version_key='version', fingerprint_key='fingerprint_bytes', receipt_key='receipt_bytes'):
    return row.get(actor_key) in actors and type(row.get(version_key)) is int and row[version_key] > 0 \
        and (not isinstance(actors, dict) or row[version_key] <= actors[row[actor_key]]) \
        and row.get(fingerprint_key) == 32 and type(row.get(receipt_key)) is int and row[receipt_key] > 0


def inventory(before, after, client, purchases):
    old = {ident(x['Id']): x for x in before['items']}
    new = {ident(x['Id']): x for x in after['items']}
    old_bits = {x['id']: x for x in before['item_single_bits']}
    new_bits = {x['id']: x for x in after['item_single_bits']}
    acks = client['supply_use_acks']
    unexplained, explained, changed = 0, 0, 0
    for uid, item in old.items():
        expected = dict(item)
        ack = acks.get(uid)
        if ack:
            need(number(ack['Template']) == item['Template'] and number(ack['first_preQuantity']) == item['Quantity'], 'SUPPLY_ACK_OLD_TEMPLATE_QUANTITY')
            uses = number(ack['confirmedUseCount'])
            need(uses > 0, 'SUPPLY_ACK_POSITIVE_CONFIRMED_USES')
            if item['Template'] == 9:
                need(number(ack['expected_food_units']) == uses and number(ack['expected_water_ml']) == 0, 'FOOD_ACK_AGGREGATE')
                expected['Quantity'] -= number(ack['expected_food_units'])
            elif item['Template'] == 10:
                need(number(ack['first_preWaterMl']) == item['WaterMl'], 'SUPPLY_ACK_OLD_WATER_BASE')
                need(number(ack['expected_food_units']) == 0
                     and number(ack['expected_water_ml']) == min(item['WaterMl'], 250 * uses), 'WATER_ACK_AGGREGATE')
                expected['WaterMl'] -= number(ack['expected_water_ml'])
                expected['Quantity'] = (expected['WaterMl'] + 999) // 1000
            else:
                raise ValueError('UNSUPPORTED_SUPPLY_TEMPLATE')
        need(expected['Quantity'] >= 0 and expected['WaterMl'] >= 0, 'SUPPLY_CONSUMPTION_OVERDRAFT')
        if ack and item['Template'] in (9, 10) and expected['Quantity'] == 0:
            explained += int(uid not in new)
            unexplained += int(uid in new)
            continue
        if uid not in new:
            unexplained += 1
            continue
        actual = new[uid]
        if actual['Slot'] != expected['Slot']:
            allowed = number(client['actions'].get('Hands', 0)) > 0 and (
                expected['Slot'] == 9 and actual['Slot'] == 0
                or expected['Slot'] == 0 and actual['Slot'] == 9 and uid == client['last_supply_uid'] and item['Template'] in (9, 10))
            if allowed:
                expected['Slot'] = actual['Slot']
        changed += int(actual != expected or old_bits[uid] != new_bits[uid])
    new_ids = set(new) - set(old)
    known_new = {uid for uid in acks if uid not in old} | new_ids
    cause = {}
    for trade in purchases:
        candidates = [(detid(trade['operation_id'], 's3-npc:' + name + ':0'), template) for name, template in [('Food', 9), ('Water', 10)]]
        matched = [(u, template) for u, template in candidates if u in known_new]
        if len(matched) == 1:
            cause[matched[0][0]] = matched[0][1]
    causal = 0
    for uid in new_ids:
        item = new[uid]
        causal += int(cause.get(uid) == item['Template'] and item['Origin'] == 'npc')
    return {'old_uid_count': len(old), 'after_uid_count': len(new), 'legit_consumed_old_uids': explained,
            'unexplained_old_missing_or_surviving_consumed': unexplained, 'unexpected_old_item_or_singlebits_changes': changed,
            'new_uid_count': len(new_ids), 'new_uid_purchase_metadata_lineage_matched': causal,
            'purchase_operations': len(purchases), 'purchase_operations_with_UID_or_ACK_evidence': len(cause),
            'global_storage_auction_UID_uniqueness_checked': False, 'full_receipt_structure_decoded': False}


def main():
    need(len(sys.argv) == 4 and sys.argv[1] == '--execute-owned-readonly', 'EXPLICIT_ROOT_RO_CONFIG_SHA')
    signal.signal(signal.SIGALRM, lambda *_: (_ for _ in ()).throw(TimeoutError()))
    signal.alarm(58)  # До2s остаётся только на reap собственного psql child.
    started = time.monotonic()
    config_ref = {'path': sys.argv[2], 'sha256': sys.argv[3]}
    c = read(config_ref, True)
    need(c['purpose'] == 'ROOT_POSTLOAD_DURABLE_METADATA_V1' and c['source_review_accepted'] is True, 'REVIEWED_ROOT_CONFIG')
    v = read(c['namespace_config'], True)
    run_id, server = v['run_id'], ident(v['server'])
    need(v['purpose'] == 'devgame-s3-qa-v1' and v['root'] == str(ROOT) and v['ready'] is True
         and v['run'] == c['run'] and v['run'] in ('t3-load-meshy-r1', 't3-soak-meshy-r1')
         and re.fullmatch('[0-9a-f]{32}', run_id) and uuid.UUID(run_id).int != 0 and run_id == c['expected_run_id']
         and server == c['expected_server'] and v['port'] == 55432
         and server != '75e6925e-44e7-4786-9a25-6cb21ff6f904'
         and v['world_database'] == 's3qa_' + run_id + '_world'
         and re.fullmatch('[A-Za-z0-9_-]{40,80}', v['world']), 'OWN_LOAD_SOAK_NAMESPACE')
    private = path(ROOT / 'work/s3-t3-stand/stands' / v['run'] / 'private')
    need(stat.S_IMODE(private.stat().st_mode) == 0o700 and private.stat().st_uid == os.getuid()
         and path(c['namespace_config']['path']) == private / 'config.json' and path(config_ref['path']).parent == private, 'OWN_PRIVATE_BINDING')
    refs = [config_ref] + [c[k] for k in ('namespace_config', 'before_decoder', 'after_decoder', 'before_raw_input',
            'after_raw_input', 'common_after', 'load_summary', 'population', 'quiescence', 'sql_template', 'helper_source', 'helper_manifest', 'psql')]
    need(type(c['source_refs']) is list and 1 <= len(c['source_refs']) <= 32, 'BOUNDED_EXPLICIT_SOURCE_REFS')
    refs += c['source_refs']
    for ref in refs:
        pinned(ref)
    need(c['helper_source']['path'] == str(Path(__file__).absolute()), 'CURRENT_HELPER_PIN')
    pop, before, after = read(c['population'], True), read(c['before_decoder'], True), read(c['after_decoder'], True)
    old, current = rows(before, run_id, server, c['population']['sha256']), rows(after, run_id, server, c['population']['sha256'])
    ids = {r['character_id'] for r in current}
    need(len(pop['accounts']) == 50 and {r['account_id'] for r in pop['accounts']} == ids, 'SEALED_POPULATION_IDS')
    before_at = raw_capture(pinned(c['before_raw_input'], True), before, c['before_raw_input'], run_id, server)
    after_at = raw_capture(pinned(c['after_raw_input'], True), after, c['after_raw_input'], run_id, server)
    need(datetime.datetime.fromisoformat(before_at) <= datetime.datetime.fromisoformat(after_at), 'CAPTURE_ORDER')
    common = read(c['common_after'], True)
    need(common['default_transaction_read_only'] == common['transaction_read_only'] == 'on'
         and common['isolation'] == 'repeatable read' and common['database'] == common['role'] == 's3qa_' + run_id + '_common'
         and common['marker'] == {'purpose': 'devgame-s3-qa-v1', 'run_id': str(uuid.UUID(run_id)), 'server_id': server, 'database_kind': 'common'}
         and common['account_count'] == 50 and {r['id'] for r in common['accounts']} == ids
         and all(r['account_id'] in ids and r['server_id'] == server and (r['state'] == 'stopped' or r['expired'] is True) for r in (common['leases'] or [])), 'SUPPLIED_COMMON_NO_LIVE_ADMISSIONS')
    q = read(c['quiescence'], True)
    need(q['run_id'] == run_id and q['server_id'] == server
         and all(q[k] is True for k in ('world_stopped', 'common_stopped', 'native_cleanup_complete', 'resource_collectors_final')), 'ROOT_QUIESCENCE_WITNESS')
    summary = read(c['load_summary'])
    clients = summary['clients']
    need(summary['run_id'] == run_id and summary['server_id'] == server and summary['requested_count'] == 50
         and summary['complete'] is True and summary['failure'] is None and len(clients) == 50
         and [r['ordinal'] for r in clients] == list(range(50))
         and all(r['cleanup_complete'] is True and r['cleanup']['native_exit_code'] == 0
                 and r['cleanup']['lease_cleanup_confirmed'] is True and r['failure'] is None for r in clients), 'WHOLE50_COMPLETE_REQUIRED_FOR_EXACT_EXPECTATIONS')
    allowed_actions = {'snapshot', 'spawn-select', 'move', 'wait', 'view', 'Hands', 'Use', 'Sleep', 'Wake',
                       'bank-quote', 'bank-transfer', 'storage', 'shop-quote', 'shop-buy'}
    need(all(set(r['actions']) <= allowed_actions for r in clients), 'OTHER_ACTIONS_NEED_NEW_EXPECTATION_PLAN')
    old_ops, after_ops = operations(before), operations(after)
    missing, new_ops = old_ops - after_ops, after_ops - old_ops
    ack_ops = {ident(a['last_confirmed_operation']) for r in clients for a in r['supply_use_acks'].values()}
    probes = old_ops | after_ops | ack_ops
    need(len(probes) <= PROBE_CAP, 'PROBE16384_TOOL_BOUND')
    query = pinned(c['sql_template']).decode('utf-8')
    replacements = {'@SERVER@': "'" + server + "'", '@BEFORE_AT@': "'" + before_at + "'", '@AFTER_AT@': "'" + after_at + "'",
                    '@OLD_MISSING@': uuid_array(missing), '@OLD_MISSING_TEXT@': uuid_array(missing),
                    '@PROBE_IDS@': uuid_array(probes), '@PROBE_LE_HEX@': uuid_array(probes, True)}
    for key, value in replacements.items():
        query = query.replace(key, value)
    need(not re.search('@[A-Z_]+@', query) and len(query.encode()) <= 2 * 1024 * 1024, 'BOUNDED_RENDERED_QUERY')
    out = private / ('postload-durable-metadata-' + uuid.uuid4().hex)
    out.mkdir(mode=0o700)
    try:
        raw = capture(c, v, query, started + 58)
        metadata_sha = save(out / 'metadata-private.json', raw, RAW_CAP)
        m = json.loads(raw)
        need(m['default_transaction_read_only'] == m['transaction_read_only'] == 'on' and m['isolation'] == 'repeatable read'
             and m['database'] == m['role'] == 's3qa_' + run_id + '_world'
             and m['marker'] == {'purpose': 'devgame-s3-qa-v1', 'run_id': str(uuid.UUID(run_id)), 'server_id': server, 'database_kind': 'world'}, 'ACTUAL_OWN_RO_RR_MARKER')
        db_rows = {r['character_id']: r for r in m['characters']}
        need(m['character_count'] == 50 and set(db_rows) == ids
             and all(db_rows[r['character_id']]['version'] == r['row_version'] and db_rows[r['character_id']]['format_version'] == r['format']
                     and db_rows[r['character_id']]['state_sha256'] == r['state_sha256'] for r in current), 'ACTUAL_SNAPSHOT_MATCHES_AFTER_PRODUCTION_DECODE')
        names = {'economy', 'auction', 'society', 'storage', 'progress', 'administration', 'spawn'}
        docs = m['documents'] or []
        need(m['document_count'] == len(docs) == 7 and {d['kind'] for d in docs} == {'s3-' + n for n in names}
             and all(d['entity_id'] == detid(server, d['kind']) and d['version'] > 0 and d['format_version'] == 1 and d['tombstone'] is False for d in docs), 'SEVEN_DOCUMENT_METADATA_ONLY')
        progress = next(d for d in docs if d['kind'] == 's3-progress')
        need(progress['version'] == after['progress_entity_version'] and progress['payload_sha256'] == after['progress_payload_sha256'], 'ACTUAL_PROGRESS_MATCHES_TYPED_DECODE')
        need(m['history_count'] <= HISTORY_CAP and m['trade_count'] <= TRADE_CAP, 'MATCHED_HISTORY_OR_TRADE_TOOL_BOUND')
        primary = {r['operation_id']: r for r in (m['primary_rows'] or [])}
        need(set(primary) == probes, 'ALL_EXPLICIT_PRIMARY_PROBES_RETURNED')
        versions = {r['character_id']: r['row_version'] for r in current}
        archived, direct = set(), {op for op, row in primary.items() if primary_ok(row, versions)}
        for h in m['history'] or []:
            op = ident(h['work_operation'])
            need(h['kind'] == 's3-history-operations' and h['version'] == h['format_version'] == 1 and h['tombstone'] is False
                 and h['envelope_format'] == '1' and h['envelope_server'] == server and h['envelope_kind'] == 'operations'
                 and h['envelope_types'] is True
                 and sorted(h['envelope_keys']) == ['format', 'kind', 'operation', 'rows', 'server', 'unix']
                 and number(h['envelope_unix']) > 0 and 0 < h['rows_count'] <= 8192 and h['all_rows_uuid'] is True and h['rows_unique'] is True
                 and h['entity_id'] in {detid(op, 's3-history:operations:' + str(i)) for i in range(32)}
                 and primary_ok(h, versions, 'archive_actor', 'archive_version', 'archive_fingerprint_bytes', 'archive_receipt_bytes'), 'TARGETED_HISTORY_LINEAGE_METADATA')
            matched = {ident(i) for i in h['matched_old_ids']}
            need(matched and matched <= missing, 'ONLY_REQUESTED_OLD_ARCHIVE_IDS')
            archived |= matched
        mapped, trades_by_actor = {}, {i: [] for i in ids}
        for trade in m['trades'] or []:
            op, actor = ident(trade['operation_id']), ident(trade['actor_id'])
            need(trade['kind'] == 's3-event-receipt' and trade['version'] == trade['format_version'] == 1 and trade['tombstone'] is False
                 and trade['envelope_server'] == server and trade['event_id'] == trade['nested_event_id'] == op
                 and trade['nested_actor_id'] == trade['primary_actor'] == actor and actor in ids
                 and trade['event_kind'] == '6' and trade['skill'] == '8' and trade['successful'] == trade['award_simple'] == 'true'
                 and trade['entity_id'] == detid(op, 's3-event-receipt')
                 and primary_ok(trade, versions, 'primary_actor', 'primary_version'), 'TRADE_TO_ROOT_PRIMARY_METADATA')
            mapped[detid(op, 'progress')] = op
            if trade['is_new']:
                trades_by_actor[actor].append(trade)
        unexplained_old = missing - (archived & (direct | set(mapped)))
        new_primary = {op for op in new_ops | ack_ops if op in direct and primary[op]['is_new']}
        new_primary |= {op for op in mapped.values() if any(t['operation_id'] == op and t['is_new'] for ts in trades_by_actor.values() for t in ts)}
        per_actor, money_matches, xp_matches, pinned_proof_bytes = [], 0, 0, 0
        storage_roles = set(range(11)) | {21, 32, 42}
        for i, (b, a, client) in enumerate(zip(old, current, clients)):
            need(b['character_id'] == a['character_id'] == pop['accounts'][i]['account_id']
                 and client['owner_public_id'] == a['public_id'], 'ACTOR_ORDINAL_BINDING')
            outgoing = number(client['actions'].get('bank-transfer', 0))
            incoming = number(clients[(i - 1) % 50]['actions'].get('bank-transfer', 0))
            fees, expenses = number(client['fees']), number(client['purchases'])
            need(fees >= 0 and expenses >= 0, 'NONNEGATIVE_ACK_TOTALS')
            expected_money = number(b['money']) - fees - expenses - outgoing + incoming
            buys = trades_by_actor[a['character_id']]
            positive = sum(number(t['turnover']) > 0 for t in buys)
            expected_xp = min(2401000, number(b['general_xp']) + 5 * positive)
            skills = dict(b['skills'])
            skills['Trading'] = min(500000, number(skills['Trading']) + 5 * positive)
            mm, xm = a['money'] == expected_money, a['general_xp'] == expected_xp and a['skills'] == skills
            money_matches += int(mm)
            xp_matches += int(xm)
            proofs = client['cleanup_snapshots']
            need(len(proofs) == 2 and path(client['native_directory']).parent == private
                 and re.fullmatch('native-[0-9a-f]{32}', Path(client['native_directory']).name), 'TWO_OWN_PARKING_PROOFS')
            for proof in proofs:
                ref = {'path': proof['path'], 'sha256': proof['sha256']}
                need(path(ref['path']).parent == path(client['native_directory']), 'OWN_PINNED_SNAPSHOT_PATH')
                proof_raw = pinned(ref, True)
                pinned_proof_bytes += len(proof_raw)
                need(pinned_proof_bytes <= 8 * 1024 * 1024, 'PARKING_PROOFS8M_TOOL_BOUND')
                full = json.loads(proof_raw)
                need(full['run_id'] == run_id and full['server_id'] == server and full['owner_public_id'] == a['public_id']
                     and full['sequence'] == proof['sequence'] and full['complete'] is True and full['status'] == 'snapshot_ready'
                     and full['life'] == 0 and full['sleeping'] is False and full['owner_aim_projection']['stance'] == 0
                     and full['current_position'] == proof['actual_position']
                     and all(abs(full['current_position'][axis] - pop['accounts'][i][axis]) <= .08 for axis in ('x', 'y', 'z')),
                     'PINNED_FULL_XYZ_PARKING_PROOF')
            need(client['storage_role'] is (i in storage_roles), 'EXACT14_STORAGE_ROLES')
            if i in storage_roles:
                need(client['storage_actual_returned'] is True and client['storage_failure'] is None
                     and number(client['storage_cycles_within_deadline']) >= 1
                     and client['storage_deposits'] == client['storage_withdrawals'] == client['storage_cycles'], 'STORAGE14_COMPLETED_ROUNDTRIPS')
            per_actor.append({'ordinal': i, 'before_money': b['money'], 'expected_money_from_summary': expected_money, 'after_money': a['money'], 'wallet_match': mm,
                'before_general_xp': b['general_xp'], 'expected_general_xp_from_new_trade_events': expected_xp, 'after_general_xp': a['general_xp'], 'XP_and_skills_match': xm,
                'summary_buy_count': number(client['actions'].get('shop-buy', 0)), 'new_trade_receipt_count': len(buys),
                'purchase_count_matches_trade_events': number(client['actions'].get('shop-buy', 0)) == len(buys),
                'purchase_total_matches_trade_events': expenses == sum(number(t['turnover']) for t in buys),
                'played_seconds_delta': number(a['played_seconds']) - number(b['played_seconds']),
                'played_seconds_nondecreasing': number(a['played_seconds']) >= number(b['played_seconds']),
                'identity_body_public_unchanged': all(b[k] == a[k] for k in ('character_id', 'body_id', 'public_id', 'identity')),
                'health_parts_ammo_unchanged': all(b[k] == a[k] for k in ('health', 'body_parts_single_bits', 'ammunition')),
                'inventory_comparison': inventory(b, a, client, buys),
                'storage_completed_within_deadline': client['storage_cycles_within_deadline'],
                'cleanup_snapshot_pins': len(client['cleanup_snapshots'])})
        for ref in refs:
            pinned(ref)
        comparisons_match = bool(new_primary) and not unexplained_old and money_matches == xp_matches == 50
        for actor in per_actor:
            item = actor['inventory_comparison']
            comparisons_match = comparisons_match and all(actor[k] for k in ('purchase_count_matches_trade_events',
                'purchase_total_matches_trade_events', 'played_seconds_nondecreasing', 'identity_body_public_unchanged', 'health_parts_ammo_unchanged'))
            comparisons_match = comparisons_match and item['unexplained_old_missing_or_surviving_consumed'] == 0 \
                and item['unexpected_old_item_or_singlebits_changes'] == 0 \
                and item['new_uid_count'] == item['new_uid_purchase_metadata_lineage_matched'] \
                and item['purchase_operations'] == item['purchase_operations_with_UID_or_ACK_evidence']
        report = {'status': 'METADATA_CAPTURED_REVIEW_REQUIRED_NOT_DURABLE_PASS', 'metadata_sha256': metadata_sha,
            'query_sha256': hashlib.sha256(query.encode()).hexdigest(), 'input_config_sha256': config_ref['sha256'],
            'elapsed_seconds': time.monotonic() - started, 'actual_owned_RO_RR': True, 'character_state_SHA_matches_after_decoder': True,
            'old_operation_ids': len(old_ops), 'old_retention_nonvacuous': bool(old_ops), 'old_empty_is_not_meaningful_retention_proof': not old_ops,
            'old_ids_remaining_cache': len(old_ops & after_ops), 'old_missing_cache': len(missing), 'targeted_archived_old_ids': len(archived),
            'old_ids_without_valid_cache_or_history_primary_lineage': len(unexplained_old), 'new_primary_minimum_proved': len(new_primary) > 0,
            'new_primary_count_probed': len(new_primary), 'wallet_matches': money_matches, 'XP_matches': xp_matches, 'actors': per_actor,
            'bounded_comparisons_match_not_durable_PASS': bool(comparisons_match),
            'quiescence_is_Root_supplied_witness': True, 'OS_or_services_sampled_here': False,
            'full_primary_receipt_structure_decoded': False, 'global_item_UID_storage_auction_proof': False,
            'canonical7document_metadata_only': True, 'pinned100cleanup_snapshots_verified': True,
            'storage_roles_with_completed_within_deadline_return': len(storage_roles),
            'full_historical_fingerprint_rehash_claimed': False, 'whole_gameplay_or_T3_PASS': False,
            'required_followup': ['Независимый review всех фактов/расхождений и retained storage proof files.',
                'Для globalUID conservation нужны ещё6typed world documents через production validators.',
                'world_receipt metadata nonnull/length не заменяет production LoadWorldOperationAsync/DecodeReceipt validation.']}
        report_sha = save(out / 'ASSESSMENT.json', report, REPORT_CAP)
        print(json.dumps({'output': str(out), 'assessment_sha256': report_sha, 'metadata_sha256': metadata_sha,
                          'old_ids': len(old_ops), 'new_primary_probed': len(new_primary), 'wallet_matches': money_matches,
                          'bounded_comparisons_match': bool(comparisons_match), 'T3_PASS': False}))
        return 0 if comparisons_match else 2
    except BaseException as error:
        reason = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__
        save(out / 'FAILED.json', {'status': 'REFUSED_OR_INCOMPLETE', 'reason': reason, 'mutations': False, 'T3_PASS': False}, REPORT_CAP)
        raise


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        reason = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__
        print(json.dumps({'status': 'READONLY_METADATA_REFUSED', 'reason': reason, 'T3_PASS': False}))
        raise SystemExit(1)
