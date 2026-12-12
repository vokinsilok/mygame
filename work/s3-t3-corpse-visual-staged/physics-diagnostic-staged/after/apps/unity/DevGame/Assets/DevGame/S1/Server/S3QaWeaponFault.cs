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
        internal static void AfterStoreSuccess(WorldTransaction request,WorldTransactionResult result)
        {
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
#if UNITY_SERVER
        static int physicsDiagnosticOnce;
        static object PhysicsField(object value,string name)
        {return value?.GetType().GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic)?.GetValue(value);}
        static JObject PhysicsVector(Vector3 value)
        {if(!float.IsFinite(value.x)||!float.IsFinite(value.y)||!float.IsFinite(value.z))throw new InvalidDataException();return new JObject{["x"]=value.x,["y"]=value.y,["z"]=value.z};}
        static string PhysicsText(string value)
        {value=System.Text.RegularExpressions.Regex.Replace(value??"","[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}|[0-9a-fA-F]{32}","[id]");return value.Length>128?value.Substring(0,128):value;}
        static string PhysicsHash(string run,string kind,Guid id)=>Hash(Encoding.UTF8.GetBytes("s3-qa-physics-v1:"+run+":"+kind+":"+id.ToString("D")));
        static JObject PhysicsBody(S1Player player)
        {
            var cc=player.GetComponent<CharacterController>();if(cc==null||player.Avatar==null)throw new InvalidDataException();
            return new JObject{["authoritative_server_component"]=player.IsServer,["spawned"]=player.IsSpawned,["position"]=PhysicsVector(player.transform.position),
                ["scale"]=PhysicsVector(player.transform.localScale),["yaw"]=player.Avatar.Yaw.Value,["eye"]=PhysicsVector(player.Avatar.ServerEyePosition),
                ["cc_enabled"]=cc.enabled,["cc_layer"]=cc.gameObject.layer,["cc_trigger"]=cc.isTrigger,["cc_height"]=cc.height,["cc_radius"]=cc.radius,
                ["cc_center"]=PhysicsVector(cc.center),["cc_skin_width"]=cc.skinWidth,["bounds_center"]=PhysicsVector(cc.bounds.center),["bounds_size"]=PhysicsVector(cc.bounds.size)};
        }
        static void PhysicsDiagnostic(Guid world,Guid actor,Guid operation)
        {
            const string run="4ecfdf74f82b4ea8aef81413cc001ef4",server="627b1fae-7420-4177-9128-3ad5e7bab657";
            if(!Debug.isDebugBuild||Env("DEVGAME_SYNTHETIC_TEST")!="1"||Env("DEVGAME_S3_QA_PURPOSE")!=Purpose||
                Env("DEVGAME_S3_QA_RUN_NAME")!="t3-visual-corpse-s3b-r1"||Env("DEVGAME_S3_QA_RUN_ID")!=run||Env("DOTNET_ENVIRONMENT")!="Development"||
                Array.IndexOf(Environment.GetCommandLineArgs(),"--s1-server")<0||S1Game.Version!="s3.0.0-dev"||
                (Env("DEVGAME_S3_QA_WEAPON_FAULT")!=""&&Env("DEVGAME_S3_QA_WEAPON_FAULT")!="0")||
                (Env("DEVGAME_COMMON_URL")!="http://host.docker.internal:5280"&&Env("DEVGAME_COMMON_URL")!="http://127.0.0.1:5280")||
                world.ToString("D")!=server||Env("DEVGAME_S3_QA_SERVER_ID")!=server||Env("DEVGAME_WORLD_ID")!=server||Env("DEVGAME_SERVER_ID")!=server||
                !Id(Env("DEVGAME_S3_QA_PHYSICS_ACTOR"),out var selected)||selected!=actor||
                !Id(Env("DEVGAME_S3_QA_PHYSICS_TARGET"),out var target)||target==actor||
                !Id(Env("DEVGAME_S3_QA_PHYSICS_OPERATION"),out var exact)||exact!=operation||Arg("--s3-qa-physics-diagnostic")!=exact.ToString("D"))return;
            if(Hash(Encoding.UTF8.GetBytes("s3-qa-physics-v1:"+run+":"+actor.ToString("D")))!="3fb49329d6a9dfef63214469f2cb83461e35f3f38645a09251caa6803289c1c3"||
                Hash(Encoding.UTF8.GetBytes("s3-qa-physics-v1:"+run+":"+target.ToString("D")))!="e8ab742b589794414e4c82690720ad724aee408e6b13be88703bc3fc20d46788"||Interlocked.CompareExchange(ref physicsDiagnosticOnce,1,0)!=0)return;
            var row=new JObject{["purpose"]=Purpose,["kind"]="launch_first_collider_readonly_v1",["protocol"]=204,["read_only"]=true,["runtime_ballistics_proof"]=false,
                ["run_hash"]=Hash(Encoding.UTF8.GetBytes("s3-qa-physics-run-v1:"+run)),["world_hash"]=PhysicsHash(run,"world",world),["actor_hash"]=PhysicsHash(run,"actor",actor),
                ["target_hash"]=PhysicsHash(run,"target",target),["operation_hash"]=PhysicsHash(run,"operation",operation),["unix_ms"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),["frame"]=Time.frameCount};
            try{
                var servers=UnityEngine.Object.FindObjectsByType<S1Dedicated>(FindObjectsInactive.Exclude,FindObjectsSortMode.None);
                if(servers.Length!=1)throw new InvalidDataException();var owner=servers[0];var game=PhysicsField(owner,"game") as S1Game;
                if((Guid)PhysicsField(owner,"worldId")!=world||(bool)PhysicsField(owner,"stopping")||game==null||game.Dedicated!=owner||game.Network==null||!game.Network.IsServer||!game.Network.IsListening||game.Network.NetworkConfig.ProtocolVersion!=204)throw new InvalidDataException();
                var rounds=PhysicsField(owner,"rounds") as System.Collections.IList;var sessions=PhysicsField(owner,"sessions") as System.Collections.IDictionary;
                if(rounds==null||rounds.Count<1||rounds.Count>64||sessions==null||sessions.Count<2||sessions.Count>50)throw new InvalidDataException();
                object round=null;int matches=0;foreach(object candidate in rounds)if((Guid)PhysicsField(candidate,"Operation")==operation&&(Guid)PhysicsField(candidate,"Shooter")==actor){round=candidate;matches++;}
                if(matches!=1)throw new InvalidDataException();S1Player shooter=null,victim=null;int shooterMatches=0,targetMatches=0;
                foreach(object session in sessions.Values){Guid id=(Guid)PhysicsField(session,"Character");if(id!=actor&&id!=target)continue;
                    var player=PhysicsField(session,"Player") as S1Player;if(player==null||!player.IsServer||!player.IsSpawned||player.NetworkManager!=game.Network||(bool)PhysicsField(session,"Closing")||(bool)PhysicsField(session,"Detached"))throw new InvalidDataException();
                    if(id==actor){shooter=player;shooterMatches++;}else{victim=player;targetMatches++;}}
                if(shooterMatches!=1||targetMatches!=1)throw new InvalidDataException();Vector3 origin=(Vector3)PhysicsField(round,"Position"),velocity=(Vector3)PhysicsField(round,"Velocity");
                row["round_origin"]=PhysicsVector(origin);row["round_velocity"]=PhysicsVector(velocity);if(!float.IsFinite(velocity.sqrMagnitude)||velocity.sqrMagnitude<=0)throw new InvalidDataException();
                row["shooter"]=PhysicsBody(shooter);row["target"]=PhysicsBody(victim);row["auto_sync_transforms"]=Physics.autoSyncTransforms;row["ray_max_metres"]=5;
                bool found=Physics.Raycast(origin,velocity.normalized,out RaycastHit hit,5,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);row["ray_hit"]=found;
                if(found){var player=hit.collider.GetComponentInParent<S1Player>();string name=player==null?hit.collider.name:"[player collider]";
                    row["first_collider"]=new JObject{["name"]=PhysicsText(name),["type"]=PhysicsText(hit.collider.GetType().Name),["layer"]=hit.collider.gameObject.layer,["enabled"]=hit.collider.enabled,["trigger"]=hit.collider.isTrigger,
                        ["point"]=PhysicsVector(hit.point),["distance"]=hit.distance,["is_target_player"]=player==victim,["is_shooter_player"]=player==shooter,["is_target_cc"]=hit.collider==victim.GetComponent<CharacterController>()};}
            }catch(Exception exception){row["diagnostic_error"]=PhysicsText(exception.GetType().Name);}
            string encoded=row.ToString(Formatting.None);if(Encoding.UTF8.GetByteCount("S3_QA_PHYSICS_TRACE "+encoded)>16384)
                encoded=new JObject{["purpose"]=Purpose,["kind"]="launch_first_collider_readonly_v1",["operation_hash"]=PhysicsHash(run,"operation",operation),["diagnostic_error"]="ROW_LIMIT16K"}.ToString(Formatting.None);
            Debug.Log("S3_QA_PHYSICS_TRACE "+encoded);
        }
#endif
        internal static void Launch(Guid world,Guid actor,Guid operation)
        {
#if UNITY_SERVER
            if(Env("DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC")=="1")try{PhysicsDiagnostic(world,actor,operation);}catch(Exception){}
#endif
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
