using System;
using System.Linq;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    [Serializable] public sealed class S4VehicleWheelRig
    {
        public string SlotId="";
        public WheelCollider Collider;
        public bool Driven, Steering;
    }
    [Serializable] public sealed class S4VehicleBuoyancyRig
    {
        public Transform Point;
        [Min(.001f)] public float CubicMetres=.4f, FullSubmersionMetres=.5f;
    }

    // Один motor на один реальный Rigidbody/VehicleUID. Root владеет registry/spawn/persistence.
    // Нет Rpc, Camera, Audio, Input polling, создания collider или альтернативного fleet.
    [DisallowMultipleComponent]
    public sealed partial class S4VehicleServerMotor : MonoBehaviour
    {
        [SerializeField] Rigidbody body;
        [SerializeField] Collider[] hullColliders=Array.Empty<Collider>();
        [SerializeField] S4VehicleMotorProfile profile=new S4VehicleMotorProfile();
        [SerializeField] S4VehicleWheelRig[] wheels=Array.Empty<S4VehicleWheelRig>();
        [SerializeField] Transform[] seatAnchors=Array.Empty<Transform>();
        [SerializeField] S4VehicleBuoyancyRig[] buoyancy=Array.Empty<S4VehicleBuoyancyRig>();
        [SerializeField] Transform propeller, rotorHub;

        NetworkManager network;
        IS4VehiclePhysicsAuthority authority;
        IPrototypeWorldStreaming streaming;
        Guid vehicleId, runtimeEpoch, driverCharacter, driverBody, driverSession;
        ulong driverPeer;
        long appliedRestoreRevision;
        Guid controlGeneration;
        S4VehicleControlIntent input;
        ulong acceptedSequence;
        double lastInputAt=-1, lastClock=-1, nextPublish;
        bool clockFault, haveSafePose;
        Vector3 safePosition;
        Quaternion safeRotation;
        S4VehicleWaterSample[] waterSamples=Array.Empty<S4VehicleWaterSample>();
        S4VehicleWaterSample propellerWater;
        S4VehicleState checkedDriveState, checkedWheelState;
        S3SocietyState checkedSociety;
        S4VehicleSettings checkedSettings;
        Guid checkedCharacter, checkedBody, checkedEpoch;
        bool checkedDriveAllowed;
        bool[] wheelAvailable=Array.Empty<bool>();

        public Guid VehicleId=>vehicleId;
        public Guid ControlGeneration=>controlGeneration;
        public float ControlDeadmanSeconds=>profile.DeadmanSeconds;
        public float ControlInputIntervalSeconds=>profile.MinimumInputIntervalSeconds;
        public S4VehicleCategory ControlCategory=>profile.Category;
        // Просмотр не вызывает RefreshDriver/RevokeControl и не сбрасывает clock/sequence.
        public bool TryReadCurrentControl(Guid epoch,S4VehicleDriverIdentity identity,out Guid generation,out ulong sequence)
        {
            generation=Guid.Empty;sequence=0;double now=Time.realtimeSinceStartupAsDouble;
            if(!ServerBound||epoch!=runtimeEpoch||controlGeneration==Guid.Empty||identity==null||
                identity.CharacterId!=driverCharacter||identity.BodyId!=driverBody||identity.SessionId!=driverSession||identity.SenderClientId!=driverPeer||
                !Finite(now)||identity.LeaseExpiresMonotonicSeconds<=now||lastInputAt>=0&&now-lastInputAt>profile.DeadmanSeconds)return false;
            generation=controlGeneration;sequence=acceptedSequence;return true;
        }
        ulong collisionSequence;
        long physicsContinuity;
        bool captureWasSuspended;
        // Фактический seat anchor, ещё до принятия intent; позиция клиента/старый avatar transform не используется.
        public bool TryCaptureDriverPosition(out Vector3 point)
        {
            point=default;if(!ServerBound||body==null||body.isKinematic||seatAnchors==null||seatAnchors.Length<1||seatAnchors[0]==null)return false;
            point=seatAnchors[0].position;return Finite(point);
        }
        public ulong LastAcceptedSequence=>acceptedSequence;
        public ulong AcceptedInputs { get; private set; }
        public ulong RejectedInputs { get; private set; }
        public S4VehicleMotorStatus Status { get; private set; }=S4VehicleMotorStatus.Unbound;

        void Awake(){HoldPhysics(true);}
        void OnDisable(){RevokeControl();HoldPhysics(!ServerBound);}
        bool ServerBound=>network!=null&&network.IsListening&&network.IsServer&&authority!=null&&vehicleId!=Guid.Empty;

        public void BindServer(NetworkManager server,IS4VehiclePhysicsAuthority resolver,IPrototypeWorldStreaming worldStreaming,Guid uid)
        {
            if(vehicleId!=Guid.Empty||server==null||!server.IsServer||!server.IsListening||resolver==null||worldStreaming==null||uid==Guid.Empty)
                throw new InvalidOperationException("S4_MOTOR_SERVER_BIND");
            if(profile==null)throw new InvalidOperationException("S4_MOTOR_PROFILE_REQUIRED");profile.Validate();ValidateEquipment();
            network=server;authority=resolver;streaming=worldStreaming;vehicleId=uid;
            runtimeEpoch=Guid.Empty;appliedRestoreRevision=0;clockFault=false;lastClock=-1;nextPublish=0;haveSafePose=false;RevokeControl();
            body.linearDamping=profile.LinearDamping;body.angularDamping=profile.AngularDamping;body.useGravity=true;
            waterSamples=new S4VehicleWaterSample[buoyancy.Length];wheelAvailable=new bool[wheels.Length];checkedDriveState=checkedWheelState=null;checkedSociety=null;checkedSettings=null;
            Status=S4VehicleMotorStatus.AwaitingRestore;HoldPhysics(false);
        }
        public void UnbindServer()
        {
            RevokeControl();HoldPhysics(true);network=null;authority=null;streaming=null;vehicleId=runtimeEpoch=Guid.Empty;appliedRestoreRevision=0;haveSafePose=false;Status=S4VehicleMotorStatus.Unbound;
        }
        // Вызывается Root transport handler с реальным Rpc Receive.SenderClientId.
        // Никакой переданный клиентом Guid actor/body/session не используется.
        public bool TrySubmitInput(ulong receivedSenderClientId,S4VehicleControlIntent intent)
        {
            bool accepted=false;
            try
            {
                if(!ServerBound||Status!=S4VehicleMotorStatus.Simulating||!ReadClock(out var now)||!ReadFrame(out var frame,out var vehicle)||frame.TransactionPaused||vehicle.Location!=S4VehicleLocation.World||frame.State.RuntimeEpoch!=runtimeEpoch||frame.RestoreRevision!=appliedRestoreRevision) return Reject();
                if(!RefreshDriver(frame,vehicle,now)||!authority.TryResolveInputSender(receivedSenderClientId,out var sender)||!SameDriver(sender,frame.Driver,now)||sender.SenderClientId!=receivedSenderClientId)return Reject();
                if(lastInputAt>=0&&now-lastInputAt>profile.DeadmanSeconds){RevokeControl();return Reject();}
                if(intent.RuntimeEpoch!=runtimeEpoch||intent.ControlGeneration==Guid.Empty||intent.ControlGeneration!=controlGeneration||!Bounded(intent)||intent.Sequence==0||intent.Sequence<=acceptedSequence||intent.Sequence-acceptedSequence>profile.MaximumSequenceGap)return Reject();
                if(lastInputAt>=0&&now-lastInputAt<profile.MinimumInputIntervalSeconds)return Reject();
                if(!authority.TryAcceptControlCause(vehicleId,intent,sender))return Reject();
                input=intent;acceptedSequence=intent.Sequence;lastInputAt=now;AcceptedInputs++;accepted=true;
            }
            catch(Exception){Status=S4VehicleMotorStatus.MissingAuthority;RevokeControl();HoldPhysics(false);}
            return accepted||Reject();
        }
        bool Reject(){RejectedInputs++;return false;}

        void FixedUpdate()
        {
            if(S4PhysicsSpaces.ServerCaptureSuspended)
            {if(!captureWasSuspended){physicsContinuity=checked(physicsContinuity+1);captureWasSuspended=true;}return;}
            captureWasSuspended=false;
            if(!ServerBound){RevokeControl();HoldPhysics(true);return;}
            try
            {
                if(!ReadClock(out var now)){Stop(S4VehicleMotorStatus.ClockFault);return;}
                if(!ReadFrame(out var frame,out var vehicle)){Stop(S4VehicleMotorStatus.MissingAuthority);return;}
                if(frame.State.RuntimeEpoch!=runtimeEpoch)
                {runtimeEpoch=frame.State.RuntimeEpoch;appliedRestoreRevision=0;haveSafePose=false;RevokeControl();}
                if(frame.TransactionPaused){Stop(S4VehicleMotorStatus.Paused);return;}
                if(vehicle.Location!=S4VehicleLocation.World){Stop(S4VehicleMotorStatus.Stored);return;}
                if(frame.RestoreRevision<appliedRestoreRevision){Stop(S4VehicleMotorStatus.AwaitingRestore);return;}
                if(frame.RestoreRevision>appliedRestoreRevision)RestorePose(frame,vehicle);
                if(!EquipmentIntact()||!Finite(Time.fixedDeltaTime)||Time.fixedDeltaTime<=0||Time.fixedDeltaTime>profile.MaximumFixedStepSeconds){Stop(S4VehicleMotorStatus.InvalidEquipment);return;}
                if(!PhysicsPoseFinite()){StopAtSafePose(S4VehicleMotorStatus.InvalidEquipment);return;}
                float radius=profile.CollisionEnvelopeMetres+profile.CollisionSkinMetres;
                if(!streaming.IsCollisionReady(body.position,radius)){StopAtSafePose(S4VehicleMotorStatus.StreamingPending);return;}
                safePosition=body.position;safeRotation=body.rotation;haveSafePose=true;
                float horizon=Mathf.Max(Time.fixedDeltaTime,profile.PredictionSeconds);
                float velocity=body.isKinematic?0:body.linearVelocity.magnitude;
                float coverage=radius+velocity*horizon+.5f*profile.PredictionAcceleration*horizon*horizon;
                if(!Finite(coverage)||!streaming.IsCollisionReady(body.position,coverage)){Stop(S4VehicleMotorStatus.StreamingPending);return;}
                if(profile.Category==S4VehicleCategory.Boat&&!ReadWater()){Stop(S4VehicleMotorStatus.WaterUnavailable);return;}
                bool driver=RefreshDriver(frame,vehicle,now);
                if(lastInputAt>=0&&now-lastInputAt>profile.DeadmanSeconds){RevokeControl();driver=false;}
                bool powered=driver&&lastInputAt>=0&&controlGeneration!=Guid.Empty;
                var controls=powered?input:Neutral();
                UpdateWheels(frame.State,vehicle);
                ResumePhysics();
                if(profile.Category==S4VehicleCategory.Boat)SimulateBoat(controls,powered);
                else if(profile.Category==S4VehicleCategory.Helicopter)SimulateHelicopter(controls,powered);
                else SimulateGround(controls,powered);
                Status=S4VehicleMotorStatus.Simulating;
                if(now>=nextPublish){authority.PublishPhysics(BuildSample(frame,vehicle,powered));nextPublish=now+profile.SampleSeconds;}
            }
            catch(Exception){StopAtSafePose(S4VehicleMotorStatus.MissingAuthority);}
        }

        bool ReadFrame(out S4VehiclePhysicsFrame frame,out S4Vehicle vehicle)
        {
            vehicle=null;
            if(!authority.TryReadVehicle(vehicleId,out frame)||frame==null||frame.State==null||frame.Society==null||frame.Settings==null||frame.State.ServerId==Guid.Empty||frame.State.RuntimeEpoch==Guid.Empty||frame.Society.ServerId!=frame.State.ServerId||frame.Settings.ServerId!=frame.State.ServerId||
                frame.SimulationMilliseconds<frame.State.LastSimulationMilliseconds||frame.UnixSeconds<=0||frame.LastCombatUnixSeconds<0||frame.LastCombatUnixSeconds>frame.UnixSeconds||frame.RestoreRevision<=0)return false;
            vehicle=frame.Vehicle;
            if(vehicle==null||vehicle.Id!=vehicleId)return false;
            string modelId=vehicle.ModelId;
            var model=frame.Settings.Models.SingleOrDefault(x=>x.Id==modelId);
            return model!=null&&model.Category==profile.Category&&model.Seats==seatAnchors.Length&&model.Slots.Count(x=>x.Kind==S4VehiclePartKind.Wheel)==wheels.Length&&
                wheels.All(w=>model.Slots.Any(s=>s.Id==w.SlotId&&s.Kind==S4VehiclePartKind.Wheel));
        }
        bool RefreshDriver(S4VehiclePhysicsFrame frame,S4Vehicle vehicle,double now)
        {
            var driver=frame.Driver;var character=frame.DriverCharacter;
            if(driver==null||character==null||driver.CharacterId==Guid.Empty||driver.BodyId==Guid.Empty||driver.SessionId==Guid.Empty||!Finite(driver.LeaseExpiresMonotonicSeconds)||driver.LeaseExpiresMonotonicSeconds<=now||
                character.CharacterId!=driver.CharacterId||character.BodyId!=driver.BodyId||character.Health<=0||character.Vitals.Life!=S2LifeState.Conscious||
                !DriveAllowed(frame,driver))
            {RevokeControl();return false;}
            if(controlGeneration==Guid.Empty||driverCharacter!=driver.CharacterId||driverBody!=driver.BodyId||driverSession!=driver.SessionId||driverPeer!=driver.SenderClientId)
            {
                RevokeControl();driverCharacter=driver.CharacterId;driverBody=driver.BodyId;driverSession=driver.SessionId;driverPeer=driver.SenderClientId;
                controlGeneration=Guid.NewGuid();nextPublish=0;
            }
            return true;
        }
        bool DriveAllowed(S4VehiclePhysicsFrame frame,S4VehicleDriverIdentity driver)
        {
            // Published realm immutable: любой gameplay commit публикует новые State/Society refs.
            // Это кэш решения правила, не второй fleet; live life/session проверяются каждый tick.
            if(!ReferenceEquals(checkedDriveState,frame.State)||!ReferenceEquals(checkedSociety,frame.Society)||!ReferenceEquals(checkedSettings,frame.Settings)||checkedCharacter!=driver.CharacterId||checkedBody!=driver.BodyId||checkedEpoch!=frame.State.RuntimeEpoch)
            {
                checkedDriveAllowed=S4VehicleRules.CanDrive(frame.State,frame.Society,vehicleId,driver.CharacterId,driver.BodyId,frame.Settings);
                checkedDriveState=frame.State;checkedSociety=frame.Society;checkedSettings=frame.Settings;checkedCharacter=driver.CharacterId;checkedBody=driver.BodyId;checkedEpoch=frame.State.RuntimeEpoch;
            }
            return checkedDriveAllowed;
        }
        static bool SameDriver(S4VehicleDriverIdentity a,S4VehicleDriverIdentity b,double now)
        {return a!=null&&b!=null&&a.CharacterId==b.CharacterId&&a.BodyId==b.BodyId&&a.SessionId==b.SessionId&&a.SenderClientId==b.SenderClientId&&Finite(a.LeaseExpiresMonotonicSeconds)&&a.LeaseExpiresMonotonicSeconds>now;}
        bool ReadClock(out double now)
        {
            now=Time.realtimeSinceStartupAsDouble;
            if(clockFault||!Finite(now)||now<0||lastClock>=0&&now<lastClock){clockFault=true;return false;}
            lastClock=now;return true;
        }
        void RevokeControl()
        {controlGeneration=driverCharacter=driverBody=driverSession=Guid.Empty;driverPeer=0;acceptedSequence=0;lastInputAt=-1;input=Neutral();}
        static S4VehicleControlIntent Neutral()=>new S4VehicleControlIntent{Brake=1};
        static bool Bounded(S4VehicleControlIntent value)
        {return Axis(value.Throttle)&&Axis(value.Steer)&&Axis(value.Pitch)&&Axis(value.Roll)&&Unit(value.Brake)&&Unit(value.Collective);}
        static bool Axis(float value)=>Finite(value)&&value>=-1&&value<=1;
        static bool Unit(float value)=>Finite(value)&&value>=0&&value<=1;
        static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        static bool Finite(double value)=>!double.IsNaN(value)&&!double.IsInfinity(value);
        static bool Finite(Vector3 value)=>Finite(value.x)&&Finite(value.y)&&Finite(value.z);
        static bool Finite(Quaternion value)=>Finite(value.x)&&Finite(value.y)&&Finite(value.z)&&Finite(value.w);

        void RestorePose(S4VehiclePhysicsFrame frame,S4Vehicle vehicle)
        {
            var pose=vehicle.Pose;if(pose==null)throw new InvalidOperationException("S4_MOTOR_RESTORE_POSE");
            var checkedPose=S4VehicleRules.PoseFromPhysics(pose.X,pose.Y,pose.Z,pose.Yaw,pose.Pitch,pose.Roll);
            RevokeControl();HoldPhysics(false);body.position=new Vector3(checkedPose.X,checkedPose.Y,checkedPose.Z);body.rotation=Quaternion.Euler(checkedPose.Pitch,checkedPose.Yaw,checkedPose.Roll);
            appliedRestoreRevision=frame.RestoreRevision;haveSafePose=false;nextPublish=0;
        }
        void Stop(S4VehicleMotorStatus status){RevokeControl();HoldPhysics(false);Status=status;}
        void StopAtSafePose(S4VehicleMotorStatus status)
        {Stop(status);if(haveSafePose&&body!=null){body.position=safePosition;body.rotation=safeRotation;}}
        void HoldPhysics(bool disableWheels)
        {
            if(wheels!=null)foreach(var wheel in wheels)if(wheel?.Collider!=null){wheel.Collider.motorTorque=0;wheel.Collider.brakeTorque=0;if(disableWheels)wheel.Collider.enabled=false;}
            if(body==null)return;
            if(!body.isKinematic){physicsContinuity=checked(physicsContinuity+1);body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;}
        }
        void ResumePhysics()
        {if(body.isKinematic){body.isKinematic=false;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.WakeUp();}}
        bool PhysicsPoseFinite()=>Finite(body.position)&&Finite(body.rotation)&&(body.isKinematic||Finite(body.linearVelocity)&&Finite(body.angularVelocity)&&Finite(body.linearVelocity.sqrMagnitude)&&Finite(body.angularVelocity.sqrMagnitude));

        void ValidateEquipment()
        {
            if(profile==null||body==null||body.transform!=transform||!Finite(body.mass)||body.mass<=0||!Finite(body.centerOfMass)||hullColliders==null||hullColliders.Length==0||seatAnchors==null||seatAnchors.Length==0||wheels==null||buoyancy==null||!EquipmentIntact())throw new InvalidOperationException("S4_MOTOR_AUTHORED_EQUIPMENT");
            if(seatAnchors.Distinct().Count()!=seatAnchors.Length||wheels.Select(x=>x.SlotId).Distinct(StringComparer.Ordinal).Count()!=wheels.Length||wheels.Select(x=>x.Collider).Distinct().Count()!=wheels.Length)throw new InvalidOperationException("S4_MOTOR_DUPLICATE_DEVICE");
            foreach(var collider in hullColliders)
            {
                if(collider is WheelCollider||collider is MeshCollider mesh&&!mesh.convex||!(collider is BoxCollider||collider is SphereCollider||collider is CapsuleCollider||collider is MeshCollider))throw new InvalidOperationException("S4_MOTOR_DYNAMIC_COLLIDER");
                if(Vector3.Distance(collider.bounds.center,body.position)+collider.bounds.extents.magnitude>profile.CollisionEnvelopeMetres)throw new InvalidOperationException("S4_MOTOR_COLLISION_ENVELOPE");
            }
            bool ground=profile.Category!=S4VehicleCategory.Boat&&profile.Category!=S4VehicleCategory.Helicopter;
            if(ground&&(wheels.Length<2||!wheels.Any(x=>x.Driven)||!wheels.Any(x=>x.Steering))||!ground&&wheels.Length!=0)throw new InvalidOperationException("S4_MOTOR_WHEEL_LAYOUT");
            foreach(var wheel in wheels)
                if(string.IsNullOrWhiteSpace(wheel.SlotId)||!Finite(wheel.Collider.radius)||wheel.Collider.radius<=0||!Finite(wheel.Collider.suspensionDistance)||wheel.Collider.suspensionDistance<0||Vector3.Distance(wheel.Collider.transform.TransformPoint(wheel.Collider.center),body.position)+wheel.Collider.radius+wheel.Collider.suspensionDistance>profile.CollisionEnvelopeMetres)throw new InvalidOperationException("S4_MOTOR_WHEEL_ENVELOPE");
            if(profile.Category==S4VehicleCategory.Boat&&(buoyancy.Length<3||propeller==null)||profile.Category==S4VehicleCategory.Helicopter&&rotorHub==null)throw new InvalidOperationException("S4_MOTOR_PROPULSION_DEVICE");
            if(profile.Category==S4VehicleCategory.Boat)
            {
                if(buoyancy.Select(x=>x.Point).Distinct().Count()!=buoyancy.Length||Vector3.Distance(propeller.position,body.position)>profile.CollisionEnvelopeMetres||buoyancy.Any(x=>Vector3.Distance(x.Point.position,body.position)>profile.CollisionEnvelopeMetres))throw new InvalidOperationException("S4_MOTOR_FORCE_POINTS");
                bool area=false;
                for(int i=1;i<buoyancy.Length;i++)for(int j=i+1;j<buoyancy.Length;j++)
                    if(Vector3.Cross(buoyancy[i].Point.position-buoyancy[0].Point.position,buoyancy[j].Point.position-buoyancy[0].Point.position).sqrMagnitude>.0001f)area=true;
                if(!area)throw new InvalidOperationException("S4_MOTOR_BUOYANCY_AREA");
            }
            if(profile.Category==S4VehicleCategory.Helicopter&&Vector3.Distance(rotorHub.position,body.position)>profile.CollisionEnvelopeMetres)throw new InvalidOperationException("S4_MOTOR_ROTOR_ENVELOPE");
        }
        bool EquipmentIntact()
        {
            if(body==null||!body.gameObject.activeInHierarchy||hullColliders==null||hullColliders.Length==0||seatAnchors==null||wheels==null||buoyancy==null)return false;
            if(!Finite(body.mass)||body.mass<=0||!Finite(Physics.gravity)||Mathf.Abs(Physics.gravity.x)>.001f||Mathf.Abs(Physics.gravity.z)>.001f||Physics.gravity.y>=-.001f||Physics.gravity.magnitude>20)return false;
            if(hullColliders.Any(x=>x==null||!x.enabled||x.isTrigger||x.attachedRigidbody!=body)||seatAnchors.Any(x=>x==null||!x.IsChildOf(transform)||!Finite(x.position))||wheels.Any(x=>x==null||x.Collider==null||!x.Collider.gameObject.activeInHierarchy||x.Collider.GetComponentInParent<Rigidbody>()!=body||x.Collider.enabled&&x.Collider.attachedRigidbody!=body))return false;
            if(profile.Category==S4VehicleCategory.Boat&&(propeller==null||!propeller.IsChildOf(transform)||!Finite(propeller.position)||Vector3.Distance(propeller.position,body.position)>profile.CollisionEnvelopeMetres||buoyancy.Any(x=>x==null||x.Point==null||!x.Point.IsChildOf(transform)||!Finite(x.Point.position)||Vector3.Distance(x.Point.position,body.position)>profile.CollisionEnvelopeMetres||!Finite(x.CubicMetres)||x.CubicMetres<=0||!Finite(x.FullSubmersionMetres)||x.FullSubmersionMetres<=0)))return false;
            return profile.Category!=S4VehicleCategory.Helicopter||rotorHub!=null&&rotorHub.IsChildOf(transform)&&Finite(rotorHub.position)&&Vector3.Distance(rotorHub.position,body.position)<=profile.CollisionEnvelopeMetres;
        }
        void UpdateWheels(S4VehicleState state,S4Vehicle vehicle)
        {
            if(!ReferenceEquals(checkedWheelState,state))
            {
                var installed=state.Parts.Where(x=>x.HolderId==vehicle.Id&&x.Location==S4VehiclePartLocation.Installed&&x.Kind==S4VehiclePartKind.Wheel).ToArray();
                for(int i=0;i<wheels.Length;i++)wheelAvailable[i]=installed.Any(x=>x.SlotId==wheels[i].SlotId&&x.Health>0);
                checkedWheelState=state;
            }
            for(int i=0;i<wheels.Length;i++)wheels[i].Collider.enabled=wheelAvailable[i];
        }

        public bool TryCaptureTrustedSample(out S4VehiclePhysicsSample sample)
        {
            sample=null;
            if(!ServerBound||!ReadClock(out var now)||!ReadFrame(out var frame,out var vehicle)||frame.TransactionPaused||frame.State.RuntimeEpoch!=runtimeEpoch||frame.RestoreRevision!=appliedRestoreRevision||vehicle.Location!=S4VehicleLocation.World||!PhysicsPoseFinite()||!streaming.IsCollisionReady(body.position,profile.CollisionEnvelopeMetres+profile.CollisionSkinMetres))return false;
            bool powered=Status==S4VehicleMotorStatus.Simulating&&RefreshDriver(frame,vehicle,now)&&lastInputAt>=0&&now-lastInputAt<=profile.DeadmanSeconds;
            sample=BuildSample(frame,vehicle,powered);return true;
        }
        // Снимок фактического удержанного body для collision commit. Busy не означает restore старой pose.
        // Не меняет grant/driver и не подменяет время старого контакта текущим.
        public bool TryCaptureCollisionFence(out S4VehiclePhysicsSample sample)
        {
            sample=null;
            if(!ServerBound||!ReadClock(out _)||!ReadFrame(out var frame,out var vehicle)||frame.State.RuntimeEpoch!=runtimeEpoch||
                frame.RestoreRevision!=appliedRestoreRevision||vehicle.Location!=S4VehicleLocation.World||!PhysicsPoseFinite()||
                !streaming.IsCollisionReady(body.position,profile.CollisionEnvelopeMetres+profile.CollisionSkinMetres))return false;
            sample=BuildSample(frame,vehicle,false);return true;
        }
        static bool ActiveIntent(S4VehicleControlIntent value)=>Math.Abs(value.Throttle)>.01f||Math.Abs(value.Steer)>.01f||
            Math.Abs(value.Pitch)>.01f||Math.Abs(value.Roll)>.01f||value.Collective>.01f;
        S4VehiclePhysicsSample BuildSample(S4VehiclePhysicsFrame frame,S4Vehicle vehicle,bool powered)
        {
            Vector3 euler=body.rotation.eulerAngles;
            var occupants=vehicle.Seats.Where(x=>x.CharacterId!=Guid.Empty).Select(seat=>
            {
                var anchor=seatAnchors[seat.Index];var angles=anchor.rotation.eulerAngles;var point=anchor.position;
                return new S4VehicleSeatPhysicsPose{SeatIndex=seat.Index,CharacterId=seat.CharacterId,BodyId=seat.BodyId,Pose=S4VehicleRules.PoseFromPhysics(point.x,point.y,point.z,angles.y,angles.x,angles.z)};
            }).ToArray();
            return new S4VehiclePhysicsSample
            {
                Observation=new S4VehicleObservation{ServerId=frame.State.ServerId,VehicleId=vehicleId,RuntimeEpoch=runtimeEpoch,SimulationMilliseconds=frame.SimulationMilliseconds,LastCombatUnixSeconds=frame.LastCombatUnixSeconds,
                    Pose=S4VehicleRules.PoseFromPhysics(body.position.x,body.position.y,body.position.z,euler.y,euler.x,euler.z),SpeedMetersPerSecond=body.isKinematic?0:body.linearVelocity.magnitude},
                Seats=occupants,LinearVelocityMetresPerSecond=body.isKinematic?Vector3.zero:body.linearVelocity,AngularVelocityRadiansPerSecond=body.isKinematic?Vector3.zero:body.angularVelocity,
                ControlGeneration=controlGeneration,LastAcceptedSequence=acceptedSequence,PhysicsContinuity=physicsContinuity,Powered=powered,ActiveControl=powered&&ActiveIntent(input),MotorStatus=Status,Throttle=powered?input.Throttle:0,Collective=powered?input.Collective:0
            };
        }
        void OnCollisionEnter(Collision collision)
        {
            try
            {
                if(!ServerBound||body==null||body.isKinematic||collision==null||S4PhysicsSpaces.ServerCaptureSuspended||!ReadFrame(out var frame,out var vehicle)||frame.RestoreRevision!=appliedRestoreRevision||frame.State.RuntimeEpoch!=runtimeEpoch||vehicle.Location!=S4VehicleLocation.World)return;
                var contact=collision.contactCount>0?collision.GetContact(0):default;
                if(!Finite(collision.impulse)||!Finite(collision.relativeVelocity)||!Finite(contact.point)||!Finite(contact.normal))throw new InvalidOperationException("S4_MOTOR_COLLISION_DATA");
                authority.PublishCollision(new S4VehicleCollisionSample{ServerId=frame.State.ServerId,RuntimeEpoch=frame.State.RuntimeEpoch,VehicleId=vehicleId,SimulationMilliseconds=frame.SimulationMilliseconds,RestoreRevision=appliedRestoreRevision,FixedTime=Time.fixedTimeAsDouble,ContactSequence=checked(++collisionSequence),
                    ImpulseNewtonSeconds=collision.impulse,RelativeVelocityMetresPerSecond=collision.relativeVelocity,ContactPoint=collision.contactCount>0?contact.point:body.position,ContactNormal=contact.normal,ContactCount=collision.contactCount},collision.collider);
            }
            catch(Exception){StopAtSafePose(S4VehicleMotorStatus.MissingAuthority);}
        }
    }
}
