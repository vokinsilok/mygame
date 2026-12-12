"""Изолированный наблюдатель физики без игровых команд и без подготовки персонажей."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,sys,uuid
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');H=Path(__file__).resolve().parent
RID='4ecfdf74f82b4ea8aef81413cc001ef4';WORLD='627b1fae-7420-4177-9128-3ad5e7bab657'
def need(v,c):
 if not v:raise ValueError(c)
def sha(p):
 p=Path(p);need(not any(q.is_symlink() for q in (p,*p.parents)),'NO_SYMLINK')
 with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def read(ref):
 p=Path(ref['path']);need(p.is_absolute() and p.stat().st_size<=2*1024*1024 and sha(p)==ref['sha256'],'EXACT_SMALL_REF');return json.loads(p.read_text())
p=argparse.ArgumentParser();p.add_argument('--execute-owned-no-fire-stand',action='store_true');p.add_argument('--plan',required=True);p.add_argument('--plan-sha256',required=True);a=p.parse_args();need(a.execute_owned_no_fire_stand,'EXPLICIT_NO_FIRE_ROOT_FLAG');plan=read({'path':a.plan,'sha256':a.plan_sha256})
need(plan['purpose']=='devgame-s3-no-fire-shape-query-stand-v1' and plan['execution_ready'] is True and plan['new_fire_authorized'] is False and plan['accepted_shots_preserved']==2 and plan['run']=='t3-visual-corpse-s3b-r1' and plan['run_id']==RID and plan['server_id']==WORLD,'NO_FIRE_SAME_SAVED_SCOPE')
query=plan['query_id'];need(str(uuid.UUID(query))==query and query not in ('4fbf5271-2c8b-5d30-a2cd-c8373c7fb321','4d19bd7c-42a6-4d12-a769-80fb73709a84'),'QUERY_ID_NOT_WEAPON_OPERATION')
proof=read(plan['two_misses_readonly']);need(proof['fire_receipts']==2 and proof['damage_receipts']==proof['corpse_entities_count']==0 and proof['rollback_completed'] is True,'PRESERVED_TWO_MISSES_NO_DAMAGE')
for ref,account,ammo in zip(plan['before_checkpoints'],(plan['actor'],plan['target']),(58,60)):
 s=read(ref)['result']['snapshot'];need(s['character_id']==account and s['ammunition']==ammo and s['money']==100000 and s['health']==100 and s['blood_ml']==5000 and s['life']=='Conscious' and len(s['items'])==18,'CURRENT_58_60_HEALTHY_FULL_INVENTORY')
b=read(plan['temporary_server_manifest']);need(b['kind']=='TEMPORARY_NO_FIRE_SHAPE_QUERY_NOT_CANONICAL_LOAD_IMAGE' and b['outside459_QA_overlay_sha256']==plan['QA_overlay_sha256']=='6a68f7a2d93ef72f0dff4bd2946858ba275fd4f8f157e006afd5b4473179807c','EXACT_NO_FIRE_OVERLAY');root=Path(b['path']);need(root==H/'linux20-build/FrozenBuilds/LinuxARM64shape20','OWN_NO_FIRE_BUNDLE')
files={str(q.relative_to(root)):sha(q) for q in root.rglob('*') if q.is_file()};need(files==b['files'] and len(files)==b['full_file_count']==955,'ALL955_NO_FIRE_BINARY_FILES_EXACT')
sources=json.loads((R/'work/s3-t3-integration/candidate-33-remote-equipment/source-pins.json').read_text());need(len(sources)==459 and all(sha(R/q)==v for q,v in sources.items()),'CANONICAL459_EXACT')
source=R/'tools/s3/run-isolated.py';need(sha(source)=='e1842fac5c35bab34439642e16c885adedc6d6b6137fa74ad0cfa37b76508b8b','ORIGINAL_CONTROLLER_UNCHANGED');spec=importlib.util.spec_from_file_location('shape_original_controller',source);base=importlib.util.module_from_spec(spec);spec.loader.exec_module(base);base.BUILD=root;values=base.isolated.load(plan['run']);need(values['run_id']==RID and values['server']==WORLD and values['ready'] is True,'OWN_EXISTING_WORLD')
extra={'DEVGAME_SYNTHETIC_TEST':'1','DEVGAME_S3_QA_SHAPE_QUERY':'1','DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC':'0','DEVGAME_S3_QA_WEAPON_FAULT':'0','DEVGAME_S3_QA_PURPOSE':'devgame-s3-qa-v1','DEVGAME_S3_QA_RUN_ID':RID,'DEVGAME_S3_QA_SERVER_ID':WORLD,'DEVGAME_S3_QA_SHAPE_ACTOR':plan['actor'],'DEVGAME_S3_QA_SHAPE_TARGET':plan['target'],'DEVGAME_S3_QA_SHAPE_QUERY_ID':query,'DOTNET_ENVIRONMENT':'Development'}
oldenv=base.isolated.environment
def environment(values,container=False):
 need(values['run_id']==RID and values['server']==WORLD,'EXACT_ENV_NAMESPACE');e=oldenv(values,container=container)
 if container:e.update(extra)
 return e
base.isolated.environment=environment
oldspawn=base.Route.spawn
def spawn(self,command,env,label):
 if label=='world':
  need(command[-1]=='--s1-server','NO_OTHER_SERVER_OPTIONS');command=[*command,'--s3-qa-shape-query',query]
 return oldspawn(self,command,env,label)
base.Route.spawn=spawn
oldwrite=base.isolated.private_write;directory=base.isolated.run_path(plan['run'])
def write(path,value):
 path=Path(path)
 if path.parent==directory and path.name.startswith('runtime-') and path.suffix=='.json':
  d=json.loads(value);need(d['run_id']==RID and d['server_id']==WORLD,'EXACT_NO_FIRE_RUNTIME');d.update(qa_shape_query={'plan_sha256':a.plan_sha256,'query_id':query,'outside459_QA_overlay_sha256':plan['QA_overlay_sha256']},world_bundle_manifest=plan['temporary_server_manifest'],world_bundle_path=str(root),canonical_default_or_perf_image=False);value=json.dumps(d)
 return oldwrite(path,value)
base.isolated.private_write=write
sys.argv=[str(source),'up','--run',plan['run']]
base.main()
