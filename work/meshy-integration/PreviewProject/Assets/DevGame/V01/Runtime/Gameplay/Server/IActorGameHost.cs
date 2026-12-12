#if UNITY_EDITOR || UNITY_SERVER
using System;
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
    // Дескриптор принадлежит coordinator; host не может менять lifecycle или authority.
    public sealed class ActorHandle
    {
        public Guid Connection { get; }=Guid.NewGuid();
        public Guid CloseOperation { get; }=Guid.NewGuid();
        public ulong Client { get; internal set; }
        public ActorConnectionState State { get; internal set; }
        public PrototypeAvatar Avatar { get; internal set; }
        public RuntimeBinding Binding { get; internal set; }
        public CharacterRuntimeClient Api { get; internal set; }
        public bool IsCurrent()=>Current!=null&&Current();
        public bool CanPersist()=>PersistenceCurrent!=null&&PersistenceCurrent();
        internal Func<bool> Current,PersistenceCurrent;
        internal NetworkManager.ConnectionApprovalResponse Response;
        internal bool Disconnected,Spawned,Closing,Unknown,Abort,Paused,Renewing;
        internal Task Work,CloseTask;
        internal AdmissionEnvelope Envelope;
        internal AuthorityBudget Budget;
        internal AuthorityWindow Authority;
        internal Vector3 PausedPosition;
        internal float PausedHealth;
    }
    public interface IActorGameHost
    {
        NetworkManager Manager { get; }
        IPrototypeWorldStreaming World { get; }
        bool Finished { get; }
        int Capacity { get; }
        bool CanSimulate(ActorHandle actor);
        void Report(string code,JObject detail=null);
        void StartServer(string certificate,string key,Action<NetworkManager.ConnectionApprovalRequest,NetworkManager.ConnectionApprovalResponse> approval);
        void Finish();
        Task PrepareAsync(ActorHandle actor,CancellationToken token);
        Task BeforeSpawnAsync(CancellationToken token);
        // Возвращает ещё не spawned avatar с полностью подготовленным состоянием.
        PrototypeAvatar CreateAvatar(ActorHandle actor);
        void Spawned(ActorHandle actor);
        // Снимок захватывается до StopServerSimulation и возможного NGO despawn.
        void Pausing(ActorHandle actor);
        Task<bool> PersistFinalAsync(ActorHandle actor,CancellationToken token);
        void Closed(ActorHandle actor);
    }
}
#endif
