#!/usr/bin/env python3
"""Pinned pure-domain probe. No Unity, game, services, DB, network or existing save IO."""
import argparse, datetime, hashlib, json, os, pathlib, shutil, subprocess, sys, time
HERE = pathlib.Path(__file__).resolve().parent
ROOT = next(p for p in HERE.parents if (p / 'CURRENT.md').is_file() and (p / 'apps/unity/DevGame').is_dir())
def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def write(path, value): path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')
def pins():
    link = json.loads((HERE / 'LINKED-SOURCES.json').read_text())
    inputs = json.loads((HERE / 'INPUT-PINS.json').read_text())
    rows = link + [inputs['manifest']] + inputs['testBindingSources'] + inputs['referenceSources']
    mismatches = [{'path': r['path'], 'expected': r['sha256'], 'actual': sha(ROOT/r['path']) if (ROOT/r['path']).is_file() else 'MISSING'} for r in rows if not (ROOT/r['path']).is_file() or sha(ROOT/r['path']) != r['sha256']]
    if mismatches: raise RuntimeError('Pinned source/input changed: ' + json.dumps(mismatches, ensure_ascii=False))
    return inputs, link
parser = argparse.ArgumentParser()
parser.add_argument('--attempt', required=True, help='New evidence directory identifier; never overwrite')
parser.add_argument('--cases', help='Comma-separated exact case IDs; omitted means all 21')
args = parser.parse_args()
if not args.attempt or any(c not in 'abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_' for c in args.attempt): parser.error('invalid attempt')
if args.cases and (len(set(args.cases.split(','))) != len(args.cases.split(',')) or any(c not in {'R01','R02','R03','R04','R05','R06','V01','V02','V03','V04','V05','V06','V07','V08','T01','T02','T03','T04','T05','J01','J02'} for c in args.cases.split(','))): parser.error('unknown/duplicate case')
run = HERE / 'evidence' / args.attempt
run.mkdir(parents=True, exist_ok=False)
status = {'schema':'devgame-t4-domain51-execution-v1','startedUtc':datetime.datetime.now(datetime.timezone.utc).isoformat(),'status':'RUNNING','cases':args.cases or 'ALL21','productWritten':False,'existingSaveRead':False,'unityStarted':False,'servicesStarted':False}
write(run/'STATUS.json', status)
try:
    inputs, link = pins()
    for name in ['LINKED-SOURCES.json','INPUT-PINS.json','SOURCE-TRANSITIONS.json','Program.cs','Domain51.csproj','run.py']:
        shutil.copy2(HERE/name, run/name)
    status['testSources']=[{'path':n,'sha256':sha(HERE/n)} for n in ['Program.cs','Domain51.csproj','BindingDtos.cs','ExtractedAdoptionDto.cs','run.py']]
    status['manifestSha256']=inputs['manifest']['sha256']; status['linkedSources']=len(link)
    env=dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1')
    # Build only this linked source probe; no NuGet packages are declared and RestoreSources is empty.
    began=time.monotonic()
    build=subprocess.run(['dotnet','build',str(HERE/'Domain51.csproj'),'--nologo','-v:q'],cwd=ROOT,env=env,capture_output=True,text=True,timeout=90)
    (run/'build.log').write_text((build.stdout+build.stderr)[-65536:])
    status['buildExit']=build.returncode;status['buildSeconds']=round(time.monotonic()-began,3)
    if build.returncode: raise RuntimeError('domain probe compilation failed; see build.log')
    pins() # No silently mixed source snapshot between compilation and execution.
    command=['dotnet',str(HERE/'bin/Debug/net10.0/Domain51.dll'),str(ROOT/inputs['manifest']['path']),str(run)]
    if args.cases: command.append(args.cases)
    began=time.monotonic(); result=subprocess.run(command,cwd=ROOT,env=env,capture_output=True,text=True,timeout=30)
    (run/'run.log').write_text((result.stdout+result.stderr)[-32768:]);status['runSeconds']=round(time.monotonic()-began,3);status['runExit']=result.returncode
    pins()
    report=json.loads((run/'RESULTS.json').read_text())
    status['passed']=sum(s['status']=='PASS' for s in report['scenarios']);status['failed']=sum(s['status']=='FAIL' for s in report['scenarios']);status['status']='PASS' if result.returncode==0 and status['failed']==0 else 'FAIL'
except Exception as exc:
    status['status']='ERROR';status['error']=str(exc)
finally:
    status['finishedUtc']=datetime.datetime.now(datetime.timezone.utc).isoformat();write(run/'STATUS.json',status)
print(json.dumps({k:status[k] for k in ['status','cases','passed','failed','error'] if k in status},ensure_ascii=False))
sys.exit(0 if status['status']=='PASS' else 1)
