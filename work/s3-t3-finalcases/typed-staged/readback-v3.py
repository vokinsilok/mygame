#!/usr/bin/env python3
"""Root-only readonly before/after; production C# decoder, private outputs."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]


def need(value, code):
    if not value:
        raise ValueError(code)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(path, value):
    fd = os.open(path, os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd,'w') as stream:
        json.dump(value,stream,ensure_ascii=False,indent=2,allow_nan=False)
        stream.write('\n')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--execute-owned-read-only',action='store_true')
    p.add_argument('--mode',choices=['before','after'],required=True)
    p.add_argument('--helper-sha256',required=True)
    for name in ('before','native','server-build-artifact'):
        p.add_argument('--'+name,type=Path);p.add_argument('--'+name+'-sha256')
    args = p.parse_args()
    need(args.execute_owned_read_only,'EXPLICIT_READONLY_FLAG_REQUIRED_BEFORE_ENV_CONNECTION')
    need(re.fullmatch('[0-9a-f]{64}',args.helper_sha256),'EXPLICIT_HELPER_SHA256')
    stage = HERE/('before-v3' if args.mode == 'before' else 'after-v2')
    manifest = json.loads((stage/'manifest.json').read_text())
    for name,h in manifest['input_sha256'].items():
        need(sha(ROOT/name) == h,'SOURCE_DECODER_OR_INPUT_PIN_CHANGED')
    helper = stage/'bin/Release/net10.0'/('TypedFinalCases.Before.dll' if args.mode == 'before' else 'TypedFinalCases.After.dll')
    need(sha(helper) == args.helper_sha256,'ACTUAL_COMPILED_HELPER_SHA')
    for name,h in manifest['decoder_sha256'].items():
        need(sha(helper.parent/name) == h,'ACTUAL_LOCAL_PRODUCTION_DECODER_PIN')
    spec = importlib.util.spec_from_file_location('typed_cases_native',ROOT/'tools/s3/gameplay-probe.py')
    n = importlib.util.module_from_spec(spec);spec.loader.exec_module(n)
    values = n.isolated.load('t3-r1')
    population = n.read_private(n.isolated.run_path('t3-r1')/'private/population.json')
    b = n.read_private(HERE.parent/'private/bindings.json')
    need(values['run_id'] == b['run_id'] == population['run_id'] and values['server'] == b['server_id'] == population['server_id']
         and values['ready'] is True and population['seeded'] is True,'CANONICAL_EXISTING_T3_R1')
    roles = (1,2,3,10,11,12)
    actors = {str(i):b['actors'][str(i)]['character_id'] for i in roles}
    for i in roles:
        row = next(r for r in population['accounts'] if r['ordinal'] == i)
        need(row['account_id'] == actors[str(i)] and row['world_owner'] is False,'EXACT_ORDINARY_CREDENTIAL_OWNERSHIP_NO_CREDENTIAL_READ')
    need(len(set(actors.values())) == 6 and values['owner_account'] not in actors.values(),'ORDINARY_SIX_NOT_OWNER')
    operations = {f'{i}:{label}':str(uuid.uuid5(uuid.UUID(b['run_id']),f'finalcases:auction-r1:{i}:{label}')) for i,labels in
                  [(1,('deposit-obligation','reject-nonempty','withdraw-obligation','dissolve-125','closed-room-reject')),(10,('list',)),(11,('buy','collect')),(12,('buy','collect'))] for label in labels}
    input_data = {'purpose':'devgame-s3-finalcases-readonly-v1','mode':args.mode,'run_id':b['run_id'],'server_id':b['server_id'],
                  'foreign_server_id':values['foreign_server'],'actors':actors,'bindings':b,'operations':operations}
    links = {}
    if args.mode == 'after':
        for name in ('before','native','server_build_artifact'):
            path = getattr(args,name);h = getattr(args,name+'_sha256')
            need(path is not None and re.fullmatch('[0-9a-f]{64}',h or '') and sha(path) == h,'EXPLICIT_LINKED_AFTER_INPUT_SHA')
            links[name] = {'path':str(path.absolute()),'sha256':h}
        before = n.read_private(args.before,67108864)
        native = n.read_private(args.native)
        need(before['mode'] == 'before' and before['readonly_verified'] is True and before['run_id'] == b['run_id']
             and before['server_id'] == b['server_id'],'EXACT_READONLY_BEFORE_CHAIN')
        need(args.native.parent.parent == HERE.parent/'runs' and native['status'] == 'NATIVE_SCOPED_CASES_TYPED_PENDING'
             and native['failure'] is None and not native['cleanup_errors'] and native['sources_inputs_unchanged'] is True,'AUTHENTIC_NATIVE_CASES_COMPLETE_CLEAN')
        need(native['cases']['race']['server_overlap'] is True and native['cases']['dissolve']['native'] == 'passed'
             and {a['ordinal'] for a in native['actors']} == {1,10,11,12}
             and all(a['metrics']['native_exit_code'] == 0 and a['metrics']['lease_cleanup_confirmed'] is True for a in native['actors']),'NATIVE_FOUR_OWN_LEASES_AND_TRACE')
        steps = n.read_private(args.native.parent/'private-steps.json');selected = {}
        labels = {'deposit-obligation','reject-nonempty','withdraw-obligation','dissolve-125','closed-room-reject','dissolve-replay','list-quote','list','barrier-buy','winner-replay','loser-repeat','collect','collect-replay','arrival-continue'}
        for row in steps:
            if row['label'] not in labels:continue
            path = Path(row['evidence']);need(path.parent.parent == n.isolated.run_path('t3-r1')/'private' and path.name.startswith('step-'),'OWN_NATIVE_STEP_PATH')
            sample = n.read_private(path);ordinal = row['ordinal'];key = f"{ordinal}:{row['label']}"
            need(key not in selected and sample['owner_public_id'] == b['actors'][str(ordinal)]['public_id']
                 and sample['run_id'] == b['run_id'] and sample['server_id'] == b['server_id'],'NATIVE_STEP_OWNER_SCOPE')
            selected[key] = {'metadata':row,'sample':sample,'sha256':sha(path)}
        traces = {name:n.read_private(args.native.parent/name) for name in ('server-race-trace.json','server-buy-replay-trace.json')}
        input_data.update(before=before,native=native,native_steps=selected,traces=traces,server_build_artifact=n.read_private(args.server_build_artifact))
    output_parent = HERE/'runs';n.isolated.private_directory(output_parent,create=True)
    output = output_parent/(args.mode+'-'+uuid.uuid4().hex);output.mkdir(mode=0o700)
    save(output/'input.json',input_data)
    env = {k:v for k,v in os.environ.items() if k in {'PATH','HOME','USER','LOGNAME','TMPDIR','LANG','DOTNET_ROOT'} or k.startswith('LC_')}
    env.update(DEVGAME_PLATFORM_DB=n.isolated.connection(values,'common'),DEVGAME_WORLD_DATABASE=n.isolated.connection(values,'world'),
               DEVGAME_S3_QA_PURPOSE=n.PURPOSE,DEVGAME_S3_QA_RUN_NAME='t3-r1',DEVGAME_S3_QA_RUN_ID=b['run_id'],
               DEVGAME_S3_QA_SERVER_ID=b['server_id'],DEVGAME_WORLD_ID=b['server_id'],DEVGAME_SERVER_ID=b['server_id'],
               DEVGAME_WORLD_OWNER_CHARACTER_ID=values['owner_account'],DEVGAME_S3_QA_FINALCASES_READ_ONLY='1')
    start=time.time();monotonic=time.monotonic()
    result=subprocess.run(['dotnet',str(helper),'--execute-owned-read-only',str(output/'input.json'),str(output)],env=env,capture_output=True,text=True,timeout=150)
    end=time.time();elapsed=time.monotonic()-monotonic
    save(output/'helper-output.json',{'stdout':result.stdout[-65536:],'stderr':result.stderr[-65536:],'exit_code':result.returncode})
    need(result.returncode == 0 and elapsed <= 150,'READONLY_HELPER_SUCCESS_DEADLINE')
    report=n.read_private(output/'summary.json');capture=n.read_private(output/'capture.json',67108864)
    need(capture['readonly_verified'] is True and report['readonly_verified'] is True,'ACTUAL_TYPED_READONLY_VERDICT')
    need(report['decoder_sha256'] == manifest['decoder_sha256'],'ACTUALLY_LOADED_PRODUCTION_DECODERS')
    need(all(sha(ROOT/name) == h for name,h in manifest['input_sha256'].items()) and sha(helper) == args.helper_sha256,'SOURCE_BINARY_INPUTS_UNCHANGED')
    save(output/'binding.json',{'mode':args.mode,'input_sha256':sha(output/'input.json'),'capture_sha256':sha(output/'capture.json'),
         'helper_sha256':args.helper_sha256,'decoder_sha256':manifest['decoder_sha256'],'source_manifest_sha256':sha(stage/'manifest.json'),
         'linked_inputs':links,'started_unix':start,'completed_unix':end,'elapsed_monotonic':elapsed,'exit_code':result.returncode})
    print(json.dumps({'status':report['status'],'checks':report['checks'],'capture':str(output/'capture.json'),'sha256':sha(output/'capture.json'),'summary_sha256':sha(output/'summary.json')}))


if __name__ == '__main__':
    try:main()
    except Exception as error:
        print('TYPED_FINALCASES_REFUSED_'+(str(error) if isinstance(error,ValueError) else type(error).__name__),file=sys.stderr)
        raise SystemExit(1)
