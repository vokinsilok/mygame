"""Source-only перенос принятых awake adapters41 на coherent56/V15 full600; без runtime/SQL/traffic."""
from pathlib import Path
import ast,hashlib,json,re,sys

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;G=D/'generated63-r2';A=D/'awake-v16-paired-full600-r3'
C41=R/'work/s3-t3-integration/candidate-41-diagnostic-approach';C55=R/'work/s3-t3-integration/candidate-63-final-visual-budget/runtime-recovery-20261121'
V12=R/'work/s3-t3-load/lease-confirmation-v12-staged/adapters41';OLDG=R/'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1'
V13=R/'work/s3-t3-load/native-first-response30-staged'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
binding_path=D/'frozen-candidate-binding.json';binding=json.loads(binding_path.read_text())
assert binding['purpose']=='ROOT63_SOURCE_ONLY_BINDING_REVIEWED_CANDIDATE' and binding['independent_source_review_accepted'] is True
assert sha(C55/'source-pins.json')==binding['source_sha256'] and sha(C55/'FROZEN_BUILD_HASHES.json')==binding['freeze_sha256']
assert sha(C55/'compile-witness.json')==binding['witness_sha256'] and sha(C55/'applied.json')==binding['applied_sha256']
assert json.loads((C55/'applied.json').read_text())['independent_source_review_accepted'] is True
assert sha(V13/'load-clients-first-response30-v13.py')=='13c7d65c95fdc2111ae0f7edbcf164121ce1c1c2e7aeb1f17abcf3f4e5334876'
A.mkdir(exist_ok=True)
s41=json.loads((C41/'source-pins.json').read_text());s48=json.loads((C55/'source-pins.json').read_text())
base62_path=R/'work/s3-t3-integration/candidate-62-ui-boot-status-r2/source-pins.json'
assert sha(base62_path)=='0b4bedc02a07dee545707b1aca83944f0dfe3204c3c4750836c5dfc19ceae925'
base62=json.loads(base62_path.read_text());promotion_delta=json.loads((C55/'source-delta.json').read_text())
assert set(s41)<=set(base62)<=set(s48) and len(s48)==binding['source_files'] and all(sha(R/p)==h for p,h in s48.items())
assert set(s48)-set(base62)==set(promotion_delta['added_paths'])
assert {p for p in base62 if base62[p]!=s48[p]}==set(promotion_delta['modified_existing'])
added={p:s48[p] for p in s48 if p not in s41}
delta={p:{'old':s41[p],'new':s48[p]} for p in s41 if s41[p]!=s48[p]};assert len(delta)==binding['source41_changed_existing']
assert set(added)==set(binding['source41_added_paths'])
f41=json.loads((C41/'FROZEN_BUILD_HASHES.json').read_text());f46=json.loads((C55/'FROZEN_BUILD_HASHES.json').read_text())
ga41=f41['builds']['LinuxARM64r26']['game_assembly_sha256'];ga46=f46['builds']['LinuxARM64r48']['game_assembly_sha256']
assert f46['builds']['LinuxARM64r48']['full_file_count']==31 and f46['builds']['Mac63']['full_file_count']==311
changes=[]
versions=[("'source_files': 587","'source_files': "+str(len(s48))),('len(sources) == 587','len(sources) == '+str(len(s48))),("compiled['source_files'] == 587","compiled['source_files'] == "+str(len(s48))),('source587_exact','source'+str(len(s48))+'_exact'),('candidate-41-diagnostic-approach','candidate-63-final-visual-budget/runtime-recovery-20261121'),('candidate41','candidate63'),('canonical41','canonical63'),('Mac41','Mac63'),('LinuxARM64r26','LinuxARM64r48'),('SOURCE41','SOURCE63'),('BUILD41','BUILD63'),('GA40','GA63'),('server956_exact','server31_exact')]
versions += [(sha(C41/n),sha(C55/n)) for n in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
versions += [(ga41,ga46)]+[(x['old'],x['new']) for x in delta.values()]
versions += [(sha(OLDG/'Root-preflight-current41-workers2-live-pid.py'),sha(G/'Root-preflight-current63-workers2-live-pid-v2.py'))]
def literal(text,replacements):
    mapping={}
    for old,new in replacements:
        assert old not in mapping or mapping[old]==new
        mapping[old]=new
    used_keys=set()
    pattern=re.compile('|'.join(re.escape(x) for x in sorted(mapping,key=len,reverse=True)))
    def replace(match):
        old=match.group();used_keys.add(old);return mapping[old]
    out=pattern.sub(replace,text);used=[[old,new] for old,new in mapping.items() if old in used_keys]
    inverse={new:old for old,new in used};assert len(inverse)==len(used)
    reverse_pattern=re.compile('|'.join(re.escape(x) for x in sorted(inverse,key=len,reverse=True)))
    back=reverse_pattern.sub(lambda match:inverse[match.group()],out)
    assert back==text
    return out,used
def clone(old,new,replacements):
    before=old.read_text();after,used=literal(before,replacements);ast.parse(after)
    reused=new.exists()
    if reused:assert new.read_text()==after,'EXISTING_SOURCE_BYTES_DIFFER'
    else:
        with new.open('x') as f:f.write(after)
    changes.append({'old':ref(old),'new':ref(new),'literal_replacements':used,'literal_mode':'simultaneous longest match forward and reverse','inverse_exact':True,'reused_identical_source_after_prepare_refusal':reused})
    return new
resource_names=['dockerstats-observer-candidate41.py','Root-bound-host-resource-candidate41-v2-interrupt.py','observe-thread-cpu-candidate41.py']
resources=[clone(OLDG/n,G/n.replace('candidate41','candidate63').replace('observe-thread-cpu-candidate63.py','observe-thread-cpu-candidate63-v2.py'),versions) for n in resource_names]
driver=R/'work/s3-t3-load/terminal-error-retention-v16-staged/load-clients-terminal-error-v16.py';assert sha(driver)=='d2e80afc7bf1b82de5885df88ab33dabaf856c404b9cb474ccf0ce469e34b8c6';old_driver=R/'work/s3-t3-load/lease-confirmation-v12-staged/load-clients-lease-confirmation-v12.py'
profile=json.loads((V13/'driver-v13-manifest.json').read_text())['literal_replacements'][1]
oldstem='load-material-r4-v12-lease-common-rate2-candidate41';newstem='load-material-r4-v16-paired-common-rate2-candidate63-full600-r3'
outer=clone(V12/(oldstem+'.py'),A/(newstem+'.py'),[(str(old_driver.relative_to(R)),str(driver.relative_to(R))),(sha(old_driver),sha(driver)),(oldstem,newstem),('material_lease_confirmation_v12_candidate41','material_paired_callback_v16_candidate63'),profile,*versions])
old_phase=V12/'run_atomic_awake_phase_candidate41_v12.py';phase=A/'run_atomic_awake_phase_candidate63_v16_full600.py'
phase=clone(old_phase,phase,[(str(V12.relative_to(R)),str(A.relative_to(R))),(str(OLDG.relative_to(R)),str(G.relative_to(R))),(oldstem,newstem),(old_phase.name,phase.name),(sha(V12/(oldstem+'.py')),sha(outer)),(resource_names[2],resources[2].name),*[(sha(OLDG/n),sha(p)) for n,p in zip(resource_names,resources)],*versions])
newinputs=[*[R/p for p in added],D/'frozen-candidate-binding.json',R/'work/s3-t3-load/soak-command-budget-v17-staged/manifest-source-only.json',R/'work/s3-t3-load/soak-command-budget-v17-staged/offline-summary-r1.json',*resources,G/'Root-preflight-current63-workers2-live-pid-v2.py',G/'Root-live-common-rate2-candidate63-proof-v5.py',driver,V13/'bind-startup30.py',V13/'driver-v13-manifest.json',V13/'manifest.json',R/'work/s3-t3-load/terminal-control-v14-staged/source-ready-r5.json',outer,phase,C55/'source-pins.json',C55/'FROZEN_BUILD_HASHES.json',C55/'compile-witness.json',C55/'compiled-timing-member-proof.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/manifest-source-only.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/offline-cases-r1.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/check-offline.py',R/'work/s3-t3-load/view-survival-throttle58-staged/manifest-source-only.json',R/'work/s3-t3-load/view-survival-throttle58-staged/runtime-fix-accepted.json',R/'work/s3-t3-load/projection-snapshot59-staged/manifest-source-only.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/manifest-source-only.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/offline-cases-r1.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/check-offline.py',R/'work/s3-t3-load/owned-settings60-staged/manifest-source-only.json',R/'work/s3-t3-load/owned-settings60-staged/checks/summary.json',R/'work/s3-t3-load/owned-settings60-staged/checks/equivalence-and-benchmark-r1.json',R/'work/s3-t3-load/owned-settings60-staged/checks/Program.cs']
def update_active(mapping,relative):
    result=dict(mapping);updated={}
    for key,old in mapping.items():
        p=R/key if relative else Path(key);local=str(p.relative_to(R))
        if sha(p)==old:continue
        assert local in delta and old==s41[local] and sha(p)==s48[local],('UNEXPECTED_HISTORICAL_INPUT_DRIFT',local)
        result[key]=s48[local];updated[key]={'old':old,'new':s48[local]}
    for p in newinputs:result[str(p.relative_to(R)) if relative else str(p)]=sha(p)
    return result,updated
oldguard=V12/'guard-preliminary-v12-lease-candidate41.py';text=oldguard.read_text();node=next(x for x in ast.parse(text).body if isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='PINS' for t in x.targets));oldpins=ast.literal_eval(node.value);lines=text.splitlines(keepends=True);original_line=''.join(lines[node.lineno-1:node.end_lineno]);placeholder='PINS = __ROOT_CURRENT63_EXPLICIT_INPUT_PINS__\n';core=''.join(lines[:node.lineno-1])+placeholder+''.join(lines[node.end_lineno:])
pins,changed_active=update_active(oldpins,True)
core,used=literal(core,[*versions,("'server_full_bundle_files': 956","'server_full_bundle_files': 31"),("len(server['files']) == 956","len(server['files']) == 31")])
guard=A/'guard-preliminary-v16-paired-candidate63-full600.py';guardtext=core.replace(placeholder,'PINS = '+repr(pins)+'\n');ast.parse(guardtext)
assert guardtext.count("server['full_file_count'] == len(server['files']) == 31")==1
with guard.open('x') as f:f.write(guardtext)
# Восстановить прежний body и прежнюю pins line независимо от нового набора metadata.
newnode=next(x for x in ast.parse(guardtext).body if isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='PINS' for t in x.targets));ls=guardtext.splitlines(keepends=True);back=''.join(ls[:newnode.lineno-1])+placeholder+''.join(ls[newnode.end_lineno:])
inverse={new:old for old,new in used};reverse_pattern=re.compile('|'.join(re.escape(x) for x in sorted(inverse,key=len,reverse=True)));back=reverse_pattern.sub(lambda match:inverse[match.group()],back)
assert back.replace(placeholder,original_line)==text
newinputs.append(guard)
donor=V12/'Root-manifest-candidate41-v12-lease-ready-r1.json';m=json.loads(donor.read_text());inputs,updated_source_inputs=update_active(m['source_inputs'],False)
m.update(state='CURRENT63_V16_PAIRED_FULL600_SOURCE_ONLY_REVIEW_PENDING',execution_ready=False,source_review_accepted=False,wrapper_sha256=sha(outer),current_source=ref(C55/'source-pins.json'),current_build=ref(C55/'FROZEN_BUILD_HASHES.json'),current_compile_witness=ref(C55/'compile-witness.json'),source_inputs=inputs,traffic_profile=profile[1])
m['expected_counts']['source_files']=len(s48);m['source41_changed_existing']=len(delta);m['source41_added_paths']=added
m['original_full_gate_seconds']=600;m['original_full_gate_seconds_not_executed']=600;m['expected_counts']['server_full_bundle_files']=31;m['build_keys'].update(client='Mac63',server='LinuxARM64r48')
w=m['worker_experiment'];w.update(driver=ref(driver),preflight=ref(G/'Root-preflight-current63-workers2-live-pid-v2.py'),guard=ref(guard),phase_driver=ref(phase),once_filename=newstem+'-started.once.json',docker_observer=ref(resources[0]),host_collector=ref(resources[1]),thread_observer=ref(resources[2]),host_binding_purpose='devgame-s3-canonical63-host-resource-v1',thread_binding_purpose='devgame-s3-thread-cpu-observer-binding-candidate63-v1',actual_execution=False,actual_worker_counts_verified=False,actual_improvement_proved=False,actual50_pass=False)
for k in ['root_runtime','root_pid','root_live_preflight','root_current_baseline','root_reserved_once','root_phase_config']:w[k]=None
m['common_r2']['live_common_reader']=ref(G/'Root-live-common-rate2-candidate63-proof-v5.py')
m['historical_adapters41_template']=ref(donor);m['current63_artifact_verification']=ref(C55/'compiled-timing-member-proof.json');m['V13_startup_only']=ref(V13/'driver-v13-manifest.json');m['V14_terminal_cleanup']=ref(R/'work/s3-t3-load/terminal-control-v14-staged/source-ready-r5.json');m['source_review_scope']='Current63 approved art/UI, saved item replay61 and owned60 settings, future8h QA parser only; actual full600 still original V16,50/30/14roles,27Hz,p99frame500,25TTL,FIFO,cadences unchanged. No actual capacity8h or visual acceptance claimed.'
template=A/'Root-manifest-candidate63-v16-paired-full600-template.json'
with template.open('x') as f:json.dump(m,f,ensure_ascii=False,indent=2);f.write('\n')
assert all(sha(R/p)==v for p,v in pins.items()) and all(sha(Path(p))==v for p,v in inputs.items())
report={'purpose':'CURRENT63_V16_PAIRED_FULL600_SOURCE_ONLY_FORWARD','status':'REVIEW_PENDING_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'guard':{'old':ref(oldguard),'new':ref(guard),'body_literal_replacements':used,'body_inverse_exact_excluding_explicit_pins_line':True,'old_pin_count':len(oldpins),'new_pin_count':len(pins),'changed_only_live_active_pins':changed_active,'new_pins':{str(p.relative_to(R)):sha(p) for p in newinputs if p!=guard}},'template':ref(template),'historical_donor':ref(donor),'changed_only_live_active_source_inputs':updated_source_inputs,'source_input_count':len(inputs),'canonical41_to63_source_deltas':delta,'canonical41_added_paths':added,'whole_flat_source_count':len(s48),'full600_original_gate_source_only_not_executed':True,'same_percommandTTL_FIFO_sampling_physics_caps_and_no_saved_data_changes':True,'source_current_and_all_input_pins_exact':True,'bindings_runtime_SQL_build_tests_or_native_executed':False}
with (A/'manifest.json').open('x') as f:json.dump(report,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'packet':ref(A/'manifest.json'),'outer':ref(outer),'phase':ref(phase),'guard':ref(guard),'template':ref(template),'counts':[len(pins),len(inputs)]}))
