"""Явные новые runtime bindings55/V15 paired full600; только metadata и readonly inspect, не запуск traffic."""
from pathlib import Path
import argparse,hashlib,json,os,re,subprocess,uuid

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;A=D/'awake-v16-paired-full600-r2';G=D/'generated59-r1';P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';C=R/'work/s3-t3-integration/candidate-59-projection-snapshot'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
load=lambda p:json.loads(p.read_text())
def save(name,value):
    path=P/name;raw=(json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode();assert len(raw)<=1024*1024
    fd=os.open(path,os.O_CREAT|os.O_EXCL|os.O_WRONLY|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw)
    return ref(path)
p=argparse.ArgumentParser();p.add_argument('--preflight',type=Path,required=True);p.add_argument('--baseline',type=Path,required=True);p.add_argument('--common',type=Path,required=True);p.add_argument('--ready',type=Path,required=True);p.add_argument('--prefix',required=True);a=p.parse_args()
assert re.fullmatch('Root59-[a-z0-9-]{1,64}',a.prefix)
assert a.preflight.parent==G and a.baseline.parent.parent==P and a.common.parent==P and a.ready.parent==A
for path in [a.preflight,a.baseline,a.common,a.ready]:assert path.is_absolute() and not any(x.is_symlink() for x in [path,*path.parents])
pre,baseline,common,m=map(load,[a.preflight,a.baseline,a.common,a.ready])
assert sha(a.ready)=='492717836920869fe6490eff8010fcb2d86f3fa0e8ae89770f0c599b14e0abe3'
assert baseline['status']=='ALL_CORE_DATA_PRESERVED_ALL50_PARKED' and pre['simulated_bodies_before_native']==0 and pre['actual_survival_trace_and_synthetic_flags_off'] is True and pre['authoritative_online_before_native']==0 and pre['source587_exact'] is True and pre['server958_exact'] is True
assert m['execution_ready'] is True and m['source_review_accepted'] is True
assert m['current_source']==ref(C/'source-pins.json') and m['current_build']==ref(C/'FROZEN_BUILD_HASHES.json') and m['current_compile_witness']==ref(C/'compile-witness.json')
assert all(sha(Path(path))==value for path,value in m['source_inputs'].items())
runtime_path=Path(pre['runtime_path']);runtime=load(runtime_path);runtime_ref=ref(runtime_path)
assert runtime_ref['sha256']==pre['runtime_sha256']==common['runtime_sha256'] and common['world_preflight']==ref(a.preflight) and runtime['common_pid']==common['common_pid']
assert runtime_path.parent==P.parent and runtime['run']=='t3-load-meshy-r1' and runtime['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and runtime['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
w=m['worker_experiment'];guard=Path(w['guard']['path']);phase=Path(w['phase_driver']['path']);outer=A/'load-material-r4-v16-paired-common-rate2-candidate59-full600-r2.py'
assert sha(outer)==m['wrapper_sha256'] and ref(phase)==w['phase_driver'] and ref(guard)==w['guard'] and not (P/w['once_filename']).exists()
assert pre['reader_source_sha256']==w['preflight']['sha256'] and common['reader_source_sha256']==m['common_r2']['live_common_reader']['sha256']
build=load(C/'FROZEN_BUILD_HASHES.json');client=build['builds']['Mac59'];server=build['builds']['LinuxARM64r44'];client_path=str(Path(client['path'])/client['executable'])
assert sha(Path(client_path))==client['executable_sha256'] and pre['server_game_assembly_sha256']==server['game_assembly_sha256'] and pre['build_manifest_sha256']==m['current_build']['sha256'] and pre['source_manifest_sha256']==m['current_source']['sha256']
# Только actual StartedAt текущего strongly verified container, не nominal promise.
inspection=subprocess.run(['docker','--context','desktop-linux','inspect','--format','{{.State.StartedAt}}',pre['live_container_id']],capture_output=True,text=True,timeout=10)
assert inspection.returncode==0 and 0<len(inspection.stdout.strip())<128
reserved=save(a.prefix+'-reserved.once.json',{'purpose':'ROOT_EXPLICIT_V15_CURRENT59_AWAKE_RESERVED','runtime':runtime_ref,'baseline':ref(a.baseline),'no_reset_or_reseed':True})
b=load(P/'Root41-addressed-v10-awake-preliminary-binding.json')
b.update(guard_sha256=sha(guard),source_manifest=m['current_source'],client_manifest=m['current_build'],server_manifest=m['current_build'],compile_witness=m['current_compile_witness'],client_build_key='Mac59',server_build_key='LinuxARM64r44',expected_counts=m['expected_counts'],game_assembly_sha256=server['game_assembly_sha256'],selected_measurement_pid=runtime['world_pid'],selected_measurement_world_log=runtime['world_log'],root_live_outer_preflight=ref(a.preflight),current_outer_preflight=ref(a.preflight),external_load_wrapper=ref(outer),external_load_wrapper_ready_manifest=ref(a.ready),current_baseline=ref(a.baseline),live_common_preflight=ref(a.common),note='Root current59 paired callback realtime sampler; accepted startup30 plusV14R5terminal cleanup; original600full50 pairedREAL sampler required, NOT actual capacity; preliminary only, notT3 acceptance')
b['phase_load_runtimes']['t3-load-meshy-r1']=runtime_ref
preliminary=save(a.prefix+'-preliminary-binding.json',b)
material=load(P/'Root41-addressed-v10-awake-material-binding.json')
material.update(runtime=runtime_ref,live_outer_preflight=ref(a.preflight),current_baseline=ref(a.baseline),reserved_once_marker=reserved,client=client_path,world_log=runtime['world_log'],output=str(P/('material-r4-bridge-'+uuid.uuid4().hex)),live_common_preflight=ref(a.common))
material_ref=save(a.prefix+'-material-binding.json',material)
host=load(P/'Root41-addressed-v10-awake-host-template.json')
host.update(purpose=w['host_binding_purpose'],collector_sha256=w['host_collector']['sha256'],canonical_source=m['current_source'],canonical_build=m['current_build'],runtime=runtime_ref,docker_observer_binding=None)
host_ref=save(a.prefix+'-host-template.json',host)
thread=load(P/'Root41-addressed-v10-awake-thread-binding.json')
thread.update(purpose=w['thread_binding_purpose'],runtime=runtime_ref,root_preflight=ref(a.preflight),root_preflight_reader=w['preflight'],container_id=pre['live_container_id'],container_started_at=inspection.stdout.strip())
thread_ref=save(a.prefix+'-thread-binding.json',thread)
config=load(P/'Root41-addressed-v10-awake-atomic-phase-config.json')
config.update(phase_source=ref(phase),outer=ref(outer),manifest=ref(a.ready),material_binding=material_ref,docker_source=w['docker_observer'],host_source=w['host_collector'],host_binding_template=host_ref,host_binding_purpose=w['host_binding_purpose'],game_assembly_sha256=server['game_assembly_sha256'],thread_source=w['thread_observer'],thread_binding=thread_ref)
assert config['seconds']==host['seconds']==thread['seconds']==1320 and config['purpose']=='ROOT_ONE_AWAKE50_ATOMIC_RESOURCES_V1'
config_ref=save(a.prefix+'-atomic-phase-config.json',config)
report={'purpose':'ROOT_V15_CURRENT59_EXPLICIT_BINDINGS_NO_EXECUTION','preliminary':preliminary,'phase_config':config_ref,'guard':ref(guard),'phase':ref(phase),'manifest':ref(a.ready),'current_baseline':ref(a.baseline),'live_preflight':ref(a.preflight),'live_common':ref(a.common),'runtime':runtime_ref,'new_once_not_started':True,'binder':ref(Path(__file__).resolve())}
out=save(a.prefix+'-bindings-created.json',report)
print(json.dumps({'binding_report':out,'preliminary':preliminary,'phase_config':config_ref}))
