#!/usr/bin/env python3
"""External V10 candidate65 host-receipt clock experiment; same saved-R3/current-R4 bridge and gameplay traffic."""
import argparse
import copy
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import stat
import sys

sys.dont_write_bytecode = True
ROOT = Path('/Users/vokinsilok/DevGame')
HERE = Path(__file__).absolute().parent
SMOKE = 't3-load-meshy-smoke1'
RUNS = (SMOKE, 't3-load-meshy-r1', 't3-soak-meshy-r1')
R3 = '44634eca5f3da423d9c669fcc3e4eb25e7cae7e1f6d25877134a25f008784f64'
BASE = ROOT / 'work/s3-t3-load/terminal-error-retention-v16-staged/load-clients-terminal-error-v16.py'
BASE_SHA = 'd2e80afc7bf1b82de5885df88ab33dabaf856c404b9cb474ccf0ce469e34b8c6'
SCENE = 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'
CAPS = ['--ramp-seconds','420','--stage-seconds','20','--summary-interval','30','--activity-grace','30',
        '--max-rss-mb','12288','--max-world-rss-mb','4096','--min-memory-free-percent','10','--min-disk-gb','5',
        '--max-evidence-mb','64','--max-private-mb','256','--max-logs-mb','512','--max-frame-ms','500','--min-network-hz','27','--min-input-hz','5']


def need(ok, code):
    if not ok: raise ValueError(code)


def sha(path):
    path = Path(path)
    need(path.is_absolute() and not any(p.is_symlink() for p in (path,*path.parents)), 'ABSOLUTE_NO_SYMLINK')
    with path.open('rb') as stream: return hashlib.file_digest(stream,'sha256').hexdigest()


def unique(pairs):
    result = {}
    for key,value in pairs:
        need(key not in result,'DUPLICATE_JSON_KEY'); result[key] = value
    return result


def read(ref):
    path = Path(ref['path'])
    need(re.fullmatch('[0-9a-f]{64}',ref.get('sha256') or '') is not None and path.stat().st_size <= 8388608 and sha(path)==ref['sha256'],'EXACT_INPUT_PIN')
    return json.loads(path.read_bytes(),object_pairs_hook=unique,parse_constant=lambda _: need(False,'NONFINITE_JSON'))


def private(ref):
    value = read(ref); info = Path(ref['path']).stat()
    need(stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1,'OWN_PRIVATE600')
    return value


def save(path,value):
    raw = (json.dumps(value,ensure_ascii=False,allow_nan=False,separators=(',',':'))+'\n').encode()
    need(len(raw)<=65536,'AUDIT64K')
    fd = os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as stream: stream.write(raw)


def normalized(report):
    result = copy.deepcopy(report)
    need(type(result.get('unix_ms')) is int and result['unix_ms']>0,'REPORT_REAL_TIMESTAMP')
    result.pop('unix_ms')
    for key in ('author_sha_before','author_sha_after'):
        need(type(result[key]) is dict and len(result[key])==4 and SCENE in result[key],'EXACT4_SCENE_MAP')
        result[key][SCENE] = 'DERIVED_SCENE_SHA_ONLY_NORMALIZED'
    return json.dumps(result,ensure_ascii=False,allow_nan=False,sort_keys=True,separators=(',',':'))


def candidate(m):
    expected = m['expected_counts']; source = read(m['current_source']); build = read(m['current_build']); witness = read(m['current_compile_witness'])
    need(expected['source_files']==len(source)==621 and all(sha(ROOT/k)==h for k,h in source.items()),'CURRENT_SOURCE621_EXACT')
    need(build['source_flat_pins_sha256']==witness['source_flat_pins_sha256']==m['current_source']['sha256'] and witness['sources_unchanged'] is True and witness['build_exit_code']==witness['linux_build_exit_code']==witness['windows_build_exit_code']==0 and witness['source_files']==621,'CURRENT_COHERENT_BUILD_WITNESS')
    need(build['profile']=='s3.0.0-dev' and build['ngo']==204 and build['character_format']==6 and build['corpse_format']==3,'PROFILE204_FORMAT6_3')
    for role in ('client','server'):
        key = m['build_keys'][role]; count = expected[role+'_full_bundle_files']; z = build['builds'][key]; root = Path(z['path'])
        need(type(count) is int and z['full_file_count']==len(z['files'])==count and not any(p.is_symlink() for p in root.rglob('*')) and {str(p.relative_to(root)):sha(p) for p in root.rglob('*') if p.is_file()}==z['files'],'FULL_CURRENT_BUNDLE_EXACT')
    for path,expected_sha in m['source_inputs'].items(): need(sha(Path(path))==expected_sha,'UNCHANGED_DRIVER_SDK_VALIDATOR_INPUT')
    return build


def main():
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('--execute-owned-qa',action='store_true')
    for key in ('manifest','manifest-sha256','binding','binding-sha256'): parser.add_argument('--'+key,required=True)
    a = parser.parse_args(); need(a.execute_owned_qa and Path(a.manifest).parent==HERE,'EXPLICIT_ROOT_REVIEWED_MANIFEST')
    mr = {'path':a.manifest,'sha256':a.manifest_sha256}; br = {'path':a.binding,'sha256':a.binding_sha256}; m,b = read(mr),private(br)
    need(m.get('execution_ready') is True and b.get('execution_ready') is True and b.get('root_current_candidate_baseline_and_live_preflight_reviewed') is True and m['wrapper_sha256']==sha(Path(__file__)),'ROOT_CURRENT_BINDINGS_PENDING_BEFORE_IMPORT')
    need(b['run'] in RUNS and m['build_keys']['client']=='Mac65' and all(type(m['expected_counts'][k]) is int for k in ('source_files','client_full_bundle_files','server_full_bundle_files')),'EXACT_FUTURE_BUILD_COUNTS_PENDING')
    build = candidate(m); runtime = private(b['runtime']); outer = read(b['live_outer_preflight']); common = private(b['live_common_preflight']); read(b['current_baseline']); private(b['reserved_once_marker'])
    run = b['run']; stand = ROOT/'work/s3-t3-stand/stands'/run
    need(Path(b['runtime']['path']).parent==stand and runtime['run']==run and runtime['run_id']==b['run_id'] and runtime['server_id']==b['server_id'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and not any(v for k,v in runtime.items() if k.startswith('qa_')) and not runtime.get('world_bundle_manifest') and not runtime.get('world_bundle_path'),'EXACT_DEFAULT_CURRENT_PHASE_RUNTIME')
    need(outer['runtime_path']==b['runtime']['path'] and outer['runtime_sha256']==b['runtime']['sha256'] and outer['run_id']==b['run_id'] and outer['server_id']==b['server_id'] and outer['source_manifest_sha256']==m['current_source']['sha256'] and outer['build_manifest_sha256']==m['current_build']['sha256'] and outer['server_game_assembly_sha256']==build['builds'][m['build_keys']['server']]['game_assembly_sha256'] and outer['authoritative_online_before_native']==0 and outer.get('server_job_worker_count')==2 and outer.get('actual_server_argv')==['-batchmode','-nographics','-logFile','-','--s1-server','-job-worker-count','2'] and outer.get('reader_source_sha256')==m['worker_experiment']['preflight']['sha256'],'CURRENT_OWN_LIVE_OUTER_PREFLIGHT_REFS')
    need(common.get('status')=='COMMON_RATE2_DISK_AND_LAUNCH_VERIFIED' and common['runtime_path']==b['runtime']['path'] and common['runtime_sha256']==b['runtime']['sha256'] and common['world_preflight']==b['live_outer_preflight'] and common['common_pid']==outer['common_pid']==runtime['common_pid'] and common['common_manifest']==m['common_r2']['freeze_manifest'] and common['active_dll_sha256']==m['common_r2']['dll_sha256'] and common['reader_source_sha256']==m['common_r2']['live_common_reader']['sha256'] and common['source6_active9_frozen9_exact'] is True and common['disk_pins_verified'] is True and common['process_identity_stable_before_after'] is True and common['configured_role_namespace_verified'] is True and common['process_memory_hash_verified'] is False,'COMMON_R2_LIVE_DISK_AND_LAUNCH_PREFLIGHT_REQUIRED')
    client = build['builds'][m['build_keys']['client']]; need(b['client']==str(Path(client['path'])/client['executable']) and sha(Path(b['client']))==client['executable_sha256'] and b['world_log']==runtime['world_log'],'EXACT_CLIENT_AND_WORLD_LOG')
    need(sha(BASE)==BASE_SHA,'FROZEN_V2_UNCHANGED')
    spec = importlib.util.spec_from_file_location('material_paired_callback_v16_candidate65',BASE); d = importlib.util.module_from_spec(spec); spec.loader.exec_module(d)
    iso = d.native.isolated; values = iso.load(run); need(values['run_id']==b['run_id'] and values['server']==b['server_id'],'OWN_CURRENT_NAMESPACE')
    original_validator = iso.load_sites_report; old_constant = d.TRAFFIC_LAYOUT_SHA256
    carry_source = ROOT/'work/s3-t3-load/current63-layout-physical-carry-staged/layout-carry-validator65.py'
    need(sha(carry_source)=='821e6bd80dd784e133b5dc80dc778f83a7a49c57f629ea8674a2475b42e11977','EXACT_PHYSICAL_CARRY_VALIDATOR_SOURCE')
    carry_spec = importlib.util.spec_from_file_location('source_physical_layout_carry65',carry_source)
    carry_module = importlib.util.module_from_spec(carry_spec); carry_spec.loader.exec_module(carry_module)
    bounded_validator = carry_module.make_validator(original_validator)
    need(m['layout_r4']['path']==str(ROOT/'work/s3-t3-load/load-sites-s3b-r4.json'),'FIXED_R4_PATH')
    raw_current = read(m['layout_r4']); current,r4sha = bounded_validator(Path(m['layout_r4']['path']),m['layout_r4']['sha256'])
    need(current==raw_current and len(current['poses'])==50 and len(current['passed_candidates'])==51 and len(current['failed_candidates'])==4 and current['candidate_count']==55,'ACTUAL_UNCHANGED_VALIDATOR_R4_50_51_4_55')
    preserved = [mr,br,b['runtime'],m['layout_r4']]
    bridge = {'mode':'immutable_R4_identity_validated_by_current_physical_carry','current_R4':m['layout_r4'],'old_R3_identity_retained':False,'source_physical_carry_sha256':'dadad1a90421d8ee7ed7d1316e3271e74071a60461b1a1d1e0da5179df3b17fc','current_derived_production_validated_sha256':'46bed1626ea5d51abe304aef775bad2590abe75e71257b96f98794e60a9d4189','fresh_editor_run':False}
    if run==SMOKE:
        need(values['run_id']=='af7112888c5d475180f010240963802a' and values['server']=='b70abf8f-b532-4226-a60b-ed3d4200edce','FIXED_SAVED_SMOKE_ONLY')
        refs = b['saved_refs']; saved_path = stand/'private/load-sites.json'; need(set(refs)=={'layout','config','population'},'ONLY_ORIGINAL3_SAVED_REFS')
        need(refs['layout']=={'path':str(saved_path),'sha256':R3} and refs['config']['path']==str(iso.config_path(run)) and refs['population']['path']==str(stand/'private/population.json'),'EXACT_STORED_R3_CONFIG_POPULATION_PATHS')
        stored = private(refs['layout']); config = private(refs['config']); pop = private(refs['population'])
        need(refs['population']['sha256']=='2335698b6e6cd89044d89b147207fdab8b9aa6ab4641742a33eb846aeab5f9e2' and values==config and pop['seeded'] is True and len(pop['accounts'])==50 and config['load_sites_sha256']==pop['load_sites_sha256']==R3 and config['load_sites_scene_sha256']==pop['load_sites_scene_sha256']==stored['author_sha_before'][SCENE],'SAVED_ORIGINAL_LAYOUT_METADATA_UNCHANGED')
        need(normalized(stored)==normalized(current) and stored['author_sha_before']==stored['author_sha_after'] and current['author_sha_before']==current['author_sha_after'],'ALL_REPORT_FIELDS_TYPES_AND_ORDER_EXACT_EXCEPT_TIMESTAMP_DERIVED_SHA')
        def saved_only(path,expected_sha256=None):
            if Path(path).absolute()==saved_path:
                need(expected_sha256==R3 and sha(saved_path)==R3 and sha(Path(m['layout_r4']['path']))==r4sha,'EXACT_SAVED_BRANCH_PIN')
                return copy.deepcopy(stored),R3
            return bounded_validator(path,expected_sha256)
        iso.load_sites_report = saved_only; d.TRAFFIC_LAYOUT_SHA256 = R3; preserved += list(refs.values())
        bridge = {'mode':'saved_R3_readonly_identity_proven_by_current_R4','stored_R3':refs['layout'],'current_R4':m['layout_r4'],'normalized_comparison_sha256':hashlib.sha256(normalized(stored).encode()).hexdigest(),'old_R3_identity_retained':True,'changed_fields_only':['unix_ms','author_sha_before[derived_scene]','author_sha_after[derived_scene]']}
    else:
        need(values['load_sites_sha256']==r4sha,'FRESH_REQUIRES_REAL_R4_POPULATION'); d.TRAFFIC_LAYOUT_SHA256 = r4sha; iso.load_sites_report = bounded_validator
    out = Path(b['output']); need(out.parent==stand/'private' and re.fullmatch('material-r4-bridge-[0-9a-f]{32}',out.name) and not out.exists() and not any(p.is_symlink() for p in (out,*out.parents)),'NEW_OWN_PHASE_OUTPUT')
    need(stat.S_IMODE(out.parent.stat().st_mode)==0o700 and out.parent.stat().st_uid==os.getuid(),'PRIVATE_PARENT700'); out.mkdir(mode=0o700)
    save(stand/'private/load-material-r4-v16-paired-common-rate2-candidate65-full600-r2-started.once.json',{'binding_sha256':a.binding_sha256,'wrapper_sha256':sha(Path(__file__)),'profile':'perimeter14-fifo-storage-v13-head-wake-wait-refresh-cleanup-parking-resource-audit-busy-retry-start-clock-workers-client1-server2-host-receipt-clock-exact-world-view-retry-lease-confirmation-first-valid-response-startup30'})
    save(out/'bridge-before.json',dict(bridge,manifest=mr,binding=br,current_source=m['current_source'],current_build=m['current_build'],external_V2_sha256=BASE_SHA,report_objects_not_mutated=True))
    count,cluster,seconds,interval,rest = {SMOKE:(5,5,240,5,False),RUNS[1]:(50,30,600,5,False),RUNS[2]:(50,30,28800,2,True)}[run]
    argv = ['--run',run,'--client',b['client'],'--world-log',b['world_log'],'--count',str(count),'--cluster',str(cluster),'--seconds',str(seconds),'--status-interval',str(interval)]+(['--rest-profile'] if rest else [])+CAPS
    previous_argv = sys.argv; result = 1
    try:
        sys.argv = [str(BASE)]+argv; result = d.main()
    finally:
        sys.argv = previous_argv; iso.load_sites_report = original_validator; d.TRAFFIC_LAYOUT_SHA256 = old_constant
        for value in preserved: need(sha(Path(value['path']))==value['sha256'],'CONFIG_LAYOUT_BINDINGS_UNCHANGED_AFTER_RUN')
        candidate(m)
        save(out/'bridge-after.json',{'driver_exit_code':result,'preserved_refs':preserved,'raw_config_population_layout_unchanged':True,'memory_adapter_restored':True,'traffic_thresholds_or_FIFOs_modified':False,'performance_or_T3_PASS':False})
    return result


if __name__=='__main__':
    try: raise SystemExit(main())
    except Exception as error:
        print(json.dumps({'status':'MATERIAL_LOAD_REFUSED','code':str(error) if type(error) is ValueError and re.fullmatch('[A-Z0-9_]{1,96}',str(error)) else type(error).__name__})); raise SystemExit(1)
