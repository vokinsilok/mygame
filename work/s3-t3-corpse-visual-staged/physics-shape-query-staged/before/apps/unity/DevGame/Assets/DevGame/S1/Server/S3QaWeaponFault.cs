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
