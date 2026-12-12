"""Read-only native claim evidence. Raw identifiers/state remain only in RAM."""
import importlib.util,json,struct,hashlib,uuid,datetime
from pathlib import Path
root=Path(__file__).resolve().parents[3]
def module(name,path):
 s=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
local=module('local',root/'tools/s1/local.py');codec=module('inspect_character',root/'work/s1-local/inspect-character.py');v=local.config()
sql="BEGIN TRANSACTION READ ONLY ISOLATION LEVEL REPEATABLE READ; SELECT json_build_object('kind','character','id',character_id,'version',version,'format',format_version,'state',encode(state,'hex')) FROM devgame_world.characters WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904'; SELECT json_build_object('kind','resource','generation',generation,'item',item_id,'owner',owner_character_id,'state',state,'current',is_current,'event',prepared_event_id,'formed',formed_by_event_id,'operation',consumed_operation_id) FROM devgame_world.resource_generations WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904' AND resource_key='zone.s1.pump-field' ORDER BY generation; SELECT json_build_object('kind','operation_count','id',character_id,'sale_operations',count(*)) FROM devgame_world.operations WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904' AND substring(result from 1 for 4)=decode('03000000','hex') GROUP BY character_id; COMMIT;"
rows=[json.loads(row) for row in local.sql(v,sql,'s1_world','s1_world',True).splitlines() if row.startswith('{')];characters=[];resources=[]
for row in rows:
 if row['kind']=='operation_count':continue
 if row['kind']=='resource':resources.append(row);continue
 b=bytes.fromhex(row['state']);summary=codec.decode(b,True);artifacts=[];offset=49
 if summary['format']==2:
  count=struct.unpack_from('<i',b,45)[0]
  for _ in range(count):
   ident=b[offset:offset+16];template=b[offset+16];parent=b[offset+22:offset+38];length=b[offset+42];offset+=43+length
   if template==16:artifacts.append(ident)
 characters.append((row,summary,artifacts))
baseline=json.loads((root/'work/s1-t1-review/native03/claim.json').read_text());targets=[x for x in characters if x[1]['identity_item_hash']==baseline['character']['identity_item_hash']];assert len(targets)==1
target,state,artifacts=targets[0]
def uid_hash(value):return hashlib.sha256(uuid.UUID(value).bytes_le).hexdigest()
old=[r for r in resources if uid_hash(r['item'])==baseline['artifact_uid_hash']];assert len(old)==1;old=old[0];current=[r for r in resources if r['current']];assert len(current)==1;current=current[0]
old_holders=sum(hashlib.sha256(a).hexdigest()==baseline['artifact_uid_hash'] for _,_,aa in characters for a in aa)
sales=sum(r['sale_operations'] for r in rows if r['kind']=='operation_count' and r['id']==target['id'])
evidence={'captured_at':datetime.datetime.now(datetime.timezone.utc).isoformat(),'character':state,'character_version':target['version'],'money_delta':state['money']-baseline['character']['money'],'sale_operations':sales,'old_generation':old['generation'],'old_state':old['state'],'old_is_current':old['current'],'old_consumed_operation_present':old['operation'] is not None,'old_prepared_event_present':old['event'] is not None,'old_uid_holders':old_holders,'current_generation':current['generation'],'current_state':current['state'],'current_owner_empty':current['owner'] is None,'new_uid_differs':uid_hash(current['item'])!=baseline['artifact_uid_hash'],'new_uid_hash':uid_hash(current['item']),'reform_event_matches_consumed':current['formed']==old['event'] and old['event'] is not None,'resource_history_generations':len(resources),'read_only_repeatable_read':True}
assert evidence['money_delta']==1500 and sales==1 and state['quest']==2 and not artifacts and old['state']=='consumed' and not old['current'] and old_holders==0 and current['generation']==old['generation']+1 and current['state']=='unclaimed' and evidence['current_owner_empty'] and evidence['new_uid_differs'] and evidence['reform_event_matches_consumed'],'sale invariant'
(root/'work/s1-t1-review/native03/sale.json').write_text(json.dumps(evidence,indent=2));print(json.dumps({k:evidence[k] for k in ('money_delta','sale_operations','old_state','old_uid_holders','current_generation','current_state','new_uid_differs','reform_event_matches_consumed')}))
