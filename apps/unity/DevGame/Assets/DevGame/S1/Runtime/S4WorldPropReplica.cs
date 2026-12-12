using System;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1
{
    public enum S4WorldPropStage : byte { Idle, Held, Flight, Settling }
    public sealed class S4WorldPropSignal
    {
        public Guid Prop, Boot, VictimBody;
        public bool DamageableAtContact;
        public long Generation;
        public Collider Collider;
        public Vector3 Position,Velocity,AngularVelocity,Contact;
        public Quaternion Rotation;
        public bool Rest;
    }
    // NGO публикует только actual pose. Ни клиент, ни эта replica не назначают владение/урон.
    [RequireComponent(typeof(Rigidbody),typeof(NetworkObject))]
    public sealed class S4WorldPropReplica : NetworkBehaviour
    {
        public NetworkVariable<FixedString64Bytes> Prop=new NetworkVariable<FixedString64Bytes>();
        public NetworkVariable<Vector3> Position=new NetworkVariable<Vector3>();
        public NetworkVariable<Quaternion> Rotation=new NetworkVariable<Quaternion>(Quaternion.identity);
        public NetworkVariable<byte> Stage=new NetworkVariable<byte>();
        Rigidbody body;Collider[] colliders;bool[] authoredEnabled;Guid uid,boot;long generation;
        Func<S4WorldPropSignal,bool> signal;Func<Vector3,Vector3,bool> ready;
        S4WorldPropStage phase;bool paused,waitingGeometry,contactObserved,acceptedOnce;Vector3 savedVelocity,savedAngular;float stillFor;
        public Rigidbody Body=>body;
        public bool AwaitingCommit=>paused;
        void Awake(){body=GetComponent<Rigidbody>();colliders=GetComponentsInChildren<Collider>(true);authoredEnabled=colliders.Select(c=>c.enabled).ToArray();StopPhysics();}
        public void PrepareServer(Guid id,Guid worldBoot,long sourceGeneration,S4WorldPropStage accepted,Vector3 position,Quaternion rotation,Func<S4WorldPropSignal,bool> contact,Func<Vector3,Vector3,bool> collisionReady)
        {
            if(IsSpawned||id==Guid.Empty||worldBoot==Guid.Empty)throw new InvalidOperationException("S4_WORLD_PROP_PRESPAWN_FENCE");
            uid=id;boot=worldBoot;generation=sourceGeneration;phase=accepted;Stage.Value=(byte)accepted;signal=contact;ready=collisionReady;Prop.Value=new FixedString64Bytes(id.ToString("D"));Position.Value=position;Rotation.Value=rotation;body.position=position;body.rotation=rotation;StopPhysics();
        }
        public override void OnNetworkSpawn(){if(!IsServer)StopPhysics();}
        public void Accept(long sourceGeneration,S4WorldPropStage accepted,Vector3 position,Quaternion rotation,Vector3 velocity,Vector3 angularVelocity)
        {
            if(!IsServer||!IsSpawned)throw new InvalidOperationException("S4_WORLD_PROP_NOT_PUBLISHED");
            bool newClaim=generation!=sourceGeneration;
            bool transition=!acceptedOnce||newClaim||phase!=accepted||paused;acceptedOnce=true;
            if(newClaim||accepted==S4WorldPropStage.Idle||accepted==S4WorldPropStage.Held||phase==S4WorldPropStage.Held&&accepted==S4WorldPropStage.Flight){contactObserved=false;stillFor=0;}
            generation=sourceGeneration;phase=accepted;Stage.Value=(byte)accepted;
            if(transition||accepted==S4WorldPropStage.Held||accepted==S4WorldPropStage.Idle)
            {body.isKinematic=true;body.position=position;body.rotation=rotation;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
            paused=false;
            for(int i=0;i<colliders.Length;i++)colliders[i].enabled=authoredEnabled[i];
            bool dynamic=accepted==S4WorldPropStage.Flight||accepted==S4WorldPropStage.Settling;
            if(dynamic&&transition){savedVelocity=velocity;savedAngular=angularVelocity;waitingGeometry=!ready(position,velocity);if(!waitingGeometry){body.isKinematic=false;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;body.linearVelocity=velocity;body.angularVelocity=angularVelocity;body.WakeUp();}}
            else if(!dynamic){waitingGeometry=false;body.isKinematic=true;}
            PublishPose();
        }
        public void StopPhysics(){if(body==null)body=GetComponent<Rigidbody>();if(body!=null)body.isKinematic=true;foreach(var c in colliders??GetComponentsInChildren<Collider>(true))c.enabled=false;}
        public void FreezeForCommit(){if(paused)return;savedVelocity=body.linearVelocity;savedAngular=body.angularVelocity;paused=true;body.isKinematic=true;}
        public void PublishPose(){if(!IsServer||!IsSpawned||paused)return;Position.Value=body.position;Rotation.Value=body.rotation;}
        public Vector3 CurrentVelocity=>paused||waitingGeometry?savedVelocity:body.isKinematic?Vector3.zero:body.linearVelocity;
        public Vector3 CurrentAngularVelocity=>paused||waitingGeometry?savedAngular:body.isKinematic?Vector3.zero:body.angularVelocity;
        void FixedUpdate()
        {
            if(S4PhysicsSpaces.ServerCaptureSuspended)return;
            if(!IsServer||!IsSpawned||paused||phase!=S4WorldPropStage.Flight&&phase!=S4WorldPropStage.Settling)return;
            if(waitingGeometry){if(!ready(body.position,savedVelocity))return;waitingGeometry=false;body.isKinematic=false;body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;body.linearVelocity=savedVelocity;body.angularVelocity=savedAngular;body.WakeUp();}
            if(!ready(body.position,body.linearVelocity)){savedVelocity=body.linearVelocity;savedAngular=body.angularVelocity;waitingGeometry=true;body.isKinematic=true;return;}
            bool still=body.IsSleeping()||body.linearVelocity.sqrMagnitude<.0025f&&body.angularVelocity.sqrMagnitude<.01f;
            stillFor=still?stillFor+Time.fixedDeltaTime:0;
            if(phase==S4WorldPropStage.Settling&&contactObserved&&stillFor>=1)Emit(null,body.position,true);
        }
        void OnCollisionEnter(Collision collision){if(collision.contactCount>0){contactObserved=true;Emit(collision.collider,collision.GetContact(0).point,false);}}
        void OnCollisionStay(Collision collision){if(collision.contactCount>0)contactObserved=true;}
        void Emit(Collider collider,Vector3 point,bool rest)
        {
            if(!IsServer||!IsSpawned||paused||phase!=S4WorldPropStage.Flight&&phase!=S4WorldPropStage.Settling)return;
            var value=new S4WorldPropSignal{Prop=uid,Boot=boot,Generation=generation,Collider=collider,Position=body.position,Rotation=body.rotation,Velocity=body.linearVelocity,AngularVelocity=body.angularVelocity,Contact=point,Rest=rest};
            if(signal!=null&&signal(value))FreezeForCommit();
        }
        void LateUpdate(){if(!IsSpawned)return;if(IsServer)PublishPose();else{transform.SetPositionAndRotation(Position.Value,Rotation.Value);StopPhysics();}}
    }
}
