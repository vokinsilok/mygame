"""Source-only перенос принятых awake adapters41 на coherent56/V15 full600; без runtime/SQL/traffic."""
from pathlib import Path
import ast,hashlib,json,re,sys

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;G=D/'generated65-r1';A=D/'awake-v16-paired-full600-r2'
C41=R/'work/s3-t3-integration/candidate-41-diagnostic-approach';C55=R/'work/s3-t3-integration/candidate-65-ui-focus-reflow'
V12=R/'work/s3-t3-load/lease-confirmation-v12-staged/adapters41';OLDG=R/'work/s3-t3-load/candidate41-load-adapters-staged/generated41-r1'
V13=R/'work/s3-t3-load/native-first-response30-staged'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
binding_path=D/'frozen-candidate-binding.json';binding=json.loads(binding_path.read_text())
assert binding['purpose']=='ROOT65_SOURCE_ONLY_BINDING_REVIEWED_CANDIDATE' and binding['independent_source_review_accepted'] is True
assert sha(C55/'source-pins.json')==binding['source_sha256'] and sha(C55/'FROZEN_BUILD_HASHES.json')==binding['freeze_sha256']
assert sha(C55/'compile-witness.json')==binding['witness_sha256'] and sha(C55/'applied.json')==binding['applied_sha256']
assert json.loads((C55/'applied.json').read_text())['independent_source_review_accepted'] is True
assert sha(V13/'load-clients-first-response30-v13.py')=='13c7d65c95fdc2111ae0f7edbcf164121ce1c1c2e7aeb1f17abcf3f4e5334876'
A.mkdir(exist_ok=True)
s41=json.loads((C41/'source-pins.json').read_text());s48=json.loads((C55/'source-pins.json').read_text())
base62_path=R/'work/s3-t3-integration/candidate-64-ui-text-bounds/source-pins.json'
assert sha(base62_path)=='1a42b879f5e72a186fb3c0494cfa62b7dd313ef0460237b55e9e004591e660f1'
base62=json.loads(base62_path.read_text());promotion_delta=json.loads((C55/'source-delta.json').read_text())
assert set(s41)<=set(base62)<=set(s48) and len(s48)==binding['source_files'] and all(sha(R/p)==h for p,h in s48.items())
assert set(s48)-set(base62)==set(promotion_delta['added_paths'])
assert {p for p in base62 if base62[p]!=s48[p]}==set(promotion_delta['modified_existing'])
added={p:s48[p] for p in s48 if p not in s41}
delta={p:{'old':s41[p],'new':s48[p]} for p in s41 if s41[p]!=s48[p]};assert len(delta)==binding['source41_changed_existing']
assert set(added)==set(binding['source41_added_paths'])
f41=json.loads((C41/'FROZEN_BUILD_HASHES.json').read_text());f46=json.loads((C55/'FROZEN_BUILD_HASHES.json').read_text())
ga41=f41['builds']['LinuxARM64r26']['game_assembly_sha256'];ga46=f46['builds']['LinuxARM64r50']['game_assembly_sha256']
assert f46['builds']['LinuxARM64r50']['full_file_count']==31 and f46['builds']['Mac65']['full_file_count']==311
changes=[]
versions=[("'source_files': 587","'source_files': "+str(len(s48))),('len(sources) == 587','len(sources) == '+str(len(s48))),("compiled['source_files'] == 587","compiled['source_files'] == "+str(len(s48))),('source587_exact','source'+str(len(s48))+'_exact'),('candidate-41-diagnostic-approach','candidate-65-ui-focus-reflow'),('candidate41','candidate65'),('canonical41','canonical65'),('Mac41','Mac65'),('LinuxARM64r26','LinuxARM64r50'),('SOURCE41','SOURCE63'),('BUILD41','BUILD63'),('GA40','GA63'),('server956_exact','server31_exact')]
versions += [('len(source)==587','len(source)=='+str(len(s48))), ("witness['source_files']==587","witness['source_files']=="+str(len(s48))), ("len(read(b['canonical_source']))==587","len(read(b['canonical_source']))=="+str(len(s48))), ('CURRENT_SOURCE587','CURRENT_SOURCE'+str(len(s48))), ('CANONICAL_SOURCE587','CANONICAL_SOURCE'+str(len(s48)))]
versions += [(sha(C41/n),sha(C55/n)) for n in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
versions += [(ga41,ga46)]+[(x['old'],x['new']) for x in delta.values()]
versions += [(sha(OLDG/'Root-preflight-current41-workers2-live-pid.py'),sha(G/'Root-preflight-current65-workers2-live-pid-v2.py'))]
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
versions += [("    need(layout['scene'] == scene and layout['runtime_verified'] is False\n         and layout['author_sha_before'] == layout['author_sha_after'] == current\n         and sources['apps/unity/DevGame/' + scene] == current[scene], 'CURRENT_S3B_EDITOR_LAYOUT_REQUIRED')","    carry = read_ref({'path':str(ROOT / 'work/s3-t3-load/current63-layout-physical-carry-staged/carry.json'),'sha256':'dadad1a90421d8ee7ed7d1316e3271e74071a60461b1a1d1e0da5179df3b17fc'})\n    need(carry['status'] == 'SOURCE_PHYSICAL_EQUIVALENCE_LAYOUT_CARRY_NOT_NEW_EDITOR_RUN'\n         and carry['layout'] == {'path':str(ROOT / 'work/s3-t3-load/load-sites-s3b-r4.json'),'sha256':'674c4bd6b3919e27e9314c17e84c5f21f5bb1bd3e4a1ea021d694da18f9230d9'}\n         and layout['scene'] == scene and layout['runtime_verified'] is False\n         and layout['author_sha_before'] == layout['author_sha_after'] == carry['base_scene_hashes']\n         and carry['current_scene_hashes'] == current\n         and carry['current_scene'] == {'path':str(ROOT / 'apps/unity/DevGame' / scene),'sha256':current[scene]}\n         and sources['apps/unity/DevGame/' + scene] == current[scene], 'CURRENT_S3B_REVIEWED_PHYSICAL_LAYOUT_CARRY_REQUIRED')\n    for carry_key in ('base_scene','tree_scene','current_scene','physical_before','physical_after','renderer_only_audit'):\n        carry_ref = carry[carry_key]\n        need(digest(Path(carry_ref['path'])) == carry_ref['sha256'], 'EXACT_PHYSICAL_CARRY_INPUT')\n    carry_audit = read_ref(carry['renderer_only_audit'])\n    need(carry['physical_maps_byteexact'] is True and carry['physical_map_lines'] == 1700\n         and carry['physical_before']['sha256'] == carry['physical_after']['sha256']\n         and carry['retained_old_docs'] == carry_audit['existing_scene_docs_retained'] == 3078\n         and carry_audit['deleted_docs'] == [] and carry_audit['one_existing_changed_doc_type'] == 1001\n         and carry_audit['added_overrides39_all_mEnabled0'] is True and carry_audit['all_original_overrides_exact'] is True\n         and set(carry_audit['new_docs_types']) == {'1','4','23','33','205'}\n         and set(carry_audit['verified_disabled_source_component_types']) == {'23','205'}\n         and carry_audit['physics_before_after_byteexact'] is True\n         and carry['single_sky_reference_reverse_recovers_tree_scene'] is True\n         and carry['fresh_editor_layout_or_runtime_capacity_claimed'] is False, 'RENDER_ONLY_PHYSICS_EQUIVALENCE_REQUIRED')")]
versions += [("    original_validator = iso.load_sites_report; old_constant = d.TRAFFIC_LAYOUT_SHA256\n    need(m['layout_r4']['path']==str(ROOT/'work/s3-t3-load/load-sites-s3b-r4.json'),'FIXED_R4_PATH')\n    raw_current = read(m['layout_r4']); current,r4sha = original_validator(Path(m['layout_r4']['path']),m['layout_r4']['sha256'])", "    original_validator = iso.load_sites_report; old_constant = d.TRAFFIC_LAYOUT_SHA256\n    carry_source = ROOT/'work/s3-t3-load/current63-layout-physical-carry-staged/layout-carry-validator65.py'\n    need(sha(carry_source)=='821e6bd80dd784e133b5dc80dc778f83a7a49c57f629ea8674a2475b42e11977','EXACT_PHYSICAL_CARRY_VALIDATOR_SOURCE')\n    carry_spec = importlib.util.spec_from_file_location('source_physical_layout_carry65',carry_source)\n    carry_module = importlib.util.module_from_spec(carry_spec); carry_spec.loader.exec_module(carry_module)\n    bounded_validator = carry_module.make_validator(original_validator)\n    need(m['layout_r4']['path']==str(ROOT/'work/s3-t3-load/load-sites-s3b-r4.json'),'FIXED_R4_PATH')\n    raw_current = read(m['layout_r4']); current,r4sha = bounded_validator(Path(m['layout_r4']['path']),m['layout_r4']['sha256'])"), ('return original_validator(path,expected_sha256)', 'return bounded_validator(path,expected_sha256)'), ("need(values['load_sites_sha256']==r4sha,'FRESH_REQUIRES_REAL_R4_POPULATION'); d.TRAFFIC_LAYOUT_SHA256 = r4sha", "need(values['load_sites_sha256']==r4sha,'FRESH_REQUIRES_REAL_R4_POPULATION'); d.TRAFFIC_LAYOUT_SHA256 = r4sha; iso.load_sites_report = bounded_validator"), ("bridge = {'mode':'fresh_R4_unmodified_validator','current_R4':m['layout_r4'],'old_R3_identity_retained':False}", "bridge = {'mode':'immutable_R4_identity_validated_by_current_physical_carry','current_R4':m['layout_r4'],'old_R3_identity_retained':False,'source_physical_carry_sha256':'dadad1a90421d8ee7ed7d1316e3271e74071a60461b1a1d1e0da5179df3b17fc','current_derived_production_validated_sha256':'46bed1626ea5d51abe304aef775bad2590abe75e71257b96f98794e60a9d4189','fresh_editor_run':False}")]
resource_names=['dockerstats-observer-candidate41.py','Root-bound-host-resource-candidate41-v2-interrupt.py','observe-thread-cpu-candidate41.py']
resources=[clone(OLDG/n,G/n.replace('candidate41','candidate65').replace('observe-thread-cpu-candidate65.py','observe-thread-cpu-candidate65-v2.py'),versions) for n in resource_names]
driver=R/'work/s3-t3-load/terminal-error-retention-v16-staged/load-clients-terminal-error-v16.py';assert sha(driver)=='d2e80afc7bf1b82de5885df88ab33dabaf856c404b9cb474ccf0ce469e34b8c6';old_driver=R/'work/s3-t3-load/lease-confirmation-v12-staged/load-clients-lease-confirmation-v12.py'
profile=json.loads((V13/'driver-v13-manifest.json').read_text())['literal_replacements'][1]
oldstem='load-material-r4-v12-lease-common-rate2-candidate41';newstem='load-material-r4-v16-paired-common-rate2-candidate65-full600-r2'
outer=clone(V12/(oldstem+'.py'),A/(newstem+'.py'),[(str(old_driver.relative_to(R)),str(driver.relative_to(R))),(sha(old_driver),sha(driver)),(oldstem,newstem),('material_lease_confirmation_v12_candidate41','material_paired_callback_v16_candidate65'),profile,*versions])
old_phase=V12/'run_atomic_awake_phase_candidate41_v12.py';phase=A/'run_atomic_awake_phase_candidate65_v16_full600.py'
phase=clone(old_phase,phase,[(str(V12.relative_to(R)),str(A.relative_to(R))),(str(OLDG.relative_to(R)),str(G.relative_to(R))),(oldstem,newstem),(old_phase.name,phase.name),(sha(V12/(oldstem+'.py')),sha(outer)),(resource_names[2],resources[2].name),*[(sha(OLDG/n),sha(p)) for n,p in zip(resource_names,resources)],*versions])
physical_carry_inputs=[Path(p) for p in ['/Users/vokinsilok/DevGame/work/s3-t3-load/current63-layout-physical-carry-staged/carry.json', '/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity', '/Users/vokinsilok/DevGame/work/meshy-integration/PreviewProject/Assets/DevGame/S3/Scenes/RootTreeReplacement63.unity', '/Users/vokinsilok/DevGame/apps/unity/DevGame/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity', '/Users/vokinsilok/DevGame/work/s3-tree-root-replacement-20261112/source-structural-audit.json', '/Users/vokinsilok/DevGame/work/s3-tree-root-replacement-20261112/physical-before.json', '/Users/vokinsilok/DevGame/work/s3-tree-root-replacement-20261112/physical-after.json']]
newinputs=[*[Path(p) for p in ['/Users/vokinsilok/DevGame/work/s3-t3-load/current63-layout-physical-carry-staged/layout-carry-validator65.py', '/Users/vokinsilok/DevGame/work/s3-t3-load/current63-layout-physical-carry-staged/validated-current-report65.json', '/Users/vokinsilok/DevGame/work/s3-t3-load/current63-layout-physical-carry-staged/check-layout-carry65.py', '/Users/vokinsilok/DevGame/work/s3-t3-load/current63-layout-physical-carry-staged/offline-cases65-r1.json']],*physical_carry_inputs,*[R/p for p in added],D/'frozen-candidate-binding.json',R/'work/s3-t3-load/soak-command-budget-v17-staged/manifest-source-only.json',R/'work/s3-t3-load/soak-command-budget-v17-staged/offline-summary-r1.json',*resources,G/'Root-preflight-current65-workers2-live-pid-v2.py',G/'Root-live-common-rate2-candidate65-proof-v5.py',driver,V13/'bind-startup30.py',V13/'driver-v13-manifest.json',V13/'manifest.json',R/'work/s3-t3-load/terminal-control-v14-staged/source-ready-r5.json',outer,phase,C55/'source-pins.json',C55/'FROZEN_BUILD_HASHES.json',C55/'compile-witness.json',C55/'compiled-timing-member-proof.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/manifest-source-only.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/offline-cases-r1.json',R/'work/s3-t3-load/paired-callback-rate-v15-staged/check-offline.py',R/'work/s3-t3-load/view-survival-throttle58-staged/manifest-source-only.json',R/'work/s3-t3-load/view-survival-throttle58-staged/runtime-fix-accepted.json',R/'work/s3-t3-load/projection-snapshot59-staged/manifest-source-only.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/manifest-source-only.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/offline-cases-r1.json',R/'work/s3-t3-load/terminal-error-retention-v16-staged/check-offline.py',R/'work/s3-t3-load/owned-settings60-staged/manifest-source-only.json',R/'work/s3-t3-load/owned-settings60-staged/checks/summary.json',R/'work/s3-t3-load/owned-settings60-staged/checks/equivalence-and-benchmark-r1.json',R/'work/s3-t3-load/owned-settings60-staged/checks/Program.cs']
def update_active(mapping,relative):
    result=dict(mapping);updated={}
    for key,old in mapping.items():
        p=R/key if relative else Path(key);local=str(p.relative_to(R))
        if sha(p)==old:continue
        assert local in delta and old==s41[local] and sha(p)==s48[local],('UNEXPECTED_HISTORICAL_INPUT_DRIFT',local)
        result[key]=s48[local];updated[key]={'old':old,'new':s48[local]}
    for p in newinputs:result[str(p.relative_to(R)) if relative else str(p)]=sha(p)
    return result,updated
oldguard=V12/'guard-preliminary-v12-lease-candidate41.py';text=oldguard.read_text();node=next(x for x in ast.parse(text).body if isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='PINS' for t in x.targets));oldpins=ast.literal_eval(node.value);lines=text.splitlines(keepends=True);original_line=''.join(lines[node.lineno-1:node.end_lineno]);placeholder='PINS = __ROOT_CURRENT65_EXPLICIT_INPUT_PINS__\n';core=''.join(lines[:node.lineno-1])+placeholder+''.join(lines[node.end_lineno:])
pins,changed_active=update_active(oldpins,True)
core,used=literal(core,[*versions,("'server_full_bundle_files': 956","'server_full_bundle_files': 31"),("len(server['files']) == 956","len(server['files']) == 31")])
guard=A/'guard-preliminary-v16-paired-candidate65-full600.py';guardtext=core.replace(placeholder,'PINS = '+repr(pins)+'\n');ast.parse(guardtext)
assert guardtext.count("server['full_file_count'] == len(server['files']) == 31")==1
with guard.open('x') as f:f.write(guardtext)
# Восстановить прежний body и прежнюю pins line независимо от нового набора metadata.
newnode=next(x for x in ast.parse(guardtext).body if isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='PINS' for t in x.targets));ls=guardtext.splitlines(keepends=True);back=''.join(ls[:newnode.lineno-1])+placeholder+''.join(ls[newnode.end_lineno:])
inverse={new:old for old,new in used};reverse_pattern=re.compile('|'.join(re.escape(x) for x in sorted(inverse,key=len,reverse=True)));back=reverse_pattern.sub(lambda match:inverse[match.group()],back)
assert back.replace(placeholder,original_line)==text
newinputs.append(guard)
donor=V12/'Root-manifest-candidate41-v12-lease-ready-r1.json';m=json.loads(donor.read_text());inputs,updated_source_inputs=update_active(m['source_inputs'],False)
m.update(state='CURRENT65_V16_PAIRED_FULL600_SOURCE_ONLY_REVIEW_PENDING',execution_ready=False,source_review_accepted=False,wrapper_sha256=sha(outer),current_source=ref(C55/'source-pins.json'),current_build=ref(C55/'FROZEN_BUILD_HASHES.json'),current_compile_witness=ref(C55/'compile-witness.json'),source_inputs=inputs,traffic_profile=profile[1])
m['expected_counts']['source_files']=len(s48);m['source41_changed_existing']=len(delta);m['source41_added_paths']=added
m['original_full_gate_seconds']=600;m['original_full_gate_seconds_not_executed']=600;m['expected_counts']['server_full_bundle_files']=31;m['build_keys'].update(client='Mac65',server='LinuxARM64r50')
w=m['worker_experiment'];w.update(driver=ref(driver),preflight=ref(G/'Root-preflight-current65-workers2-live-pid-v2.py'),guard=ref(guard),phase_driver=ref(phase),once_filename=newstem+'-started.once.json',docker_observer=ref(resources[0]),host_collector=ref(resources[1]),thread_observer=ref(resources[2]),host_binding_purpose='devgame-s3-canonical65-host-resource-v1',thread_binding_purpose='devgame-s3-thread-cpu-observer-binding-candidate65-v1',actual_execution=False,actual_worker_counts_verified=False,actual_improvement_proved=False,actual50_pass=False)
for k in ['root_runtime','root_pid','root_live_preflight','root_current_baseline','root_reserved_once','root_phase_config']:w[k]=None
m['common_r2']['live_common_reader']=ref(G/'Root-live-common-rate2-candidate65-proof-v5.py')
m['historical_adapters41_template']=ref(donor);m['current65_artifact_verification']=ref(C55/'compiled-timing-member-proof.json');m['V13_startup_only']=ref(V13/'driver-v13-manifest.json');m['V14_terminal_cleanup']=ref(R/'work/s3-t3-load/terminal-control-v14-staged/source-ready-r5.json');m['source_review_scope']='Current65 GUI text and focus fixes, approved63 art/UI, saved item replay61 and owned60 settings, future8h QA parser only; actual full600 still original V16,50/30/14roles,27Hz,p99frame500,25TTL,FIFO,cadences unchanged. No actual capacity8h or visual acceptance claimed.'
template=A/'Root-manifest-candidate65-v16-paired-full600-template.json'
with template.open('x') as f:json.dump(m,f,ensure_ascii=False,indent=2);f.write('\n')
assert all(sha(R/p)==v for p,v in pins.items()) and all(sha(Path(p))==v for p,v in inputs.items())
report={'purpose':'CURRENT65_V16_PAIRED_FULL600_SOURCE_ONLY_FORWARD','status':'REVIEW_PENDING_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'guard':{'old':ref(oldguard),'new':ref(guard),'body_literal_replacements':used,'body_inverse_exact_excluding_explicit_pins_line':True,'old_pin_count':len(oldpins),'new_pin_count':len(pins),'changed_only_live_active_pins':changed_active,'new_pins':{str(p.relative_to(R)):sha(p) for p in newinputs if p!=guard}},'template':ref(template),'historical_donor':ref(donor),'changed_only_live_active_source_inputs':updated_source_inputs,'source_input_count':len(inputs),'canonical41_to63_source_deltas':delta,'canonical41_added_paths':added,'whole_flat_source_count':len(s48),'full600_original_gate_source_only_not_executed':True,'same_percommandTTL_FIFO_sampling_physics_caps_and_no_saved_data_changes':True,'source_current_and_all_input_pins_exact':True,'bindings_runtime_SQL_build_tests_or_native_executed':False}
with (A/'manifest.json').open('x') as f:json.dump(report,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'packet':ref(A/'manifest.json'),'outer':ref(outer),'phase':ref(phase),'guard':ref(guard),'template':ref(template),'counts':[len(pins),len(inputs)]}))
