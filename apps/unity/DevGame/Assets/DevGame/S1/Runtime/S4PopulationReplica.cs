using System;
using System.IO;
using System.Linq;
using DevGame.World.Population;
using DevGame.S1.Zone;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace DevGame.S1
{
    // Единственная replica позы/стадий. Observer filtering/Spawn принадлежит WorldLifecycle.
    public sealed class S4PopulationReplica : NetworkBehaviour
    {
        public Animator Animation;
        public AnimationClip DeathClip;
        public BoxCollider CarcassQueryShape;
        public Transform VisualGroundingRoot;
        public Vector3 GroundingRestPosition;
        public AnimationCurve DeathGroundLift;
        static readonly int DeathState=Animator.StringToHash("Death");
        double deathAgeReceived;
        public NetworkVariable<float> DeathElapsedSeconds=new NetworkVariable<float>();
        public Transform AimPivot;
        // Логический ствол в локальных осях импортного pivot. Учитывает FBX basis/reflected visual wrapper.
        public Vector3 AimLocalForward=Vector3.forward,AimLocalUp=Vector3.up;
        public string BehaviourParameter="PopulationState",StageParameter="AttackStage",AttackKindParameter="AttackKind",HealthParameter="Health",CarcassParameter="Carcass";
        public string OpacityProperty="_PopulationOpacity";
        public NetworkVariable<FixedString64Bytes> Agent=new NetworkVariable<FixedString64Bytes>();
        public NetworkVariable<FixedString64Bytes> Profile=new NetworkVariable<FixedString64Bytes>();
        public NetworkVariable<Vector3> Position=new NetworkVariable<Vector3>();
        public NetworkVariable<Vector3> Heading=new NetworkVariable<Vector3>();
        public NetworkVariable<Vector3> LockedAim=new NetworkVariable<Vector3>();
        public NetworkVariable<float> Health=new NetworkVariable<float>();
        public NetworkVariable<float> Opacity=new NetworkVariable<float>(1);
        public NetworkVariable<byte> Behaviour=new NetworkVariable<byte>();
        public NetworkVariable<byte> Stage=new NetworkVariable<byte>();
        public NetworkVariable<byte> AttackKind=new NetworkVariable<byte>();
        public NetworkVariable<bool> Decoy=new NetworkVariable<bool>();
        public NetworkVariable<bool> Carcass=new NetworkVariable<bool>();
        // UID принятого carcass, не производная Agent на клиенте. Только existing near replica.
        public NetworkVariable<FixedString64Bytes> CarcassUID=new NetworkVariable<FixedString64Bytes>();
        public NetworkVariable<double> StageEndsAt=new NetworkVariable<double>();
        Renderer[] renderers;Collider[] colliders;bool[] authoredColliderEnabled;MaterialPropertyBlock properties;
        void Awake(){renderers=GetComponentsInChildren<Renderer>(true);colliders=GetComponentsInChildren<Collider>(true);authoredColliderEnabled=colliders.Select(c=>c.enabled).ToArray();properties=new MaterialPropertyBlock();}
        public void ValidateContent(PopulationProfile profile)=>ValidateContent(profile,true);
        // Только исходный Editor skeleton pass допускает ещё не изготовленные fallen bindings.
        // Runtime ReadRoles всегда использует строгий overload выше.
        public void ValidateContent(PopulationProfile profile,bool requireFallenBindings)
        {
            if(requireFallenBindings&&(DeathClip==null||DeathClip.length<=0||CarcassQueryShape==null||!CarcassQueryShape.transform.IsChildOf(transform)||CarcassQueryShape==GetComponent<Collider>()||CarcassQueryShape.size.x<=0||CarcassQueryShape.size.y<=0||CarcassQueryShape.size.z<=0))throw new InvalidDataException("S4_POPULATION_FALLEN_BODY_BINDING:"+profile.Key);
            if(requireFallenBindings&&(Animation==null||VisualGroundingRoot==null||VisualGroundingRoot==transform||!VisualGroundingRoot.IsChildOf(transform)||!Animation.transform.IsChildOf(VisualGroundingRoot)||!Finite(GroundingRestPosition)||DeathGroundLift==null||DeathGroundLift.length<2||DeathGroundLift.keys.Any(k=>!float.IsFinite(k.time)||!float.IsFinite(k.value)||k.time<0||k.value<0||k.value>4)))throw new InvalidDataException("S4_POPULATION_GROUNDED_DEATH_BINDING:"+profile.Key);
            foreach(var collider in GetComponentsInChildren<Collider>(true))
                if(!(collider is CapsuleCollider)&&!(collider is SphereCollider)&&!(collider is BoxCollider)&&!(collider is MeshCollider mesh&&mesh.convex))throw new InvalidDataException("S4_POPULATION_QUERY_COLLIDER_REQUIRED:"+profile.Key);
            if(Animation==null||Animation.runtimeAnimatorController==null||Animation.applyRootMotion)throw new InvalidDataException("S4_POPULATION_ANIMATION_REQUIRED:"+profile.Key);
            ValidateAnimationParameterContract();
            if(profile.Attacks.Any(a=>a.Kind==PopulationAttackKind.Shot||a.Kind==PopulationAttackKind.Disorient)&&(AimPivot==null||AimPivot==transform||!AimPivot.IsChildOf(transform)))throw new InvalidDataException("S4_POPULATION_AIM_RIG_REQUIRED:"+profile.Key);
            if(AimPivot!=null&&(!Finite(AimLocalForward)||!Finite(AimLocalUp)||AimLocalForward.sqrMagnitude<.0001f||AimLocalUp.sqrMagnitude<.0001f||Mathf.Abs(Vector3.Dot(AimLocalForward.normalized,AimLocalUp.normalized))>.99f))throw new InvalidDataException("S4_POPULATION_AIM_BASIS_REQUIRED:"+profile.Key);
#if !UNITY_SERVER
            // Dedicated Server Optimizations удаляет shaders; строгий material census остаётся в Editor/client.
            if(profile.Has(PopulationTraits.Camouflage)||profile.Has(PopulationTraits.Decoys))
                foreach(var renderer in GetComponentsInChildren<Renderer>(true))foreach(var material in renderer.sharedMaterials)
                    if(material==null||!material.HasProperty(OpacityProperty))throw new InvalidDataException("S4_POPULATION_MASK_MATERIAL_REQUIRED:"+profile.Key);
#endif
        }
        void ValidateAnimationParameterContract()
        {
            // Читаем метаданные контроллера отдельно от runtime playable экземпляра Animator.
            // Без output/Play/Evaluate/создания Animator: прежние пять строгих имён и типов.
            var graph=PlayableGraph.Create("S4-population-controller-contract");
            try
            {
                var playable=AnimatorControllerPlayable.Create(graph,Animation.runtimeAnimatorController);
                if(!playable.IsValid())throw new InvalidDataException("S4_POPULATION_ANIMATION_PARAMETER:controller");
                var parameters=new AnimatorControllerParameter[playable.GetParameterCount()];
                for(int i=0;i<parameters.Length;i++)parameters[i]=playable.GetParameter(i);
                RequireParameter(parameters,BehaviourParameter,AnimatorControllerParameterType.Int);RequireParameter(parameters,StageParameter,AnimatorControllerParameterType.Int);
                RequireParameter(parameters,AttackKindParameter,AnimatorControllerParameterType.Int);RequireParameter(parameters,HealthParameter,AnimatorControllerParameterType.Float);RequireParameter(parameters,CarcassParameter,AnimatorControllerParameterType.Bool);
            }
            finally{if(graph.IsValid())graph.Destroy();}
        }
        static void RequireParameter(AnimatorControllerParameter[] parameters,string name,AnimatorControllerParameterType kind)
        {if(string.IsNullOrEmpty(name)||!parameters.Any(p=>p.name==name&&p.type==kind))throw new InvalidDataException("S4_POPULATION_ANIMATION_PARAMETER:"+name);}
        public void StopPhysics(){foreach(var c in colliders??GetComponentsInChildren<Collider>(true))c.enabled=false;}
        public void PrepareDecoy(){StopPhysics();}
        public void PrepareServer(NetworkManager server,ZonePopulationProjection frame,PopulationAgent source)
        {
            if(server==null||!server.IsServer||IsSpawned)throw new InvalidOperationException("S4_POPULATION_PRESPAWN_SERVER_REQUIRED");
            Assign(frame,source);transform.position=V(frame.Position);StopPhysics();
        }
        public override void OnNetworkSpawn()
        {deathAgeReceived=Time.realtimeSinceStartupAsDouble;DeathElapsedSeconds.OnValueChanged+=DeathAgeChanged;if(IsServer&&!Decoy.Value)for(int i=0;i<colliders.Length;i++)colliders[i].enabled=authoredColliderEnabled[i];Apply();}
        public override void OnNetworkDespawn(){DeathElapsedSeconds.OnValueChanged-=DeathAgeChanged;StopPhysics();}
        void DeathAgeChanged(float before,float after){deathAgeReceived=Time.realtimeSinceStartupAsDouble;}
        public void Write(ZonePopulationProjection frame,PopulationAgent source)
        {
            if(!IsServer||!IsSpawned)throw new InvalidOperationException("S4_POPULATION_REPLICA_NOT_PUBLISHED");
            Assign(frame,source);Apply();
        }
        void Assign(ZonePopulationProjection frame,PopulationAgent source)
        {
            Agent.Value=new FixedString64Bytes(frame.Id.ToString("D"));Profile.Value=new FixedString64Bytes(source.Profile);
            Position.Value=V(frame.Position);Heading.Value=V(frame.Direction);LockedAim.Value=V(frame.LockedAim);Health.Value=source.Health;
            Opacity.Value=frame.Opacity;Behaviour.Value=(byte)frame.Behaviour;Stage.Value=(byte)frame.AttackStage;AttackKind.Value=(byte)frame.AttackKind;
            Decoy.Value=frame.Decoy;Carcass.Value=frame.Carcass;
            DeathElapsedSeconds.Value=frame.Carcass?Mathf.Clamp(frame.DeathElapsedSeconds,0,86400):0;
            CarcassUID.Value=new FixedString64Bytes(!frame.Decoy&&frame.Carcass&&source.Carcass!=null&&source.Carcass.Remaining>0?source.Carcass.Id.ToString("D"):"");
            StageEndsAt.Value=frame.StageEndsAt;
        }
        void LateUpdate(){if(IsSpawned)Apply();}
        void Apply()
        {
            transform.position=Position.Value;if(Heading.Value.sqrMagnitude>.0001f)transform.rotation=Quaternion.LookRotation(Heading.Value.normalized,Vector3.up);
            if(Animation!=null){Animation.SetInteger(BehaviourParameter,Behaviour.Value);Animation.SetInteger(StageParameter,Stage.Value);Animation.SetInteger(AttackKindParameter,AttackKind.Value);Animation.SetFloat(HealthParameter,Health.Value);Animation.SetBool(CarcassParameter,Carcass.Value);}
            if(Animation!=null&&Carcass.Value&&DeathClip!=null)
            {
                // Возраст смерти приходит из сохранённого server working clock. Поздний observer
                // сразу видит нужную позу; клиент плавно двигает только косметический clip time.
                double extra=IsServer?0:Math.Max(0,Time.realtimeSinceStartupAsDouble-deathAgeReceived);
                float age=(float)Math.Min(DeathClip.length,DeathElapsedSeconds.Value+extra);
                Animation.Play(DeathState,0,Mathf.Clamp01(age/DeathClip.length));if(IsClient)Animation.Update(0);
                if(VisualGroundingRoot!=null&&DeathGroundLift!=null)VisualGroundingRoot.localPosition=GroundingRestPosition+Vector3.up*Mathf.Max(0,DeathGroundLift.Evaluate(age));
            }
            else if(VisualGroundingRoot!=null)VisualGroundingRoot.localPosition=GroundingRestPosition;
            if(AimPivot!=null&&Stage.Value!=(byte)PopulationAttackStage.None)
            {
                var aim=LockedAim.Value+Vector3.up*.5f-AimPivot.position;
                if(aim.sqrMagnitude>.0001f&&AimPivot.parent!=null)
                {
                    // InverseTransformDirection игнорирует отрицательный scale; матрица сохраняет настоящий basis.
                    var inverse=AimPivot.parent.worldToLocalMatrix;var direction=inverse.MultiplyVector(aim).normalized;var up=inverse.MultiplyVector(Vector3.up).normalized;
                    if(Mathf.Abs(Vector3.Dot(direction,up))>.999f)up=Vector3.Cross(direction,Mathf.Abs(direction.x)<.9f?Vector3.right:Vector3.forward).normalized;
                    AimPivot.localRotation=Quaternion.LookRotation(direction,up)*Quaternion.Inverse(Quaternion.LookRotation(AimLocalForward,AimLocalUp));
                }
            }
            if(Decoy.Value)StopPhysics();
            else
            {
                // Живой серверный capsule выключается у туши. Её отдельная низкая форма
                // измерена по настоящей конечной Death pose, а не по росту стоящего существа.
                for(int i=0;i<colliders.Length;i++)
                {
                    var collider=colliders[i];bool fallen=collider==CarcassQueryShape;collider.isTrigger=!IsServer;
                    collider.enabled=IsSpawned&&(fallen?Carcass.Value&&CarcassUID.Value.Length>0:IsServer&&!Carcass.Value&&authoredColliderEnabled[i]);
                }
            }
            if(renderers==null)return;
            foreach(var renderer in renderers){renderer.GetPropertyBlock(properties);properties.SetFloat(OpacityProperty,Opacity.Value);renderer.SetPropertyBlock(properties);}
        }
        static bool Finite(Vector3 p)=>float.IsFinite(p.x)&&float.IsFinite(p.y)&&float.IsFinite(p.z);
        static Vector3 V(PopulationPoint p)=>new Vector3(p.X,p.Y,p.Z);
    }
}
