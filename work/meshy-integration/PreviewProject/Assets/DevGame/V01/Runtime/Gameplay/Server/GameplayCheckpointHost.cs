#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Collections.Generic;
using System.IO;
using DevGame.CheckpointRecovery;
using DevGame.V01.Admission.Dedicated;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.Checkpoints;
using DevGame.Prototype.Core;
using DevGame.V01.Runtime.Vitals;
using DevGame.V01.Vitals;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.Gameplay.Server
{
    public sealed partial class GameplayCheckpointHost:MonoBehaviour,IActorGameHost
    {
        public GameplayNetworkGame Game;
        public CheckpointConfiguration Configuration;
        readonly Dictionary<Guid,Session> sessions=new Dictionary<Guid,Session>();
        CheckpointCodec codec;readonly CancellationTokenSource life=new CancellationTokenSource();
        DurableCheckpointJournal journal;
        DurableLifeIntentStore lifeIntents;
        CharacterRuntimeClient observerApi;
        RuntimeBinding currentRuntime;
        Func<bool> runtimeCurrent;
        Task recovery=Task.CompletedTask;
        bool recoveryFault;
        readonly System.Random retryJitter=new System.Random();
        static readonly TimeSpan JournalDeadline=TimeSpan.FromSeconds(5);
        public async Task InitializeRecoveryAsync(CharacterRuntimeClient api,RuntimeBinding current,Func<bool> isCurrent,CancellationToken token)
        {
            if(journal!=null||Configuration==null)throw new InvalidOperationException("JOURNAL_INIT_CONFIG");
            codec=new CheckpointCodec(Configuration);observerApi=api;currentRuntime=current;runtimeCurrent=isCurrent;
            string path=GameplayNetworkGame.Arg("--checkpoint-journal")??Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Game.Output)),"checkpoint-journal-"+Configuration.ServerId);
            journal=await DurableCheckpointJournal.OpenAsync(new JournalOptions(Path.GetFullPath(path),Configuration.Environment,Configuration.ServerId),JournalDeadline,token);
            lifeIntents=await DurableLifeIntentStore.OpenAsync(Path.GetFullPath(path)+"-life",Configuration.Environment,Configuration.ServerId,codec,JournalDeadline,token);
            var snapshot=await journal.SnapshotAsync(JournalDeadline,token);
            foreach(var entry in snapshot.Entries)CharacterRuntimeClient.ValidatePendingCapture(codec,entry.Pending);
            var retainedLife=await lifeIntents.SnapshotAsync(JournalDeadline,token);
            foreach(var entry in retainedLife)if(entry.HasReceipt)await lifeIntents.CleanupAsync(entry.Intent.OperationId,JournalDeadline,token);
            Report("CHECKPOINT_JOURNAL_READY",new JObject{["pending_count"]=snapshot.Entries.Count,["runtime_id"]=current.RuntimeId.ToString("D")});
            recovery=RecoverRetainedAsync();
        }
        async Task RecoverRetainedAsync()
        {
            int failures=0;
            try
            {
                while(!life.IsCancellationRequested)
                {
                    int delay=failures==0?250:Math.Min(30000,(int)(1000*(1<<Math.Min(failures-1,5))*(.8+retryJitter.NextDouble()*.4)));
                    await Task.Delay(delay,life.Token);
                    if(runtimeCurrent==null||!runtimeCurrent())continue;
                    var snapshot=await journal.SnapshotAsync(JournalDeadline,life.Token);
                    bool unknown=false;
                    foreach(var entry in snapshot.Entries)
                    {
                        if(!runtimeCurrent())break;
                        Session owner=null;
                        foreach(var session in sessions.Values)if(session.Pending?.OperationId==entry.Pending.OperationId){owner=session;break;}
                        if(owner!=null&&(owner.Actor.CanPersist()||(owner.Work!=null&&!owner.Work.IsCompleted)))continue;
                        try
                        {
                            if(!entry.HasTerminalProof)
                            {
                                CharacterRuntimeClient.ValidatePendingCapture(codec,entry.Pending);
                                var reply=await observerApi.ReconcileAsync(entry.Pending,currentRuntime,life.Token);
                                if(!runtimeCurrent()){unknown=true;continue;}
                                var proof=await journal.RecordProofAsync(entry.Pending.OperationId,reply.Status,reply.GetBytes(),JournalDeadline,life.Token);
                                Report("CHECKPOINT_RECOVERY_PROOF",new JObject{["operation_id"]=entry.Pending.OperationId.ToString("D"),["kind"]=proof.Kind.ToString(),["request_sha256"]=entry.Pending.RequestSha256});
                                if(!proof.IsTerminal){unknown=true;continue;}
                            }
                            await journal.CleanupAsync(entry.Pending.OperationId,JournalDeadline,life.Token);
                            if(owner!=null){owner.Pending=null;owner.PendingCapture=null;sessions.Remove(owner.Actor.Connection);}
                            Report("CHECKPOINT_RECOVERY_CLEANED",new JObject{["operation_id"]=entry.Pending.OperationId.ToString("D")});
                        }
                        catch(OperationCanceledException) when(life.IsCancellationRequested){throw;}
                        catch(Exception e){unknown=true;Report("CHECKPOINT_RECOVERY_PENDING",new JObject{["operation_id"]=entry.Pending.OperationId.ToString("D"),["reason"]=e.Message});}
                    }
                    failures=unknown?Math.Min(failures+1,6):0;
                }
            }
            catch(OperationCanceledException) when(life.IsCancellationRequested){}
            catch(Exception e){recoveryFault=true;Report("CHECKPOINT_RECOVERY_STORE_FAILED",new JObject{["reason"]=e.Message});}
        }
        public async Task ShutdownRecoveryAsync()
        {
            life.Cancel();await recovery;
            if(journal!=null)await journal.ShutdownAsync(JournalDeadline);
            if(lifeIntents!=null)await lifeIntents.ShutdownAsync(JournalDeadline);
        }
        sealed class Session
        {
            public ActorHandle Actor;public CheckpointBinding Binding;public CheckpointCapture Last,Committed,PendingCapture;
            public PendingCheckpoint Pending;public CharacterLifeReference Life;public long LifeRevision;public long Revision,Sequence,LastAtUnixMs,PendingAtUnixMs;public double ConfirmedAt,LastAt,PendingAt;public Task<bool> Work,DeathWork;public bool SavePaused,WasSpawned,Dead,DeathCommitted,RestoreReserved;
        }
        public NetworkManager Manager=>Game.Manager;
        public IPrototypeWorldStreaming World=>Game.entry.World;
        public bool Finished=>Game.Finished;
        public int Capacity=>2;
        public bool CanSimulate(ActorHandle actor)=>!sessions.TryGetValue(actor.Connection,out var s)||(!s.Dead&&Time.realtimeSinceStartupAsDouble-s.ConfirmedAt<20);
        public void Report(string code,JObject detail=null)=>Game.Report(code,detail);
        public void StartServer(string certificate,string key,Action<NetworkManager.ConnectionApprovalRequest,NetworkManager.ConnectionApprovalResponse> approval)=>Game.StartServer(certificate,key,approval);
        public void Finish()=>Game.Finish();
        public Task BeforeSpawnAsync(CancellationToken token)=>Task.CompletedTask;
        public async Task PrepareAsync(ActorHandle actor,CancellationToken token)
        {
            if(Configuration==null)throw new InvalidOperationException("CHECKPOINT_CONFIG_REQUIRED");
            codec=codec??new CheckpointCodec(Configuration);
            if(journal==null||!journal.IsReady||lifeIntents==null||!lifeIntents.IsReady||recoveryFault)throw new InvalidOperationException("CHECKPOINT_JOURNAL_NOT_READY");
            var snapshot=await journal.SnapshotAsync(JournalDeadline,token);
            if(!snapshot.CanAdmit(actor.State.CharacterId))
            {Report("CHECKPOINT_RECONCILIATION_REQUIRED",new JObject{["character_id"]=actor.State.CharacterId.ToString("D")});throw new InvalidOperationException("CHECKPOINT_RECONCILIATION_REQUIRED");}
            var retainedLife=await lifeIntents.SnapshotAsync(JournalDeadline,token);
            foreach(var entry in retainedLife)if(entry.Intent.CharacterId==actor.State.CharacterId)
            {Report("LIFE_INTENT_RECONCILIATION_REQUIRED",new JObject{["character_id"]=actor.State.CharacterId.ToString("D"),["operation_id"]=entry.Intent.OperationId.ToString("D")});throw new InvalidOperationException("LIFE_INTENT_RECONCILIATION_REQUIRED");}
            await Coordinator.WaitForLifeAuthorityAsync(actor,token);
            var b=actor.Binding;var a=actor.State;
            // Неизвестная запись принадлежит персонажу, а не сменившемуся connection ID.
            // Удерживаем исходную operation/body до явной сверки; новый вход её не обходит.
            foreach(var previous in sessions.Values)
                if(previous.Pending!=null&&previous.Actor.State.CharacterId==a.CharacterId)
                {
                    Report("CHECKPOINT_RECONCILIATION_REQUIRED",new JObject{["character_id"]=a.CharacterId.ToString("D"),["operation_id"]=previous.Pending.OperationId.ToString()});
                    throw new InvalidOperationException("CHECKPOINT_RECONCILIATION_REQUIRED");
                }
            if(sessions.Count>=Capacity)throw new InvalidOperationException("CHECKPOINT_PENDING_CAPACITY");
            var s=new Session {Actor=actor,Binding=new CheckpointBinding(Configuration,b.RuntimeId,b.LeaseId,b.Generation,b.Epoch,b.Release,b.Profile,actor.Connection,a.CharacterSessionId,a.Epoch)};
            sessions.Add(actor.Connection,s);
            CheckpointResult result=null;
            bool lifeMode=GameplayNetworkGame.Arg("--checkpoint-life")=="1";
            if(lifeMode)
            {
                await PrepareLifeAsync(s,token);
            }
            if(!lifeMode)result=await Coordinator.RunLifeTransitionAsync(actor,()=>actor.Api.CheckpointAsync(codec,codec.PrepareLoad(s.Binding,a.CharacterId),token),token);
            await Coordinator.WaitForLifeAuthorityAsync(actor,token);
            if(lifeMode){}
            else if(result.Kind==CheckpointResultKind.Present){s.Last=s.Committed=result.Capture;s.Revision=result.Revision;s.Sequence=result.Sequence;}
            else if(result.Kind==CheckpointResultKind.Absent)
            {
                var c=Configuration.Vitals;var initial=new VitalsRuntimeCapture{Snapshot=new VitalsEngine(c).Create().Capture()};
                s.Last=codec.Capture(initial,CheckpointPose.Position(Game.entry.Layout.SpawnPosition+new Vector3((actor.Client%2)*3,0,0)),new DecimalRotation(0,0,0,1));
            }
            else throw new InvalidOperationException("LOAD_RESULT");
            if(s.Last.Restore().Snapshot.Health==0){Report("CHARACTER_DEAD",Row(s));throw new InvalidOperationException("CHARACTER_DEAD");}
            var position=CheckpointPose.RestorePosition(s.Last);CheckpointPose.RestoreYaw(s.Last);
            if(!s.RestoreReserved){Game.entry.Targets.Reserve(actor.Connection,position);s.RestoreReserved=true;}
            double until=Time.realtimeSinceStartupAsDouble+15;
            while(!World.IsCollisionReady(position,.5f))
            {await Coordinator.WaitForLifeAuthorityAsync(actor,token);if(Time.realtimeSinceStartupAsDouble>=until)throw new InvalidOperationException("RESTORE_COLLISION_TIMEOUT");await Task.Delay(25,token);}
            await Coordinator.WaitForLifeAuthorityAsync(actor,token);
            Physics.SyncTransforms();
            if(!Physics.Raycast(position+Vector3.up*.1f,Vector3.down,out var hit,4,~0,QueryTriggerInteraction.Ignore)||Physics.CheckCapsule(position+Vector3.up*.4f,position+Vector3.up*1.4f,.3f,~0,QueryTriggerInteraction.Ignore))throw new InvalidOperationException("RESTORE_POSITION_BLOCKED");
            if(!actor.IsCurrent())throw new InvalidOperationException("RESTORE_AUTHORITY_LOST");
            s.ConfirmedAt=s.LastAt=Time.realtimeSinceStartupAsDouble;s.LastAtUnixMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if(!lifeMode&&result.Kind==CheckpointResultKind.Absent&&!await Save(s,token))throw new InvalidOperationException("INITIAL_SAVE_NOT_CONFIRMED");
            Report("CHECKPOINT_PREPARED",Row(s));
        }
        public async Task BeforeSpawnLifeAsync(ulong client,CancellationToken token)
        {
            Session session=null;foreach(var value in sessions.Values)if(value.Actor.Client==client){session=value;break;}
            if(session==null||session.Life==null)return;
            var state=await session.Actor.Api.RuntimeLifeStatusAsync(codec,session.Binding,session.Actor.State.CharacterId,session.Life,session.LifeRevision,token);
            if(!session.Actor.IsCurrent()||!state.Ready)throw new InvalidOperationException("LIFE_SPAWN_NOT_READY");
        }
        public PrototypeAvatar CreateAvatar(ActorHandle actor)
        {
            var s=sessions[actor.Connection];if(!actor.IsCurrent()||s.Revision<1)throw new InvalidOperationException("SPAWN_CHECKPOINT_GATE");
            var obj=Instantiate(Game.playerPrefab);var avatar=obj.GetComponent<PrototypeAvatar>();var vitals=obj.GetComponent<NetworkVitalsAdapter>();
            if(avatar==null||vitals==null){Destroy(obj);throw new InvalidOperationException("SPAWN_COMPONENTS");}
            vitals.ConfigureServer(Manager,Configuration.Vitals,s.Last.Restore());avatar.InitializeServerBeforeSpawn(Manager,CheckpointPose.RestorePosition(s.Last),CheckpointPose.RestoreYaw(s.Last),(float)s.Last.Restore().Snapshot.Health);
            vitals.ServerDied+=death=>OnServerDeath(s,avatar,death);
            vitals.ServerDespawned+=capture=>{if(avatar!=null&&!s.Dead){s.Last=codec.Capture(capture,CheckpointPose.Position(avatar.transform.position),CheckpointPose.Rotation(avatar.transform.rotation));s.LastAt=Time.realtimeSinceStartupAsDouble;s.LastAtUnixMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}};
            return avatar;
        }
        public void Spawned(ActorHandle actor){sessions[actor.Connection].WasSpawned=true;Game.entry.Targets.Commit(actor.Connection,actor.Avatar.transform);Report("CHECKPOINT_SPAWNED",Row(sessions[actor.Connection]));}
        void Capture(Session s)
        {var a=s.Actor.Avatar;if(s.Dead||a==null||!a.IsSpawned)return;s.Last=codec.Capture(a.GetComponent<NetworkVitalsAdapter>().CaptureServer(),CheckpointPose.Position(a.transform.position),CheckpointPose.Rotation(a.transform.rotation));s.LastAt=Time.realtimeSinceStartupAsDouble;s.LastAtUnixMs=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();}
        public void Pausing(ActorHandle actor){if(sessions.TryGetValue(actor.Connection,out var s))Capture(s);}
        public async Task<bool> PersistFinalAsync(ActorHandle actor,CancellationToken token)
        {
            if(!sessions.TryGetValue(actor.Connection,out var s))return true;
            if(s.Dead){if(s.DeathWork!=null)await s.DeathWork;return s.DeathCommitted;}
            if(!s.WasSpawned)return s.Pending==null;
            if(s.Work!=null&&!s.Work.IsCompleted)await s.Work;
            if(!actor.CanPersist())return false;
            if(!await Save(s,token))return false;
            return ReferenceEquals(s.Last,s.Committed)||await Save(s,token);
        }
        public void Closed(ActorHandle actor)
        {Game.entry.Targets.Release(actor.Connection);if(sessions.TryGetValue(actor.Connection,out var s)&&s.Pending==null)sessions.Remove(actor.Connection);}
        async Task<bool> Save(Session s,CancellationToken token)
        {
            try
            {
                if(s.Dead||!s.Actor.CanPersist())return false;
                if(s.Pending==null)
                {
                    s.PendingCapture=s.Last;s.PendingAt=s.LastAt;s.PendingAtUnixMs=s.LastAtUnixMs;Guid operation=Guid.NewGuid();
                    s.Pending=s.Life==null?PendingCheckpoint.FromPrepared(codec.PrepareSave(s.Binding,s.Actor.State.CharacterId,operation,s.Revision,checked(s.Sequence+1),s.PendingCapture,s.Committed,s.Sequence)):
                        CharacterRuntimeClient.PrepareLifeSave(codec,s.Binding,s.Actor.State.CharacterId,s.Life,operation,s.Revision,checked(s.Sequence+1),s.PendingCapture,s.Committed,s.Sequence);
                }
                var durable=s.Pending;
                CharacterRuntimeClient.ValidatePendingCapture(codec,durable);
                await journal.PersistAsync(durable,JournalDeadline,token);
                Report("CHECKPOINT_JOURNAL_PERSISTED",new JObject{["operation_id"]=durable.OperationId.ToString("D"),["request_sha256"]=durable.RequestSha256});
                for(int i=0;i<3;i++)
                {
                    if(s.Dead||!s.Actor.CanPersist())return false;
                    try
                    {
                        Report("CHECKPOINT_HTTP_SEND",new JObject{["operation_id"]=durable.OperationId.ToString("D"),["request_sha256"]=durable.RequestSha256,["capture_at_ms"]=(long)(s.PendingAt*1000),["capture_at_unix_ms"]=s.PendingAtUnixMs,["send_at_unix_ms"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()});
                        var result=await s.Actor.Api.SendPreparedCheckpointAsync(codec,durable,token);
                        var reply=await observerApi.ReconcileAsync(durable,currentRuntime,token);
                        var proof=await journal.RecordProofAsync(durable.OperationId,reply.Status,reply.GetBytes(),JournalDeadline,token);
                        if(!proof.IsTerminal)return false;
                        await journal.CleanupAsync(durable.OperationId,JournalDeadline,token);
                        // Подтверждение receipt не открывает control; свежесть проверяет coordinator.
                        s.Revision=result.Revision;s.Sequence=result.StateSequence;s.Committed=s.PendingCapture;s.Pending=null;s.PendingCapture=null;s.ConfirmedAt=s.PendingAt;
                        Report("CHECKPOINT_SAVED",Row(s,true));return true;
                    }
                    catch(CheckpointException e) when(e.Outcome=="unknown"){Report("CHECKPOINT_UNKNOWN",new JObject{["code_detail"]=e.Code,["operation"]=s.Pending.OperationId.ToString()});}
                    catch(DevGame.V01.Admission.Dedicated.CharacterRuntimeException e) when(e.Outcome=="unknown"||e.Outcome=="not_sent"){Report("CHECKPOINT_TRANSPORT_PENDING",new JObject{["code_detail"]=e.Code,["operation"]=s.Pending.OperationId.ToString()});}
                    if(i<2)await Task.Delay(100,token);
                }
                return false;
            }
            catch(Exception e){Report("CHECKPOINT_SAVE_FAILED",new JObject{["reason"]=e.Message});return false;}
        }
        static JObject Row(Session s,bool committed=false)
        {
            var capture=committed?s.Committed:s.Last;var snapshot=capture.Restore().Snapshot;
            return new JObject{["capture_at_ms"]=(long)((committed?s.ConfirmedAt:s.LastAt)*1000),["confirmed_capture_at_ms"]=(long)(s.ConfirmedAt*1000),["confirmed_age_ms"]=(long)((Time.realtimeSinceStartupAsDouble-s.ConfirmedAt)*1000),["connection_id"]=s.Actor.Connection.ToString("D"),["character_id"]=s.Actor.State.CharacterId.ToString("D"),["revision"]=s.Revision.ToString(),["sequence"]=s.Sequence.ToString(),["vitals_ms"]=snapshot.TimeMs.ToString(),["stamina"]=snapshot.Stamina.ToString(System.Globalization.CultureInfo.InvariantCulture),["health"]=snapshot.Health.ToString(System.Globalization.CultureInfo.InvariantCulture),["hunger"]=snapshot.Hunger.ToString(System.Globalization.CultureInfo.InvariantCulture),["thirst"]=snapshot.Thirst.ToString(System.Globalization.CultureInfo.InvariantCulture),["x"]=(double)capture.Position.X,["z"]=(double)capture.Position.Z};
        }
        void LateUpdate()
        {
            foreach(var s in new List<Session>(sessions.Values))
            {
                if(s.Dead||s.Actor.Avatar==null||!s.Actor.Avatar.IsSpawned||!s.Actor.IsCurrent())continue;
                try{Capture(s);}catch(Exception e){s.Actor.Avatar.StopServerSimulation();Report("CHECKPOINT_CAPTURE_FAILED",new JObject{["reason"]=e.Message});continue;}
                double age=Time.realtimeSinceStartupAsDouble-s.ConfirmedAt;
                if(age>=20&&!s.SavePaused){s.SavePaused=true;s.Actor.Avatar.StopServerSimulation();Report("PERSISTENCE_MUTATIONS_PAUSED",Row(s));}
                if(age>=10&&(s.Work==null||s.Work.IsCompleted))s.Work=Save(s,life.Token);
                if(s.SavePaused&&Time.realtimeSinceStartupAsDouble-s.ConfirmedAt<10&&s.Actor.IsCurrent())
                {s.SavePaused=false;Report("PERSISTENCE_MUTATIONS_RESUMING",Row(s));}
            }
        }
        void OnDestroy(){life.Cancel();life.Dispose();}
    }
}
#endif
