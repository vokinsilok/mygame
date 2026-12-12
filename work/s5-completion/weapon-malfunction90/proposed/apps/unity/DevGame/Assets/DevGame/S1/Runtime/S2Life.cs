using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
namespace DevGame.S1
{
    public sealed class S2DeathRecord
    {
        public Guid OperationId,CorpseId,BodyId;
        public long DeathUnixSeconds,RespawnAvailableUnixSeconds;
        public float X,Y,Z;
        public S2DeathRecord Copy()=>(S2DeathRecord)MemberwiseClone();
    }
    public sealed class S2NlrZone
    {
        public Guid DeathOperationId;
        public long ActiveUnixSeconds,ExpiresUnixSeconds;
        public float X,Y,Z;
        public S2NlrZone Copy()=>(S2NlrZone)MemberwiseClone();
    }
    public sealed class S2DeathProposal
    {
        public ExpeditionState Character {get;}
        public S2Corpse Corpse {get;}
        internal S2DeathProposal(ExpeditionState c,S2Corpse body){Character=c;Corpse=body;}
    }
    public sealed class S2LootProposal
    {
        public S2Corpse Source {get;}
        public ExpeditionState Receiver {get;}
        internal S2LootProposal(S2Corpse s,ExpeditionState r){Source=s;Receiver=r;}
    }
    public sealed partial class ExpeditionState
    {
        public Guid BodyId;
        public S2DeathRecord Death;
        public List<S2NlrZone> NlrZones=new List<S2NlrZone>();
        internal List<S1InventoryItem> CopyAllItems()=>items.Select(i=>i.Copy()).ToList();
        internal void ClearAllItems(){items.Clear();Craft=null;RadioActive=false;RadioItemId=Guid.Empty;}
        internal void ReceiveTree(IEnumerable<S1InventoryItem> tree,Guid rootId)
        {
            RequireAdditionAllowed();var incoming=tree.Select(i=>i.Copy()).ToList();
            var root=incoming.SingleOrDefault(i=>i.Id==rootId)??throw new InvalidOperationException("Предмет не найден");root.ParentId=Guid.Empty;root.Slot=S1ItemSlot.Storage;
            incoming=CanonicalChamberItems(incoming);
            if(items.Count+incoming.Count>MaximumInventoryNodes||incoming.Any(i=>items.Any(old=>old.Id==i.Id)))throw new InvalidOperationException("Нет места или повтор UID предмета");
            var proposal=Copy();proposal.items.AddRange(incoming);proposal.ValidateLooseItems();proposal.RequireAdditionAllowed();
            items=proposal.items;
        }
        internal void RemoveTree(HashSet<Guid> ids){if(Craft!=null&&ids.Contains(Craft.IngredientId))throw new InvalidOperationException("Ресурс закреплён");items.RemoveAll(i=>ids.Contains(i.Id));if(ids.Contains(RadioItemId)){RadioActive=false;RadioItemId=Guid.Empty;}}
        internal void ValidateLooseItems(){ValidateInventory();}
        private void ValidateLifeMetadata()
        {
            if(BodyId==Guid.Empty||NlrZones==null||NlrZones.Count>64)throw new InvalidDataException("S2_LIFE_METADATA");
            if(Death!=null&&(Death.OperationId==Guid.Empty||Death.CorpseId==Guid.Empty||Death.BodyId==Guid.Empty||Death.DeathUnixSeconds<=0||Death.DeathUnixSeconds>253402293719||Death.RespawnAvailableUnixSeconds!=Death.DeathUnixSeconds+180))throw new InvalidDataException("S2_DEATH_RECORD");
            if(Death!=null)Point(Death.X,Death.Y,Death.Z);
            var ids=new HashSet<Guid>();foreach(var z in NlrZones){if(z==null||z.DeathOperationId==Guid.Empty||!ids.Add(z.DeathOperationId)||z.ActiveUnixSeconds<=0||z.ActiveUnixSeconds>253402298999||z.ExpiresUnixSeconds!=z.ActiveUnixSeconds+1800)throw new InvalidDataException("S2_NLR_RECORD");Point(z.X,z.Y,z.Z);}
        }
        internal static void Point(float x,float y,float z){S2Vitals.Range(x,-100000,100000);S2Vitals.Range(y,-10000,10000);S2Vitals.Range(z,-100000,100000);}
        private void WriteLifeMetadata(BinaryWriter w)
        {
            w.Write(BodyId.ToByteArray());w.Write(Death!=null);if(Death!=null){w.Write(Death.OperationId.ToByteArray());w.Write(Death.CorpseId.ToByteArray());w.Write(Death.BodyId.ToByteArray());w.Write(Death.DeathUnixSeconds);w.Write(Death.RespawnAvailableUnixSeconds);w.Write(Death.X);w.Write(Death.Y);w.Write(Death.Z);}
            w.Write((byte)NlrZones.Count);foreach(var z in NlrZones){w.Write(z.DeathOperationId.ToByteArray());w.Write(z.ActiveUnixSeconds);w.Write(z.ExpiresUnixSeconds);w.Write(z.X);w.Write(z.Y);w.Write(z.Z);}
        }
        private void ReadLifeMetadata(BinaryReader r)
        {
            BodyId=ReadId(r);if(ReadBool(r))Death=new S2DeathRecord{OperationId=ReadId(r),CorpseId=ReadId(r),BodyId=ReadId(r),DeathUnixSeconds=r.ReadInt64(),RespawnAvailableUnixSeconds=r.ReadInt64(),X=r.ReadSingle(),Y=r.ReadSingle(),Z=r.ReadSingle()};int count=r.ReadByte();if(count>64)throw new InvalidDataException("S2_NLR_COUNT");for(int i=0;i<count;i++)NlrZones.Add(new S2NlrZone{DeathOperationId=ReadId(r),ActiveUnixSeconds=r.ReadInt64(),ExpiresUnixSeconds=r.ReadInt64(),X=r.ReadSingle(),Y=r.ReadSingle(),Z=r.ReadSingle()});
        }
        internal void NewBodyItems(Guid newBodyId){BodyId=newBodyId;Populate(S1InventoryCatalog.DeterministicId(newBodyId,"rifle"),S1InventoryCatalog.DeterministicId(newBodyId,"detector"),Guid.Empty,60);items=CanonicalChamberItems(items);items.First(i=>i.Template==S1ItemTemplate.Rifle).Slot=S1ItemSlot.Hands;}
    }
    public static class S2LifeRules
    {
        public static S2DeathProposal ProposeDeath(ExpeditionState current,Guid deathOperationId,Guid corpseId,DateTimeOffset utc)
        {
            current.Validate();if(current.Vitals.Life!=S2LifeState.Dead||deathOperationId==Guid.Empty||corpseId==Guid.Empty||current.Death!=null&&current.Death.BodyId==current.BodyId)throw new InvalidOperationException("Смерть недоступна или уже зарегистрирована");
            long now=Utc(utc);var n=current.Copy();var corpse=new S2Corpse(corpseId,current.CharacterId,current.BodyId,deathOperationId,now,current.X,current.Y,current.Z,current.CopyAllItems(),current.Identity.Appearance,current.Identity.SkinTone,current.Identity.Hair);n.ClearAllItems();n.Money-=n.Money/20;n.Death=new S2DeathRecord{OperationId=deathOperationId,CorpseId=corpseId,BodyId=n.BodyId,DeathUnixSeconds=now,RespawnAvailableUnixSeconds=checked(now+180),X=n.X,Y=n.Y,Z=n.Z};n.Validate();corpse.Validate();return new S2DeathProposal(n,corpse);
        }
        public static ExpeditionState ProposeRespawn(ExpeditionState current,Guid newBodyId,DateTimeOffset utc,float x,float y,float z)
        {
            current.Validate();long now=Utc(utc);if(current.Vitals.Life!=S2LifeState.Dead||current.Death==null||current.Death.BodyId!=current.BodyId||current.Items.Count!=0||now<current.Death.RespawnAvailableUnixSeconds||newBodyId==Guid.Empty||newBodyId==current.BodyId)throw new InvalidOperationException("Возрождение недоступно");ExpeditionState.Point(x,y,z);
            var n=current.Copy();n.X=x;n.Y=y;n.Z=z;n.Vitals=new S2Vitals();n.Health=100;n.Craft=null;n.NlrZones.RemoveAll(z0=>z0.ExpiresUnixSeconds<=now);if(n.NlrZones.Count>=64)throw new InvalidOperationException("Превышен предел активных NLR");n.NlrZones.Add(new S2NlrZone{DeathOperationId=n.Death.OperationId,ActiveUnixSeconds=now,ExpiresUnixSeconds=checked(now+1800),X=n.Death.X,Y=n.Death.Y,Z=n.Death.Z});
            int quest=n.Quest;n.Quest=0;n.NewBodyItems(newBodyId);n.Quest=quest;n.Validate();return n;
        }
        public static S2AidProposal ProposeLootUnconscious(ExpeditionState source,ExpeditionState receiver,Guid itemId)
        {
            source.Validate();receiver.Validate();if(source.CharacterId==receiver.CharacterId||source.Vitals.Life!=S2LifeState.Unconscious||receiver.Vitals.Life!=S2LifeState.Conscious)throw new InvalidOperationException("Обыск недоступен");var s=source.Copy();var r=receiver.Copy();var tree=S2Corpse.Tree(s.Items,itemId);var ids=new HashSet<Guid>(tree.Select(i=>i.Id));s.RemoveTree(ids);r.ReceiveTree(tree,itemId);s.Validate();r.Validate();return new S2AidProposal(s,r);
        }
        internal static long Utc(DateTimeOffset utc){if(utc.Offset!=TimeSpan.Zero)throw new ArgumentException("Нужно UTC");long now=utc.ToUnixTimeSeconds();if(now<=0||now>253402293719)throw new ArgumentOutOfRangeException(nameof(utc));return now;}
    }
    public enum S2CorpseSpace : byte { Unknown=0, Surface=1, Room=2 }
    public sealed class S2Corpse
    {
        public const int Format=6;
        public static bool SupportsFormat(int value)=>value>=1&&value<=Format;
        public S2CorpseSpace Space {get;}
        public Guid WorldId {get;}
        public Guid RoomId {get;}
        public bool HasKnownSpace=>Space!=S2CorpseSpace.Unknown;
        public Guid Id {get;}
        public Guid OwnerCharacterId {get;}
        public Guid BodyId {get;}
        public Guid DeathOperationId {get;}
        public long DeathUnixSeconds {get;}
        public long ExpiresUnixSeconds=>DeathUnixSeconds+3600;
        public float X {get;} public float Y {get;} public float Z {get;}
        public int Appearance {get;} public int SkinTone {get;} public int Hair {get;}
        private readonly List<S1InventoryItem> items;
        public IReadOnlyList<S1InventoryItem> Items=>items.AsReadOnly();
        internal S2Corpse(Guid id,Guid owner,Guid body,Guid operation,long death,float x,float y,float z,List<S1InventoryItem> inventory,int appearance=0,int skinTone=0,int hair=0,S2CorpseSpace space=S2CorpseSpace.Unknown,Guid worldId=default,Guid roomId=default){Space=space;WorldId=worldId;RoomId=roomId;Appearance=appearance;SkinTone=skinTone;Hair=hair;Id=id;OwnerCharacterId=owner;BodyId=body;DeathOperationId=operation;DeathUnixSeconds=death;X=x;Y=y;Z=z;items=inventory;}
        public void Validate()
        {
            if(Id==Guid.Empty||OwnerCharacterId==Guid.Empty||BodyId==Guid.Empty||DeathOperationId==Guid.Empty||DeathUnixSeconds<=0||DeathUnixSeconds>253402293719)throw new InvalidDataException("S2_CORPSE");if(Appearance<0||Appearance>7||SkinTone<0||SkinTone>7||Hair<0||Hair>15)throw new InvalidDataException("S2_CORPSE_APPEARANCE");ExpeditionState.Point(X,Y,Z);
            if(!Enum.IsDefined(typeof(S2CorpseSpace),Space)||Space==S2CorpseSpace.Unknown&&(WorldId!=Guid.Empty||RoomId!=Guid.Empty)||Space!=S2CorpseSpace.Unknown&&WorldId==Guid.Empty||Space==S2CorpseSpace.Surface&&RoomId!=Guid.Empty||Space==S2CorpseSpace.Room&&RoomId==Guid.Empty)throw new InvalidDataException("S2_CORPSE_SPACE");
            // Тот же граф предметов/слотов, без живой физиологии и обязательного комплекта.
            var scratch=new ExpeditionState{CharacterId=OwnerCharacterId,BodyId=BodyId};scratch.ReplaceInventory(items);scratch.ValidateLooseItems();
        }
        // Неизменяемые копии сохраняют UID, состояние предметов, исходное время смерти и TTL.
        public S2Corpse WithSpace(Guid worldId,Guid roomId)
        {
            var result=new S2Corpse(Id,OwnerCharacterId,BodyId,DeathOperationId,DeathUnixSeconds,X,Y,Z,items.Select(i=>i.Copy()).ToList(),Appearance,SkinTone,Hair,roomId==Guid.Empty?S2CorpseSpace.Surface:S2CorpseSpace.Room,worldId,roomId);result.Validate();return result;
        }
        public S2Corpse WithPosition(float x,float y,float z)
        {
            var result=new S2Corpse(Id,OwnerCharacterId,BodyId,DeathOperationId,DeathUnixSeconds,x,y,z,items.Select(i=>i.Copy()).ToList(),Appearance,SkinTone,Hair,Space,WorldId,RoomId);result.Validate();return result;
        }
        internal static List<S1InventoryItem> Tree(IReadOnlyList<S1InventoryItem> all,Guid rootId)
        {
            var root=all.SingleOrDefault(i=>i.Id==rootId)??throw new InvalidOperationException("Предмет не найден");
            if(root.ParentId!=Guid.Empty)throw new InvalidOperationException("Сначала заберите предмет целиком с креплениями");var ids=new HashSet<Guid>{rootId};bool changed=true;while(changed){changed=false;foreach(var item in all)if(ids.Contains(item.ParentId)&&ids.Add(item.Id))changed=true;}return all.Where(i=>ids.Contains(i.Id)).Select(i=>i.Copy()).ToList();
        }
        public static S2LootProposal ProposeLoot(S2Corpse source,ExpeditionState receiver,Guid itemId,DateTimeOffset utc)
        {
            source.Validate();receiver.Validate();if(!source.HasKnownSpace)throw new InvalidOperationException("Пространство старого тела ещё не подтверждено администратором мира");if(S2LifeRules.Utc(utc)>=source.ExpiresUnixSeconds||receiver.Vitals.Life!=S2LifeState.Conscious)throw new InvalidOperationException("Тело недоступно");var tree=Tree(source.Items,itemId);var ids=new HashSet<Guid>(tree.Select(i=>i.Id));var r=receiver.Copy();r.ReceiveTree(tree,itemId);r.Validate();var s=new S2Corpse(source.Id,source.OwnerCharacterId,source.BodyId,source.DeathOperationId,source.DeathUnixSeconds,source.X,source.Y,source.Z,source.items.Where(i=>!ids.Contains(i.Id)).Select(i=>i.Copy()).ToList(),source.Appearance,source.SkinTone,source.Hair,source.Space,source.WorldId,source.RoomId);s.Validate();return new S2LootProposal(s,r);
        }
        public byte[] Encode()
        {
            Validate();using(var s=new MemoryStream())using(var w=new BinaryWriter(s,Encoding.UTF8,true)){w.Write(Format);foreach(var id in new[]{Id,OwnerCharacterId,BodyId,DeathOperationId})w.Write(id.ToByteArray());w.Write(DeathUnixSeconds);w.Write(X);w.Write(Y);w.Write(Z);w.Write((byte)Appearance);w.Write((byte)SkinTone);w.Write((byte)Hair);w.Write((byte)items.Count);foreach(var i in items){w.Write(i.Id.ToByteArray());w.Write((byte)i.Template);w.Write(i.Quantity);w.Write((byte)i.Slot);w.Write(i.ParentId.ToByteArray());w.Write(i.ChargeSeconds);w.Write(i.H);w.Write(i.M);w.Write(i.WaterMl);w.Write(i.Contaminated);var origin=new UTF8Encoding(false,true).GetBytes(i.Origin);w.Write((byte)origin.Length);w.Write(origin);w.Write((byte)i.BoltState);w.Write((byte)i.ChamberState);}w.Write((byte)Space);w.Write(WorldId.ToByteArray());w.Write(RoomId.ToByteArray());w.Flush();return s.ToArray();}
        }
        public static S2Corpse Decode(byte[] bytes)
        {
            if(bytes==null||bytes.Length<4||bytes.Length>ExpeditionState.MaximumSaveBytes)throw new InvalidDataException("S2_CORPSE_LENGTH");try{using(var s=new MemoryStream(bytes,false))using(var r=new BinaryReader(s)){int format=r.ReadInt32();if(!SupportsFormat(format))throw new InvalidDataException("S2_CORPSE_FORMAT");Guid id=IdFrom(r),owner=IdFrom(r),body=IdFrom(r),op=IdFrom(r);long death=r.ReadInt64();float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();int appearance=format>=2?r.ReadByte():0,skin=format>=2?r.ReadByte():0,hair=format>=2?r.ReadByte():0;int count=r.ReadByte();if(count>(format>=5?ExpeditionState.MaximumInventoryNodes:64))throw new InvalidDataException("S2_CORPSE_COUNT");var list=new List<S1InventoryItem>();for(int n=0;n<count;n++){var item=new S1InventoryItem{Id=IdFrom(r),Template=(S1ItemTemplate)r.ReadByte(),Quantity=r.ReadInt32(),Slot=(S1ItemSlot)r.ReadByte(),ParentId=IdFrom(r),ChargeSeconds=r.ReadSingle(),H=r.ReadSingle(),M=r.ReadSingle(),WaterMl=r.ReadInt32(),Contaminated=BoolFrom(r)};int len=r.ReadByte();if(len<1||len>64)throw new InvalidDataException("S2_ORIGIN");item.Origin=new UTF8Encoding(false,true).GetString(Exact(r,len));if(format>=3){item.BoltState=(S3BoltState)r.ReadByte();item.ChamberState=(S3ChamberState)r.ReadByte();}if(format<6&&item.BoltState==S3BoltState.Jammed)throw new InvalidDataException("S5_LEGACY_CORPSE_MALFUNCTION_STATE");list.Add(item);}var space=format>=4?(S2CorpseSpace)r.ReadByte():S2CorpseSpace.Unknown;Guid world=format>=4?IdFrom(r):Guid.Empty,room=format>=4?IdFrom(r):Guid.Empty;if(s.Position!=s.Length)throw new InvalidDataException("S2_CORPSE_TRAILING");var result=new S2Corpse(id,owner,body,op,death,x,y,z,list,appearance,skin,hair,space,world,room);result.Validate();return result;}}
            catch(EndOfStreamException e){throw new InvalidDataException("S2_CORPSE_TRUNCATED",e);}catch(DecoderFallbackException e){throw new InvalidDataException("S2_CORPSE_ORIGIN",e);}
        }
        private static byte[] Exact(BinaryReader r,int count){var b=r.ReadBytes(count);if(b.Length!=count)throw new EndOfStreamException();return b;}
        private static bool BoolFrom(BinaryReader r){byte b=r.ReadByte();if(b>1)throw new InvalidDataException("S2_BOOL");return b==1;}
        private static Guid IdFrom(BinaryReader r)=>new Guid(Exact(r,16));
    }
    public sealed partial class ExpeditionState {internal void ReplaceInventory(IEnumerable<S1InventoryItem> source){items=source.Select(i=>i.Copy()).ToList();}}
}
