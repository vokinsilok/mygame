using System;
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
        }
        void LateUpdate()
        {
            if(Replica==null||Body==null||!Replica.IsSpawned)return;Initialize();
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
