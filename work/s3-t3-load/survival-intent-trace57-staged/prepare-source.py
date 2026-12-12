"""Stage only: one opt-in QA operation trace, no dispatch cadence/TTL/gameplay change."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();pins=json.loads((R/'work/s3-t3-integration/candidate-56-paired-callback-rate/source-pins.json').read_text());changes=[]
def stage(relative,repl):
 old=R/relative;assert sha(old)==pins[relative];before=old.read_text();s=before
 for a,b in repl:assert s.count(a)==1,(old.name,a[:100],s.count(a));s=s.replace(a,b)
 new=D/old.name;assert not new.exists();new.write_text(s);back=s
 for a,b in reversed(repl):assert back.count(b)==1;back=back.replace(b,a)
 assert back==before;changes.append({'active':{'path':str(old),'sha256':sha(old)},'staged':{'path':str(new),'sha256':sha(new)},'ordered_replacements':repl,'full_inverse_exact':True})
serverhelper='''        static readonly Guid s3QaSurvivalTraceActor=ReadS3QaSurvivalTraceActor();
        static readonly Guid s3QaSurvivalTraceOperation=ReadS3QaSurvivalTraceOperation();
        static Guid ReadS3QaSurvivalTraceActor()=>Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR"),"D",out var actor)?actor:Guid.Empty;
        static int s3QaSurvivalTraceRows;
        static Guid ReadS3QaSurvivalTraceOperation()
        {
            if(s3QaSurvivalTraceActor==Guid.Empty||Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")!="1"||Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE")!="devgame-s3-qa-v1"
                ||Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_NAME")!="t3-load-meshy-r1"
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_RUN_ID"),"N",out var run)||run==Guid.Empty
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SERVER_ID"),"D",out var server)||server==Guid.Empty||server.ToString("D")=="75e6925e-44e7-4786-9a25-6cb21ff6f904"
                ||!Guid.TryParseExact(Environment.GetEnvironmentVariable("DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION"),"D",out var operation)||operation==Guid.Empty)return Guid.Empty;
            return operation;
        }
        public static void TraceSurvivalQa(string phase,S1Player player,string operation,int action,ulong sender=ulong.MaxValue,string sourceOperation="")
        {
            try {
            if(s3QaSurvivalTraceOperation==Guid.Empty||s3QaSurvivalTraceRows>=256||operation!=s3QaSurvivalTraceOperation.ToString("D")
                ||action!=(int)S2Action.Hands&&action!=(int)S2Action.Use)return;
            var dedicated=player==null||player.Game==null?null:player.Game.Dedicated;Session session=null;
            if(dedicated!=null)dedicated.sessions.TryGetValue(player.OwnerClientId,out session);
            if(session!=null&&session.Character!=s3QaSurvivalTraceActor)return;
            double now=Time.realtimeSinceStartupAsDouble;s3QaSurvivalTraceRows++;
            Debug.Log("S3_QA_SURVIVAL_TRACE "+new JObject{
                ["phase"]=phase,["watched_operation"]=operation,["source_operation"]=sourceOperation.Length==0?JValue.CreateNull():new JValue(sourceOperation),["owner_client_id"]=player==null?JValue.CreateNull():new JValue(player.OwnerClientId),["action"]=action,["realtime_seconds"]=now,["frame"]=Time.frameCount,["row"]=s3QaSurvivalTraceRows,
                ["player_server"]=player!=null&&player.IsServer,["game_present"]=player!=null&&player.Game!=null,
                ["sender_matches"]=sender==ulong.MaxValue||player==null?JValue.CreateNull():new JValue(sender==player.OwnerClientId),
                ["avatar_ready"]=player!=null&&player.Avatar!=null&&player.Avatar.Ready.Value,["session_present"]=session!=null,
                ["busy"]=session!=null&&session.Busy,["closing"]=session!=null&&session.Closing,["detached"]=session!=null&&session.Detached,
                ["queued_combat"]=session!=null&&dedicated.HasQueuedCombat(session),["next_intent_remaining_ms"]=session==null?0:Math.Max(0,session.NextIntent-now)*1000,
                ["job_present"]=session?.SurvivalJob!=null,["job_matches"]=session?.SurvivalJob!=null&&session.SurvivalJob.Request==s3QaSurvivalTraceOperation,
                ["ack_matches"]=player!=null&&player.LastActionOperation.Value.ToString()==operation,["ack_result"]=player==null?0:player.LastActionResult.Value
            }.ToString(Newtonsoft.Json.Formatting.None));
            }catch(Exception){ } // QA observation must never change action/authority/job/ACK behavior.
        }
        public static void TraceSurvivalCooldownQa(S1Player player,string sourceOperation,bool view)
        {
            if(s3QaSurvivalTraceOperation!=Guid.Empty)TraceSurvivalQa(view?"cooldown-s3-view":"cooldown-s3-other",player,s3QaSurvivalTraceOperation.ToString("D"),(int)S2Action.Hands,sourceOperation:sourceOperation);
        }
'''
stage('apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs',[
 ('        sealed class S2ActionJob\n',serverhelper+'        sealed class S2ActionJob\n'),
 ('                    if (cancelled) { s.SurvivalJob = null;', '                    if (cancelled) { TraceSurvivalQa("job-cancelled",s.Player,job.Request.ToString("D"),(int)job.Action); s.SurvivalJob = null;'),
 ('                    else if (now >= job.Due) { s.SurvivalJob = null;', '                    else if (now >= job.Due) { TraceSurvivalQa("job-due",s.Player,job.Request.ToString("D"),(int)job.Action); s.SurvivalJob = null;'),
 ('        {\n            if (!sessions.TryGetValue(player.OwnerClientId, out var s)', '        {\n            TraceSurvivalQa("intent-entry",player,operation,action);\n            if (!sessions.TryGetValue(player.OwnerClientId, out var s)'),
 ('if(player.S3ControlBlocked.Value)return;', 'if(player.S3ControlBlocked.Value){TraceSurvivalQa("intent-control-blocked",player,operation,action);return;}'),
 ('if(s.Busy||HasQueuedCombat(s)||op==Guid.Empty||Time.realtimeSinceStartupAsDouble<s.NextIntent)return;', 'if(s.Busy||HasQueuedCombat(s)||op==Guid.Empty||Time.realtimeSinceStartupAsDouble<s.NextIntent){TraceSurvivalQa("intent-not-admitted",player,operation,action);return;}'),
 ('                job.Due = Time.realtimeSinceStartupAsDouble + duration; s.SurvivalJob = job;', '                job.Due = Time.realtimeSinceStartupAsDouble + duration; s.SurvivalJob = job;TraceSurvivalQa("job-started",player,operation,action);'),
 ('        async Task FinishSurvival(Session s, S2ActionJob job)\n        {\n            if (s.Busy || s.Closing) return;', '        async Task FinishSurvival(Session s, S2ActionJob job)\n        {\n            TraceSurvivalQa("finish-entry",s.Player,job.Request.ToString("D"),(int)job.Action);\n            if (s.Busy || s.Closing) {TraceSurvivalQa("finish-not-admitted",s.Player,job.Request.ToString("D"),(int)job.Action);return;}'),
 ('                next=await WriteSurvivor(s,next,job.Operation,message,job);', '                TraceSurvivalQa("finish-write-start",s.Player,job.Request.ToString("D"),(int)job.Action);\n                next=await WriteSurvivor(s,next,job.Operation,message,job);\n                TraceSurvivalQa("finish-write-complete",s.Player,job.Request.ToString("D"),(int)job.Action);'),
 ('                if(uiRejected||uiReplayed||s.Version>beforeVersion)AckS3UiAction(s,job.Request==Guid.Empty?job.Operation:job.Request,job.Action,uiRejected);', '                if(uiRejected||uiReplayed||s.Version>beforeVersion){TraceSurvivalQa("ack-before",s.Player,job.Request.ToString("D"),(int)job.Action);AckS3UiAction(s,job.Request==Guid.Empty?job.Operation:job.Request,job.Action,uiRejected);TraceSurvivalQa("ack-after",s.Player,job.Request.ToString("D"),(int)job.Action);}')])
stage('apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs',[
 ('        void SurvivalRpc(FixedString64Bytes operation, int action, FixedString64Bytes item, ulong target, int part, RpcParams rpc = default)\n        {\n            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || Game == null || !Avatar.HasServerAuthority()) return;\n            Game.Dedicated?.SurvivalIntent(this, operation.ToString(), action, item.ToString(), target, part);', '        void SurvivalRpc(FixedString64Bytes operation, int action, FixedString64Bytes item, ulong target, int part, RpcParams rpc = default)\n        {\n            Server.S1Dedicated.TraceSurvivalQa("rpc-entry",this,operation.ToString(),action,rpc.Receive.SenderClientId);\n            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || Game == null || !Avatar.HasServerAuthority()) {Server.S1Dedicated.TraceSurvivalQa("rpc-rejected",this,operation.ToString(),action,rpc.Receive.SenderClientId);return;}\n            Server.S1Dedicated.TraceSurvivalQa("rpc-authorized",this,operation.ToString(),action,rpc.Receive.SenderClientId);\n            Game.Dedicated?.SurvivalIntent(this, operation.ToString(), action, item.ToString(), target, part);')])
clienthelper='''        readonly JArray itemDispatchTrace=new JArray();int itemDispatchTraceDropped;
        void TraceItemDispatch(string phase)
        {
            if((bool?)command?["trace_item_dispatch"]!=true)return;
            if(itemDispatchTrace.Count>=8){itemDispatchTraceDropped++;return;}
            itemDispatchTrace.Add(new JObject{["phase"]=phase,["sequence"]=sequence,["operation"]=operation.ToString("D"),
                ["realtime_seconds"]=Time.realtimeSinceStartupAsDouble,["unix_seconds"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()/1000d,["frame"]=Time.frameCount,
                ["owner_nv_matches"]=player!=null&&player.LastActionOperation.Value.ToString()==operation.ToString("D"),["owner_nv_result"]=player==null?0:player.LastActionResult.Value});
        }
'''
stage('apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs',[
 ('        static string Env(string name)',clienthelper+'        static string Env(string name)'),
 ('            sequence=next;command=incoming;activeWire=wire;', '            if(incoming["trace_item_dispatch"]!=null&&(incoming["trace_item_dispatch"].Type!=JTokenType.Boolean||Text(incoming,"kind")!="item-action"||!new[]{"Hands","Use"}.Contains(Text(incoming,"action"))))throw new IOException("ITEM_TRACE_INVALID");\n            itemDispatchTrace.Clear();itemDispatchTraceDropped=0;\n            sequence=next;command=incoming;activeWire=wire;'),
 ('wakeWasSleeping=player.Sleeping.Value;submitted=true;nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);status="item_action_submitted";', 'wakeWasSleeping=player.Sleeping.Value;submitted=true;nextRequest=Time.unscaledTime+5;TraceItemDispatch("client-dispatch");player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);status="item_action_submitted";'),
 ('                    response=new JObject{["operation"]=operation.ToString("D"),["ack_observed"]=true,["result"]=(int)player.LastActionResult.Value};', '                    TraceItemDispatch("client-ack-observed");\n                    response=new JObject{["operation"]=operation.ToString("D"),["ack_observed"]=true,["result"]=(int)player.LastActionResult.Value};'),
 ('                if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);}return;', '                if(Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+5;TraceItemDispatch("client-dispatch");player.Request(itemAction,item,target:sourceTarget,bodyPart:medicalPart,operation:operation);}return;'),
 ('["metrics_only"]=!full};', '["metrics_only"]=!full};\n            if((bool?)command?["trace_item_dispatch"]==true){result["qa_item_dispatch_trace"]=itemDispatchTrace.DeepClone();result["qa_item_dispatch_trace_dropped"]=itemDispatchTraceDropped;}')])
stage('apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs',[
 ('                    if(s3Queued>=64){S3TimingReject();', '                    TraceSurvivalCooldownQa(session.Player,operation.ToString("D"),(string)request["action"]=="view");\n                    if(s3Queued>=64){S3TimingReject();')])
manifest={'status':'SOURCE_ONLY_ONE_OPTIN_SURVIVAL_OPERATION_TRACE_NOT_APPLIED','changes':changes,'server_trace_requires_synthetic_QA_nondefault_owned_load_run_and_exact_operation_env':True,'server_max_rows256_per_process':True,'exact_actor_UUID_env_required_and_filters_live_session':True,'shared_cooldown_writer_s3_view_traced_with_distinct_source_operation':True,'client_explicit_control_bool_Hands_Use_only_max8_with_dropcounter':True,'default_trace_off':True,'original_RPC_authority_condition_busy_NextIntent_job_ownership_ACK_effects_5s_retry_25TTL_unchanged':True,'no_native_or_runtime_executed':True}
p=D/'manifest-source-only.json';p.write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'manifest_sha256':sha(p),'changed_sources':len(changes),'staged':[(Path(c['staged']['path']).name,c['staged']['sha256']) for c in changes]}))
