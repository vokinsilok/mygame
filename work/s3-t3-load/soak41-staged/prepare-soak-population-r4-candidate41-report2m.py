#!/usr/bin/env python3
"""Fresh R4 material candidate once through unchanged production population and historical cache11."""
import argparse
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import stat
import subprocess
import sys
import uuid
ROOT=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).absolute().parent;CACHE_SCOPE=ROOT/'work/s3-t3-load/fixture-scene-fix-staged';RUNS=('t3-load-meshy-r1','t3-soak-meshy-r1');sys.dont_write_bytecode=True
OUT=None

def need(ok,code):
    if not ok:raise ValueError(code)

def sha(p):
    p=Path(p);need(not any(q.is_symlink() for q in (p,*p.parents)),'NO_SYMLINK_INPUT')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref):
    p=Path(ref['path']);need(p.is_absolute() and re.fullmatch('[0-9a-f]{64}',ref['sha256']) and p.stat().st_size<=8388608 and sha(p)==ref['sha256'],'EXPLICIT_BOUNDED_INPUT_SHA');return json.loads(p.read_bytes())

def private(p):
    s=p.lstat();need(stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode)==0o600 and s.st_uid==os.getuid() and s.st_nlink==1 and not p.is_symlink(),'OWN_PRIVATE_FILE600')

def save(p,value):
    raw=json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2).encode();need(len(raw)<=8388608,'PRIVATE_OUTPUT8M');fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())

def private_output(out,mode):
    need(out.is_absolute() and out.parent==HERE/'private' and re.fullmatch(mode+'-[0-9a-f]{32}',out.name),'FIXED_PRIVATE_OUTPUT_SCOPE')
    need(all(q.is_dir() and not q.is_symlink() for q in (HERE,*HERE.parents)) and HERE.stat().st_uid==os.getuid(),'REAL_OWNED_OUTPUT_SCOPE_NO_SYMLINK_ANCESTORS')
    parent=out.parent
    if parent.exists() or parent.is_symlink():
        info=parent.lstat();need(stat.S_ISDIR(info.st_mode) and not parent.is_symlink() and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700,'EXISTING_PRIVATE_PARENT_MUST_BE_REAL_OWNED700')
    else:parent.mkdir(mode=0o700)
    info=parent.lstat();need(stat.S_ISDIR(info.st_mode) and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700 and not any(q.is_symlink() for q in (parent,*parent.parents)),'PRIVATE_PARENT_REAL_OWNED700_NO_SYMLINK')
    need(not out.exists() and not out.is_symlink(),'NEW_CASE_DIRECTORY_MUST_BE_ABSENT');out.mkdir(mode=0o700)
    info=out.lstat();need(stat.S_ISDIR(info.st_mode) and not out.is_symlink() and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700,'NEW_CASE_DIRECTORY_REAL_OWNED700');return out

def main():
    global OUT
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--run',choices=RUNS,required=True);p.add_argument('--execute-owned-fresh-population',action='store_true')
    for n in ('manifest','manifest-sha256','binding','binding-sha256','output'):p.add_argument('--'+n,required=True)
    a=p.parse_args();need(a.execute_owned_fresh_population and Path(a.manifest).parent==HERE,'EXPLICIT_ROOT_FRESH_POPULATION_FLAG');m=read({'path':a.manifest,'sha256':a.manifest_sha256});need(sha(Path(__file__))==m['wrapper_sha256'] and m.get('execution_ready') is True,'REVIEWED_CURRENT_MANIFEST_PENDING_BEFORE_IMPORT')
    b=read({'path':a.binding,'sha256':a.binding_sha256});need(b.get('execution_ready') is True and b.get('actual_phase_binding_reviewed') is True and b['run']==a.run,'ROOT_ACTUAL_PHASE_BINDING_PENDING')
    signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError('FRESH_POPULATION180_TIMEOUT')));signal.alarm(180)
    def preserved():
        need(all(sha(Path(n))==h for n,h in m['immutable_sha256'].items()),'SOURCE_AND_ACTIVE_FIXTURE_IMMUTABLE');sources=read(m['current_source']);need(len(sources)==m['expected_counts']['source_files']==587 and all(sha(ROOT/n)==h for n,h in sources.items()),'WHOLE_CURRENT587_SOURCE_EXACT')
        build=read(m['current_build']);witness=read(m['current_compile_witness'])
        need(build['source_flat_pins_sha256']==witness['source_flat_pins_sha256']==m['current_source']['sha256'] and witness['source_files']==587 and witness['sources_unchanged'] is True and witness['build_exit_code']==witness['linux_build_exit_code']==witness['windows_build_exit_code']==0,'CURRENT587_COHERENT_BUILD_WITNESS')
        need(build['profile']=='s3.0.0-dev' and build['ngo']==204 and build['character_format']==6 and build['corpse_format']==3 and m['build_keys']=={'client':'Mac41','server':'LinuxARM64r26'},'EXPLICIT_MATERIAL_BUILD_PROFILE')
        for role in ('client','server'):
            key=m['build_keys'][role];count=m['expected_counts'][role+'_full_bundle_files'];z=build['builds'][key];path=Path(z['path']);need(type(count) is int and z['full_file_count']==len(z['files'])==count and not any(q.is_symlink() for q in path.rglob('*')) and {str(q.relative_to(path)):sha(q) for q in path.rglob('*') if q.is_file()}==z['files'],'FULL_CURRENT_CLIENT_SERVER_BYTES')
        cp=read(m['cache_compile_proof']);cache=Path(cp['cache_root']);need(cp['status']=='EXTERNAL_SCENE_FIXED_FIXTURE_COMPILED' and cp['manifest_source_sha256']==m['source_manifest_sha256'] and cp['source459_exact_before_after'] is True and cp['production_inputs34_exact_before_after'] is True and cp['active_fixture_and_corpse_inputs_untouched'] is True and cache==CACHE_SCOPE/'cache/Release/net10.0' and cache.is_dir() and not any(q.is_symlink() for q in (cache,*cache.parents)),'FIXED_ROOT_COMPILED_CACHE')
        files=list(cache.rglob('*'));need(len(files)==len(cp['cache_files_sha256'])==11 and all(q.parent==cache and q.is_file() and not q.is_symlink() for q in files) and {q.name:sha(q) for q in files}==cp['cache_files_sha256'],'ACTUAL_CACHE11_EXACT_NO_EXTRA_DIR_SYMLINK');return cache/'ScenarioFixture.SceneFixed.dll'
    fixture=preserved();need(sha(fixture)==b['cache_fixture_sha256']==m['cache_fixture_sha256'],'EXPLICIT_REVIEWED_CACHE_DLL')
    spec=importlib.util.spec_from_file_location('fresh_load_external_fixture',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso);v=iso.load(a.run);stand=iso.run_path(a.run)
    need(v['run_id']==b['run_id'] and v['server']==b['server_id'] and not v.get('owner_account') and not v.get('sustain_supplies') and v.get('initial_profile','baseline')=='baseline','FRESH_UNPREPARED_DEFAULT_NAMESPACE')
    ready=read(b['common_ready_proof']);private(Path(b['common_ready_proof']['path']));need(ready['purpose']=='devgame-s3-fresh-load-common-ready-v1' and ready['run']==a.run and ready['run_id']==v['run_id'] and ready['server_id']==v['server'] and ready['common_host']=='127.0.0.1' and ready['common_port']==5280 and ready['world_port']==7977 and ready['world_pid'] is None and ready['native_count']==0 and ready['root_world_native_editor_heavy_clear'] is True,'ROOT_EXACT_COMMON_ONLY_WINDOW')
    pid=ready['common_pid'];need(type(pid) is int and pid>1 and ready['common_listener_pid']==pid,'OWN_COMMON_LISTENER_PID');env=dict(os.environ,LC_ALL='C');ps=subprocess.run(['ps','-ww','-p',str(pid),'-o','uid=','-o','lstart=','-o','command='],capture_output=True,timeout=5,env=env)
    need(ps.returncode==0 and 0<len(ps.stdout)<=16384 and int(ps.stdout.split(None,1)[0])==os.getuid() and hashlib.sha256(ps.stdout).hexdigest()==ready['common_process_snapshot_sha256'],'CURRENT_OWN_COMMON_PID_START_COMMAND_IDENTITY')
    out=private_output(Path(a.output),'fresh-'+a.run);OUT=out;lock=os.open(stand/'.fixture.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600)
    with os.fdopen(lock,'a') as stream:
        fcntl.flock(stream,fcntl.LOCK_EX|fcntl.LOCK_NB);v=iso.load(a.run);need(v['run_id']==b['run_id'] and v['server']==b['server_id'] and not v.get('owner_account') and not v.get('sustain_supplies'),'STILL_FRESH_UNDER_FIXTURE_LOCK')
        marker=stand/'private/external-fixture-fresh-population-v1-once.json';report_path=stand/'evidence/population-seed.json';absent=(stand/'private/population.json',stand/'private/load-sites.json',report_path,marker)
        need(all(not q.exists() and not q.is_symlink() for q in absent) and not list((stand/'private').glob('client-*.json')),'FIRST_PREPARE_ONLY_NO_OLD_POPULATION_CREDENTIALS_REPORT_OR_MARKER')
        need(m['layout_path']==str(ROOT/'work/s3-t3-load/load-sites-s3b-r4.json'),'FIXED_R4_PATH');layout,layout_sha=iso.load_sites_report(Path(m['layout_path']),m['layout_sha256']);need(layout_sha==m['layout_sha256'],'GENUINE_CURRENT4SCENE_R4_REPORT');iso.prove_common(v);preserved()
        save(out/'binding.json',{'binding_sha256':a.binding_sha256,'current_source':m['current_source'],'current_build':m['current_build'],'current_R4_sha256':layout_sha,'cache_compile_proof_is_historical459_not_current587':True,'common_ready_proof':b['common_ready_proof'],'cache_fixture_sha256':sha(fixture),'pre_config_sha256':sha(iso.config_path(a.run))});save(marker,{'purpose':'ONE_FRESH_POPULATION_ATTEMPT_NO_RETRY','run':a.run,'run_id':v['run_id'],'server_id':v['server'],'binding_sha256':a.binding_sha256,'output':str(out)})
        original=iso.FIXTURE
        try:
            iso.FIXTURE=fixture;iso.population(v,prepare_population=True,sustain_supplies=True,load_sites=Path(m['layout_path']))
        finally:iso.FIXTURE=original
        population=iso.read_json(stand/'private/population.json',private=True);private(report_path);need(report_path.stat().st_size<=2*1024*1024,'SEED_REPORT2M');report=read({'path':str(report_path),'sha256':sha(report_path)});need(population['seeded'] is True and population['sustain_supplies'] is True and population['run_id']==v['run_id'] and population['server_id']==v['server'] and len(population['accounts'])==50 and population['load_sites_sha256']==m['layout_sha256'],'ORIGINAL_POPULATION_COMPLETED_STOCK50')
        need(report['purpose']==iso.PURPOSE and report['action']=='seed-population' and report['run_id']==v['run_id'] and report['server_id']==v['server'] and report['result']['accounts']==50 and len(report['result']['seeded_documents'])==7 and report['result']['sustain_supplies'] is True and report['result']['expected_version']==0 and report['result']['committed_version']==1,'ORIGINAL_PRODUCTION_TYPED_READBACK_REPORT')
        preserved();save(out/'summary.json',{'status':'FRESH_POPULATION_COMPLETE_ROOT_POSTRO_REVIEW_WORLD_START_PENDING','run':a.run,'population_sha256':sha(stand/'private/population.json'),'seed_report_sha256':sha(report_path),'config_after_sha256':sha(iso.config_path(a.run)),'cache_fixture_sha256':sha(fixture),'no_wrapper_SQL_service_native_worldstart':True});print(json.dumps({'status':'FRESH_POPULATION_COMPLETE_WORLD_START_PENDING','output':str(out),'summary_sha256':sha(out/'summary.json')}))

if __name__=='__main__':
    try:main()
    except Exception as e:
        failure={'status':'FRESH_PARTIAL_PRESERVED_NO_AUTORERUN','code':str(e) if type(e) in (ValueError,TimeoutError) and re.fullmatch('[A-Z0-9_]{1,96}',str(e)) else type(e).__name__}
        if OUT is not None:
            try:save(OUT/'failure.json',failure)
            except Exception:pass
        print(json.dumps(failure));raise SystemExit(1)
