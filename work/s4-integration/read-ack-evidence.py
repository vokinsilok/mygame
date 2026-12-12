"""Read-only T4 receipt/row proof on the already verified restored QA world."""
from pathlib import Path
import argparse
import hashlib
import importlib.util
import json
import re
import struct
import sys
import uuid

sys.dont_write_bytecode = True
ROOT = Path('/Users/vokinsilok/DevGame')
spec = importlib.util.spec_from_file_location('t4_receipt_recovery', ROOT / 'tools/s3/backup-restore.py')
recovery = importlib.util.module_from_spec(spec)
spec.loader.exec_module(recovery)

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('operation')
parser.add_argument('--tag', required=True)
parser.add_argument('--expect-absent', action='store_true')
parser.add_argument('--fault-log', type=Path)
args = parser.parse_args()
operation = uuid.UUID(args.operation)
recovery.require(operation.int != 0 and str(operation) == args.operation, 'T4_CANONICAL_OPERATION')
recovery.require(re.fullmatch('[a-z0-9-]{1,48}', args.tag), 'T4_EVIDENCE_TAG')
values, _ = recovery.load_recovery('t4-world-migration-r1')
directory = recovery.iso.run_path(values['run'])
output = directory / 'evidence' / ('t4-ack-' + args.tag + '.json')
recovery.require(not output.exists(), 'T4_EVIDENCE_CREATE_ONLY')
recovery.marker(values, 'world')

def query(sql):
    return recovery.pg(values, 'world', 'BEGIN READ ONLY; ' + sql + '; COMMIT;')

world = str(uuid.UUID(values['server']))
raw = json.loads(query("SELECT coalesce((SELECT json_build_object('actor',character_id,'fingerprint',encode(fingerprint,'hex'),"
    "'resultSha256',encode(sha256(result),'hex'),'receipt',encode(world_receipt,'hex')) FROM devgame_world.operations "
    f"WHERE server_id='{world}' AND operation_id='{operation}'),'null'::json)"))
proof = {'schema': 'devgame-t4-pg-ack-readback-v1', 'world': world, 'operation': str(operation), 'readOnly': True,
         'operationPresent': raw is not None, 'gamePass': False}
if args.expect_absent:
    recovery.require(raw is None and args.fault_log is None, 'T4_OPERATION_ALREADY_PRESENT')
else:
    recovery.require(raw is not None and isinstance(raw['receipt'], str), 'T4_WORLD_RECEIPT_REQUIRED')
    receipt = bytes.fromhex(raw.pop('receipt'))
    offset = 0

    def integer():
        global offset
        recovery.require(offset + 4 <= len(receipt), 'T4_RECEIPT_TRUNCATED')
        value = struct.unpack_from('<i', receipt, offset)[0]
        offset += 4
        return value

    def versions(minimum):
        global offset
        count = integer()
        recovery.require(minimum <= count <= 128, 'T4_RECEIPT_COUNT')
        rows = {}
        for _ in range(count):
            recovery.require(offset + 24 <= len(receipt), 'T4_RECEIPT_TRUNCATED')
            identity = str(uuid.UUID(bytes_le=receipt[offset:offset + 16]))
            version = struct.unpack_from('<q', receipt, offset + 16)[0]
            offset += 24
            recovery.require(uuid.UUID(identity).int != 0 and version > 0 and identity not in rows, 'T4_RECEIPT_VERSION')
            rows[identity] = version
        return rows

    recovery.require(integer() == 1, 'T4_RECEIPT_FORMAT')
    characters, entities = versions(1), versions(0)
    recovery.require(offset == len(receipt) and raw['actor'] in characters, 'T4_RECEIPT_BINDING')

    def read_rows(table, column, payload, expected):
        if not expected:
            return []
        identities = ','.join("'" + str(uuid.UUID(value)) + "'" for value in expected)
        rows = json.loads(query("SELECT coalesce(json_agg(json_build_object('id'," + column + ", 'version',version,"
            "'format',format_version,'stateSha256',encode(sha256(" + payload + "),'hex')) ORDER BY " + column + "),'[]'::json) "
            f"FROM devgame_world.{table} WHERE server_id='{world}' AND {column} IN ({identities})"))
        recovery.require({row['id'] for row in rows} == set(expected), 'T4_RECEIPT_ROW_MISSING')
        recovery.require(all(row['version'] >= expected[row['id']] for row in rows), 'T4_RECEIPT_ROW_OLDER')
        return rows

    character_rows = read_rows('characters', 'character_id', 'state', characters)
    entity_rows = read_rows('entities', 'entity_id', 'payload', entities)
    proof.update(receiptSha256=hashlib.sha256(receipt).hexdigest(), receiptMetadata=raw,
                 writtenCharacterVersions=characters, writtenEntityVersions=entities,
                 currentCharacters=character_rows, currentEntities=entity_rows)
    if args.fault_log:
        path = args.fault_log.absolute()
        recovery.require(path.parent == directory / 'logs', 'T4_OWNED_LOG_PATH')
        recovery.private_file(path, 134217728)
        marker = 'S4_T4_ACK_FAULT_AFTER_ADOPTION '
        matching = []
        with path.open() as stream:
            for line in stream:
                if marker not in line:
                    continue
                row = json.loads(line.split(marker, 1)[1])
                if row.get('operation') == str(operation):
                    matching.append(row)
        recovery.require(len(matching) == 1, 'T4_ONE_REAL_ADOPTION_TRACE_REQUIRED')
        trace = matching[0]
        recovery.require(trace.get('phase') in {'event', 'work', 'direct'} and trace.get('onlineRAMMatches') is True, 'T4_RAM_ADOPTION_UNCONFIRMED')
        traced = {row['character']: row for row in trace['written']}
        recovery.require(len(traced) == len(trace['written']) and set(traced) == set(characters), 'T4_TRACE_WRITE_SET')
        for row in character_rows:
            actual = traced[row['id']]
            recovery.require(row['version'] == characters[row['id']] == actual['version'] and row['stateSha256'] == actual['stateHash'], 'T4_PG_RAM_RECEIPT_MISMATCH')
        proof['faultTrace'] = trace
        proof['traceLineSha256'] = recovery.digest(trace)
        proof['pgRamWrittenBytesMatch'] = True
recovery.write(output, proof)
print(json.dumps({'evidence': str(output), 'sha256': recovery.file_hash(output), 'operationPresent': proof['operationPresent'],
                  'characters': len(proof.get('currentCharacters', [])), 'entities': len(proof.get('currentEntities', [])),
                  'pgRamWrittenBytesMatch': proof.get('pgRamWrittenBytesMatch'), 'readOnly': True}))
