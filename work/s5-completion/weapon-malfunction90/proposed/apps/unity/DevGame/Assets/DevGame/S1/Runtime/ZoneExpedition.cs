using System;
using System.IO;
using System.Linq;
using System.Text;

namespace DevGame.S1
{
    public sealed partial class ExpeditionState
    {
        public const int Format=8, MaximumInventoryNodes=128, MaximumSaveBytes=65536;
        public int SourceFormat { get; private set; }=Format;
        public bool NeedsMigration => SourceFormat!=Format;
        public Guid CharacterId;
        public int Money;
        public int Quest;
        public bool StashTaken;
        public float X,Y,Z,Health=100;
        public ExpeditionState Copy()
        {var copy=(ExpeditionState)MemberwiseClone();copy.items=items.Select(i=>i.Copy()).ToList();copy.Vitals=Vitals.Copy();copy.Skills=Skills.Copy();copy.Craft=Craft?.Copy();copy.Death=Death?.Copy();copy.Identity=Identity.Copy();copy.NlrZones=NlrZones.Select(z=>z.Copy()).ToList();return copy;}
        public static ExpeditionState Create(Guid characterId,float x,float y,float z)
        {
            var state=new ExpeditionState {CharacterId=characterId,BodyId=Guid.NewGuid(),Money=500,X=x,Y=y,Z=z};
            state.Identity=S2Identity.Create(characterId);state.Populate(Guid.NewGuid(),Guid.NewGuid(),Guid.Empty,60);state.items.First(i=>i.Template==S1ItemTemplate.Rifle).Slot=S1ItemSlot.Hands;state=state.ProposeChamberMigration();state.Validate();return state;
        }
        public byte[] Encode()
        {
            Validate();if(NeedsChamberMigration)throw new InvalidDataException("S5_CHAMBER_MIGRATION_REQUIRED");
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
            {
                writer.Write(Format);writer.Write(CharacterId.ToByteArray());writer.Write(Money);writer.Write(Quest);writer.Write(StashTaken);
                writer.Write(X);writer.Write(Y);writer.Write(Z);writer.Write(Health);writer.Write(items.Count);
                foreach(var item in items)
                {
                    writer.Write(item.Id.ToByteArray());writer.Write((byte)item.Template);writer.Write(item.Quantity);
                    writer.Write((byte)item.Slot);writer.Write(item.ParentId.ToByteArray());writer.Write(item.ChargeSeconds);writer.Write(item.H);writer.Write(item.M);writer.Write(item.WaterMl);writer.Write(item.Contaminated);
                    var origin=new UTF8Encoding(false,true).GetBytes(item.Origin);writer.Write((byte)origin.Length);writer.Write(origin);writer.Write((byte)item.BoltState);writer.Write((byte)item.ChamberState);
                }
                WriteS2(writer);WriteProgress(writer);WriteCharacter5(writer);writer.Flush();return stream.ToArray();
            }
        }
        public static ExpeditionState Decode(byte[] bytes)
        {
            if(bytes==null||bytes.Length<4||bytes.Length>MaximumSaveBytes)throw new InvalidDataException("S1_SAVE_LENGTH");
            try
            {
                using(var stream=new MemoryStream(bytes,false))
                using(var reader=new BinaryReader(stream))
                {
                    int format=reader.ReadInt32();ExpeditionState state;
                    if(format==1)
                    {
                        if(bytes.Length!=97)throw new InvalidDataException("S1_SAVE_LENGTH");
                        state=new ExpeditionState {CharacterId=ReadId(reader),SourceFormat=1};
                        Guid rifle=ReadId(reader),detector=ReadId(reader),artifact=ReadId(reader);
                        int ammo=reader.ReadInt32();state.Money=reader.ReadInt32();state.Quest=reader.ReadInt32();state.StashTaken=ReadBool(reader);
                        state.X=reader.ReadSingle();state.Y=reader.ReadSingle();state.Z=reader.ReadSingle();state.Health=reader.ReadSingle();
                        if(rifle==Guid.Empty||detector==Guid.Empty||ammo<0||ammo>1000)throw new InvalidDataException("S1_LEGACY_INVARIANT");
                        state.Populate(rifle,detector,artifact,ammo);
                    }
                    else if(format==2||format==3||format==4||format==5||format==6||format==7||format==Format)
                    {
                        state=new ExpeditionState {SourceFormat=format,CharacterId=ReadId(reader),Money=reader.ReadInt32(),Quest=reader.ReadInt32(),StashTaken=ReadBool(reader),X=reader.ReadSingle(),Y=reader.ReadSingle(),Z=reader.ReadSingle(),Health=reader.ReadSingle()};
                        int count=reader.ReadInt32();if(count<0||count>(format>=7?MaximumInventoryNodes:64))throw new InvalidDataException("S1_ITEM_COUNT");
                        for(int i=0;i<count;i++)
                        {
                            var item=new S1InventoryItem {Id=ReadId(reader),Template=(S1ItemTemplate)reader.ReadByte(),Quantity=reader.ReadInt32(),Slot=(S1ItemSlot)reader.ReadByte(),ParentId=ReadId(reader),ChargeSeconds=reader.ReadSingle()};
                            if(format>=3){item.H=reader.ReadSingle();item.M=reader.ReadSingle();item.WaterMl=reader.ReadInt32();item.Contaminated=ReadBool(reader);}else if(item.Template==S1ItemTemplate.Water)item.WaterMl=item.Quantity*1000;
                            int length=reader.ReadByte();if(length<1||length>64)throw new InvalidDataException("S1_ITEM_ORIGIN");
                            item.Origin=new UTF8Encoding(false,true).GetString(ReadExact(reader,length));if(format>=6){item.BoltState=(S3BoltState)reader.ReadByte();item.ChamberState=(S3ChamberState)reader.ReadByte();}state.items.Add(item);
                        }
                    }
                    else throw new InvalidDataException("S1_SAVE_FORMAT");
                    if(format>=3)state.ReadS2(reader);else state.MigrateS2();
                    if(format>=4)state.ReadProgress(reader);
                    if(format>=5)state.ReadCharacter5(reader);
                    if(stream.Position!=stream.Length)throw new InvalidDataException("S1_SAVE_TRAILING");
                    if(format<8&&state.items.Any(i=>i.BoltState==S3BoltState.Jammed))throw new InvalidDataException("S5_LEGACY_WEAPON_MALFUNCTION_STATE");
                    state.Validate();return state;
                }
            }
            catch(EndOfStreamException error){throw new InvalidDataException("S1_SAVE_TRUNCATED",error);}
            catch(DecoderFallbackException error){throw new InvalidDataException("S1_ITEM_ORIGIN",error);}
        }
        private static byte[] ReadExact(BinaryReader reader,int count)
        {var value=reader.ReadBytes(count);if(value.Length!=count)throw new EndOfStreamException();return value;}
        private static Guid ReadId(BinaryReader reader)=>new Guid(ReadExact(reader,16));
        private static bool ReadBool(BinaryReader reader)
        {byte value=reader.ReadByte();if(value>1)throw new InvalidDataException("S1_SAVE_BOOL");return value==1;}
        public void Validate()
        {
            if(CharacterId==Guid.Empty||Money<0||Quest<0||Quest>2||!Finite(X)||!Finite(Y)||!Finite(Z)||!Finite(Health)||Health<0||Health>100||Math.Abs(X)>100000||Math.Abs(Y)>10000||Math.Abs(Z)>100000)
                throw new InvalidDataException("S1_SAVE_INVARIANT");
            ValidateCharacter5();ValidateInventory();ValidateProgress();ValidateS2();
            if(Ammunition>1000)throw new InvalidDataException("S1_SAVE_INVARIANT");
        }
        private static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    }
    public enum ExpeditionAction {TakeQuest,SearchStash,RecoverArtifact,CompleteQuest,Fire,ReloadMagazine,LoadSpareRound,ToggleDetector,OpenBolt,CloseBolt,LoadFixedRound,AimWeapon,LowerWeapon,ClearWeaponMalfunction}
    public static class ExpeditionRules
    {
        public static ExpeditionState Propose(ExpeditionState current,ExpeditionAction action,out string result,Guid sourceItemId=default)
        {
            current.Validate();var next=current.Copy();if(current.Vitals.Life!=S2LifeState.Conscious||current.Health<=0)throw new InvalidOperationException("Персонаж без сознания");
            switch(action)
            {
                case ExpeditionAction.TakeQuest:
                    if(current.Quest!=0)throw new InvalidOperationException("Задание уже получено");
                    current.RequireAdditionAllowed();next.Quest=1;next.AddCase();next.RequireAdditionAllowed();
                    result="Найдите артефакт у насосной. Получен защитный футляр.";break;
                case ExpeditionAction.SearchStash:
                    if(current.StashTaken)throw new InvalidOperationException("Тайник уже обыскан");
                    current.RequireAdditionAllowed();next.AddStashAmmo();next.RequireAdditionAllowed();next.StashTaken=true;
                    result="Тайник: 12 свободных патронов. Снарядите запасной магазин.";break;
                case ExpeditionAction.RecoverArtifact:
                    if(current.Quest!=1||current.ArtifactId!=Guid.Empty)throw new InvalidOperationException("Артефакт сейчас недоступен");
                    if(sourceItemId==Guid.Empty)throw new InvalidOperationException("Нужен UID общего артефакта мира");
                    if(current.DetectorChargeSeconds<=0)throw new InvalidOperationException("Батарея детектора разряжена");
                    current.RequireAdditionAllowed();next.AddArtifact(sourceItemId);next.RequireAdditionAllowed();result="Артефакт в футляре. Возвращайтесь к торговцу.";break;
                case ExpeditionAction.CompleteQuest:
                    if(current.Quest!=1||current.ArtifactId==Guid.Empty)throw new InvalidOperationException("Для сдачи нужен найденный артефакт");
                    next.RemoveArtifact();next.Money=checked(current.Money+1500);next.Quest=2;result="Артефакт продан, задание выполнено: +1500 ₽. Сохранено.";break;
                case ExpeditionAction.Fire:next.FireLoadedRound();result="Выстрел";break;
                case ExpeditionAction.ReloadMagazine:next.SwapMagazine();result="Магазин заменён";break;
                case ExpeditionAction.LoadSpareRound:next.LoadSpareOneRound();result="Патрон снаряжён в запасной магазин";break;
                case ExpeditionAction.ToggleDetector:result="Переключение детектора";break;
                default:throw new ArgumentOutOfRangeException(nameof(action));
            }
            next.Validate();return next;
        }
    }
}
