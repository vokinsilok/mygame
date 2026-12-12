using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DevGame.World.Server;

namespace DevGame.S1.Server
{
    // Формат outbox не зависит от JSON-конструкторов store DTO. Только уже проверенные
    // полные снимки; никакого запуска gameplay rules при декодировании/retry.
    static class S4DurableWorldFrameCodec
    {
        internal const int PageBytes=2*1024*1024, MaximumPages=96;
        internal const int MaximumPlanBytes=PageBytes*MaximumPages;
        internal static string Hash(byte[] bytes)
        {using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        internal static byte[] Encode(WorldTransaction request)
        {
            // World frames не получают право придумывать resource/identity transitions.
            if(request.OptionalResourceMutation!=null||request.OptionalIdentityWrite!=null)throw new InvalidDataException("S4_FRAME_UNSUPPORTED_MUTATION");
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {
                w.Write(1);Id(w,request.ServerId);Id(w,request.ActorCharacterId);Id(w,request.OperationId);
                w.Write(request.Characters.Count);
                foreach(var c in request.Characters){Id(w,c.CharacterId);w.Write(c.ExpectedVersion);w.Write(c.FormatVersion);Bytes(w,c.State);}
                w.Write(request.Entities.Count);
                foreach(var e in request.Entities)
                {Id(w,e.EntityId);w.Write(e.Kind);w.Write(e.ExpectedVersion);w.Write(e.FormatVersion);Bytes(w,e.Payload);w.Write(e.Tombstone);w.Write(e.ExpiresAt.HasValue);if(e.ExpiresAt.HasValue)w.Write(e.ExpiresAt.Value.UtcTicks);}
                Bytes(w,request.Result);w.Flush();
                if(stream.Length>MaximumPlanBytes)throw new InvalidDataException("S4_FRAME_REQUEST_BYTES");
                return stream.ToArray();
            }
        }
        internal static WorldTransaction Decode(byte[] bytes)
        {
            if(bytes==null||bytes.Length<1||bytes.Length>MaximumPlanBytes)throw new InvalidDataException("S4_FRAME_REQUEST_BYTES");
            using(var stream=new MemoryStream(bytes,false))using(var r=new BinaryReader(stream))
            {
                if(r.ReadInt32()!=1)throw new InvalidDataException("S4_FRAME_REQUEST_FORMAT");
                Guid server=Id(r),actor=Id(r),operation=Id(r);int count=Count(r,1,WorldTransaction.MaximumCharacters);
                var cs=new List<CharacterWrite>(count);
                for(int i=0;i<count;i++)cs.Add(new CharacterWrite(Id(r),r.ReadInt64(),r.ReadInt32(),Bytes(r,4*1024*1024)));
                count=Count(r,0,WorldTransaction.MaximumEntities);var es=new List<EntityWrite>(count);
                for(int i=0;i<count;i++)
                {
                    Guid id=Id(r);string kind=r.ReadString();if(kind.Length>64)throw new InvalidDataException("S4_FRAME_KIND");
                    long version=r.ReadInt64();int format=r.ReadInt32();byte[] payload=Bytes(r,4*1024*1024);
                    bool tombstone=r.ReadBoolean();DateTimeOffset? expiry=r.ReadBoolean()?new DateTimeOffset(r.ReadInt64(),TimeSpan.Zero):(DateTimeOffset?)null;
                    es.Add(new EntityWrite(id,kind,version,format,payload,tombstone,expiry));
                }
                byte[] result=Bytes(r,1024*1024);if(stream.Position!=stream.Length)throw new InvalidDataException("S4_FRAME_REQUEST_TRAILING");
                return new WorldTransaction(server,actor,operation,cs,es,result);
            }
        }
        internal static void Receipt(WorldTransaction request,WorldTransactionResult result)
        {
            if(result==null||result.ActorCharacterId!=request.ActorCharacterId||!result.Result.SequenceEqual(request.Result)||
                result.Characters.Count!=request.Characters.Count||result.Entities.Count!=request.Entities.Count||
                request.Characters.Any(c=>!result.Characters.Any(v=>v.Id==c.CharacterId&&v.Version==checked(c.ExpectedVersion+1)))||
                request.Entities.Any(e=>!result.Entities.Any(v=>v.Id==e.EntityId&&v.Version==checked(e.ExpectedVersion+1))))
                throw new InvalidDataException("S4_FRAME_RECEIPT_BINDING");
        }
        static void Id(BinaryWriter w,Guid id)=>w.Write(id.ToByteArray());
        static Guid Id(BinaryReader r){var bytes=r.ReadBytes(16);if(bytes.Length!=16)throw new EndOfStreamException();return new Guid(bytes);}
        static void Bytes(BinaryWriter w,byte[] bytes){w.Write(bytes.Length);w.Write(bytes);}
        static byte[] Bytes(BinaryReader r,int maximum)
        {int count=Count(r,0,maximum);if(count>r.BaseStream.Length-r.BaseStream.Position)throw new EndOfStreamException();var bytes=r.ReadBytes(count);if(bytes.Length!=count)throw new EndOfStreamException();return bytes;}
        static int Count(BinaryReader r,int minimum,int maximum)
        {int count=r.ReadInt32();if(count<minimum||count>maximum)throw new InvalidDataException("S4_FRAME_COUNT");return count;}
    }

    [Serializable] sealed class S4DurableFrameParticipant
    {
        public Guid Character,Body,Admission;
        public long ExpectedVersion;
        public float X,Y,Z,RadioTxPending;
        public byte[] Before;
    }
    [Serializable] sealed class S4DurableFramePlan
    {
        public int Format=1;
        public Guid World,Boot,Frame,Coordinator;
        public string ContentHash;
        public long FromMilliseconds,ToMilliseconds,TickSequence,UnixSeconds;
        public List<S4DurableFrameParticipant> Participants=new List<S4DurableFrameParticipant>();
        public List<byte[]> Requests=new List<byte[]>();
        public List<string> RequestHashes=new List<string>();
    }
    [Serializable] sealed class S4DurableFrameHead
    {
        public int Format=1;
        public Guid World,Boot,Frame,Coordinator;
        public bool Pending;
        public string ContentHash,PlanHash;
        public int PlanBytes,Requests;
        public long FromMilliseconds,ToMilliseconds,TickSequence;
        public List<string> PageHashes=new List<string>();
    }
    [Serializable] sealed class S4DurableFrameCursor
    {
        public int Format=1;
        public Guid World,Frame;
        public int Next;
        public bool Finalized;
    }
}
