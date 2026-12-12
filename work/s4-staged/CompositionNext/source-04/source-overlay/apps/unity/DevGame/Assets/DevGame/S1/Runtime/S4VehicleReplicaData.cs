using System;
using Unity.Netcode;
using UnityEngine;
using DevGame.Prototype.Core;

namespace DevGame.S1
{
    public struct S4VehiclePublicSeat : INetworkSerializable,IEquatable<S4VehiclePublicSeat>
    {
        public int SeatIndex;
        public ulong AvatarNetworkId;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T:IReaderWriter
        {serializer.SerializeValue(ref SeatIndex);serializer.SerializeValue(ref AvatarNetworkId);}
        public bool Equals(S4VehiclePublicSeat other)=>SeatIndex==other.SeatIndex&&AvatarNetworkId==other.AvatarNetworkId;
    }
    public struct S4VehiclePublicMotion : INetworkSerializable,IEquatable<S4VehiclePublicMotion>
    {
        public ulong Sequence;
        public long SimulationMilliseconds,PoseRevision;
        public Vector3 Position,LinearVelocity,AngularVelocity;
        public Quaternion Rotation;
        public bool EngineOn,Wreck;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T:IReaderWriter
        {
            serializer.SerializeValue(ref Sequence);serializer.SerializeValue(ref SimulationMilliseconds);serializer.SerializeValue(ref PoseRevision);
            serializer.SerializeValue(ref Position);serializer.SerializeValue(ref Rotation);serializer.SerializeValue(ref LinearVelocity);serializer.SerializeValue(ref AngularVelocity);
            serializer.SerializeValue(ref EngineOn);serializer.SerializeValue(ref Wreck);
        }
        public bool Equals(S4VehiclePublicMotion other)=>Sequence==other.Sequence&&SimulationMilliseconds==other.SimulationMilliseconds&&PoseRevision==other.PoseRevision&&Position.Equals(other.Position)&&Rotation.Equals(other.Rotation)&&LinearVelocity.Equals(other.LinearVelocity)&&AngularVelocity.Equals(other.AngularVelocity)&&EngineOn==other.EngineOn&&Wreck==other.Wreck;
    }
    [Serializable] public sealed class S4VehicleSeatRig
    {
        // Те же authored Transform ссылки, что в S4VehicleServerMotor.seatAnchors.
        public Transform SeatAnchor,EyeAnchor;
        [Range(0,180)] public float LookYawDegrees=100;
        [Range(-89,89)] public float MinimumLookPitch=-70,MaximumLookPitch=70;
    }
    // Только Root post-commit resolver; не network DTO, не список персонажей для клиента.
    public sealed class S4VehicleAvatarBinding
    {
        public Guid CharacterId,BodyId,SeatAttachmentId;
        public PrototypeAvatar Avatar;
    }
    public struct S4VehicleSeatLoss
    {
        // Только server callback/очередь Root; никогда не network DTO.
        public Guid VehicleId,RuntimeEpoch,CharacterId,BodyId,SeatAttachmentId;
        public ulong VehicleNetworkId;
        public PrototypeAvatar Avatar;
        public string Reason;
    }
}
