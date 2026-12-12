"""Explicit owned temporary diagnostic stand only; never seed or send gameplay commands."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,sys,uuid
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');H=Path(__file__).resolve().parent
RUN='t3-visual-corpse-s3b-r1';RID='4ecfdf74f82b4ea8aef81413cc001ef4';WORLD='627b1fae-7420-4177-9128-3ad5e7bab657'
def need(ok,code):
 if not ok:raise ValueError(code)
def sha(p):
 p=Path(p);need(not any(x.is_symlink() for x in (p,*p.parents)),'NO_SYMLINK')
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def read(ref):
 p=Path(ref['path']);need(p.is_absolute() and p.stat().st_size<=2*1024*1024 and sha(p)==ref['sha256'],'EXACT_SMALL_REF');return json.loads(p.read_text())
p=argparse.ArgumentParser();p.add_argument('--execute-owned-temporary-controller',action='store_true');p.add_argument('--plan',required=True);p.add_argument('--plan-sha256',required=True);a=p.parse_args()
need(a.execute_owned_temporary_controller,'EXPLICIT_ROOT_START_FLAG');plan=read({'path':a.plan,'sha256':a.plan_sha256});need(plan['execution_controller_ready'] is True and plan['run']==RUN and plan['run_id']==RID and plan['server_id']==WORLD and plan['fault_flags_required_off'] is True,'REVIEWED_OWNED_TEMPORARY_START_ONLY')
need(plan['accepted_shots_prior']==1 and plan['new_script_intents_max']==1 and plan['global_accepted_shots_max_after']==2,'EXPLICIT_PROPOSED_SCOPE_NOT_OLD_CASE_RETRY');op=plan['operation'];need(str(uuid.UUID(op))==op and op not in (plan['old_accepted_fire_operation'],plan['old_rejected_operation']),'FRESH_FIXED_OPERATION')
need(plan.get('postmiss_typed_before') is not None,'ACTUAL_POSTMISS_TYPED_BEFORE_REQUIRED');before=read(plan['postmiss_typed_before'])
need(before['status']=='SCOPED_CORPSE_POSTMISS_BEFORE_TYPED_PASS' and before['baseline_kind']=='society-ready-postmiss' and before['current_postmiss_verified'] is True and before['opening_before_sha256']=='71a16a6c0d7300f95ce5f6e182f1f03ba4bcf1de1701030f5111a65d246f3402' and before['miss_fire_operation']==plan['old_accepted_fire_operation'] and before['miss_damage_operation_absent'] is True and before['old_accepted_miss_preserved'] is True and before['corpse_entities_count']==0 and before['readonly_startup'] is True and before['default_transaction_read_only']==before['transaction_read_only']=='on','ACTUAL_TYPED_POSTMISS_PROVENANCE_NO_CORPSE')
need(len(before['owners'])==2,'EXACT_TWO_TYPED_OWNERS')
for owner,ordinal,account,ammo in zip(before['owners'],(2,3),(plan['actor'],plan['target']),(59,60)):
 need(owner['ordinal']==ordinal and owner['account']==account and owner['ammo']==ammo and owner['money']==100000 and owner['health']==100 and owner['life']==0 and owner['blood']==5000 and owner['general_xp']==100000 and len(owner['items'])==18 and len(owner['skill_xp'])==9 and all(v==80000 for v in owner['skill_xp'].values()),'EXACT_HEALTHY_18UID_CURRENT_AMMO59_60_WALLET_XP')
b=read(plan['temporary_server_manifest']);need(b['kind']=='TEMPORARY_PHYSICS_DIAGNOSTIC_NOT_CANONICAL_LOAD_IMAGE' and b['source_flat_pins_sha256']=='41bbbedaf98032a3f39d70c4893c55c6cb526aae1e91e1797eac093af7aa5b14' and b['outside459_QA_overlay_sha256']==plan['QA_overlay_sha256']=='d2ea1288110eda081f70c59a5a09c47743f960c26a384f2ca98d222df41d39f6' and b['actual_compile_exit_code']==0,'EXPLICIT_COMPILED_QA_OVERLAY_NOT_CANONICAL18')
bundle=Path(b['path']);need(bundle==H/'linux19-build/FrozenBuilds/LinuxARM64diag19' and not any(x.is_symlink() for x in bundle.rglob('*')),'OWN_FIXED_TEMP_BUNDLE');files={str(x.relative_to(bundle)):sha(x) for x in bundle.rglob('*') if x.is_file()};need(files==b['files'] and len(files)==b['full_file_count']==955,'FULL_TEMPORARY_955_FILES_EXACT')
sources=json.loads((R/'work/s3-t3-integration/candidate-33-remote-equipment/source-pins.json').read_text());need(len(sources)==459 and all(sha(R/n)==v for n,v in sources.items()),'CANONICAL459_UNCHANGED')
source=R/'tools/s3/run-isolated.py';need(sha(source)==plan['controller_original_source_sha256'],'ORIGINAL_CONTROLLER_PIN');spec=importlib.util.spec_from_file_location('owned_diag_controller_original',source);base=importlib.util.module_from_spec(spec);spec.loader.exec_module(base);base.BUILD=bundle
v=base.isolated.load(RUN);need(v['run_id']==RID and v['server']==WORLD and v.get('ready') is True and v.get('initial_profile')=='baseline' and not v.get('sustain_supplies'),'OWN_EXISTING_SAVED_WORLD_ONLY');directory=base.isolated.run_path(RUN);population=base.isolated.read_json(directory/'private/population.json',private=True);need(population['seeded'] is True and len(population['accounts'])==50,'NO_SEED_OR_RESET')
original_env=base.isolated.child_environment
extra={'DEVGAME_SYNTHETIC_TEST':'1','DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC':'1','DEVGAME_S3_QA_WEAPON_FAULT':'0','DEVGAME_S3_QA_PURPOSE':'devgame-s3-qa-v1','DEVGAME_S3_QA_RUN_ID':RID,'DEVGAME_S3_QA_SERVER_ID':WORLD,'DEVGAME_S3_QA_PHYSICS_ACTOR':plan['actor'],'DEVGAME_S3_QA_PHYSICS_TARGET':plan['target'],'DEVGAME_S3_QA_PHYSICS_OPERATION':op,'DOTNET_ENVIRONMENT':'Development'}
def own_env(values):
 need(values['run_id']==RID and values['server']==WORLD,'EXACT_CHILD_NAMESPACE');env=original_env(values);env.update(extra);return env
base.isolated.child_environment=own_env
original_environment=base.isolated.environment
def container_environment(values,container=False):
 need(values['run_id']==RID and values['server']==WORLD,'EXACT_CONTAINER_NAMESPACE');env=original_environment(values,container=container)
 if container:env.update(extra)
 return env
base.isolated.environment=container_environment
original_spawn=base.Route.spawn
def spawn(self,command,env,label):
 if label=='world':
  need(command[-1]=='--s1-server' and '--s3-qa-weapon-fault' not in command,'PLAIN_SERVER_BEFORE_READONLY_OPTIN');command=[*command,'--s3-qa-physics-diagnostic',op]
 return original_spawn(self,command,env,label)
base.Route.spawn=spawn
original_write=base.isolated.private_write
def write(path,value):
 path=Path(path)
 if path.parent==directory and path.name.startswith('runtime-') and path.suffix=='.json':
  state=json.loads(value);need(state['run_id']==RID and state['server_id']==WORLD,'EXACT_NEW_RUNTIME');state['qa_physics_diagnostic']={'plan_sha256':a.plan_sha256,'operation':op,'outside459_QA_overlay_sha256':plan['QA_overlay_sha256']};state['world_bundle_manifest']=plan['temporary_server_manifest'];state['world_bundle_path']=str(bundle);state['canonical_default_or_perf_image']=False;value=json.dumps(state)
 return original_write(path,value)
base.isolated.private_write=write
sys.argv=[str(source),'up','--run',RUN]  # No --prepare-population and no gameplay/native commands.
base.main()
