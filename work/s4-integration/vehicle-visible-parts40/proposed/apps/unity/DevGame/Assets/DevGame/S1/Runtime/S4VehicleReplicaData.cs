using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using DevGame.Prototype.Core;

namespace DevGame.S1
{
    // Public physical node state only. No part UID, owner, cargo, rights, prices or fluid amounts.
    public struct S4VehiclePublicParts : INetworkSerializable,IEquatable<S4VehiclePublicParts>
    {
        public ulong Sequence,Layout;
        public FixedString64Bytes ModelId;
        public byte SlotCount;
        public uint Installed,Functional,Damaged,Destroyed;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer)where T:IReaderWriter
        {serializer.SerializeValue(ref Sequence);serializer.SerializeValue(ref Layout);serializer.SerializeValue(ref ModelId);serializer.SerializeValue(ref SlotCount);serializer.SerializeValue(ref Installed);serializer.SerializeValue(ref Functional);serializer.SerializeValue(ref Damaged);serializer.SerializeValue(ref Destroyed);}
        public bool Equals(S4VehiclePublicParts other)=>Sequence==other.Sequence&&SameContent(other);
        public bool SameContent(S4VehiclePublicParts other)=>Layout==other.Layout&&ModelId.Equals(other.ModelId)&&SlotCount==other.SlotCount&&Installed==other.Installed&&Functional==other.Functional&&Damaged==other.Damaged&&Destroyed==other.Destroyed;
        public bool Valid()
        {
            uint mask=SlotCount==32?uint.MaxValue:SlotCount>0&&SlotCount<32?(1u<<SlotCount)-1:0;
            return Sequence>0&&ModelId.Length>0&&Layout!=0&&SlotCount>0&&SlotCount<=32&&((Installed|Functional|Damaged|Destroyed)&~mask)==0&&(Functional&~Installed)==0&&(Damaged&~Installed)==0&&(Destroyed&~Damaged)==0&&(Destroyed&Functional)==0;
        }
        public static ulong LayoutFor(string model,IEnumerable<string> slots)
        {unchecked{ulong hash=14695981039346656037UL;foreach(byte value in Encoding.UTF8.GetBytes(model+"\0"+string.Join("\0",slots))){hash^=value;hash*=1099511628211UL;}return hash;}}
        public static S4VehiclePublicParts FromCommitted(S4VehicleModel model,IEnumerable<S4VehiclePart> installed)
        {
            var slots=model.Slots.Select(s=>s.Id).OrderBy(id=>id,StringComparer.Ordinal).ToArray();if(slots.Length<1||slots.Length>32||slots.Distinct().Count()!=slots.Length)throw new InvalidOperationException("S4_PUBLIC_PARTS_SLOT_LAYOUT");
            var value=new S4VehiclePublicParts{Sequence=1,ModelId=new FixedString64Bytes(model.Id),SlotCount=(byte)slots.Length,Layout=LayoutFor(model.Id,slots)};var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var part in installed)
            {
                int index=Array.IndexOf(slots,part.SlotId);if(index<0||part.Location!=S4VehiclePartLocation.Installed||!seen.Add(part.SlotId)||!float.IsFinite(part.Health)||!float.IsFinite(part.Maximum)||part.Maximum<=0||part.Health<0||part.Health>part.Maximum)throw new InvalidOperationException("S4_PUBLIC_PARTS_COMMITTED_STATE");uint bit=1u<<index;value.Installed|=bit;
                // Functional means intact physical node. Tank volume/charge is intentionally not a public quantity.
                if(part.Health>0)value.Functional|=bit;if(part.Health<part.Maximum)value.Damaged|=bit;if(part.Health<=0)value.Destroyed|=bit;
            }
            if(!value.Valid())throw new InvalidOperationException("S4_PUBLIC_PARTS_INVALID");return value;
        }
    }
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
