#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Checkpoints;
using DevGame.CheckpointRecovery;
using DevGame.Prototype.Core;
using DevGame.V01.Admission.Dedicated;
using DevGame.V01.Runtime.Vitals;
using DevGame.V01.Vitals;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.V01.Gameplay.Server
{
    public sealed partial class GameplayCheckpointHost
    {
        ActorLifecycleCoordinator Coordinator=>GetComponent<ActorLifecycleCoordinator>();
        async Task<LifeCheckpointLoad> LoadLifeAsync(Session s,CancellationToken token)
        {
            var loaded=await Coordinator.RunLifeTransitionAsync(s.Actor,()=>s.Actor.Api.LoadLifeCheckpointAsync(codec,codec.PrepareLoad(s.Binding,s.Actor.State.CharacterId),token),token);
            await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);return loaded;
        }
        async Task<LifeIntentReceipt> SendLifeAsync(Session session,LifeIntent intent,CancellationToken token)
        {
            await lifeIntents.PersistAsync(intent,JournalDeadline,token);
            Report("LIFE_INTENT_PERSISTED",new JObject{["operation_id"]=intent.OperationId.ToString("D"),["kind"]=intent.Kind.ToString(),["request_sha256"]=intent.RequestSha256});
            return await Coordinator.RunLifeTransitionAsync(session.Actor,async()=>
            {
                for(int attempt=0;attempt<3;attempt++)
                {
                    if(!session.Actor.CanPersist())throw new InvalidOperationException("LIFE_AUTHORITY_LOST");
                    try
                    {
                        Report("LIFE_HTTP_SEND",new JObject{["operation_id"]=intent.OperationId.ToString("D"),["kind"]=intent.Kind.ToString(),["request_sha256"]=intent.RequestSha256});
                        var reply=await session.Actor.Api.SendLifeIntentAsync(intent,token);
                        var receipt=await lifeIntents.RecordReceiptAsync(intent.OperationId,reply.Status,reply.GetBytes(),JournalDeadline,token);
                        if(receipt.IsTerminal)
                        {
                            await lifeIntents.CleanupAsync(intent.OperationId,JournalDeadline,token);
                            Report("LIFE_INTENT_CONFIRMED",new JObject{["operation_id"]=intent.OperationId.ToString("D"),["kind"]=intent.Kind.ToString(),["phase"]=receipt.Code});
                            return receipt;
                        }
                        throw new InvalidOperationException("LIFE_INTENT_RETAINED_"+receipt.Code);
                    }
                    catch(CharacterRuntimeException error) when(error.Outcome=="unknown"&&attempt<2)
                    {Report("LIFE_INTENT_UNKNOWN",new JObject{["operation_id"]=intent.OperationId.ToString("D"),["reason"]=error.Code});await Task.Delay(100,token);}
                }
                throw new InvalidOperationException("LIFE_INTENT_RECONCILIATION_REQUIRED");
            },token);
        }
        async Task<RuntimeLifeState> WaitLifeAsync(Session s,bool activation,CancellationToken token)
        {
            double until=Time.realtimeSinceStartupAsDouble+10;
            while(true)
            {
                await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);
                var state=await Coordinator.RunLifeTransitionAsync(s.Actor,()=>s.Actor.Api.RuntimeLifeStatusAsync(codec,s.Binding,s.Actor.State.CharacterId,s.Life,s.LifeRevision,token),token);
                await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);
                if(activation?state.Ready:state.Initialized)return state;
                if(state.Phase=="DEAD"||Time.realtimeSinceStartupAsDouble>=until)throw new InvalidOperationException(activation?"LIFE_INVENTORY_ACTIVATION_REQUIRED":"LIFE_INVENTORY_INITIALIZATION_REQUIRED");
                await Task.Delay(100,token);
            }
        }
        async Task PrepareLifeAsync(Session s,CancellationToken token)
        {
            LifeCheckpointLoad loaded;
            try{loaded=await LoadLifeAsync(s,token);}
            catch(CharacterRuntimeException error) when(error.Code=="LIFE_INITIALIZATION_REQUIRED"&&error.Outcome=="rejected")
            {
                await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);
                await SendLifeAsync(s,CharacterRuntimeClient.PrepareFirstLife(codec,s.Binding,s.Actor.State.CharacterId,Guid.NewGuid()),token);
                loaded=await LoadLifeAsync(s,token);
            }
            await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);
            s.Life=loaded.Life;s.LifeRevision=loaded.LifeRevision;
            if(loaded.Phase=="DEAD")throw new InvalidOperationException("CHARACTER_DEAD");
            if(loaded.Phase=="SPAWN_PENDING")
            {
                await WaitLifeAsync(s,false,token);
                var policy=ReadSpawnPolicy(s);
                CheckpointCapture initial=loaded.Capture;
                if(initial==null)
                {
                    var point=(JObject)policy["values"]["spawn_points"][(string)policy["selected"]];
                    var position=new Vector3((float)decimal.Parse((string)point["x"],CultureInfo.InvariantCulture),(float)decimal.Parse((string)point["y"],CultureInfo.InvariantCulture),(float)decimal.Parse((string)point["z"],CultureInfo.InvariantCulture));
                    position=await GroundSpawnAsync(s,position,true,token);
                    var snapshot=new VitalsEngine(Configuration.Vitals).Create().Capture();
                    var values=policy["values"]["initial_vitals"];
                    snapshot.Health=decimal.Parse((string)values["health"],CultureInfo.InvariantCulture);snapshot.Stamina=decimal.Parse((string)values["stamina"],CultureInfo.InvariantCulture);
                    snapshot.Hunger=decimal.Parse((string)values["hunger"],CultureInfo.InvariantCulture);snapshot.Thirst=decimal.Parse((string)values["thirst"],CultureInfo.InvariantCulture);
                    initial=codec.Capture(new VitalsRuntimeCapture{Snapshot=snapshot},CheckpointPose.Position(position),new DecimalRotation(0,0,0,1));
                }
                else await GroundSpawnAsync(s,CheckpointPose.RestorePosition(initial),false,token);
                if(initial.Restore().Snapshot.Health<=0)throw new InvalidOperationException("LEGACY_DEAD_RECONCILIATION_REQUIRED");
                var confirmed=await SendLifeAsync(s,CharacterRuntimeClient.PrepareConfirmLife(codec,s.Binding,s.Actor.State.CharacterId,Guid.NewGuid(),s.Life,s.LifeRevision,(string)policy["selected"],(string)policy["values"]["world_policy_revision"],initial,true),token);
                s.LifeRevision=confirmed.LifeRevision;
                loaded=await LoadLifeAsync(s,token);
                if(loaded.Life.Id!=s.Life.Id||loaded.Life.Epoch!=s.Life.Epoch||loaded.LifeRevision!=s.LifeRevision)throw new InvalidOperationException("LIFE_LOAD_CHANGED");
            }
            if(loaded.Phase!="ALIVE"||!loaded.Present)throw new InvalidOperationException("LIFE_CANONICAL_NOT_ALIVE");
            s.Last=s.Committed=loaded.Capture;s.Revision=loaded.Revision;s.Sequence=loaded.StateSequence;
            await WaitLifeAsync(s,true,token);
            Report("LIFE_ACTIVATE_READY",Row(s));
        }
        JObject ReadSpawnPolicy(Session s)
        {
            string path=GameplayNetworkGame.Arg("--life-policy");
            if(Configuration.Environment!="test"||string.IsNullOrWhiteSpace(path))throw new InvalidOperationException("LIFE_TRUSTED_POLICY_REQUIRED");
            var file=new FileInfo(Path.GetFullPath(path));if(!file.Exists||file.Length>16384)throw new InvalidOperationException("LIFE_POLICY_SIZE");
            var policy=JObject.Parse(File.ReadAllText(file.FullName));
            var format=JObject.Parse(Encoding.UTF8.GetString(codec.PrepareLoad(s.Binding,s.Actor.State.CharacterId).GetBytes()))["format"];
            if(!JToken.DeepEquals(policy["format"],format)||(string)policy["values"]?["tag"]!="TEST_ONLY")throw new InvalidOperationException("LIFE_POLICY_BINDING");
            var points=policy["values"]?["spawn_points"] as JObject;
            if(points==null||points.Count<1||points.Count>Capacity)throw new InvalidOperationException("LIFE_POLICY_POINT");
            string selected=points.Properties().OrderBy(p=>p.Name,StringComparer.Ordinal).ElementAt((int)(s.Actor.Client%(ulong)points.Count)).Name;
            if(!(policy["values"]?["spawn_points"]?[selected] is JObject))throw new InvalidOperationException("LIFE_POLICY_POINT");
            policy["selected"]=selected;return policy;
        }
        async Task<Vector3> GroundSpawnAsync(Session s,Vector3 position,bool project,CancellationToken token)
        {
            if(!s.RestoreReserved){Game.entry.Targets.Reserve(s.Actor.Connection,position);s.RestoreReserved=true;}
            double until=Time.realtimeSinceStartupAsDouble+15;
            while(!World.IsCollisionReady(position,.5f))
            {await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);if(Time.realtimeSinceStartupAsDouble>=until)throw new InvalidOperationException("LIFE_GROUND_TIMEOUT");await Task.Delay(25,token);}
            await Coordinator.WaitForLifeAuthorityAsync(s.Actor,token);
            Physics.SyncTransforms();
            if(!Physics.Raycast(position+Vector3.up*.1f,Vector3.down,out var hit,4,~0,QueryTriggerInteraction.Ignore))throw new InvalidOperationException("LIFE_GROUND_MISSING");
            if(project)position.y=hit.point.y;
            if(Physics.CheckCapsule(position+Vector3.up*.4f,position+Vector3.up*1.4f,.3f,~0,QueryTriggerInteraction.Ignore)||!s.Actor.IsCurrent())throw new InvalidOperationException("LIFE_GROUND_BLOCKED");
            Report("LIFE_GROUND_VALIDATED",new JObject{["character_id"]=s.Actor.State.CharacterId.ToString("D"),["legacy"]=!project,["x"]=position.x,["y"]=position.y,["z"]=position.z,["support_y"]=hit.point.y});return position;
        }
        void OnServerDeath(Session s,PrototypeAvatar avatar,ServerDeath death)
        {
            if(s.Dead)return;
            s.Dead=true;avatar.StopServerSimulation();
            s.Last=codec.Capture(death.Capture(),CheckpointPose.Position(avatar.transform.position),CheckpointPose.Rotation(avatar.transform.rotation));s.LastAt=Time.realtimeSinceStartupAsDouble;s.LastAtUnixMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Report("LIFE_SERVER_DIED",new JObject{["character_id"]=s.Actor.State.CharacterId.ToString("D"),["death_id"]=death.DeathId.ToString("D"),["cause"]=death.CauseCode,["simulation_tick"]=death.SimulationTick});
            s.DeathWork=PersistDeathAsync(s,death);
        }
        async Task<bool> PersistDeathAsync(Session s,ServerDeath death)
        {
            try
            {
                if(s.Work!=null&&!s.Work.IsCompleted)await s.Work;
                if(s.Life==null)throw new InvalidOperationException("LIFE_DEATH_PROTOCOL_REQUIRED");
                var pending=s.Pending==null?Array.Empty<PendingCheckpoint>():new[]{s.Pending};
                // SAVE мог уже быть отправлен. Его exact ID/digest остаётся в death obligation.
                var intent=CharacterRuntimeClient.PrepareDeath(codec,s.Binding,s.Actor.State.CharacterId,Guid.NewGuid(),s.Life,s.LifeRevision,death.DeathId,death.CauseCode,death.Source,death.SimulationTick,s.Last,s.Committed,pending);
                var receipt=await SendLifeAsync(s,intent,life.Token);s.LifeRevision=receipt.LifeRevision;s.DeathCommitted=true;
                Coordinator.CloseDeadActor(s.Actor);return true;
            }
            catch(Exception error){Report("LIFE_DEATH_UNRESOLVED",new JObject{["character_id"]=s.Actor.State.CharacterId.ToString("D"),["reason"]=error.Message});return false;}
        }
    }
}
#endif
