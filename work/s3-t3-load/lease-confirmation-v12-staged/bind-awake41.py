"""Создать новые явные private bindings V12 из текущих Root proofs; ничего не запускать."""
from pathlib import Path
import hashlib,json,os,sys,uuid
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;A=D/'adapters41';P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def load(p):return json.loads(p.read_text())
def save(name,v):
    p=P/name;fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
    return ref(p)
assert len(sys.argv)==5
pre,baseline,common,ready=map(Path,sys.argv[1:]);assert all(p.is_absolute() and not any(x.is_symlink() for x in (p,*p.parents)) for p in (pre,baseline,common,ready))
pv=load(pre);b=load(baseline);c=load(common);m=load(ready)
assert pre.parent==R/'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1' and baseline.parent.parent==P and common.parent==P and ready.parent==A
assert b['status']=='ALL_CORE_DATA_PRESERVED_ALL50_PARKED' and pv['authoritative_online_before_native']==0 and m['execution_ready'] is True and m['source_review_accepted'] is True
rt=Path(pv['runtime_path']);runtime=load(rt);rr=ref(rt);assert rr['sha256']==pv['runtime_sha256'] and runtime['common_pid']==c['common_pid'] and c['runtime_sha256']==rr['sha256'] and c['world_preflight']==ref(pre)
assert runtime['run']=='t3-load-meshy-r1' and runtime['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and runtime['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
for p,h in m['source_inputs'].items():assert sha(Path(p))==h
outer=Path(m['worker_experiment']['phase_driver']['path']).parent/'load-material-r4-v12-lease-common-rate2-candidate41.py';guard=Path(m['worker_experiment']['guard']['path']);phase=Path(m['worker_experiment']['phase_driver']['path']);assert sha(outer)==m['wrapper_sha256']
assert not (P/m['worker_experiment']['once_filename']).exists()
prefix='Root41-v12-lease-awake'
reserved=save('material41-v12-lease-awake-reserved.once.json',{'purpose':'ROOT_EXPLICIT_V12_AWAKE_RESERVED','runtime':rr,'baseline':ref(baseline),'no_reset_or_reseed':True})
p=load(P/'Root41-addressed-v10-awake-preliminary-binding.json')
p.update(guard_sha256=sha(guard),selected_measurement_pid=runtime['world_pid'],selected_measurement_world_log=runtime['world_log'],root_live_outer_preflight=ref(pre),current_outer_preflight=ref(pre),external_load_wrapper=ref(outer),external_load_wrapper_ready_manifest=ref(ready),current_baseline=ref(baseline),live_common_preflight=ref(common),note='Root V12 exact WorldBusy-view retry plus bounded same-lease cleanup; preliminary measurement only')
p['phase_load_runtimes']['t3-load-meshy-r1']=rr
preliminary=save(prefix+'-preliminary-binding.json',p)
material=load(P/'Root41-addressed-v10-awake-material-binding.json');material.update(runtime=rr,live_outer_preflight=ref(pre),current_baseline=ref(baseline),reserved_once_marker=reserved,world_log=runtime['world_log'],output=str(P/('material-r4-bridge-'+uuid.uuid4().hex)),live_common_preflight=ref(common))
material_ref=save(prefix+'-material-binding.json',material)
host=load(P/'Root41-addressed-v10-awake-host-template.json');host['runtime']=rr
host_ref=save(prefix+'-host-template.json',host)
thread=load(P/'Root41-addressed-v10-awake-thread-binding.json');thread.update(runtime=rr,root_preflight=ref(pre),container_id=pv['live_container_id'])
# StartedAt comes from the strongly verified preflight's actual container inspect.
import subprocess
inspection=subprocess.run(['docker','--context','desktop-linux','inspect','--format','{{.State.StartedAt}}',pv['live_container_id']],capture_output=True,text=True,timeout=10)
assert inspection.returncode==0 and len(inspection.stdout)<128 and inspection.stdout.strip();thread['container_started_at']=inspection.stdout.strip()
thread_ref=save(prefix+'-thread-binding.json',thread)
config=load(P/'Root41-addressed-v10-awake-atomic-phase-config.json');config.update(phase_source=ref(phase),outer=ref(outer),manifest=ref(ready),material_binding=material_ref,host_binding_template=host_ref,thread_binding=thread_ref)
config_ref=save(prefix+'-atomic-phase-config.json',config)
report={'purpose':'ROOT_V12_EXPLICIT_CURRENT_BINDINGS_CREATED_NO_EXECUTION','preliminary':preliminary,'phase_config':config_ref,'guard':ref(guard),'phase':ref(phase),'manifest':ref(ready),'current_baseline':ref(baseline),'live_preflight':ref(pre),'live_common':ref(common),'runtime':rr,'new_once_not_started':True}
out=save(prefix+'-bindings-created.json',report);print(json.dumps({'binding_report':out,'preliminary':preliminary,'phase_config':config_ref}))
