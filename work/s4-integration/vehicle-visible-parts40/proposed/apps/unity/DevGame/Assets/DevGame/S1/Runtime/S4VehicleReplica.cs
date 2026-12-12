using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.Prototype.Core;
using DevGame.S1.Server;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace DevGame.S1
{
    // Единственный writer клиентской transform транспорта. Server pose пишет только real motor.
    [DefaultExecutionOrder(800),DisallowMultipleComponent]
    public sealed class S4VehicleReplica : NetworkBehaviour
    {
        [SerializeField] Rigidbody body;
        [SerializeField] S4VehicleSeatRig[] seats=Array.Empty<S4VehicleSeatRig>();
        [SerializeField,Range(.02f,.5f)] float interpolationSeconds=.1f;
        [SerializeField,Range(0,.2f)] float maximumExtrapolationSeconds=.1f;
        public readonly NetworkVariable<FixedString64Bytes> VehicleUid=new NetworkVariable<FixedString64Bytes>(default,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<S4VehiclePublicMotion> Motion=new NetworkVariable<S4VehiclePublicMotion>(default,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);
        public readonly NetworkVariable<S4VehiclePublicParts> Parts=new NetworkVariable<S4VehiclePublicParts>(default,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);
        public NetworkList<S4VehiclePublicSeat> OccupiedSeats;
        // Root обязан поставить ReleaseOccupant в общую очередь операции death/disconnect/restore.
        public event Action<S4VehicleSeatLoss> ServerSeatLost;
        readonly Dictionary<int,S4VehicleAvatarBinding> attached=new Dictionary<int,S4VehicleAvatarBinding>();
        readonly Dictionary<Guid,S4VehicleAvatarBinding> pendingExit=new Dictionary<Guid,S4VehicleAvatarBinding>();
        readonly Dictionary<ulong,PrototypeAvatar> presented=new Dictionary<ulong,PrototypeAvatar>();
        readonly List<S4VehicleAvatarBinding> syncScratch=new List<S4VehicleAvatarBinding>();
        readonly HashSet<ulong> clientSeen=new HashSet<ulong>();
        readonly List<ulong> clientGone=new List<ulong>();
        readonly List<S4VehiclePublicMotion> buffer=new List<S4VehiclePublicMotion>(8);
        S4VehicleServerMotor motor;
        Guid uid,epoch;
        ulong sequence;
        long poseRevision;
        double latestReceipt,lastRenderTime;
        bool haveRenderTime;
        public bool ReplicaStale { get; private set; }
        // Только число мест авторского rig; без private bindings и прав.
        public int ClientSeatCount => seats.Length;

        void Awake(){OccupiedSeats=new NetworkList<S4VehiclePublicSeat>(null,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);}
        public override void OnNetworkSpawn()
        {
            ValidateRig();RequireServerOwned();Motion.OnValueChanged+=MotionChanged;
            if(!IsServer){KeepClientKinematic();AcceptMotion(Motion.Value);}
        }
        public override void OnNetworkDespawn()
        {
            Motion.OnValueChanged-=MotionChanged;
            if(IsServer)foreach(var entry in attached.Values.ToArray())if(entry.Avatar!=null)entry.Avatar.ServerLoseVehicleSeat("vehicle-despawn");
            foreach(var entry in attached.Values.ToArray())if(entry.Avatar!=null)entry.Avatar.ServerVehicleSeatInvalidated-=SeatInvalidated;
            attached.Clear();pendingExit.Clear();
#if !UNITY_SERVER
            foreach(var avatar in presented.Values)if(avatar!=null)avatar.ClientUnbindVehicleSeatPresentation(NetworkObjectId);
#endif
            presented.Clear();buffer.Clear();motor=null;uid=epoch=Guid.Empty;haveRenderTime=false;
        }
        public void ServerBind(S4VehicleServerMotor actualMotor,Guid runtimeEpoch,long initialPoseRevision)
        {
            RequireServer();ValidateRig();
            if(motor!=null||actualMotor==null||actualMotor.gameObject!=gameObject||actualMotor.VehicleId==Guid.Empty||runtimeEpoch==Guid.Empty||initialPoseRevision<=0)throw new InvalidOperationException("S4_REPLICA_BIND");
            motor=actualMotor;uid=actualMotor.VehicleId;epoch=runtimeEpoch;poseRevision=initialPoseRevision;sequence=0;Parts.Value=default;VehicleUid.Value=new FixedString64Bytes(uid.ToString("D"));
        }
        // Root вызывает из PublishPhysics/runtime projection, никогда не из клиентского RPC pose.
        public void ServerPublishMotion(S4VehiclePhysicsSample sample,S4Vehicle committedVehicle,long explicitPoseRevision)
        {
            RequireServer();ValidateSample(sample,committedVehicle);
            if(explicitPoseRevision<poseRevision)throw new InvalidOperationException("S4_REPLICA_POSE_REVISION");
            poseRevision=explicitPoseRevision;
            var p=sample.Observation.Pose;
            var value=new S4VehiclePublicMotion{Sequence=checked(++sequence),SimulationMilliseconds=sample.Observation.SimulationMilliseconds,PoseRevision=poseRevision,Position=new Vector3(p.X,p.Y,p.Z),Rotation=Quaternion.Euler(p.Pitch,p.Yaw,p.Roll),
                LinearVelocity=sample.LinearVelocityMetresPerSecond,AngularVelocity=sample.AngularVelocityRadiansPerSecond,EngineOn=committedVehicle.EngineOn,Wreck=committedVehicle.Wreck};
            if(!Valid(value))throw new InvalidOperationException("S4_REPLICA_INVALID_MOTION");Motion.Value=value;
        }
        // Only the post-durable fleet index may publish this. Send/delta is not an operation ACK.
        public void ServerPublishCommittedParts(Guid expectedVehicle,S4VehiclePublicParts value)
        {
            RequireServer();if(uid==Guid.Empty||uid!=expectedVehicle||!value.Valid()||Parts.Value.Sequence>value.Sequence)throw new InvalidOperationException("S4_REPLICA_PARTS_COMMITTED_SCOPE");
            if(Parts.Value.Sequence==value.Sequence&&Parts.Value.Sequence>0&&!Parts.Value.SameContent(value))throw new InvalidOperationException("S4_REPLICA_PARTS_MUTATED_SEQUENCE");
            if(!Parts.Value.Equals(value))Parts.Value=value;
        }
        // Фактическая post-durable посадка. Binding разрешён из текущей server session/body map.
        public void ServerProjectCommittedSeats(S4Vehicle committedVehicle,S4VehiclePhysicsSample sample,IReadOnlyDictionary<Guid,S4VehicleAvatarBinding> avatars)
        {
            RequireServer();ValidateSample(sample,committedVehicle);
            if(avatars==null||committedVehicle.Seats.Count!=seats.Length)throw new InvalidOperationException("S4_REPLICA_SEAT_PROFILE");
            var occupied=committedVehicle.Seats.Where(x=>x.CharacterId!=Guid.Empty).ToArray();var desired=new List<S4VehiclePublicSeat>();
            foreach(var entry in attached)
                if(!occupied.Any(x=>x.Index==entry.Key&&x.CharacterId==entry.Value.CharacterId&&x.BodyId==entry.Value.BodyId))throw new InvalidOperationException("S4_REPLICA_EXIT_POSE_REQUIRED");
            // Все входы проверены до привязки первого Avatar; никакого частичного списка клиентов.
            foreach(var seat in occupied)
            {
                if(seat.Index<0||seat.Index>=seats.Length||!avatars.TryGetValue(seat.CharacterId,out var binding)||binding==null||binding.CharacterId!=seat.CharacterId||binding.BodyId!=seat.BodyId||binding.Avatar==null||!binding.Avatar.IsSpawned||!binding.Avatar.IsServer||!binding.Avatar.HasServerAuthority()||binding.Avatar.Health.Value<=0)throw new InvalidOperationException("S4_REPLICA_CURRENT_BODY");
                if(binding.Avatar.VehicleSeated.Value&&!binding.Avatar.ServerHasVehicleSeat(NetworkObjectId,seat.Index))throw new InvalidOperationException("S4_REPLICA_AVATAR_ALREADY_SEATED");
                var observation=sample.Seats.SingleOrDefault(x=>x.SeatIndex==seat.Index&&x.CharacterId==seat.CharacterId&&x.BodyId==seat.BodyId);
                if(observation.Pose==null||!SamePose(seats[seat.Index].SeatAnchor,observation.Pose))throw new InvalidOperationException("S4_REPLICA_MOTOR_SEAT_ANCHOR_MISMATCH");
                if(attached.TryGetValue(seat.Index,out var old)&&old.Avatar!=binding.Avatar)throw new InvalidOperationException("S4_REPLICA_AVATAR_CHANGED");
                desired.Add(new S4VehiclePublicSeat{SeatIndex=seat.Index,AvatarNetworkId=binding.Avatar.NetworkObjectId});
            }
            if(desired.Select(x=>x.AvatarNetworkId).Distinct().Count()!=desired.Count)throw new InvalidOperationException("S4_REPLICA_DOUBLE_SEAT");
            foreach(var seat in occupied)
            {
                var binding=avatars[seat.CharacterId];
                if(!attached.ContainsKey(seat.Index))
                {
                    binding.Avatar.ServerAttachVehicleSeat(NetworkObjectId,seat.Index,seats[seat.Index].SeatAnchor,seats[seat.Index].EyeAnchor);
                    var active=new S4VehicleAvatarBinding{CharacterId=binding.CharacterId,BodyId=binding.BodyId,Avatar=binding.Avatar,SeatAttachmentId=binding.Avatar.ServerVehicleSeatBindingId};
                    attached.Add(seat.Index,active);pendingExit.Remove(binding.CharacterId);binding.Avatar.ServerVehicleSeatInvalidated+=SeatInvalidated;
                }
            }
            if(OccupiedSeats.Count!=desired.Count||Enumerable.Range(0,desired.Count).Any(i=>!OccupiedSeats[i].Equals(desired[i])))
            {OccupiedSeats.Clear();foreach(var value in desired)OccupiedSeats.Add(value);}
        }
        // Root уже подтвердил Exit/cleanup и сохранил именно эту safe pose, удерживая её резерв.
        public bool ServerCompleteExit(Guid character,Guid bodyId,Vector3 reservedSafePosition,float safeYaw)
        {
            RequireServer();var entry=attached.SingleOrDefault(x=>x.Value.CharacterId==character&&x.Value.BodyId==bodyId);
            var binding=entry.Value;
            if(binding==null&&(!pendingExit.TryGetValue(character,out binding)||binding.BodyId!=bodyId))return false;
            if(binding.Avatar==null||!binding.Avatar.TryServerCompleteVehicleExit(NetworkObjectId,binding.SeatAttachmentId,reservedSafePosition,safeYaw))return false;
            binding.Avatar.ServerVehicleSeatInvalidated-=SeatInvalidated;pendingExit.Remove(character);
            if(entry.Value!=null){attached.Remove(entry.Key);RemovePublicSeat(entry.Key);}return true;
        }
        void SeatInvalidated(PrototypeAvatar avatar,string reason)
        {
            var entry=attached.SingleOrDefault(x=>x.Value.Avatar==avatar);if(entry.Value==null)return;
            avatar.ServerVehicleSeatInvalidated-=SeatInvalidated;attached.Remove(entry.Key);pendingExit[entry.Value.CharacterId]=entry.Value;RemovePublicSeat(entry.Key);
            ServerSeatLost?.Invoke(new S4VehicleSeatLoss{VehicleId=uid,RuntimeEpoch=epoch,VehicleNetworkId=NetworkObjectId,CharacterId=entry.Value.CharacterId,BodyId=entry.Value.BodyId,
                SeatAttachmentId=entry.Value.SeatAttachmentId,Avatar=avatar,Reason=reason});
        }
        void RemovePublicSeat(int index)
        {for(int i=OccupiedSeats.Count-1;i>=0;i--)if(OccupiedSeats[i].SeatIndex==index)OccupiedSeats.RemoveAt(i);}

        void LateUpdate()
        {
            if(!IsSpawned)return;
            if(IsServer)
            {syncScratch.Clear();syncScratch.AddRange(attached.Values);foreach(var entry in syncScratch)if(entry.Avatar!=null)entry.Avatar.SyncServerVehicleSeat();}
            else{KeepClientKinematic();RenderMotion();}
#if !UNITY_SERVER
            if(IsClient)ProjectClientSeats();
#endif
        }
        void MotionChanged(S4VehiclePublicMotion before,S4VehiclePublicMotion after){if(!IsServer)AcceptMotion(after);}
        void AcceptMotion(S4VehiclePublicMotion value)
        {
            if(value.Sequence==0)return;if(!Valid(value))return;
            if(buffer.Count>0)
            {
                var last=buffer[buffer.Count-1];if(value.Sequence<=last.Sequence)return;
                if(value.PoseRevision<last.PoseRevision)return;
                if(value.PoseRevision!=last.PoseRevision){buffer.Clear();haveRenderTime=false;}
                else if(value.SimulationMilliseconds<last.SimulationMilliseconds)return;
                else if(value.SimulationMilliseconds==last.SimulationMilliseconds)buffer.RemoveAt(buffer.Count-1);
            }
            buffer.Add(value);while(buffer.Count>8)buffer.RemoveAt(0);latestReceipt=Time.realtimeSinceStartupAsDouble;
            if(!haveRenderTime)SetRenderedPose(value.Position,value.Rotation);
        }
        void RenderMotion()
        {
            if(buffer.Count==0)return;
            double since=Math.Max(0,Time.realtimeSinceStartupAsDouble-latestReceipt);ReplicaStale=since>1;
            var latest=buffer[buffer.Count-1];double target=latest.SimulationMilliseconds-interpolationSeconds*1000+since*1000;
            target=Math.Min(target,latest.SimulationMilliseconds+maximumExtrapolationSeconds*1000);
            if(haveRenderTime)target=Math.Max(lastRenderTime,target);lastRenderTime=target;haveRenderTime=true;
            for(int i=1;i<buffer.Count;i++)
            {
                var a=buffer[i-1];var b=buffer[i];if(target<a.SimulationMilliseconds||target>b.SimulationMilliseconds)continue;
                float seconds=(b.SimulationMilliseconds-a.SimulationMilliseconds)/1000f;
                float t=seconds<=0?1:(float)((target-a.SimulationMilliseconds)/(seconds*1000));
                // Hermite использует настоящую velocity, Quaternion.Slerp сохраняет полный наклон.
                float t2=t*t,t3=t2*t;
                Vector3 position=(2*t3-3*t2+1)*a.Position+(t3-2*t2+t)*seconds*a.LinearVelocity+(-2*t3+3*t2)*b.Position+(t3-t2)*seconds*b.LinearVelocity;
                SetRenderedPose(position,Quaternion.Slerp(a.Rotation,b.Rotation,t));return;
            }
            if(target<=buffer[0].SimulationMilliseconds){SetRenderedPose(buffer[0].Position,buffer[0].Rotation);return;}
            float extra=(float)Math.Max(0,(target-latest.SimulationMilliseconds)/1000);
            Vector3 angular=latest.AngularVelocity;Quaternion delta=angular.sqrMagnitude<.000001f?Quaternion.identity:Quaternion.AngleAxis(angular.magnitude*extra*Mathf.Rad2Deg,angular.normalized);
            SetRenderedPose(latest.Position+latest.LinearVelocity*extra,delta*latest.Rotation);
        }
        void SetRenderedPose(Vector3 position,Quaternion rotation){transform.SetPositionAndRotation(position,rotation);}
        void KeepClientKinematic(){if(body!=null&&!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;body.isKinematic=true;}}

#if !UNITY_SERVER
        void ProjectClientSeats()
        {
            clientSeen.Clear();
            for(int i=0;i<OccupiedSeats.Count;i++)
            {
                var value=OccupiedSeats[i];if(value.SeatIndex<0||value.SeatIndex>=seats.Length||!clientSeen.Add(value.AvatarNetworkId))continue;
                if(!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(value.AvatarNetworkId,out var obj))continue;
                var avatar=obj.GetComponent<PrototypeAvatar>();if(avatar==null||!avatar.VehicleSeated.Value)continue;
                var rig=seats[value.SeatIndex];avatar.ClientBindVehicleSeatPresentation(NetworkObjectId,value.SeatIndex,rig.SeatAnchor,rig.EyeAnchor,rig.LookYawDegrees,rig.MinimumLookPitch,rig.MaximumLookPitch);
                avatar.ClientProjectVehicleSeat(NetworkObjectId);presented[value.AvatarNetworkId]=avatar;
            }
            clientGone.Clear();foreach(var pair in presented)if(!clientSeen.Contains(pair.Key))clientGone.Add(pair.Key);
            foreach(var key in clientGone){if(presented[key]!=null)presented[key].ClientUnbindVehicleSeatPresentation(NetworkObjectId);presented.Remove(key);}
        }
#endif
        void ValidateSample(S4VehiclePhysicsSample sample,S4Vehicle vehicle)
        {
            if(motor==null||uid==Guid.Empty||sample==null||sample.Observation==null||sample.Seats==null||sample.Observation.VehicleId!=uid||sample.Observation.RuntimeEpoch!=epoch||vehicle==null||vehicle.Id!=uid||vehicle.Location!=S4VehicleLocation.World||sample.Observation.Pose==null)throw new InvalidOperationException("S4_REPLICA_TRUSTED_SAMPLE");
        }
        void RequireServer(){if(!IsSpawned||!IsServer)throw new InvalidOperationException("S4_REPLICA_SERVER_REQUIRED");RequireServerOwned();}
        void RequireServerOwned(){if(OwnerClientId!=Unity.Netcode.NetworkManager.ServerClientId)throw new InvalidOperationException("S4_REPLICA_SERVER_OWNERSHIP_REQUIRED");}
        void ValidateRig()
        {
#if !UNITY_SERVER
            S4VehicleVisiblePartsCatalog.ValidatePrefab(gameObject);
#endif
            if(body==null||body.gameObject!=gameObject||seats==null||seats.Length==0||seats.Length>64||GetComponent<NetworkTransform>()!=null)throw new InvalidOperationException("S4_REPLICA_AUTHORED_RIG");
            foreach(var rig in seats)if(rig==null||rig.SeatAnchor==null||rig.EyeAnchor==null||!rig.SeatAnchor.IsChildOf(transform)||!rig.EyeAnchor.IsChildOf(rig.SeatAnchor)||!float.IsFinite(rig.LookYawDegrees)||rig.LookYawDegrees<0||rig.LookYawDegrees>180||!float.IsFinite(rig.MinimumLookPitch)||!float.IsFinite(rig.MaximumLookPitch)||rig.MinimumLookPitch>rig.MaximumLookPitch||rig.MinimumLookPitch< -89||rig.MaximumLookPitch>89)throw new InvalidOperationException("S4_REPLICA_SEAT_RIG");
            if(seats.Select(x=>x.SeatAnchor).Distinct().Count()!=seats.Length)throw new InvalidOperationException("S4_REPLICA_DUPLICATE_ANCHOR");
        }
        static bool SamePose(Transform anchor,S4VehiclePose pose)=>Vector3.Distance(anchor.position,new Vector3(pose.X,pose.Y,pose.Z))<=.001f&&Quaternion.Angle(anchor.rotation,Quaternion.Euler(pose.Pitch,pose.Yaw,pose.Roll))<=.1f;
        static bool Valid(S4VehiclePublicMotion value)
        {
            float q=value.Rotation.x*value.Rotation.x+value.Rotation.y*value.Rotation.y+value.Rotation.z*value.Rotation.z+value.Rotation.w*value.Rotation.w;
            return value.PoseRevision>0&&value.SimulationMilliseconds>=0&&Finite(value.Position)&&Mathf.Abs(value.Position.x)<=100000&&Mathf.Abs(value.Position.y)<=10000&&Mathf.Abs(value.Position.z)<=100000&&Finite(value.LinearVelocity)&&Finite(value.AngularVelocity)&&float.IsFinite(q)&&Mathf.Abs(q-1)<.005f&&value.LinearVelocity.sqrMagnitude<=1000000&&value.AngularVelocity.sqrMagnitude<=10000;
        }
        static bool Finite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);
    }
}
