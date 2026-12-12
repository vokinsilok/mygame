#if UNITY_EDITOR || UNITY_SERVER
using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.V01.Admission;
using DevGame.V01.Admission.Dedicated;
using DevGame.V01.Gameplay.Server;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
namespace DevGame.V01.QA.ActorBridge.Server
{
    public sealed class ActorBridgeServer : MonoBehaviour,IActorGameHost
    {
        public ActorBridgeGame Game;
        public AuthorityClockGuard Clock;
        public int TestSpawnDelayMilliseconds;
        ActorLifecycleCoordinator coordinator;
        public void Begin(CharacterRuntimeClient adapter,RuntimeBinding config,string certificate,string key)
        {
            coordinator=gameObject.AddComponent<ActorLifecycleCoordinator>();
            coordinator.Begin(this,Clock,adapter,config,certificate,key);
        }
        public Task ShutdownAsync()=>coordinator!=null?coordinator.ShutdownAsync():Task.CompletedTask;
        public NetworkManager Manager=>Game.Manager;
        public IPrototypeWorldStreaming World=>Game;
        public bool Finished=>Game.Finished;
        public int Capacity=>8;
        public bool CanSimulate(ActorHandle actor)=>true;
        public void Report(string code,JObject detail=null)=>Game.Report(code,detail);
        public void StartServer(string certificate,string key,Action<NetworkManager.ConnectionApprovalRequest,NetworkManager.ConnectionApprovalResponse> approval)=>Game.StartServer(certificate,key,approval);
        public void Finish()=>Game.Finish();
        public Task PrepareAsync(ActorHandle actor,CancellationToken token)=>Task.CompletedTask;
        public Task BeforeSpawnAsync(CancellationToken token)=>TestSpawnDelayMilliseconds>0?Task.Delay(TestSpawnDelayMilliseconds,token):Task.CompletedTask;
        public PrototypeAvatar CreateAvatar(ActorHandle actor)=>Instantiate(Game.playerPrefab).GetComponent<PrototypeAvatar>();
        public void Spawned(ActorHandle actor)=>actor.Avatar.SetServerState(new Vector3((actor.Client%2)*3,0,0),100);
        public void Pausing(ActorHandle actor) { }
        public Task<bool> PersistFinalAsync(ActorHandle actor,CancellationToken token)=>Task.FromResult(true);
        public void Closed(ActorHandle actor) { }
    }
}
#endif
