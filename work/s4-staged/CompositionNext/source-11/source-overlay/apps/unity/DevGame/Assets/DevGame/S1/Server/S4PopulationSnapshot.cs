using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DevGame.World.Population;
using DevGame.World.Server;

namespace DevGame.S1.Server
{
    // Один root CAS + всегда16 фиксированных shards в одной WorldTransaction; каждый <4MiB.
    // Пустой shard хранит один byte. Индекс root задаёт реальную длину полного neutral snapshot.
    static class S4PopulationSnapshot
    {
        internal const int ChunkBytes=1024*1024,Chunks=16,RootFormat=2;
        internal const string RootKind="zone-population",ChunkKind="zone-population-chunk";
        internal static Guid Root(Guid world)=>PopulationIds.Derive(world,"zone-population-v1");
        internal static Guid Chunk(Guid world,int index)=>PopulationIds.Derive(Root(world),"chunk:"+index);
        internal static List<EntityWrite> Writes(PopulationState state,IReadOnlyDictionary<string,PopulationProfile> profiles,string content,IDictionary<Guid,long> versions,IDictionary<Guid,Guid> bodyOwners)
        {
            var bytes=PopulationPersistence.Encode(state,profiles);
            if(bytes.Length>ChunkBytes*Chunks)throw new InvalidDataException("S4_POPULATION_SHARD_BUDGET");
            var writes=new List<EntityWrite>();
            for(int i=0;i<Chunks;i++)
            {int offset=i*ChunkBytes,length=Math.Max(0,Math.Min(ChunkBytes,bytes.Length-offset));var part=new byte[Math.Max(1,length)];if(length>0)Buffer.BlockCopy(bytes,offset,part,0,length);var id=Chunk(state.World,i);writes.Add(new EntityWrite(id,ChunkKind,Version(versions,id),1,part));}
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream,Encoding.UTF8,true))
            {w.Write("S4_POPULATION_SHARDS_2");w.Write(state.World.ToByteArray());w.Write(content);w.Write(bytes.Length);using(var hash=SHA256.Create())w.Write(hash.ComputeHash(bytes));var pending=state.PendingImpacts.Select(i=>i.VictimBody).Distinct().OrderBy(id=>id).ToArray();w.Write(pending.Length);foreach(var body in pending){if(!bodyOwners.TryGetValue(body,out var actor)||actor==Guid.Empty)throw new InvalidDataException("S4_POPULATION_OUTBOX_OWNER_REQUIRED");w.Write(body.ToByteArray());w.Write(actor.ToByteArray());}w.Flush();var id=Root(state.World);writes.Add(new EntityWrite(id,RootKind,Version(versions,id),RootFormat,stream.ToArray()));}
            return writes;
        }
        internal static PopulationState Read(Guid world,WorldEntityRecord root,WorldEntityRecord[] chunks,IReadOnlyDictionary<string,PopulationProfile> profiles,string content,IDictionary<Guid,Guid> bodyOwners)
        {
            if(root==null)return null;
            Require(root.EntityId==Root(world)&&root.Kind==RootKind&&!root.Tombstone,"ROOT_KIND");
            if(root.FormatVersion==PopulationState.Format)
            {var legacy=PopulationPersistence.Decode(root.Payload,profiles);Require(legacy.World==world,"WORLD");return legacy;}
            Require(root.FormatVersion==RootFormat,"ROOT_FORMAT");
            using(var stream=new MemoryStream(root.Payload,false))using(var r=new BinaryReader(stream,Encoding.UTF8,true))
            {
                Require(r.ReadString()=="S4_POPULATION_SHARDS_2"&&new Guid(r.ReadBytes(16))==world,"ROOT_HEADER");
                Require(r.ReadString()==content,"CONTENT_MIGRATION_REQUIRED");int length=r.ReadInt32();var expected=r.ReadBytes(32);int owners=r.ReadInt32();Require(owners>=0&&owners<=PopulationSimulation.MaxPendingImpacts,"OWNER_COUNT");var savedOwners=new Dictionary<Guid,Guid>();for(int k=0;k<owners;k++){var body=new Guid(r.ReadBytes(16));var actor=new Guid(r.ReadBytes(16));Require(body!=Guid.Empty&&actor!=Guid.Empty&&!savedOwners.ContainsKey(body),"OWNER_BINDING");savedOwners.Add(body,actor);}
                Require(stream.Position==stream.Length&&expected.Length==32&&length>0&&length<=Chunks*ChunkBytes,"ROOT_SIZE");
                var bytes=new byte[length];
                for(int i=0;i<Chunks;i++)
                {var row=chunks[i];Require(row!=null&&row.EntityId==Chunk(world,i)&&row.Kind==ChunkKind&&row.FormatVersion==1&&!row.Tombstone,"CHUNK_HEADER");int count=Math.Max(0,Math.Min(ChunkBytes,length-i*ChunkBytes));var payload=row.Payload;Require(payload.Length==Math.Max(1,count),"CHUNK_SIZE");if(count>0)Buffer.BlockCopy(payload,0,bytes,i*ChunkBytes,count);}
                using(var sha=SHA256.Create())Require(sha.ComputeHash(bytes).SequenceEqual(expected),"CHUNK_HASH");var state=PopulationPersistence.Decode(bytes,profiles);Require(state.World==world,"WORLD");Require(state.PendingImpacts.Select(i=>i.VictimBody).Distinct().OrderBy(id=>id).SequenceEqual(savedOwners.Keys.OrderBy(id=>id)),"OWNER_SET");foreach(var pair in savedOwners)bodyOwners[pair.Key]=pair.Value;return state;
            }
        }
        static long Version(IDictionary<Guid,long> versions,Guid id)=>versions.TryGetValue(id,out var value)?value:0;
        static void Require(bool ok,string reason){if(!ok)throw new InvalidDataException("S4_POPULATION_"+reason);}
    }
}
