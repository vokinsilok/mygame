using System;
using DevGame.Prototype.Core;
using DevGame.V01.Vitals;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.V01.Runtime.Vitals
{
    [RequireComponent(typeof(PrototypeAvatar))]
    public sealed class NetworkVitalsAdapter : NetworkBehaviour,IPrototypeVitals
    {
        public readonly NetworkVariable<float> Stamina=new NetworkVariable<float>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Hunger=new NetworkVariable<float>(0,NetworkVariableReadPermission.Owner);
        public readonly NetworkVariable<float> Thirst=new NetworkVariable<float>(0,NetworkVariableReadPermission.Owner);
        public event Action<VitalsRuntimeCapture> ServerDespawned;
        public event Action<ServerDeath> ServerDied;
        private CharacterVitalsRuntime runtime;
        private PrototypeAvatar avatar;
        private VitalsConfiguration configuration;
        private long simulationTick;
        private bool deathPublished;
        public float CurrentHealth=>runtime==null?0:(float)runtime.State.Health;
        public VitalsRuntimeCapture CaptureServer() { RequireServer();return runtime.Capture(); }
        public int DeathTransitions { get { RequireServer();return runtime.DeathTransitions; } }
        public void BeginServerTreatment(long operationId,long durationMs,decimal heal,bool stopBleeding,bool cancelOnDamage,bool cancelOnExertion)
        { RequireAuthority();runtime.BeginTreatment(operationId,durationMs,heal,stopBleeding,cancelOnDamage,cancelOnExertion); }
        public void CancelServerTreatment(long operationId) { RequireAuthority();runtime.CancelTreatment(operationId); }

        public void ConfigureServer(NetworkManager server,VitalsConfiguration configuration,VitalsRuntimeCapture capture)
        {
            if(server==null || !server.IsServer || IsSpawned || runtime!=null)throw new InvalidOperationException("VITALS_RUNTIME_SERVER_BIND");
            this.configuration=configuration;runtime=new CharacterVitalsRuntime(configuration,capture);
        }
        public override void OnNetworkSpawn()
        {
            avatar=GetComponent<PrototypeAvatar>();
            if(!IsServer)return;
            if(runtime==null)throw new InvalidOperationException("VITALS_RUNTIME_UNBOUND");
            avatar.AttachVitalsRuntime(this);Publish();
        }
        public override void OnNetworkDespawn()
        {
            if(runtime==null)return;
            runtime.Suspend();ServerDespawned?.Invoke(runtime.Capture());
        }
        public bool Advance(float simulationDeltaSeconds,bool moving,bool sprintRequested)
        {
            RequireServer();
            if(!avatar.HasServerAuthority()){Suspend();return false;}
            runtime.Resume();
            decimal previous=runtime.State.Health;simulationTick=checked(simulationTick+1);
            bool sprint=runtime.Step((decimal)simulationDeltaSeconds,moving,sprintRequested);Publish();PublishDeath(previous,ServerDeathCause.Environment,null);return sprint;
        }
        public void Suspend() { if(runtime!=null)runtime.Suspend(); }
        public void ApplyServerDamage(decimal amount,ServerDeathCause cause,Guid? source,decimal bleedingRate=0,long bleedingDurationMs=0)
        {
            RequireAuthority();
            if(cause!=ServerDeathCause.Environment&&cause!=ServerDeathCause.Threat)throw new ArgumentOutOfRangeException(nameof(cause));
            if(source==Guid.Empty)throw new ArgumentException("VITALS_DAMAGE_SOURCE");
            decimal previous=runtime.State.Health;
            runtime.Damage(amount,bleedingRate,bleedingDurationMs);Publish();PublishDeath(previous,cause,source);
        }
        private void PublishDeath(decimal previous,ServerDeathCause cause,Guid? source)
        {
            if(deathPublished||previous<=0||runtime.State.Health!=0)return;
            deathPublished=true;runtime.Suspend();avatar.StopServerSimulation();
            ServerDied?.Invoke(new ServerDeath(configuration,runtime.Capture(),cause,source,simulationTick));
        }
        private void RequireAuthority()
        { RequireServer();if(!avatar.HasServerAuthority())throw new InvalidOperationException("VITALS_RUNTIME_NO_AUTHORITY"); }
        private void RequireServer()
        { if(!IsSpawned || !IsServer || runtime==null)throw new InvalidOperationException("VITALS_RUNTIME_SERVER_REQUIRED"); }
        private void Publish()
        {
            Stamina.Value=(float)runtime.State.Stamina;Hunger.Value=(float)runtime.State.Hunger;Thirst.Value=(float)runtime.State.Thirst;
            avatar.RefreshVitalsProjection();
        }
    }
}
