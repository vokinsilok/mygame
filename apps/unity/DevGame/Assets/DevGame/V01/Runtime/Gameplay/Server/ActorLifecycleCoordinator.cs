#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using DevGame.V01.Admission.Dedicated;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.Gameplay.Server
{
    [DefaultExecutionOrder(-10000)]
    public sealed class ActorLifecycleCoordinator : MonoBehaviour
    {
        IActorGameHost Game;
        public AuthorityClockGuard Clock;
        CharacterRuntimeClient api;
        RuntimeBinding binding;
        AuthorityBudget runtimeBudget;
        bool runtimeActive,runtimeInstalled;
        Task startup=Task.CompletedTask,renewal=Task.CompletedTask;
        readonly SemaphoreSlim transitions=new SemaphoreSlim(1,1);
        readonly CancellationTokenSource life=new CancellationTokenSource();
        readonly Dictionary<ulong,ActorHandle> entries=new Dictionary<ulong,ActorHandle>();
        JObject Identity(ActorHandle e)=>new JObject { ["connection_id"]=e.Connection.ToString("D"),["close_operation_id"]=e.CloseOperation.ToString("D"),["client_id"]=(long)e.Client };
        bool RuntimeCurrent()=>runtimeActive&&runtimeBudget!=null&&runtimeBudget.IsCurrent();
        bool Current(ActorHandle e)=>!Game.Finished&&RuntimeCurrent()&&e.Budget!=null&&e.Budget.IsCurrent()&&!e.Abort&&!e.Disconnected&&!e.Closing&&!e.Renewing;
        // Остановка управления не отзывает разрешение на последний durable checkpoint.
        bool CanPersist(ActorHandle e)=>RuntimeCurrent()&&e.Budget!=null&&e.Budget.IsCurrent()&&e.State?.State=="ACTIVE"&&!e.Closing&&!e.Renewing;
        public void Begin(IActorGameHost host,AuthorityClockGuard clock,CharacterRuntimeClient adapter,RuntimeBinding config,string certificate,string key)
        {startup=StartAsync(host,clock,adapter,config,certificate,key);}
        async Task StartAsync(IActorGameHost host,AuthorityClockGuard clock,CharacterRuntimeClient adapter,RuntimeBinding config,string certificate,string key)
        {
            Game=host??throw new ArgumentNullException(nameof(host));Clock=clock;api=adapter;
            try
            {
                if(Clock==null)throw new InvalidOperationException("CLOCK_PROOF_REQUIRED");
                runtimeBudget=new AuthorityBudget(Clock);
                Guid request=Guid.NewGuid();RuntimeLeaseState lease=null;
                for(int attempt=0;attempt<2&&lease==null&&!life.IsCancellationRequested;attempt++)
                    try { lease=await api.AcquireAsync(request,life.Token); }
                    catch(CharacterRuntimeException e) when(e.Outcome=="unknown"&&attempt==0) { Game.Report("LEASE_ACQUIRE_UNKNOWN"); }
                if(lease==null)throw new InvalidOperationException("LEASE_UNKNOWN");binding=lease.Binding;
                for(int i=0;lease.State=="PREPARING"&&i<50;i++) { await Task.Delay(100,life.Token);lease=await api.LeaseAsync(binding,life.Token); }
                if(lease.State!="ACTIVE"||!runtimeBudget.ObserveActive(lease.ExpiresAt))throw new InvalidOperationException("LEASE_NOT_CURRENT");
                if(life.IsCancellationRequested||Game.Finished)return;
                runtimeInstalled=true;runtimeActive=true;Game.Report("BACKEND_LEASE_ACTIVE",new JObject { ["lease_id"]=binding.LeaseId.ToString("D"),["epoch"]=binding.Epoch,["deadline"]=runtimeBudget.Deadline });
                if(Game is GameplayCheckpointHost checkpoint)await checkpoint.InitializeRecoveryAsync(api,binding,RuntimeCurrent,life.Token);
                if(!RuntimeCurrent())throw new InvalidOperationException("JOURNAL_RUNTIME_EXPIRED");
                Game.StartServer(certificate,key,Approve);Game.Manager.OnClientDisconnectCallback+=Disconnect;Game.Manager.OnClientConnectedCallback+=Spawn;
                renewal=Renew();
            }
            catch(Exception) when(life.IsCancellationRequested) { }
            catch(Exception e) { Game.Report("SERVER_FAILED_"+e.GetType().Name,new JObject { ["reason"]=e is CharacterRuntimeException c?c.Code:e.Message });Game.Finish(); }
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request,NetworkManager.ConnectionApprovalResponse response)
        {
            response.Pending=true;response.Approved=false;response.CreatePlayerObject=false;
            if(Game.Finished||!RuntimeCurrent()||entries.Count>=Game.Capacity||entries.ContainsKey(request.ClientNetworkId)) { Game.Report("ADMISSION_BUSY",new JObject{["runtime_current"]=RuntimeCurrent(),["entries"]=entries.Count});response.Pending=false;response.Reason="ADMISSION_BUSY";return; }
            AdmissionEnvelope envelope;
            try { envelope=new AdmissionEnvelope(request.Payload); }
            catch(Exception) { response.Pending=false;response.Reason="ADMISSION_INVALID";return; }
            var entry=new ActorHandle { Client=request.ClientNetworkId,Response=response,Envelope=envelope,Budget=new AuthorityBudget(Clock),Binding=binding,Api=api };
            entry.Current=()=>Current(entry);entry.PersistenceCurrent=()=>CanPersist(entry);
            entries.Add(entry.Client,entry);Game.Report("BACKEND_ADMIT_PENDING",Identity(entry));entry.Work=Admit(entry);
        }
        void Reject(ActorHandle e,string reason)
        { e.Response.Approved=false;e.Response.CreatePlayerObject=false;e.Response.Pending=false;e.Response.Reason=reason; }
        async Task Admit(ActorHandle e)
        {
            try
            {
                await transitions.WaitAsync(life.Token);
                try
                {
                    if(e.Disconnected||e.Abort||Game.Finished||!RuntimeCurrent())
                    {Reject(e,"ADMISSION_NOT_SENT");entries.Remove(e.Client);return;}
                    try { e.State=await api.AdmitAsync(binding,e.Connection,e.Envelope,life.Token); }
                    catch(CharacterRuntimeException error) when(error.Outcome=="unknown")
                    {
                        // Ранний GET-miss ничего не доказывает об исходном POST. Его IDs сохраняются.
                        e.Unknown=true;e.Abort=true;Reject(e,"ADMISSION_UNKNOWN");Game.Report("ADMIT_UNKNOWN",Identity(e));
                    }
                    if(!e.Unknown)
                        for(int i=0;e.State.State=="PREPARING"&&i<100;i++) { await Task.Delay(100,life.Token);e.State=await api.ConnectionAsync(binding,e.Connection,e.State,life.Token); }
                }
                finally { transitions.Release(); }
                if(e.Unknown){await ReconcileUnknown(e);return;}
                if(e.Disconnected||e.Abort) { await Close(e);return; }
                if(e.State.State!="ACTIVE"||!e.Budget.ObserveActive(e.State.ExpiresAt)||!Current(e))throw new InvalidOperationException("ACTOR_NOT_CURRENT");
                var row=Identity(e);row["character_id"]=e.State.CharacterId.ToString("D");row["epoch"]=e.State.Epoch;row["deadline"]=Math.Min(runtimeBudget.Deadline,e.Budget.Deadline);
                Game.Report("BACKEND_ACTOR_ACTIVE",row);
                await Game.PrepareAsync(e,life.Token);
                if(Game is GameplayCheckpointHost)await WaitForLifeAuthorityAsync(e,life.Token);
                if(!Current(e)||e.State?.State!="ACTIVE")throw new InvalidOperationException("ACTOR_NOT_CURRENT");
                e.Response.Approved=true;e.Response.CreatePlayerObject=false;e.Response.Pending=false;e.Envelope=null;
            }
            catch(Exception error)
            {
                Reject(e,"BACKEND_ADMISSION_FAILED");var row=Identity(e);row["reason"]=error is CharacterRuntimeException c?c.Code:error is InvalidOperationException?error.Message:error.GetType().Name;Game.Report("ADMIT_FAILED",row);
                if(!e.Unknown&&e.State==null&&error is CharacterRuntimeException known&&known.Outcome=="rejected")entries.Remove(e.Client);
                else if(e.State!=null)await Close(e);
                else { e.Abort=true;Game.Report("ADMIT_UNRESOLVED",Identity(e)); }
            }
        }
        async Task ReconcileUnknown(ActorHandle e)
        {
            double until=Time.realtimeSinceStartupAsDouble+30;
            while(!life.IsCancellationRequested&&Time.realtimeSinceStartupAsDouble<until)
            {
                try
                {
                    e.State=await api.ConnectionAsync(binding,e.Connection,token:life.Token);
                    Game.Report("UNKNOWN_ROW_FOUND",Identity(e));await Close(e);e.Envelope=null;return;
                }
                catch(CharacterRuntimeException error)
                { var row=Identity(e);row["reason"]=error.Code;Game.Report("UNKNOWN_LOOKUP_PENDING",row); }
                await Task.Delay(200,life.Token);
            }
            // Registry entry/IDs не удаляются: отсутствие эффекта не доказано.
            Game.Report("ADMIT_RECONCILIATION_EXHAUSTED",Identity(e));
        }
        async void Spawn(ulong client)
        {
            try
            {
                await transitions.WaitAsync(life.Token);
                try
                {
                    if(!entries.TryGetValue(client,out var actor)||!Current(actor))throw new InvalidOperationException("SPAWN_NOT_CURRENT");
                    await Game.BeforeSpawnAsync(life.Token);
                    if(Game is GameplayCheckpointHost checkpoint)await checkpoint.BeforeSpawnLifeAsync(client,life.Token);
                    SpawnCurrent(client);
                }
                finally{transitions.Release();}
            }
            catch(OperationCanceledException) { }
            catch(Exception error)
            {
                Game.Report("SPAWN_FAILED",new JObject { ["client_id"]=(long)client,["reason"]=error.GetType().Name });
                if(entries.TryGetValue(client,out var e)) { e.Abort=true;_=Close(e); }
                if(Game.Manager.IsListening)Game.Manager.DisconnectClient(client);
            }
        }
        void SpawnCurrent(ulong client)
        {
            if(!entries.TryGetValue(client,out var e)||e.Spawned||e.State?.State!="ACTIVE"||!Current(e))
            { Game.Report("SPAWN_CALLBACK_REJECTED",new JObject { ["client_id"]=(long)client });if(e!=null) { e.Abort=true;_=Close(e); }Game.Manager.DisconnectClient(client);return; }
            var avatar=Game.CreateAvatar(e);
            if(avatar==null||avatar.IsSpawned||!Current(e))
            { if(avatar!=null)Destroy(avatar.gameObject);throw new InvalidOperationException("SPAWN_NOT_CURRENT"); }
            e.Avatar=avatar;e.Spawned=true;
            e.Authority=new AuthorityWindow(Math.Min(runtimeBudget.Deadline,e.Budget.Deadline));e.Avatar.Authority=e.Authority;e.Avatar.Streaming=Game.World;
            avatar.GetComponent<NetworkObject>().SpawnAsPlayerObject(client,true);
            if(!Current(e)) { e.Abort=true;Pause(e,"SPAWN_NOT_CURRENT");_=Close(e);Game.Manager.DisconnectClient(client);return; }
            Game.Spawned(e);Game.Report("PLAYER_SPAWNED",Identity(e));
        }
        void Pause(ActorHandle e,string reason)
        {
            if(!e.Spawned||e.Paused||e.Avatar==null)return;
            e.Paused=true;e.PausedPosition=e.Avatar.transform.position;e.PausedHealth=e.Avatar.Health.Value;try { Game.Pausing(e); }finally { e.Avatar.StopServerSimulation(); }
            var row=Identity(e);row["reason"]=reason;row["network_id"]=(long)e.Avatar.NetworkObjectId;row["accepted"]=(long)e.Avatar.LastAcceptedInputSequence.Value;
            row["x"]=e.PausedPosition.x;row["z"]=e.PausedPosition.z;Game.Report("AUTHORITY_PAUSED",row);
        }
        bool Resume(ActorHandle e)
        {
            if(!Current(e)||!Game.CanSimulate(e))return Current(e);
            if(e.Authority==null||!e.Authority.TryExtend(Time.realtimeSinceStartupAsDouble,Math.Min(runtimeBudget.Deadline,e.Budget.Deadline)))return false;
            if(e.Paused)
            {
                e.Avatar.SetServerState(e.PausedPosition,e.PausedHealth);e.Paused=false;
                var row=Identity(e);row["network_id"]=(long)e.Avatar.NetworkObjectId;row["epoch"]=e.State.Epoch;row["x"]=e.Avatar.transform.position.x;row["z"]=e.Avatar.transform.position.z;Game.Report("AUTHORITY_RESUMED",row);
            }
            return true;
        }
        void Disconnect(ulong client)
        {
            if(!entries.TryGetValue(client,out var e))return;e.Disconnected=true;e.Abort=true;Pause(e,"DISCONNECT");
            if(e.State!=null&&!e.Unknown)_=Close(e);
        }
        Task Close(ActorHandle e) { if(e.CloseTask==null)e.CloseTask=CloseCore(e);return e.CloseTask; }
        public async Task WaitForLifeAuthorityAsync(ActorHandle actor,CancellationToken token)
        {
            await transitions.WaitAsync(token);
            try{if(!Current(actor))throw new InvalidOperationException("LIFE_AUTHORITY_LOST");}
            finally{transitions.Release();}
        }
        public async Task<T> RunLifeTransitionAsync<T>(ActorHandle actor,Func<Task<T>> operation,CancellationToken token)
        {
            await transitions.WaitAsync(token);
            try
            {
                if(!CanPersist(actor))throw new InvalidOperationException("LIFE_AUTHORITY_LOST");
                return await operation();
            }
            finally{transitions.Release();}
        }
        public void CloseDeadActor(ActorHandle actor)
        {
            actor.Abort=true;actor.Authority?.Revoke();Pause(actor,"CHARACTER_DEAD");
            _=Close(actor);
            if(Game.Manager.IsListening)Game.Manager.DisconnectClient(actor.Client);
        }
        async Task CloseCore(ActorHandle e)
        {
            await transitions.WaitAsync(life.Token);
            try { await CloseExclusive(e); }
            finally { transitions.Release(); }
        }
        async Task CloseExclusive(ActorHandle e)
        {
            e.Abort=true;Pause(e,"CLOSE");
            if(CanPersist(e))
            {
                bool durable=false;
                try { durable=await Game.PersistFinalAsync(e,life.Token); }
                catch(Exception error) { var failed=Identity(e);failed["reason"]=error is CharacterRuntimeException c?c.Code:error.GetType().Name;Game.Report("FINAL_SAVE_FAILED",failed); }
                if(!durable)Game.Report("FINAL_NOT_DURABLE",Identity(e));
            }
            else if(e.Spawned)Game.Report("FINAL_NOT_DURABLE",Identity(e));
            e.Closing=true;e.Budget?.Revoke();e.Authority?.Revoke();
            double until=Time.realtimeSinceStartupAsDouble+30;
            while(!life.IsCancellationRequested&&Time.realtimeSinceStartupAsDouble<until)
            {
                try
                {
                    // Старый admit может ещё выполнять barrier. Не конфликтовать с ним новым transition.
                    if(e.State?.State=="PREPARING")
                    { await Task.Delay(100,life.Token);e.State=await api.ConnectionAsync(binding,e.Connection,e.State,life.Token);continue; }
                    var close=await api.CloseConnectionAsync(e.Connection,e.CloseOperation,life.Token);
                    var row=Identity(e);row["state"]=close.State;Game.Report("BACKEND_CLOSE",row);
                    bool closed=close.State=="CLOSED";
                    while(!closed&&Time.realtimeSinceStartupAsDouble<until)
                    { await Task.Delay(100,life.Token);e.State=await api.ConnectionAsync(binding,e.Connection,e.State,life.Token);closed=e.State.State=="CLOSED"; }
                    if(closed) { Game.Report("BACKEND_CLOSED",Identity(e));entries.Remove(e.Client);Game.Closed(e);return; }
                }
                catch(CharacterRuntimeException error) when(error.Outcome=="unknown"||error.Code=="TRANSITION_PENDING"||error.Code=="MEMBERSHIP_NOT_READY")
                {
                    var row=Identity(e);row["reason"]=error.Code;Game.Report("CLOSE_RECONCILING",row);
                    try { e.State=await api.ConnectionAsync(binding,e.Connection,e.State,life.Token); }catch(CharacterRuntimeException) { }
                    await Task.Delay(200,life.Token);
                }
                catch(Exception error)
                { var row=Identity(e);row["reason"]=error is CharacterRuntimeException c?c.Code:error.GetType().Name;Game.Report("CLOSE_UNKNOWN",row);return; }
            }
            Game.Report("CLOSE_UNRESOLVED",Identity(e));
        }
        void ValidateBudgets()
        {
            if(!runtimeInstalled)return;
            bool runtimeValid=runtimeBudget.IsCurrent();
            foreach(var e in new List<ActorHandle>(entries.Values))
            {
                if(e.State?.State!="ACTIVE"||e.Closing||e.Abort)continue;
                if(e.Spawned&&!Game.CanSimulate(e))Pause(e,"PERSISTENCE_DEADLINE");
                else if(e.Paused&&Current(e))Resume(e);
                if(!runtimeValid||!e.Budget.IsCurrent()) { e.Abort=true;e.Authority?.Revoke();Pause(e,"AUTHORITY_EXPIRED");if(Game.Manager.IsListening)Game.Manager.DisconnectClient(e.Client);_=Close(e); }
            }
        }
        void Update()=>ValidateBudgets();
        void FixedUpdate()=>ValidateBudgets();
        async Task Renew()
        {
            while(!life.IsCancellationRequested&&!Game.Finished)
            {
                bool locked=false;
                try
                {
                    await Task.Delay(5000,life.Token);
                    if(Game.Finished)break;
                    await transitions.WaitAsync(life.Token);locked=true;
                    bool unsettled=false;foreach(var pending in entries.Values)if(pending.Unknown)unsettled=true;
                    if(unsettled) { runtimeActive=false;foreach(var pending in new List<ActorHandle>(entries.Values))Pause(pending,"UNKNOWN_OBLIGATION");continue; }
                    runtimeActive=false;
                    foreach(var e in new List<ActorHandle>(entries.Values)){if(e.Spawned)e.Renewing=true;Pause(e,"RUNTIME_RENEW");}
                    var lease=await api.RenewLeaseAsync(binding,Guid.NewGuid(),life.Token);
                    if(lease.State=="PREPARING")Game.Report("RUNTIME_PREPARING");
                    for(int n=0;lease.State=="PREPARING"&&n<40;n++) { await Task.Delay(100,life.Token);lease=await api.LeaseAsync(binding,life.Token); }
                    if(lease.State!="ACTIVE"||!runtimeBudget.ObserveActive(lease.ExpiresAt))throw new InvalidOperationException("LEASE_NOT_CURRENT");runtimeActive=true;
                    foreach(var e in new List<ActorHandle>(entries.Values))
                    {
                        if(!e.Spawned||e.Disconnected||e.Closing)
                        {
                            // Runtime renew завершён; actor renew не начинался. Final save всё ещё требует текущий Budget.
                            e.Renewing=false;continue;
                        }
                        Pause(e,"ACTOR_RENEW");
                        var state=await api.RenewConnectionAsync(binding,e.State,Guid.NewGuid(),life.Token);e.State=state;
                        if(state.State=="PREPARING")Game.Report("ACTOR_PREPARING",Identity(e));
                        for(int n=0;state.State=="PREPARING"&&n<40;n++) { await Task.Delay(100,life.Token);state=await api.ConnectionAsync(binding,e.Connection,e.State,life.Token);e.State=state; }
                        e.State=state;
                        e.Renewing=false;
                        if(state.State!="ACTIVE"||!e.Budget.ObserveActive(state.ExpiresAt)||!Resume(e))
                        { e.Abort=true;e.Authority?.Revoke();Game.Manager.DisconnectClient(e.Client);_=Close(e); }
                    }
                }
                catch(OperationCanceledException) { break; }
                catch(Exception) when(life.IsCancellationRequested) { break; }
                catch(Exception error)
                {
                    runtimeActive=false;var row=new JObject { ["reason"]=error is CharacterRuntimeException c?c.Code:error.GetType().Name };Game.Report("RENEW_FAILED",row);
                    foreach(var e in new List<ActorHandle>(entries.Values)) { e.Abort=true;e.Authority?.Revoke();Pause(e,"RENEW_FAILED");if(Game.Manager.IsListening)Game.Manager.DisconnectClient(e.Client);_=Close(e); }break;
                }
                finally { if(locked)transitions.Release(); }
            }
        }
        public async Task ShutdownAsync()
        {
            foreach(var e in new List<ActorHandle>(entries.Values)){e.Abort=true;Pause(e,"SHUTDOWN");}
            foreach(var e in new List<ActorHandle>(entries.Values))
            { e.Abort=true;if(e.Unknown&&e.Work!=null)await e.Work;else if(e.State!=null)await Close(e); }
            life.Cancel();
            // Cancellation должна завершить фоновые I/O до закрытия клиента и CTS.
            await startup;await renewal;
            if(Game?.Manager!=null) { Game.Manager.OnClientDisconnectCallback-=Disconnect;Game.Manager.OnClientConnectedCallback-=Spawn; }
            if(Game is GameplayCheckpointHost checkpoint)await checkpoint.ShutdownRecoveryAsync();
            if(api!=null)await api.CloseAsync();transitions.Dispose();life.Dispose();
        }
    }
}
#endif
