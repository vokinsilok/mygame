"""Read-only native claim evidence. Raw identifiers/state remain only in RAM."""
import importlib.util,json,struct,hashlib,uuid,datetime
from pathlib import Path
root=Path(__file__).resolve().parents[3]
def module(name,path):
 s=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
local=module('local',root/'tools/s1/local.py');codec=module('inspect_character',root/'work/s1-local/inspect-character.py');v=local.config()
sql="BEGIN TRANSACTION READ ONLY ISOLATION LEVEL REPEATABLE READ; SELECT json_build_object('kind','character','id',character_id,'version',version,'format',format_version,'state',encode(state,'hex')) FROM devgame_world.characters WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904'; SELECT json_build_object('kind','resource','generation',generation,'item',item_id,'owner',owner_character_id,'state',state,'current',is_current,'event',prepared_event_id,'formed',formed_by_event_id,'operation',consumed_operation_id) FROM devgame_world.resource_generations WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904' AND resource_key='zone.s1.pump-field' ORDER BY generation; COMMIT;"
rows=[json.loads(row) for row in local.sql(v,sql,'s1_world','s1_world',True).splitlines() if row.startswith('{')];characters=[];resources=[]
for row in rows:
 if row['kind']=='resource':resources.append(row);continue
 b=bytes.fromhex(row['state']);summary=codec.decode(b,True);artifacts=[];offset=49
 if summary['format']==2:
  count=struct.unpack_from('<i',b,45)[0]
  for _ in range(count):
   ident=b[offset:offset+16];template=b[offset+16];parent=b[offset+22:offset+38];length=b[offset+42];offset+=43+length
   if template==16:artifacts.append(ident)
 characters.append((row,summary,artifacts))
targets=[x for x in characters if x[1]['identity_item_hash'].startswith('b4220c8b')];assert len(targets)==1,'target identity';target,state,artifacts=targets[0];assert len(artifacts)==1,'target artifact';current=[x for x in resources if x['current']];assert len(current)==1;resource=current[0];raw=artifacts[0];item=str(uuid.UUID(bytes_le=raw));holders=sum(item==str(uuid.UUID(bytes_le=a)) for _,_,aa in characters for a in aa)
evidence={'captured_at':datetime.datetime.now(datetime.timezone.utc).isoformat(),'character':state,'character_version':target['version'],'current_generation':resource['generation'],'resource_state':resource['state'],'resource_owner_matches_character':resource['owner']==target['id'],'resource_item_matches_character_artifact':resource['item']==item,'characters_holding_exact_uid':holders,'artifact_uid_hash':hashlib.sha256(raw).hexdigest(),'resource_history_generations':len(resources),'read_only_repeatable_read':True}
assert resource['state']=='owned' and evidence['resource_owner_matches_character'] and evidence['resource_item_matches_character_artifact'] and holders==1,'claim invariant'
(root/'work/s1-t1-review/native03/claim.json').write_text(json.dumps(evidence,indent=2));print(json.dumps({k:evidence[k] for k in ('current_generation','resource_state','resource_owner_matches_character','resource_item_matches_character_artifact','characters_holding_exact_uid')}))
