from pathlib import Path
p=Path(__file__).resolve().parent/'proposed/apps/unity/DevGame/Assets/DevGame/S1'
f=p/'Runtime/S4VehicleReplicaData.cs';s=f.read_text().replace('using System;','using System;\nusing System.Collections.Generic;\nusing System.Linq;\nusing System.Text;\nusing Unity.Collections;',1)
insert='''    // Public physical node state only. No part UID, owner, cargo, rights, prices or fluid amounts.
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
        {unchecked{ulong hash=14695981039346656037UL;foreach(byte value in Encoding.UTF8.GetBytes(model+"\\0"+string.Join("\\0",slots))){hash^=value;hash*=1099511628211UL;}return hash;}}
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
'''
s=s.replace('    public struct S4VehiclePublicSeat',insert+'    public struct S4VehiclePublicSeat',1);f.write_text(s)
f=p/'Runtime/S4VehicleReplica.cs';s=f.read_text().replace('        public NetworkList<S4VehiclePublicSeat> OccupiedSeats;','        public readonly NetworkVariable<S4VehiclePublicParts> Parts=new NetworkVariable<S4VehiclePublicParts>(default,NetworkVariableReadPermission.Everyone,NetworkVariableWritePermission.Server);\n        public NetworkList<S4VehiclePublicSeat> OccupiedSeats;',1)
s=s.replace('        // Фактическая post-durable посадка.','''        // Only the post-durable fleet index may publish this. Send/delta is not an operation ACK.
        public void ServerPublishCommittedParts(Guid expectedVehicle,S4VehiclePublicParts value)
        {
            RequireServer();if(uid==Guid.Empty||uid!=expectedVehicle||!value.Valid()||Parts.Value.Sequence>value.Sequence)throw new InvalidOperationException("S4_REPLICA_PARTS_COMMITTED_SCOPE");
            if(Parts.Value.Sequence==value.Sequence&&Parts.Value.Sequence>0&&!Parts.Value.SameContent(value))throw new InvalidOperationException("S4_REPLICA_PARTS_MUTATED_SEQUENCE");
            if(!Parts.Value.Equals(value))Parts.Value=value;
        }
        // Фактическая post-durable посадка.''',1)
s=s.replace('        void ValidateRig()\n        {','        void ValidateRig()\n        {\n            S4VehicleVisiblePartsCatalog.ValidatePrefab(gameObject);',1);f.write_text(s)
f=p/'Server/S4VehicleAuthorityServer.cs';s=f.read_text();s=s.replace('        S4VehicleState s4IndexedFleet;','''        S4VehicleState s4IndexedFleet;
        Dictionary<Guid,S4VehiclePublicParts> s4VisibleParts=new Dictionary<Guid,S4VehiclePublicParts>();
        S4VehicleSettings s4VisiblePartsSettings;
        ulong s4VisiblePartsSequence;''',1)
s=s.replace('            var state=s3Realm?.Vehicles;if(ReferenceEquals(state,s4IndexedFleet))return;','''            var state=s3Realm?.Vehicles;var settings=state!=null?s4VehicleSettings:null;
            if(ReferenceEquals(state,s4IndexedFleet)&&ReferenceEquals(settings,s4VisiblePartsSettings))return;
            // This is the same immutable committed snapshot used by motor authority; never a pending work clone.
            var projected=new Dictionary<Guid,S4VehiclePublicParts>();
            if(state!=null&&settings!=null)
            {
                var installed=state.Parts.Where(part=>part.Location==S4VehiclePartLocation.Installed).ToLookup(part=>part.HolderId);
                foreach(var vehicle in state.Vehicles)
                {
                    var model=settings.Models.Single(m=>m.Id==vehicle.ModelId);var next=S4VehiclePublicParts.FromCommitted(model,installed[vehicle.Id]);
                    if(s4VisibleParts.TryGetValue(vehicle.Id,out var previous)&&previous.SameContent(next))next.Sequence=previous.Sequence;
                    else next.Sequence=checked(++s4VisiblePartsSequence);projected.Add(vehicle.Id,next);
                }
            }
            s4VisibleParts=projected;s4VisiblePartsSettings=settings;''',1)
s=s.replace('            s4IndexedFleet=state;','''            s4IndexedFleet=state;
            foreach(var live in s4LiveVehicles.Values)
                if(live.Replica!=null&&live.Replica.IsSpawned&&live.Replica.VehicleUid.Value.ToString()==live.Id.ToString("D")&&s4VisibleParts.TryGetValue(live.Id,out var visible))live.Replica.ServerPublishCommittedParts(live.Id,visible);''',1)
s=s.replace('            if(s4VehicleIndex.TryGetValue(live.Id,out var vehicle))live.Replica.ServerPublishMotion(sample,vehicle,live.PoseRevision);','''            if(s4VehicleIndex.TryGetValue(live.Id,out var vehicle))
            {
                if(!s4VisibleParts.TryGetValue(live.Id,out var visible))throw new InvalidOperationException("S4_PUBLIC_PARTS_COMMITTED_INDEX_MISSING");
                live.Replica.ServerPublishCommittedParts(live.Id,visible);live.Replica.ServerPublishMotion(sample,vehicle,live.PoseRevision);
            }''',1)
f.write_text(s)
