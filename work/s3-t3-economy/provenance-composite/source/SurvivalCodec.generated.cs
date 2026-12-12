using System;
using System.IO;
using System.Text;
using DevGame.World.Server;
internal static class SurvivalCodec {
public static byte[] Encode(int action,Guid item,ulong target,int part,string message)
{
            using(var memory=new MemoryStream())using(var w=new BinaryWriter(memory,Encoding.UTF8,true)){
                w.Write("S2_INTENT_1");w.Write(action);w.Write(item.ToByteArray());w.Write(target);w.Write(part);w.Write(message);w.Flush();return memory.ToArray();
            }
        }
public static string Read(WorldTransactionResult old,Guid actor,int action,Guid item,ulong target,int part)
{
            if(old.ActorCharacterId!=actor)throw new InvalidOperationException("S2_OPERATION_OWNER");
            using(var memory=new MemoryStream(old.Result,false))using(var r=new BinaryReader(memory)){
                if(r.ReadString()!="S2_INTENT_1"||r.ReadInt32()!=action||new Guid(r.ReadBytes(16))!=item||r.ReadUInt64()!=target||r.ReadInt32()!=part)throw new InvalidOperationException("S2_OPERATION_PAYLOAD_CHANGED");
                string text=r.ReadString();if(memory.Position!=memory.Length)throw new InvalidOperationException("S2_OPERATION_FORMAT");return text;
            }
        }
}
