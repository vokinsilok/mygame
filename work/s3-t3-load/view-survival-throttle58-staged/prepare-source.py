"""Stage: keep S3 message rate budget; readonly view never changes the shared gameplay-intent deadline."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();pins=json.loads((R/'work/s3-t3-integration/candidate-57-survival-intent-trace/source-pins.json').read_text());changes=[]
def stage(rel,repl):
 p=R/rel;assert sha(p)==pins[rel];s=p.read_text()
 for a,b in repl:assert s.count(a)==1,(p.name,a[:90],s.count(a));s=s.replace(a,b)
 q=D/p.name;assert not q.exists();q.write_text(s);back=s
 for a,b in reversed(repl):assert back.count(b)==1;back=back.replace(b,a)
 assert back==p.read_text();changes.append({'active':{'path':str(p),'sha256':sha(p)},'staged':{'path':str(q),'sha256':sha(q)},'ordered_replacements':repl,'full_inverse_exact':True})
stage('apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs',[
 ('public double LastSimulation, NextSimulationSave, NextIntent, RadioTransmitUntil,', 'public double LastSimulation, NextSimulationSave, NextIntent, NextS3Message, RadioTransmitUntil,')])
stage('apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs',[
 ('if(reader.Length-reader.Position>32768||Time.realtimeSinceStartupAsDouble<session.NextIntent)return;\n                session.NextIntent=Time.realtimeSinceStartupAsDouble+.15;', 'if(reader.Length-reader.Position>32768||Time.realtimeSinceStartupAsDouble<session.NextS3Message)return;\n                session.NextS3Message=Time.realtimeSinceStartupAsDouble+.15;'),
 ('                    TraceSurvivalCooldownQa(session.Player,operation.ToString("D"),(string)request["action"]=="view");', '                    if((string)request["action"]!="view"){\n                        if(Time.realtimeSinceStartupAsDouble<session.NextIntent)return;\n                        session.NextIntent=Time.realtimeSinceStartupAsDouble+.15;\n                    }\n                    TraceSurvivalCooldownQa(session.Player,operation.ToString("D"),(string)request["action"]=="view");')])
stage('apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs',[
 ('["next_intent_remaining_ms"]=session==null?0:Math.Max(0,session.NextIntent-now)*1000,', '["next_intent_remaining_ms"]=session==null?0:Math.Max(0,session.NextIntent-now)*1000,["next_s3_message_remaining_ms"]=session==null?0:Math.Max(0,session.NextS3Message-now)*1000,')])
m={'status':'SOURCE_ONLY_READONLY_VIEW_AND_GAMEPLAY_INTENT_THROTTLE_FIX','changes':changes,'actual_repro':{'path':str(R/'work/s3-t3-load/survival-intent-trace57-r2-staged/case-ae2c876b01474fc2a606cd8d8e3b8931/trace-analysis.json'),'sha256':'e15e0661493213c1a3ea2c5c71de8e3c3c5dc67ee86946397c663790afa77ace'},'S3_message_coarse150ms_still_before_JSON_parse_for_valid_and_malformed':True,'nonview_S3_retains_original_shared_NextIntent_guard_and150ms_write_budget':True,'view_does_not_read_or_write_shared_NextIntent':True,'S2_Busy_rate120ms_job_effects_RPC_authority_retry5_TTL25_unchanged':True,'no_new_persistent_or_network_fields_protocol204_formats6_3_unchanged':True,'diagnostic_logger_only_adds_coarse_budget_remaining_field':True,'not_applied_compiled_or_runtime_tested':True};p=D/'manifest-source-only.json';p.write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n');print('manifest58',sha(p));print('staged',[(Path(c['staged']['path']).name,c['staged']['sha256']) for c in changes])
