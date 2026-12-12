using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DevGame.World.Population;
using DevGame.World.Server;
using UnityEngine;

namespace DevGame.S1.Server
{
    sealed class S4WorldPropRecord
    {
        public Guid Id,Authored,Model,OwnerAgent,Attack;
        public string Profile="";
        public int Slot;
        public long Generation,AttackSequence;
        public S4WorldPropStage Stage;
        public float Mass,Radius;
        public Vector3 Position,Velocity,AngularVelocity;
        public Quaternion Rotation;
        public List<Guid> HitBodies=new List<Guid>();
        public S4WorldPropRecord Copy(){var n=(S4WorldPropRecord)MemberwiseClone();n.HitBodies=new List<Guid>(HitBodies);return n;}
        public void Return(){Stage=S4WorldPropStage.Idle;OwnerAgent=Attack=Guid.Empty;Profile="";Slot=0;AttackSequence=0;HitBodies.Clear();Velocity=AngularVelocity=Vector3.zero;}
    }
    sealed class S4WorldPropState
    {
        public Guid World;
        public string Content;
        public long Revision;
        public List<S4WorldPropRecord> Props=new List<S4WorldPropRecord>();
        public S4WorldPropState Copy()=>new S4WorldPropState{World=World,Content=Content,Revision=Revision,Props=Props.Select(p=>p.Copy()).ToList()};
    }
    // Не inventory: постоянные физические корни мира. Один CAS, максимум512 записей <4MiB.
    // Рост сверх512 требует отдельной миграции/chunk scheme, а не усечения или нового seed.
    static class S4WorldPropSnapshot
    {
        public const string Kind="world-physics-props";
        public const int Format=1,Maximum=512,ByteLimit=4*1024*1024;
        public static Guid Root(Guid world)=>PopulationIds.Derive(world,"world-physics-props:1");
        public static S4WorldPropState Create(Guid world,string content,IReadOnlyList<S4WorldPropBinding> authored)
        {var n=new S4WorldPropState{World=world,Content=content,Revision=1};foreach(var p in authored)n.Props.Add(new S4WorldPropRecord{Id=PopulationIds.Derive(world,"world-prop:"+Guid.Parse(p.AuthoredId).ToString("D")),Authored=Guid.Parse(p.AuthoredId),Model=Guid.Parse(p.ModelId),Mass=p.Mass,Radius=p.Radius,Position=p.Spawn.position,Rotation=p.Spawn.rotation});return n;}
        public static EntityWrite Write(S4WorldPropState n,long version)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true))
            {
                w.Write("S4_WORLD_PROPS_1");Id(w,n.World);w.Write(n.Content);w.Write(n.Revision);w.Write(n.Props.Count);
                foreach(var p in n.Props.OrderBy(p=>p.Id))
                {Id(w,p.Id);Id(w,p.Authored);Id(w,p.Model);w.Write(p.Mass);w.Write(p.Radius);w.Write((byte)p.Stage);w.Write(p.Generation);Vec(w,p.Position);w.Write(p.Rotation.x);w.Write(p.Rotation.y);w.Write(p.Rotation.z);w.Write(p.Rotation.w);Vec(w,p.Velocity);Vec(w,p.AngularVelocity);Id(w,p.OwnerAgent);Id(w,p.Attack);w.Write(p.Profile);w.Write(p.Slot);w.Write(p.AttackSequence);w.Write(p.HitBodies.Count);foreach(var b in p.HitBodies)Id(w,b);}
                w.Flush();Require(stream.Length>0&&stream.Length<=ByteLimit,"ENTITY_SIZE");return new EntityWrite(Root(n.World),Kind,version,Format,stream.ToArray());
            }
        }
        public static S4WorldPropState Read(Guid world,string content,WorldEntityRecord row,IReadOnlyList<S4WorldPropBinding> authored,IReadOnlyDictionary<string,PopulationProfile> profiles,PopulationState population)
        {
            if(row==null)return null;
            Require(row.EntityId==Root(world)&&row.Kind==Kind&&row.FormatVersion==Format&&!row.Tombstone&&row.Payload.Length<=ByteLimit,"ROOT_FORMAT");
            using(var stream=new MemoryStream(row.Payload,false))using(var r=new BinaryReader(stream,Encoding.UTF8,true))
            {
                Require(r.ReadString()=="S4_WORLD_PROPS_1","HEADER");var n=new S4WorldPropState{World=Id(r),Content=r.ReadString(),Revision=r.ReadInt64()};int count=r.ReadInt32();Require(count>0&&count<=Maximum,"COUNT");
                for(int k=0;k<count;k++)
                {var p=new S4WorldPropRecord{Id=Id(r),Authored=Id(r),Model=Id(r),Mass=r.ReadSingle(),Radius=r.ReadSingle(),Stage=(S4WorldPropStage)r.ReadByte(),Generation=r.ReadInt64(),Position=Vec(r),Rotation=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()),Velocity=Vec(r),AngularVelocity=Vec(r),OwnerAgent=Id(r),Attack=Id(r),Profile=r.ReadString(),Slot=r.ReadInt32(),AttackSequence=r.ReadInt64()};int hits=r.ReadInt32();Require(hits>=0&&hits<=64,"HIT_COUNT");for(int j=0;j<hits;j++)p.HitBodies.Add(Id(r));n.Props.Add(p);}
                Require(stream.Position==stream.Length,"TRAILING_BYTES");Validate(n,world,content,authored,profiles,population);return n;
            }
        }
        public static void Validate(S4WorldPropState n,Guid world,string content,IReadOnlyList<S4WorldPropBinding> authored,IReadOnlyDictionary<string,PopulationProfile> profiles,PopulationState population)
        {
            Require(n.World==world&&n.Content==content&&n.Revision>0,"CONTENT_MIGRATION_REQUIRED");Require(n.Props.Count==authored.Count&&n.Props.Count<=Maximum&&n.Props.Select(p=>p.Id).Distinct().Count()==n.Props.Count,"IDENTITY_SET");
            var defs=authored.ToDictionary(p=>Guid.Parse(p.AuthoredId));var agents=population.Agents.ToDictionary(a=>a.Id);
            foreach(var p in n.Props)
            {
                Require(defs.TryGetValue(p.Authored,out var d)&&p.Id==PopulationIds.Derive(world,"world-prop:"+p.Authored.ToString("D"))&&p.Model==Guid.Parse(d.ModelId)&&p.Mass==d.Mass&&p.Radius==d.Radius,"AUTHORING_MIGRATION_REQUIRED");
                Require(Enum.IsDefined(typeof(S4WorldPropStage),p.Stage)&&p.Generation>=0&&Finite(p.Position)&&Finite(p.Velocity)&&Finite(p.AngularVelocity)&&Finite(p.Rotation)&&p.Position.sqrMagnitude<10000000000f&&p.Velocity.sqrMagnitude<=1000000&&p.AngularVelocity.sqrMagnitude<=1000000,"POSE");
                Require(p.HitBodies.Count<=64&&p.HitBodies.All(b=>b!=Guid.Empty)&&p.HitBodies.Distinct().Count()==p.HitBodies.Count,"CONTACTS");
                if(p.Stage==S4WorldPropStage.Idle)Require(p.OwnerAgent==Guid.Empty&&p.Attack==Guid.Empty&&p.Profile==""&&p.AttackSequence==0&&p.Velocity==Vector3.zero&&p.AngularVelocity==Vector3.zero,"IDLE_OWNER");
                else Require(p.Generation>0&&agents.TryGetValue(p.OwnerAgent,out var owner)&&owner.Profile==p.Profile&&profiles.TryGetValue(p.Profile,out var profile)&&p.Slot>=0&&p.Slot<profile.Attacks.Count&&profile.Attacks[p.Slot].Kind==PopulationAttackKind.Throw&&p.AttackSequence>0&&p.AttackSequence<=owner.AttackSequence&&p.Attack==PopulationIds.Derive(p.OwnerAgent,"attack:"+p.AttackSequence),"RESERVATION");
            }
            Require(n.Props.Where(p=>p.Stage==S4WorldPropStage.Held).Select(p=>p.OwnerAgent).Distinct().Count()==n.Props.Count(p=>p.Stage==S4WorldPropStage.Held),"OWNER_DUPLICATE");
        }
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f);
        static bool Finite(Vector3 p)=>Finite(p.x)&&Finite(p.y)&&Finite(p.z);
        static bool Finite(Quaternion q)=>Finite(q.x)&&Finite(q.y)&&Finite(q.z)&&Finite(q.w)&&Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)<.01f;
        static void Vec(BinaryWriter w,Vector3 p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        static Vector3 Vec(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static void Id(BinaryWriter w,Guid id)=>w.Write(id.ToByteArray());
        static Guid Id(BinaryReader r){var b=r.ReadBytes(16);Require(b.Length==16,"SHORT_GUID");return new Guid(b);}
        static void Require(bool ok,string code){if(!ok)throw new InvalidDataException("S4_WORLD_PROP_"+code);}
    }
}
