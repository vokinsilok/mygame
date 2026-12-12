"""Explicit before/after owned QA PG readback; no services/native/seed. Defaults to no database access."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import uuid

sys.dont_write_bytecode=True
os.umask(0o077)
BASE=Path(__file__).resolve().parent
ROOT=BASE.parents[2]


def require(value,code):
    if not value:
        raise ValueError(code)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path,maximum=16*1024*1024):
    path=path.absolute()
    require(not any(p.is_symlink() for p in (path,*path.parents)),'PRIVATE_SYMLINK')
    info=path.stat()
    require(stat.S_ISREG(info.st_mode) and info.st_uid==os.getuid() and info.st_nlink==1
            and stat.S_IMODE(info.st_mode)==0o600 and info.st_size<=maximum,'PRIVATE_FILE')
    return json.loads(path.read_text())


def write(path,value):
    fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'w') as stream:
        json.dump(value,stream,ensure_ascii=False,indent=2)
        stream.write('\n')


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('phase',choices=('before','after'))
    parser.add_argument('--run',required=True,choices=('t3-r1',))
    parser.add_argument('--ordinal',type=int,choices=(8,9),default=8)
    parser.add_argument('--before',type=Path)
    parser.add_argument('--evidence',type=Path)
    parser.add_argument('--execute-owned-read-only',action='store_true',help='Explicit root command enabling only the owned read-only PG connection')
    args=parser.parse_args()
    require(args.run=='t3-r1','CANONICAL_T3_R1_ONLY')
    if not args.execute_owned_read_only:
        parser.error('No database connection without --execute-owned-read-only')
    if args.phase=='after' and (not args.before or not args.evidence):
        parser.error('after requires --before snapshot.json and --evidence actual native execution')
    spec=importlib.util.spec_from_file_location('provenance_readonly_isolated',ROOT/'tools/s3/isolated-world.py')
    isolated=importlib.util.module_from_spec(spec)
    spec.loader.exec_module(isolated)
    values=isolated.load(args.run)
    require(values.get('run')==args.run=='t3-r1','CANONICAL_CONFIG_RUN_ONLY')
    population=read(isolated.run_path(args.run)/'private/population.json')
    require(population.get('purpose')==isolated.PURPOSE and population.get('run_id')==values['run_id']
            and population.get('server_id')==values['server'] and population.get('seeded') is True,'POPULATION_NAMESPACE')
    row=next(r for r in population['accounts'] if r['ordinal']==args.ordinal)
    require(row.get('kind')=='economy-basic' and row.get('world_owner') is False
            and isinstance(values.get('owner_account'),str) and row['account_id']!=values['owner_account'],'ORDINARY_ACTOR_NOT_BOOTSTRAP_OWNER')
    seed=read(isolated.run_path(args.run)/'evidence/population-seed.json')
    require(seed.get('purpose')==isolated.PURPOSE and seed.get('run_id')==values['run_id']
            and seed.get('server_id')==values['server'],'SEED_NAMESPACE')
    declaration=next(r for r in seed['result']['declarations'] if r['ordinal']==args.ordinal)
    require(declaration['account_id']==row['account_id'],'SEED_ACTOR_MATCH')
    build=json.loads((BASE/'build-manifest.json').read_text())
    require(all(digest(ROOT/name)==value for name,value in build['sources'].items()),'REBUILD_REQUIRED_SOURCE_CHANGED')
    dll=BASE/'bin/Release/net10.0/ProvenanceReadback.dll'
    require(digest(dll)==build['binary_sha256'],'REBUILD_REQUIRED_BINARY_CHANGED')
    payload={'purpose':isolated.PURPOSE,'run':'t3-r1','run_id':values['run_id'],'server_id':values['server'],
             'actor_id':row['account_id'],'bootstrap_owner_id':values['owner_account'],
             'actor_ordinal':args.ordinal,'seed_declaration':declaration}
    if args.phase=='after':
        before_path=args.before.absolute()
        require(before_path.parent.parent==BASE and before_path.name=='snapshot.json'
                and before_path.parent.name.startswith('before-'),'BEFORE_ARTIFACT_SCOPE')
        previous=read(before_path,64*1024*1024)
        previous_summary=read(before_path.parent/'summary.json')
        require(previous_summary.get('status')=='PASS' and previous_summary.get('phase')=='before'
                and previous_summary['snapshot_sha256']==digest(before_path),'BEFORE_ARTIFACT_SHA')
        require(previous.get('run')=='t3-r1' and previous.get('actor_id')==row['account_id'] and previous.get('run_id')==values['run_id']
                and previous.get('server_id')==values['server'],'BEFORE_NAMESPACE')
        source=args.evidence.absolute()
        require(source.parent==ROOT/'work/s3-t3-economy/provenance-native','NATIVE_EVIDENCE_SCOPE')
        isolated.private_directory(source)
        plan=read(source/'root-typed-readback-required.json')
        require(plan.get('purpose')==isolated.PURPOSE and plan.get('run_id')==values['run_id']
                and plan.get('server_id')==values['server'] and plan.get('actor_id')==row['account_id']
                and plan.get('actor_ordinal')==args.ordinal,'NATIVE_PLAN_NAMESPACE')
        summary=read(source/'summary.json')
        native_sources=read(source/'sources-before.json')
        require(all(digest(ROOT/name)==value for name,value in native_sources.items()),'NATIVE_SOURCE_SNAPSHOT_CHANGED')
        selected=['accept-supply','accept-workshop','submit-supply-cloth','submit-workshop-metal-a','submit-workshop-metal-b',
                  'complete-supply','complete-workshop','claim-supply-first','claim-supply-second','reject-synthetic-metal',
                  'craft-bandage','craft-saved-replay-after-hands','crafted-bandage-sale-quote','crafted-bandage-sale',
                  'C2-reservation-pending-observed','C2-reservation-only-replay-reject']
        for label in ['gather-supply-cloth','gather-workshop-metal-a','gather-workshop-metal-b','gather-craft-cloth','gather-interrupted-craft-cloth']:
            selected.extend((label,label+'-saved-replay'))
        steps=read(source/'private-steps.json');actual={}
        for label in selected:
            found=[step for step in steps if step['label']==label]
            require(len(found)==1,'ACTUAL_NATIVE_STEP_MISSING_OR_AMBIGUOUS')
            step=found[0];path=Path(step['evidence'])
            require(path.parent.parent==isolated.run_path(args.run)/'private'
                    and re.fullmatch(r'native-[0-9a-f]{32}',path.parent.name)
                    and re.fullmatch(r'step-[0-9]{4}.json',path.name),'NATIVE_STEP_SCOPE')
            sample=read(path,600_000)
            require(sample.get('purpose')==isolated.PURPOSE and sample.get('run_id')==values['run_id']
                    and sample.get('server_id')==values['server'] and sample.get('protocol')==204,'NATIVE_STEP_IDENTITY')
            actual[label]={'operation':step.get('operation'),'sample':sample,'source_sha256':digest(path)}
        payload.update(before=previous,native_plan=plan,native_summary=summary,native_final=read(source/'native-final.json'),
                       native_steps=actual,before_sha256=digest(before_path),native_evidence=str(source))
    output=BASE/(args.phase+'-'+args.run+'-ord'+str(args.ordinal)+'-'+uuid.uuid4().hex)
    output.mkdir(mode=0o700)
    write(output/'input.json',payload)
    write(output/'source-build-manifest.json',build)
    env=isolated.child_environment(values)
    env.update(DEVGAME_QA_READBACK_INPUT=str(output/'input.json'),DEVGAME_QA_READBACK_OUTPUT=str(output),DEVGAME_QA_ALLOW_OWNED_READ_ONLY='1')
    with (output/'process.log').open('x') as log:
        result=subprocess.run([str(Path.home()/'.dotnet/dotnet'),str(dll),args.phase],env=env,stdout=log,stderr=subprocess.STDOUT,timeout=150)
    require(all(digest(ROOT/name)==value for name,value in build['sources'].items()),'SOURCE_CHANGED_DURING_READBACK')
    summary=read(output/'summary.json')
    print(json.dumps({'phase':args.phase,'status':summary['status'],'checks':summary.get('checks'),
                      'code':summary.get('code'),'summary':str(output/'summary.json'),
                      'summary_sha256':digest(output/'summary.json'),'own_processes_remaining':0},ensure_ascii=False))
    return result.returncode


if __name__=='__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        safe=str(error) if isinstance(error,ValueError) and re.fullmatch(r'[A-Z_]+',str(error)) else type(error).__name__
        print('PROVENANCE_READBACK_SETUP_FAILED '+safe,file=sys.stderr)
        raise SystemExit(1)
