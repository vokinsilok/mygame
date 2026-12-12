using System;
using System.Collections.Generic;
using UnityEngine;

namespace DevGame.S1
{
    [Serializable] public sealed class S4VehicleWheelPresentation
    {
        public Transform VisualPivot;
        public WheelCollider ServerCollider;
        public float RadiusMetres=.3f;
        public bool Steering;
    }

    // Только дочерние visual transforms. Не пишет body/solver, input, authority или gameplay state.
    [DefaultExecutionOrder(850),DisallowMultipleComponent]
    public sealed class S4VehicleMechanicalPresentation : MonoBehaviour
    {
        public S4VehicleReplica Replica;
        public Rigidbody Body;
        public S4VehicleWheelPresentation[] Wheels=Array.Empty<S4VehicleWheelPresentation>();
        public Transform SteeringPivot,MainRotorPivot,TailRotorPivot,PropellerPivot;
        public Vector3 SteeringLocalAxis=Vector3.forward;
        public float WheelbaseMetres=2.5f,MaximumSteeringDegrees=35,SteeringRatio=12;
        public float MainRotorRpm=320,TailRotorRatio=5.5f,PropellerRpm=1100;
        Quaternion[] wheelRest=Array.Empty<Quaternion>();Vector3[] wheelPositions=Array.Empty<Vector3>();
        float[] wheelAngles=Array.Empty<float>();
        Quaternion steeringRest,mainRest,tailRest,propellerRest;
        float forwardSpeed,steeringDegrees,mainRpm,propRpm,mainAngle,tailAngle,propAngle;
        bool initialized;

        public bool VisiblePartsReady=>visibleBinding!=null&&string.IsNullOrEmpty(VisiblePartsFailure);
        public bool VisiblePartsProjected{get;private set;}
        public string VisiblePartsFailure{get;private set;}="";
        S4VehicleVisiblePartsCatalog.Binding visibleBinding;
        Material[][] originalMaterials;
        MaterialPropertyBlock[][] originalBlocks;
        bool[] originalForceOff;
        readonly Dictionary<Material,Material> damagedMaterials=new Dictionary<Material,Material>();
        ulong visibleSequence;bool visibleWreck;
        void InitializeVisibleParts()
        {
            try
            {
                visibleBinding=S4VehicleVisiblePartsCatalog.Bind(gameObject);int count=visibleBinding.Renderers.Length;originalMaterials=new Material[count][];originalBlocks=new MaterialPropertyBlock[count][];originalForceOff=new bool[count];
                for(int i=0;i<count;i++){var r=visibleBinding.Renderers[i];originalForceOff[i]=r.forceRenderingOff;originalMaterials[i]=r.sharedMaterials;originalBlocks[i]=new MaterialPropertyBlock[originalMaterials[i].Length];for(int m=0;m<originalBlocks[i].Length;m++){var block=new MaterialPropertyBlock();r.GetPropertyBlock(block,m);originalBlocks[i][m]=block;}}
            }
            catch(Exception){visibleBinding=null;VisiblePartsFailure="S4_VISIBLE_PARTS_CONTENT_MATRIX_FAILED";Debug.LogError(VisiblePartsFailure,this);}
        }
        void ApplyVisibleParts()
        {
            if(!VisiblePartsReady||Replica==null||!Replica.IsClient)return;var state=Replica.Parts.Value;
            if(state.Sequence==0){VisiblePartsProjected=false;foreach(var r in visibleBinding.Renderers)r.forceRenderingOff=true;return;}
            if(!state.Valid()||state.ModelId.ToString()!=visibleBinding.ModelId||state.Layout!=visibleBinding.Layout||state.SlotCount!=visibleBinding.Slots.Length)
            {VisiblePartsProjected=false;if(VisiblePartsFailure.Length==0){VisiblePartsFailure="S4_VISIBLE_PARTS_PROJECTION_LAYOUT_MISMATCH";Debug.LogError(VisiblePartsFailure,this);}return;}
            bool wreck=Replica.Motion.Value.Wreck;if(VisiblePartsProjected&&visibleSequence==state.Sequence&&visibleWreck==wreck)return;
            try
            {
                var damageShader=S4VehicleVisiblePartsCatalog.RequireDamageShader();
                for(int i=0;i<visibleBinding.Renderers.Length;i++)
                {
                    var r=visibleBinding.Renderers[i];int slot=visibleBinding.RendererSlots[i];uint bit=1u<<slot;bool installed=(state.Installed&bit)!=0,body=visibleBinding.Slots[slot]=="body",destroyed=(state.Destroyed&bit)!=0||body&&wreck,damaged=(state.Damaged&bit)!=0||destroyed;
                    r.forceRenderingOff=originalForceOff[i]||!installed;
                    if(!installed||!damaged){r.sharedMaterials=originalMaterials[i];for(int m=0;m<originalBlocks[i].Length;m++)r.SetPropertyBlock(originalBlocks[i][m],m);continue;}
                    var materials=new Material[originalMaterials[i].Length];
                    for(int m=0;m<materials.Length;m++)
                    {
                        var source=originalMaterials[i][m];if(!damagedMaterials.TryGetValue(source,out var material)){material=new Material(source){shader=damageShader,name=source.name+"_CommittedDamage"};material.CopyPropertiesFromMaterial(source);damagedMaterials.Add(source,material);}materials[m]=material;
                    }
                    r.sharedMaterials=materials;
                    for(int m=0;m<materials.Length;m++){var block=new MaterialPropertyBlock();r.GetPropertyBlock(block,m);block.SetFloat("_S4PartDamage",destroyed?1:.28f);block.SetFloat("_S4PartDestroyed",destroyed?1:0);block.SetFloat("_S4PartBody",body?1:0);block.SetFloat("_S4PartSeed",slot*17+.5f);r.SetPropertyBlock(block,m);}
                }
                visibleSequence=state.Sequence;visibleWreck=wreck;VisiblePartsProjected=true;
            }
            catch(Exception){VisiblePartsProjected=false;VisiblePartsFailure="S4_VISIBLE_PARTS_DAMAGE_PRESENTATION_FAILED";Debug.LogError(VisiblePartsFailure,this);}
        }
        void RestoreVisibleParts()
        {
            if(visibleBinding==null||originalMaterials==null)return;
            for(int i=0;i<visibleBinding.Renderers.Length;i++)if(visibleBinding.Renderers[i]!=null){var r=visibleBinding.Renderers[i];r.forceRenderingOff=originalForceOff[i];r.sharedMaterials=originalMaterials[i];for(int m=0;m<originalBlocks[i].Length;m++)r.SetPropertyBlock(originalBlocks[i][m],m);}
            visibleSequence=0;VisiblePartsProjected=false;
        }
        void OnDisable(){RestoreVisibleParts();}
        void OnDestroy(){RestoreVisibleParts();foreach(var material in damagedMaterials.Values)if(material!=null)Destroy(material);damagedMaterials.Clear();}
        void OnGUI(){if(VisiblePartsFailure.Length>0&&Replica!=null&&Replica.IsClient){GUI.color=Color.red;GUI.Label(new Rect(20,70,700,32),"Ошибка содержимого транспорта: "+VisiblePartsFailure);GUI.color=Color.white;}}
        void Awake(){Initialize();}
        void Initialize()
        {
            if(initialized)return;
            wheelRest=new Quaternion[Wheels.Length];wheelPositions=new Vector3[Wheels.Length];wheelAngles=new float[Wheels.Length];
            for(int i=0;i<Wheels.Length;i++)if(Wheels[i]?.VisualPivot!=null){wheelRest[i]=Wheels[i].VisualPivot.localRotation;wheelPositions[i]=Wheels[i].VisualPivot.localPosition;}
            steeringRest=SteeringPivot!=null?SteeringPivot.localRotation:Quaternion.identity;
            mainRest=MainRotorPivot!=null?MainRotorPivot.localRotation:Quaternion.identity;
            tailRest=TailRotorPivot!=null?TailRotorPivot.localRotation:Quaternion.identity;
            propellerRest=PropellerPivot!=null?PropellerPivot.localRotation:Quaternion.identity;initialized=true;
#if !UNITY_SERVER
            InitializeVisibleParts();
#endif
        }
        void LateUpdate()
        {
            if(Replica==null||Body==null||!Replica.IsSpawned)return;Initialize();ApplyVisibleParts();
            float dt=Mathf.Clamp(Time.deltaTime,0,.1f);if(dt<=0)return;
            var motion=Replica.Motion.Value;
            bool stale=Replica.ReplicaStale||motion.Sequence==0;
            bool halted=stale||motion.Wreck;
            float actualForward=Vector3.Dot(motion.LinearVelocity,transform.forward);
            if(!float.IsFinite(actualForward))actualForward=0;
            forwardSpeed=Mathf.MoveTowards(forwardSpeed,halted?0:actualForward,dt*(halted?20:80));
            float estimate=0;
            if(!halted&&Mathf.Abs(actualForward)>.35f)
            {
                // Только визуальная оценка: реальный yaw rate / velocity из серверной projection.
                float yawRate=Vector3.Dot(motion.AngularVelocity,transform.up);
                if(float.IsFinite(yawRate))estimate=Mathf.Atan(WheelbaseMetres*yawRate/actualForward)*Mathf.Rad2Deg;
            }
            steeringDegrees=Mathf.MoveTowards(steeringDegrees,Mathf.Clamp(estimate,-MaximumSteeringDegrees,MaximumSteeringDegrees),dt*120);
            float serverSteer=0;int serverSteeringCount=0;
            bool actualSolver=Replica.IsServer&&!Body.isKinematic;
            for(int i=0;i<Wheels.Length;i++)
            {
                var wheel=Wheels[i];if(wheel?.VisualPivot==null||wheel.RadiusMetres<=0)continue;
                if(actualSolver&&wheel.ServerCollider!=null&&wheel.ServerCollider.enabled)
                {
                    // GetWorldPose читает единственный серверный solver; ни одно поле WheelCollider не меняется.
                    wheel.ServerCollider.GetWorldPose(out var p,out var q);wheel.VisualPivot.SetPositionAndRotation(p,q);
                    if(wheel.Steering){serverSteer+=wheel.ServerCollider.steerAngle;serverSteeringCount++;}
                }
                else
                {
                    wheelAngles[i]=Mathf.Repeat(wheelAngles[i]+forwardSpeed/wheel.RadiusMetres*Mathf.Rad2Deg*dt,360);
                    wheel.VisualPivot.localPosition=wheelPositions[i];
                    wheel.VisualPivot.localRotation=wheelRest[i]*Quaternion.AngleAxis(wheel.Steering?steeringDegrees:0,Vector3.up)*Quaternion.AngleAxis(wheelAngles[i],Vector3.right);
                }
            }
            float steer=serverSteeringCount>0?serverSteer/serverSteeringCount:steeringDegrees;
            if(SteeringPivot!=null)SteeringPivot.localRotation=steeringRest*Quaternion.AngleAxis(-steer*SteeringRatio,SteeringLocalAxis.normalized);
            bool powered=!halted&&motion.EngineOn;
            mainRpm=Mathf.MoveTowards(mainRpm,powered?MainRotorRpm:0,dt*(powered?140:110));
            propRpm=Mathf.MoveTowards(propRpm,powered?PropellerRpm:0,dt*(powered?850:700));
            mainAngle=Mathf.Repeat(mainAngle+mainRpm*6*dt,360);tailAngle=Mathf.Repeat(tailAngle+mainRpm*TailRotorRatio*6*dt,360);propAngle=Mathf.Repeat(propAngle+propRpm*6*dt,360);
            if(MainRotorPivot!=null)MainRotorPivot.localRotation=mainRest*Quaternion.AngleAxis(mainAngle,Vector3.up);
            if(TailRotorPivot!=null)TailRotorPivot.localRotation=tailRest*Quaternion.AngleAxis(tailAngle,Vector3.right);
            if(PropellerPivot!=null)PropellerPivot.localRotation=propellerRest*Quaternion.AngleAxis(propAngle,Vector3.forward);
        }
    }
}
