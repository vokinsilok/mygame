using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    // Только локальный Development/SYNTHETIC QA. Нет RPC, изменения store API или эффекта по умолчанию.
    internal static class S3QaWeaponFault
    {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        const string Purpose="devgame-s3-qa-v1",DefaultServer="75e6925e-44e7-4786-9a25-6cb21ff6f904";
        const int TraceLimit=4096,IntentLimit=512;
        static readonly object Gate=new object();
        sealed class Configuration { internal Guid Server,Actor,Fire,Load;internal string Run,Instance,ActorHash; }
        sealed class IntentValue { internal ExpeditionAction Action;internal string Payload; }
        static readonly Dictionary<Guid,IntentValue> Intents=new Dictionary<Guid,IntentValue>();
        static Configuration configuration;
        static int sequence,injected,dropped;
        static bool armed,loadCommitted;
        static string Env(string key)=>Environment.GetEnvironmentVariable(key)??"";
        static string Arg(string key){var a=Environment.GetCommandLineArgs();int at=Array.IndexOf(a,key);return at>=0&&at+1<a.Length?a[at+1]:"";}
        static string Hash(byte[] bytes){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static bool Id(string text,out Guid id)=>Guid.TryParseExact(text,"D",out id)&&id!=Guid.Empty&&id.ToString("D")==text;
        static Configuration Enabled(Guid world)
        {
            if(!Debug.isDebugBuild||Env("DEVGAME_SYNTHETIC_TEST")!="1"||Env("DEVGAME_S3_QA_WEAPON_FAULT")!="1"||Env("DEVGAME_S3_QA_PURPOSE")!=Purpose)return null;
            if(Env("DEVGAME_COMMON_URL")!="http://host.docker.internal:5280"&&Env("DEVGAME_COMMON_URL")!="http://127.0.0.1:5280")return null;
            string run=Env("DEVGAME_S3_QA_RUN_ID");
            if(!System.Text.RegularExpressions.Regex.IsMatch(run,"^[0-9a-f]{32}$")||run==new string('0',32)||
                !Id(Env("DEVGAME_S3_QA_SERVER_ID"),out var server)||server!=world||server.ToString("D")==DefaultServer||
                Env("DEVGAME_WORLD_ID")!=server.ToString("D")||Env("DEVGAME_SERVER_ID")!=server.ToString("D")||
                !Id(Env("DEVGAME_S3_QA_FAULT_ACTOR"),out var actor)||!Id(Env("DEVGAME_S3_QA_FIRE_FAULT_OPERATION"),out var fire)||
                !Id(Env("DEVGAME_S3_QA_LOAD_ACK_DROP_OPERATION"),out var load)||fire==load||Arg("--s3-qa-weapon-fault")!=fire.ToString("D"))return null;
            lock(Gate){
                if(configuration==null)configuration=new Configuration{Server=server,Actor=actor,Fire=fire,Load=load,Run=run,Instance=Guid.NewGuid().ToString("N"),ActorHash=Hash(Encoding.UTF8.GetBytes("s3-qa-actor:"+actor.ToString("D")))};
                return configuration.Server==world&&configuration.Actor==actor&&configuration.Fire==fire&&configuration.Load==load&&configuration.Run==run?configuration:null;
            }
        }
        static bool Weapon(ExpeditionAction action)=>action==ExpeditionAction.OpenBolt||action==ExpeditionAction.CloseBolt||action==ExpeditionAction.LoadFixedRound||action==ExpeditionAction.Fire;
        static string Payload(ExpeditionAction action,Vector3 aim)
        {using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write((int)action);w.Write(aim.x);w.Write(aim.y);w.Write(aim.z);w.Flush();return Hash(s.ToArray());}}
        static void Emit(Configuration c,string kind,Guid operation,IntentValue intent=null,byte result=0,bool replayed=false,Guid source=default)
        {
            if(sequence>=TraceLimit)return;
            var row=new JObject{["purpose"]=Purpose,["run_id"]=c.Run,["server_id"]=c.Server.ToString("D"),["version"]=S1Game.Version,["protocol"]=204,
                ["instance"]=c.Instance,["sequence"]=++sequence,["unix_ms"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),["kind"]=kind,
                ["actor_hash"]=c.ActorHash,["operation"]=operation.ToString("D"),["action"]=intent==null?-1:(int)intent.Action,
                ["payload_hash"]=intent?.Payload??"",["result"]=result,["replayed"]=replayed,["source_operation"]=source.ToString("D")};
            // Существующий private world.log захватывает stdout. Никакого нового file transport.
            Debug.Log("S3_QA_NATIVE_TRACE "+row.ToString(Formatting.None));
        }
        static void Arm(Configuration c){if(!armed){armed=true;Emit(c,"armed",Guid.Empty);}}
        internal static void Intent(Guid world,Guid actor,Guid operation,ExpeditionAction action,Vector3 aim)
        {
            var c=Enabled(world);if(c==null||actor!=c.Actor||!Weapon(action))return;
            lock(Gate){Arm(c);if(Intents.Count>=IntentLimit&&!Intents.ContainsKey(operation))return;
                var value=new IntentValue{Action=action,Payload=Payload(action,aim)};Intents[operation]=value;Emit(c,"intent",operation,value);}
        }
        static bool Receipt(WorldTransaction request,out ExpeditionAction action,out Vector3 aim)
        {
            action=default;aim=default;byte[] bytes=request.Result;if(bytes.Length<17||bytes.Length>4096)return false;
            try{using(var s=new MemoryStream(bytes,false))using(var r=new BinaryReader(s,new UTF8Encoding(false,true))){action=(ExpeditionAction)r.ReadInt32();aim=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());string message=r.ReadString();return Weapon(action)&&!float.IsNaN(aim.sqrMagnitude)&&!float.IsInfinity(aim.sqrMagnitude)&&message.Length<=1024&&s.Position==s.Length;}}
            catch{return false;}
        }
        static bool ActualFire(WorldTransaction request,Configuration c)
        {
            try{
                if(request.OptionalResourceMutation!=null||request.OptionalIdentityWrite!=null||request.Characters.Count!=1)return false;
                var written=request.Characters.Single(w=>w.CharacterId==c.Actor);var state=ExpeditionState.Decode(written.State);
                if(state.HeldFirearm?.Template!=S1ItemTemplate.M700||state.HeldFirearm.BoltState!=S3BoltState.Closed||state.HeldFirearm.ChamberState!=S3ChamberState.Spent)return false;
                return request.Entities.Where(e=>e.Kind=="s3-event-receipt"&&!e.Tombstone).Any(e=>{
                    var proof=JObject.Parse(Encoding.UTF8.GetString(e.Payload));var evt=proof["Event"];
                    return (string)proof["ServerId"]==c.Server.ToString("D")&&(string)proof["OperationId"]==request.OperationId.ToString("D")&&
                        (string)evt?["Actor"]==c.Actor.ToString("D")&&(int?)evt?["Kind"]==(int)S3ProgressEventKind.WorldAction&&(string)evt?["Action"]=="fire";
                });
            }catch{return false;}
        }
        // Вызывается СТРОГО после настоящего успешного store.CommitWorldAsync внутри существующего retry loop.
#if UNITY_SERVER
        // Query-only observer: never invokes gameplay and never changes physics state.
        static SynchronizationContext shapeContext;
        static int shapeMainThread,shapePosts;
        static bool shapeDebug,shapePending;
        static long shapeLastPost;
        static Guid shapeLastCommit;
        static readonly object ShapeGate=new object();
        sealed class ShapeJob { internal Guid World,Actor,Target,Query,Commit;internal int HookThread,Post;internal bool HookPool; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ShapeCaptureContext()
        {if(Env("DEVGAME_S3_QA_SHAPE_QUERY")=="1"){shapeContext=SynchronizationContext.Current;shapeMainThread=Thread.CurrentThread.ManagedThreadId;shapeDebug=Debug.isDebugBuild;}}
        static object ShapeField(object value,string name)=>value?.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)?.GetValue(value);
        static string ShapeHash(string kind,Guid value)=>Hash(Encoding.UTF8.GetBytes("s3-qa-shape-v1:4ecfdf74f82b4ea8aef81413cc001ef4:"+kind+":"+value.ToString("D")));
        static string ShapeText(string value)
        {value=System.Text.RegularExpressions.Regex.Replace(value??"","[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}|[0-9a-fA-F]{32}","[id]");return value.Length>128?value.Substring(0,128):value;}
        static JObject ShapeVector(Vector3 value)
        {if(!float.IsFinite(value.x)||!float.IsFinite(value.y)||!float.IsFinite(value.z))throw new InvalidDataException();return new JObject{["x"]=value.x,["y"]=value.y,["z"]=value.z};}
        static void ShapeNaturalSave(WorldTransaction request,WorldTransactionResult result)
        {
            const string run="4ecfdf74f82b4ea8aef81413cc001ef4",server="627b1fae-7420-4177-9128-3ad5e7bab657";
            if(Env("DEVGAME_S3_QA_SHAPE_QUERY")!="1"||!shapeDebug||shapeContext==null||shapeContext.GetType().Name!="UnitySynchronizationContext"||
                Env("DEVGAME_SYNTHETIC_TEST")!="1"||Env("DEVGAME_S3_QA_PURPOSE")!=Purpose||Env("DEVGAME_S3_QA_RUN_NAME")!="t3-visual-corpse-s3b-r1"||Env("DEVGAME_S3_QA_RUN_ID")!=run||Env("DOTNET_ENVIRONMENT")!="Development"||
                Array.IndexOf(Environment.GetCommandLineArgs(),"--s1-server")<0||S1Game.Version!="s3.0.0-dev"||
                (Env("DEVGAME_S3_QA_WEAPON_FAULT")!=""&&Env("DEVGAME_S3_QA_WEAPON_FAULT")!="0")||(Env("DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC")!=""&&Env("DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC")!="0")||
                (Env("DEVGAME_COMMON_URL")!="http://host.docker.internal:5280"&&Env("DEVGAME_COMMON_URL")!="http://127.0.0.1:5280")||request.ServerId.ToString("D")!=server||
                Env("DEVGAME_S3_QA_SERVER_ID")!=server||Env("DEVGAME_WORLD_ID")!=server||Env("DEVGAME_SERVER_ID")!=server||
                !Id(Env("DEVGAME_S3_QA_SHAPE_ACTOR"),out var actor)||!Id(Env("DEVGAME_S3_QA_SHAPE_TARGET"),out var target)||actor==target||
                !Id(Env("DEVGAME_S3_QA_SHAPE_QUERY_ID"),out var query)||Arg("--s3-qa-shape-query")!=query.ToString("D")||request.ActorCharacterId!=actor||result.ActorCharacterId!=actor||result.Replayed||request.OperationId==Guid.Empty||
                request.OptionalIdentityWrite!=null||request.OptionalResourceMutation!=null||request.Characters.Count<1||request.Characters.Count>50||!request.Characters.Any(w=>w.CharacterId==actor)||request.Result.Length>4096||!request.Result.SequenceEqual(result.Result))return;
            if(Hash(Encoding.UTF8.GetBytes("s3-qa-physics-v1:"+run+":"+actor.ToString("D")))!="3fb49329d6a9dfef63214469f2cb83461e35f3f38645a09251caa6803289c1c3"||Hash(Encoding.UTF8.GetBytes("s3-qa-physics-v1:"+run+":"+target.ToString("D")))!="e8ab742b589794414e4c82690720ad724aee408e6b13be88703bc3fc20d46788")return;
            var receipt=JObject.Parse(Encoding.UTF8.GetString(request.Result));if(receipt.Properties().Count()!=3||(string)receipt["kind"]!="S3_INTENT_1"||(string)receipt["intent"]!="played-time:"+request.OperationId.ToString("D")||(string)receipt["message"]!="Наигранное время сохранено")return;
            var job=new ShapeJob{World=request.ServerId,Actor=actor,Target=target,Query=query,Commit=request.OperationId,HookThread=Thread.CurrentThread.ManagedThreadId,HookPool=Thread.CurrentThread.IsThreadPoolThread};
            lock(ShapeGate){long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();if(shapePosts>=3||shapePending||shapeLastCommit==request.OperationId||now-shapeLastPost<2000)return;shapePosts++;shapePending=true;shapeLastPost=now;shapeLastCommit=request.OperationId;job.Post=shapePosts;}
            try{shapeContext.Post(_=>{try{ShapeObserve(job);}catch(Exception){}finally{lock(ShapeGate)shapePending=false;}},null);}catch(Exception){lock(ShapeGate)shapePending=false;}
        }
        static bool ShapeHealthy(ExpeditionState state,int ammo)
        {return state!=null&&state.Health==100&&state.Vitals.Life==S2LifeState.Conscious&&!state.Vitals.Sleeping&&state.Vitals.BloodMl==5000&&state.Vitals.Shock==0&&state.Vitals.Pain==0&&state.Vitals.Fractures==0&&state.Vitals.StabilizedFractures==0&&state.Vitals.Bleeding.All(v=>v==0)&&state.Vitals.Parts.Select((v,i)=>v==S2Vitals.Maximum((S2BodyPart)i)).All(v=>v)&&state.Items.Count==18&&state.Money==100000&&state.Ammunition==ammo;}
        static JObject ShapeBody(S1Player player,CharacterController cc)
        {
            var scene=player.gameObject.scene;var physics=scene.GetPhysicsScene();
            return new JObject{["active_self"]=player.gameObject.activeSelf,["active_hierarchy"]=player.gameObject.activeInHierarchy,["spawned"]=player.IsSpawned,["server"]=player.IsServer,
                ["position"]=ShapeVector(player.transform.position),["rotation_euler"]=ShapeVector(player.transform.eulerAngles),["lossy_scale"]=ShapeVector(player.transform.lossyScale),
                ["cc_enabled"]=cc.enabled,["cc_detect_collisions"]=cc.detectCollisions,["cc_layer"]=cc.gameObject.layer,["cc_trigger"]=cc.isTrigger,["cc_height"]=cc.height,["cc_radius"]=cc.radius,["cc_center"]=ShapeVector(cc.center),
                ["cc_skin_width"]=cc.skinWidth,["cc_contact_offset"]=cc.contactOffset,["cc_include_layers"]=cc.includeLayers.value,["cc_exclude_layers"]=cc.excludeLayers.value,
                ["bounds_center"]=ShapeVector(cc.bounds.center),["bounds_size"]=ShapeVector(cc.bounds.size),["scene_name"]=ShapeText(scene.name),["scene_valid"]=scene.IsValid(),["scene_loaded"]=scene.isLoaded,
                ["physics_valid"]=physics.IsValid(),["physics_default"]=physics==Physics.defaultPhysicsScene,["physics_empty"]=physics.IsValid()?physics.IsEmpty():true};
        }
        static JObject ShapeHit(bool found,RaycastHit hit,CharacterController target)
        {
            var row=new JObject{["hit"]=found};if(!found)return row;var player=hit.collider.GetComponentInParent<S1Player>();
            row["name"]=ShapeText(player==null?hit.collider.name:"[player collider]");row["type"]=ShapeText(hit.collider.GetType().Name);row["layer"]=hit.collider.gameObject.layer;
            row["point"]=ShapeVector(hit.point);row["distance"]=hit.distance;row["is_target_cc"]=hit.collider==target;
            if(hit.collider==target){float fraction=target.transform.InverseTransformPoint(hit.point).y/target.height;if(!float.IsFinite(fraction))throw new InvalidDataException();row["hit_fraction"]=fraction;}return row;
        }
        static JObject ShapeRay(string name,Vector3 origin,Vector3 direction,CharacterController target)
        {
            ShapeVector(direction);if(!float.IsFinite(direction.sqrMagnitude)||direction.sqrMagnitude<.0001f)throw new InvalidDataException();direction.Normalize();
            var scene=target.gameObject.scene.GetPhysicsScene();bool global=Physics.Raycast(origin,direction,out var a,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            bool local=scene.Raycast(origin,direction,out var b,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);bool direct=target.Raycast(new Ray(origin,direction),out var c,5);
            return new JObject{["kind"]=name,["origin"]=ShapeVector(origin),["direction"]=ShapeVector(direction),["max_metres"]=5,["global"]=ShapeHit(global,a,target),["target_scene"]=ShapeHit(local,b,target),["direct_cc"]=ShapeHit(direct,c,target),["direct_cc_bypasses_scene_mask"]=true};
        }
        static JObject ShapeOverlap(CharacterController target,bool local)
        {
            var rows=new Collider[16];int count=local?target.gameObject.scene.GetPhysicsScene().OverlapSphere(target.bounds.center,.05f,rows,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore):Physics.OverlapSphereNonAlloc(target.bounds.center,.05f,rows,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            bool contains=false;for(int i=0;i<count&&i<rows.Length;i++)if(rows[i]==target)contains=true;
            return new JObject{["count"]=count,["overflow_or_full"]=count>=rows.Length,["contains_target_cc"]=contains,["radius"]=.05f,["center"]=ShapeVector(target.bounds.center)};
        }
        static void ShapeObserve(ShapeJob job)
        {
            var row=new JObject{["purpose"]=Purpose,["kind"]="no_fire_shape_query_v1",["protocol"]=204,["read_only"]=true,["no_fire"]=true,["runtime_hit_proof"]=false,["sequence"]=job.Post,
                ["world_hash"]=ShapeHash("world",job.World),["actor_hash"]=ShapeHash("actor",job.Actor),["target_hash"]=ShapeHash("target",job.Target),["query_hash"]=ShapeHash("query",job.Query),["natural_commit_hash"]=ShapeHash("commit",job.Commit),
                ["hook_thread_id"]=job.HookThread,["hook_thread_pool"]=job.HookPool,["hook_main_thread"]=job.HookThread==shapeMainThread,["main_thread_id"]=shapeMainThread,["query_thread_id"]=Thread.CurrentThread.ManagedThreadId,["query_thread_pool"]=Thread.CurrentThread.IsThreadPoolThread};
            try{
                if(Thread.CurrentThread.ManagedThreadId!=shapeMainThread)throw new InvalidDataException();
                row["frame_count"]=Time.frameCount;row["time_scale"]=Time.timeScale;row["delta_time"]=Time.deltaTime;row["fixed_delta_time"]=Time.fixedDeltaTime;row["fixed_time"]=Time.fixedTime;row["auto_sync_transforms"]=Physics.autoSyncTransforms;row["simulation_mode"]=Physics.simulationMode.ToString();row["default_physics_valid"]=Physics.defaultPhysicsScene.IsValid();
                var servers=UnityEngine.Object.FindObjectsByType<S1Dedicated>(FindObjectsInactive.Exclude,FindObjectsSortMode.None);if(servers.Length!=1)throw new InvalidDataException();var owner=servers[0];var game=ShapeField(owner,"game") as S1Game;
                if((Guid)ShapeField(owner,"worldId")!=job.World||(bool)ShapeField(owner,"stopping")||game==null||game.Dedicated!=owner||game.Network==null||!game.Network.IsServer||!game.Network.IsListening||game.Network.NetworkConfig.ProtocolVersion!=204)throw new InvalidDataException();
                var sessions=ShapeField(owner,"sessions") as System.Collections.IDictionary;if(sessions==null||sessions.Count<2||sessions.Count>50)throw new InvalidDataException();S1Player actor=null,target=null;int actors=0,targets=0;
                foreach(object session in sessions.Values){Guid id=(Guid)ShapeField(session,"Character");if(id!=job.Actor&&id!=job.Target)continue;
                    var player=ShapeField(session,"Player") as S1Player;var state=ShapeField(session,"State") as ExpeditionState;
                    if(player==null||!player.IsServer||!player.IsSpawned||player.NetworkManager!=game.Network||(bool)ShapeField(session,"Closing")||(bool)ShapeField(session,"Detached")||!ShapeHealthy(state,id==job.Actor?58:60)||player.Shots.Value!=0)throw new InvalidDataException();
                    if(id==job.Actor){actor=player;actors++;}else{target=player;targets++;}}
                if(actors!=1||targets!=1||actor.Avatar==null)throw new InvalidDataException();var ac=actor.GetComponent<CharacterController>();var tc=target.GetComponent<CharacterController>();if(ac==null||tc==null)throw new InvalidDataException();
                row["actor"]=ShapeBody(actor,ac);row["target"]=ShapeBody(target,tc);row["same_gameobject_scene"]=actor.gameObject.scene==target.gameObject.scene;row["same_physics_scene"]=actor.gameObject.scene.GetPhysicsScene()==target.gameObject.scene.GetPhysicsScene();
                Vector3 baseMuzzle=actor.Avatar.ServerEyePosition-Vector3.up*.205f+(Quaternion.Euler(0,actor.Avatar.Yaw.Value,0)*Vector3.right)*.22f;
                Vector3 head=target.transform.position+Vector3.up*(tc.height*.88f),chest=target.transform.position+Vector3.up*(tc.height*.55f);Vector3 ha=(head-baseMuzzle).normalized,ca=(chest-baseMuzzle).normalized;
                Vector3 westBase=actor.Avatar.ServerEyePosition-Vector3.up*.205f+(Quaternion.Euler(0,270,0)*Vector3.right)*.22f;Vector3 wa=(head-westBase).normalized;
                row["server_head_threshold_exclusive"]=.84f;row["planned_west_yaw_degrees"]=270;row["planned_west_is_counterfactual_geometry_only"]=true;
                row["rays"]=new JArray(ShapeRay("recorded_launch_ray",new Vector3(9.881071f,1.58342218f,-7.766903f),new Vector3(-744.9319f,86.72756f,7.4065485f),tc),
                    ShapeRay("current_head_geometry_088",baseMuzzle+ha*1.37f,ha,tc),ShapeRay("planned_west_yaw270_head_geometry_088",westBase+wa*1.37f,wa,tc),ShapeRay("current_chest_geometry",baseMuzzle+ca*1.37f,ca,tc));row["overlap_global"]=ShapeOverlap(tc,false);row["overlap_target_scene"]=ShapeOverlap(tc,true);
            }catch(Exception exception){row["diagnostic_error"]=ShapeText(exception.GetType().Name);}
            string encoded=row.ToString(Formatting.None);if(Encoding.UTF8.GetByteCount("S3_QA_SHAPE_QUERY "+encoded)>16384)encoded=new JObject{["purpose"]=Purpose,["kind"]="no_fire_shape_query_v1",["query_hash"]=ShapeHash("query",job.Query),["sequence"]=job.Post,["diagnostic_error"]="ROW_LIMIT16K"}.ToString(Formatting.None);
            Console.WriteLine("S3_QA_SHAPE_QUERY "+encoded);
        }
#endif
        internal static void AfterStoreSuccess(WorldTransaction request,WorldTransactionResult result)
        {
#if UNITY_SERVER
            try{ShapeNaturalSave(request,result);}catch(Exception){}
#endif
            var c=Enabled(request.ServerId);if(c==null||request.ActorCharacterId!=c.Actor||result.ActorCharacterId!=c.Actor||!result.Result.SequenceEqual(request.Result)||!Receipt(request,out var action,out var aim))return;
            bool loseResponse=false;
            lock(Gate){
                Arm(c);var intent=new IntentValue{Action=action,Payload=Payload(action,aim)};Emit(c,"store_success",request.OperationId,intent,replayed:result.Replayed);
                if(request.OperationId==c.Load&&action==ExpeditionAction.LoadFixedRound&&!result.Replayed)loadCommitted=true;
                if(sequence<TraceLimit&&request.OperationId==c.Fire&&action==ExpeditionAction.Fire&&!result.Replayed&&ActualFire(request,c)&&Interlocked.CompareExchange(ref injected,1,0)==0){Emit(c,"fault_after_real_commit",request.OperationId,intent);loseResponse=true;}
            }
            if(loseResponse)throw new IOException("S3_QA_AFTER_REAL_FIRE_COMMIT_RESPONSE_LOST");
        }
        internal static bool SuppressAck(Guid actor,Guid operation,byte result)
        {
            var c=configuration;if(c==null||Enabled(c.Server)==null||actor!=c.Actor)return false;
            lock(Gate){if(sequence>=TraceLimit||operation!=c.Load||result!=1||!loadCommitted||!Intents.TryGetValue(operation,out var intent)||intent.Action!=ExpeditionAction.LoadFixedRound||Interlocked.CompareExchange(ref dropped,1,0)!=0)return false;
                Emit(c,"weapon_ack_suppressed",operation,intent,result);return true;}
        }
        internal static void Ack(Guid actor,Guid operation,byte result)
        {
            var c=configuration;if(c==null||Enabled(c.Server)==null||actor!=c.Actor)return;
            lock(Gate){if(Intents.TryGetValue(operation,out var intent))Emit(c,"weapon_ack",operation,intent,result);}
        }
        internal static void Launch(Guid world,Guid actor,Guid operation)
        {
            var c=Enabled(world);if(c==null||actor!=c.Actor)return;
            lock(Gate){if(Intents.TryGetValue(operation,out var intent)&&intent.Action==ExpeditionAction.Fire)Emit(c,"launch",operation,intent,source:operation);}
        }
#else
        internal static void Intent(Guid world,Guid actor,Guid operation,ExpeditionAction action,Vector3 aim){}
        internal static void AfterStoreSuccess(WorldTransaction request,WorldTransactionResult result){}
        internal static bool SuppressAck(Guid actor,Guid operation,byte result)=>false;
        internal static void Ack(Guid actor,Guid operation,byte result){}
        internal static void Launch(Guid world,Guid actor,Guid operation){}
#endif
    }
}
