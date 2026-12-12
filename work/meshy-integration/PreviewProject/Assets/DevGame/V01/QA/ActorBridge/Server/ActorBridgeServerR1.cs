#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using DevGame.V01.Admission.Dedicated;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge.Server.Red
{
    public sealed class ActorBridgeServerR1 : MonoBehaviour
    {
        public ActorBridgeGame Game;CharacterRuntimeClient api;RuntimeBinding binding;
        bool runtimeActive;
        CancellationTokenSource life=new CancellationTokenSource();readonly Dictionary<ulong,Entry> entries=new Dictionary<ulong,Entry>();
        sealed class Entry
        {
            public Guid Connection=Guid.NewGuid(),CloseOperation=Guid.NewGuid();public ulong Client;public NetworkManager.ConnectionApprovalResponse Response;
            public bool Disconnected,Spawned,Closing;public Task CloseTask;public ActorConnectionState State;public PrototypeAvatar Avatar;public AuthorityWindow Authority;
        }
        public async void Begin(CharacterRuntimeClient adapter,RuntimeBinding config,string certificate,string key)
        {
            api=adapter;
            try
            {
                Guid request=Guid.NewGuid();RuntimeLeaseState lease=null;
                for(int attempt=0;attempt<2&&lease==null;attempt++)
                    try { lease=await api.AcquireAsync(request,life.Token); }catch(CharacterRuntimeException e) when(e.Outcome=="unknown"&&attempt==0) { Game.Report("LEASE_ACQUIRE_UNKNOWN"); }
                if(lease==null)throw new InvalidOperationException("LEASE_UNKNOWN");binding=lease.Binding;
                for(int i=0;lease.State=="PREPARING"&&i<50;i++) { await Task.Delay(100,life.Token);lease=await api.LeaseAsync(binding,life.Token); }
                if(lease.State!="ACTIVE")throw new InvalidOperationException("LEASE_NOT_ACTIVE");
                runtimeActive=true;Game.Report("BACKEND_LEASE_ACTIVE",new JObject { ["lease_id"]=binding.LeaseId.ToString("D"),["epoch"]=binding.Epoch });
                Game.StartServer(certificate,key,Approve);Game.Manager.OnClientDisconnectCallback+=Disconnect;Game.Manager.OnClientConnectedCallback+=Spawn;
                _=Renew();
            }
            catch(Exception e) { Game.Report("SERVER_FAILED_"+e.GetType().Name,new JObject { ["reason"]=e is CharacterRuntimeException c?c.Code:e.Message });Game.Finish(); }
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request,NetworkManager.ConnectionApprovalResponse response)
        {
            response.Pending=true;response.Approved=false;response.CreatePlayerObject=false;
            if(!runtimeActive||entries.Count>=8||entries.ContainsKey(request.ClientNetworkId)) { response.Pending=false;response.Reason="ADMISSION_BUSY";return; }
            AdmissionEnvelope envelope;
            try { envelope=new AdmissionEnvelope(request.Payload); }
            catch(Exception) { response.Pending=false;response.Reason="ADMISSION_INVALID";return; }
            var entry=new Entry { Client=request.ClientNetworkId,Response=response };entries.Add(entry.Client,entry);
            Game.Report("BACKEND_ADMIT_PENDING",new JObject { ["connection_id"]=entry.Connection.ToString("D"),["client_id"]=(long)entry.Client });_ = Admit(entry,envelope);
        }
        async Task Admit(Entry entry,AdmissionEnvelope envelope)
        {
            try
            {
                try { entry.State=await api.AdmitAsync(binding,entry.Connection,envelope,life.Token); }
                catch(CharacterRuntimeException e) when(e.Outcome=="unknown") { Game.Report("ADMIT_UNKNOWN",new JObject { ["connection_id"]=entry.Connection.ToString("D") });entry.State=await api.ConnectionAsync(binding,entry.Connection,token:life.Token); }
                for(int i=0;entry.State.State=="PREPARING"&&i<100;i++) { await Task.Delay(100,life.Token);entry.State=await api.ConnectionAsync(binding,entry.Connection,entry.State,life.Token); }
                if(entry.Disconnected) { await Close(entry);return; }
                if(entry.State.State!="ACTIVE"||entry.State.ExpiresAt<=DateTimeOffset.UtcNow.ToUnixTimeSeconds())throw new InvalidOperationException("ACTOR_NOT_ACTIVE");
                Game.Report("BACKEND_ACTOR_ACTIVE",new JObject { ["connection_id"]=entry.Connection.ToString("D"),["character_id"]=entry.State.CharacterId.ToString("D"),["epoch"]=entry.State.Epoch,["client_id"]=(long)entry.Client });
                entry.Response.Approved=true;entry.Response.CreatePlayerObject=false;entry.Response.Pending=false;
            }
            catch(Exception e)
            {
                Game.Report("ADMIT_FAILED",new JObject { ["reason"]=e is CharacterRuntimeException c?c.Code:e.GetType().Name });entry.Response.Approved=false;entry.Response.Pending=false;entry.Response.Reason="BACKEND_ADMISSION_FAILED";
                if(e is CharacterRuntimeException known&&known.Outcome=="rejected"&&entry.State==null)entries.Remove(entry.Client);
                else await Close(entry);
            }
        }
        void Spawn(ulong client)
        {
            if(!entries.TryGetValue(client,out var entry)||entry.Spawned||entry.Disconnected||entry.State?.State!="ACTIVE") { Game.Manager.DisconnectClient(client);return; }
            entry.Spawned=true;var obj=Instantiate(Game.playerPrefab);entry.Avatar=obj.GetComponent<PrototypeAvatar>();
            entry.Authority=new AuthorityWindow(Time.realtimeSinceStartupAsDouble+Math.Max(0,entry.State.ExpiresAt-DateTimeOffset.UtcNow.ToUnixTimeSeconds()-1));
            entry.Avatar.Authority=entry.Authority;entry.Avatar.Streaming=Game;
            obj.GetComponent<NetworkObject>().SpawnAsPlayerObject(client,true);entry.Avatar.SetServerState(new Vector3((client%2)*3,0,0),100);
            Game.Report("PLAYER_SPAWNED",new JObject { ["connection_id"]=entry.Connection.ToString("D"),["client_id"]=(long)client });
        }
        void Disconnect(ulong client) { if(entries.TryGetValue(client,out var entry)) { entry.Disconnected=true;entry.Authority?.Revoke();if(entry.Avatar!=null&&entry.Avatar.IsSpawned)entry.Avatar.StopServerSimulation();if(entry.State!=null)_=Close(entry); } }
        Task Close(Entry entry)
        {
            if(entry.CloseTask==null)entry.CloseTask=CloseCore(entry);return entry.CloseTask;
        }
        async Task CloseCore(Entry entry)
        {
            entry.Closing=true;entry.Authority?.Revoke();
            try
            {
                var close=await api.CloseConnectionAsync(entry.Connection,entry.CloseOperation,life.Token);
                bool closed=close.State=="CLOSED";
                Game.Report("BACKEND_CLOSE",new JObject { ["connection_id"]=entry.Connection.ToString("D"),["state"]=close.State });
                for(int i=0;close.State!="CLOSED"&&i<40;i++) { await Task.Delay(100,life.Token);var state=await api.ConnectionAsync(binding,entry.Connection,entry.State,life.Token);if(state.State=="CLOSED") { closed=true;Game.Report("BACKEND_CLOSED",new JObject { ["connection_id"]=entry.Connection.ToString("D") });break; } }
                if(closed)entries.Remove(entry.Client);
            }
            catch(Exception e) { Game.Report("CLOSE_UNKNOWN",new JObject { ["reason"]=e is CharacterRuntimeException c?c.Code:e.GetType().Name,["connection_id"]=entry.Connection.ToString("D") }); }
        }
        async Task Renew()
        {
            while(!life.IsCancellationRequested&&!Game.Finished)
            {
                try
                {
                    await Task.Delay(5000,life.Token);runtimeActive=false;var lease=await api.RenewLeaseAsync(binding,Guid.NewGuid(),life.Token);
                    for(int n=0;lease.State=="PREPARING"&&n<40;n++) { await Task.Delay(100,life.Token);lease=await api.LeaseAsync(binding,life.Token); }
                    if(lease.State!="ACTIVE")throw new InvalidOperationException("LEASE_LOST");runtimeActive=true;
                    foreach(var entry in new List<Entry>(entries.Values))
                    {
                        if(!entry.Spawned||entry.Disconnected||entry.Closing)continue;
                        var state=await api.RenewConnectionAsync(binding,entry.State,Guid.NewGuid(),life.Token);
                        for(int n=0;state.State=="PREPARING"&&n<40;n++) { await Task.Delay(100,life.Token);state=await api.ConnectionAsync(binding,entry.Connection,entry.State,life.Token); }
                        if(state.State!="ACTIVE"||entry.Authority==null||!entry.Authority.TryExtend(Time.realtimeSinceStartupAsDouble,Time.realtimeSinceStartupAsDouble+Math.Max(0,state.ExpiresAt-DateTimeOffset.UtcNow.ToUnixTimeSeconds()-1)))
                        { entry.Authority?.Revoke();Game.Manager.DisconnectClient(entry.Client);await Close(entry); }
                        else entry.State=state;
                    }
                }
                catch(OperationCanceledException) { break; }
                catch(Exception e)
                {
                    runtimeActive=false;Game.Report("RENEW_FAILED",new JObject { ["reason"]=e is CharacterRuntimeException c?c.Code:e.GetType().Name });
                    foreach(var entry in new List<Entry>(entries.Values)) { entry.Authority?.Revoke();if(Game.Manager.IsListening)Game.Manager.DisconnectClient(entry.Client);_=Close(entry); }break;
                }
            }
        }
        public async Task ShutdownAsync()
        {
            foreach(var entry in new List<Entry>(entries.Values))await Close(entry);
            life.Cancel();await api.CloseAsync();life.Dispose();
        }
    }
}
#endif
