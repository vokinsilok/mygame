using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
namespace DevGame.S1
{
    public struct S2MedicalContext
    {
        // Только authority после проверки станции/близости/допуска/непрерывности.
        public bool StationValidated,QualifiedNpc;
    }
    public static class S2MedicalCatalog
    {
        public const float ReviveSeconds=15,SalineMl=500,SalineShockRelief=15,SedativeShockRelief=30,PainRelief=30;
        public const float SalineSeconds=15,SedativeSeconds=5,SplintSeconds=10,PainkillerSeconds=5,AntisepticSeconds=5,DiseaseMedicineSeconds=10,StationSeconds=60;
        public const int StationSkill=10,FractureSkill=40;
        public static int Price(S1ItemTemplate type)
        {
            switch(type){case S1ItemTemplate.Saline:return 60;case S1ItemTemplate.Sedative:return 35;case S1ItemTemplate.Splint:return 20;case S1ItemTemplate.Painkiller:return 15;case S1ItemTemplate.Antiseptic:return 20;case S1ItemTemplate.Enterosorbent:return 30;case S1ItemTemplate.Antibiotic:return 50;default:throw new InvalidOperationException("Нет медицинского предложения");}
        }
        public static float StationDuration(int medicineXp)=>StationSeconds*(1-.3f*S2Skills.Level(medicineXp)/100f);
        public static float Duration(S1ItemTemplate type,int medicineXp)=>Duration(type)*(1-.3f*S2Skills.Level(medicineXp)/100f);
        public static float Duration(S1ItemTemplate type)
        {
            switch(type){case S1ItemTemplate.Saline:return SalineSeconds;case S1ItemTemplate.Sedative:return SedativeSeconds;case S1ItemTemplate.Splint:return SplintSeconds;case S1ItemTemplate.Painkiller:return PainkillerSeconds;case S1ItemTemplate.Antiseptic:return AntisepticSeconds;case S1ItemTemplate.Enterosorbent:case S1ItemTemplate.Antibiotic:return DiseaseMedicineSeconds;default:throw new InvalidOperationException("Нет медицинского рецепта");}
        }
    }
    public static partial class S2Rules
    {
        public static S2AidProposal ProposeRevive(ExpeditionState actor,ExpeditionState target,Guid uid,out string message)
        {
            if(actor.CharacterId==target.CharacterId)throw new InvalidOperationException("Нужен другой медик");var a=Edit(actor);var t=Edit(target,false);var v=t.Vitals;
            if(v.Life!=S2LifeState.Unconscious||v.BloodMl<3000||v.Shock>=40||v.Parts[0]<=0||v.Parts[1]<=0||v.Bleeding.Any(b=>b!=0))throw new InvalidOperationException("Сначала устраните критические причины: кровь ≥3000, шок <40, без кровотечений");
            var kit=Item(a,uid);Free(a,uid);if(a.HandsId!=uid||kit.Template!=S1ItemTemplate.Medkit)throw new InvalidOperationException("Нужен малый меднабор в руках");a.ConsumeS2(uid,1);v.Life=S2LifeState.Conscious;v.UnconsciousSeconds=0;v.Sleeping=false;a.Skills.Reward(ref a.Skills.MedicineXp);Done(a);Done(t);message="Пострадавший пришёл в сознание";return new S2AidProposal(a,t);
        }
        private static void ApplyMedicalItem(ExpeditionState actor,ExpeditionState target,S1InventoryItem item,S2BodyPart part,out string message)
        {
            var v=target.Vitals;int p=(int)part;bool useful;byte bit=(byte)(1<<p);
            switch(item.Template)
            {
                case S1ItemTemplate.Saline:useful=v.BloodMl<5000||v.Shock>0;v.BloodMl=Math.Min(5000,v.BloodMl+S2MedicalCatalog.SalineMl);v.Shock=Math.Max(0,v.Shock-S2MedicalCatalog.SalineShockRelief);message="Введён стерильный инфузионный раствор";break;
                case S1ItemTemplate.Sedative:useful=v.Shock>0;v.Shock=Math.Max(0,v.Shock-S2MedicalCatalog.SedativeShockRelief);message="Шок снижен";break;
                case S1ItemTemplate.Painkiller:useful=v.Pain>0;v.Pain=Math.Max(0,v.Pain-S2MedicalCatalog.PainRelief);message="Боль снижена";break;
                case S1ItemTemplate.Splint:useful=(v.Fractures&bit)!=0&&(v.StabilizedFractures&bit)==0;v.StabilizedFractures|=bit;message="Перелом стабилизирован шиной; требуется оборудованное лечение";break;
                case S1ItemTemplate.Antiseptic:useful=(v.OpenWounds&bit)!=0;v.OpenWounds&=(byte)~bit;v.WoundExposureSeconds[p]=0;message="Рана обработана антисептиком";break;
                case S1ItemTemplate.Enterosorbent:useful=(v.Diseases&S2Disease.FoodPoisoning)!=0;v.Diseases&=~S2Disease.FoodPoisoning;message="Применено средство от пищевого отравления";break;
                case S1ItemTemplate.Antibiotic:useful=(v.Diseases&S2Disease.WoundInfection)!=0;v.Diseases&=~S2Disease.WoundInfection;message="Применено средство от раневой инфекции";break;
                default:throw new InvalidOperationException("Этот предмет нельзя применить");
            }
            if(!useful)throw new InvalidOperationException("Применение не даст результата");actor.ConsumeS2(item.Id,1);actor.Skills.Reward(ref actor.Skills.MedicineXp);v.Evaluate();
        }
        public static S2AidProposal ProposeStationTreatment(ExpeditionState actor,ExpeditionState target,Guid medkitUid,S2BodyPart part,S2MedicalContext context,out string message)
        {
            var a=Edit(actor);var t=actor.CharacterId==target.CharacterId?a:Edit(target,false);S2Vitals.Maximum(part);int p=(int)part;byte bit=(byte)(1<<p);var v=t.Vitals;int threshold=(v.Fractures&bit)!=0?S2MedicalCatalog.FractureSkill:S2MedicalCatalog.StationSkill;
            if(!context.StationValidated||!context.QualifiedNpc&&S2Skills.Level(a.Skills.MedicineXp)<threshold)throw new InvalidOperationException("Нужно оборудованное место и квалификация медика");var kit=Item(a,medkitUid);Free(a,medkitUid);if(a.HandsId!=medkitUid||kit.Template!=S1ItemTemplate.Medkit)throw new InvalidOperationException("Нужен меднабор в руках");
            if(v.Parts[p]>=S2Vitals.Maximum(part)&&(v.Fractures&bit)==0&&(v.OpenWounds&bit)==0)throw new InvalidOperationException("Лечение не даст результата");
            v.Parts[p]=S2Vitals.Maximum(part);v.Fractures&=(byte)~bit;v.StabilizedFractures&=(byte)~bit;v.OpenWounds&=(byte)~bit;v.WoundExposureSeconds[p]=0;a.ConsumeS2(medkitUid,1);a.Skills.Reward(ref a.Skills.MedicineXp);Done(a);Done(t);message="Оборудованное лечение завершено";return new S2AidProposal(a,t);
        }
        public static S2AidProposal ProposeStationBloodTreatment(ExpeditionState actor,ExpeditionState target,Guid salineUid,S2MedicalContext context,out string message)
        {
            if(!context.StationValidated||!context.QualifiedNpc&&S2Skills.Level(actor.Skills.MedicineXp)<S2MedicalCatalog.StationSkill)throw new InvalidOperationException("Нужно оборудованное место и квалификация медика");
            var a=Edit(actor);var t=actor.CharacterId==target.CharacterId?a:Edit(target,false);var item=Item(a,salineUid);Free(a,salineUid);if(a.HandsId!=salineUid||item.Template!=S1ItemTemplate.Saline)throw new InvalidOperationException("Нужен инфузионный раствор в руках");ApplyMedicalItem(a,t,item,S2BodyPart.Chest,out message);Done(a);Done(t);return new S2AidProposal(a,t);
        }
        // Покупка у NPC — результат конкретной серверной котировки. Root фиксирует запас/плату вместе.
        public static ExpeditionState ProposeMedicalPurchase(ExpeditionState current,S1ItemTemplate type,Guid resultUid)
        {
            var n=Edit(current);int price=S2MedicalCatalog.Price(type);if(n.Money<price)throw new InvalidOperationException("Недостаточно денег");n.RequireAdditionAllowed();n.AddS2(type,resultUid,1,"ordinary");n.RequireAdditionAllowed();n.Money-=price;return Done(n);
        }
        public static ExpeditionState ProposeSleep(ExpeditionState current)
        {var n=Edit(current);if(n.Vitals.Sleeping)throw new InvalidOperationException("Персонаж уже спит");n.Craft=null;n.Vitals.Sleeping=true;return Done(n);}
        public static ExpeditionState ProposeWake(ExpeditionState current)
        {var n=Edit(current,true,true);if(!n.Vitals.Sleeping)throw new InvalidOperationException("Персонаж не спит");n.Vitals.Sleeping=false;return Done(n);}
        public static S2AidProposal ProposeWakeOther(ExpeditionState actor,ExpeditionState target)
        {
            if(actor.CharacterId==target.CharacterId)throw new InvalidOperationException("Нужен другой персонаж");
            var a=Edit(actor);var t=ProposeWake(target);return new S2AidProposal(a,t);
        }
        private static bool Risk(ExpeditionState s,string role,int sequence,int numerator)
        {
            using(var hash=SHA256.Create()){var bytes=hash.ComputeHash(Encoding.UTF8.GetBytes("devgame-s2-medical-v1:"+s.BodyId.ToString("D")+":"+role+":"+sequence));uint value=(uint)(bytes[0]|bytes[1]<<8|bytes[2]<<16|bytes[3]<<24);return value%100<numerator;}
        }
        private static void ExposeFood(ExpeditionState s)
        {s.Vitals.FoodExposureCount=checked(s.Vitals.FoodExposureCount+1);if(Risk(s,"food",s.Vitals.FoodExposureCount,20))s.Vitals.Diseases|=S2Disease.FoodPoisoning;}
        private static void TickWounds(ExpeditionState s,float dt)
        {
            var v=s.Vitals;for(int i=0;i<7;i++){if((v.OpenWounds&(1<<i))==0)continue;v.WoundExposureSeconds[i]+=dt;if(v.WoundExposureSeconds[i]>=600){v.WoundExposureSeconds[i]-=600;v.WoundExposureCount[i]=checked(v.WoundExposureCount[i]+1);if(Risk(s,"wound-"+i,v.WoundExposureCount[i],10))v.Diseases|=S2Disease.WoundInfection;}}
            if(v.Temperature>=36)v.Diseases&=~S2Disease.Hypothermia;
        }
        // Root передаёт результат общей добычи, не клиентский произвольный item constructor.
        public static ExpeditionState ProposeGatherNutrition(ExpeditionState current,S1ItemTemplate type,Guid itemId,int count,bool contaminated)
        {if(type!=S1ItemTemplate.Food&&type!=S1ItemTemplate.Water)throw new InvalidOperationException("Неверный тип пищи");var n=Edit(current);n.RequireAdditionAllowed();n.AddS2(type,itemId,count,"ordinary");var item=Item(n,itemId);item.Contaminated=contaminated;if(type==S1ItemTemplate.Water)item.WaterMl=count*1000;n.RequireAdditionAllowed();return Done(n);}
        public static ExpeditionState ProposeProcessNutrition(ExpeditionState current,Guid itemUid,S2MedicalContext context)
        {var n=Edit(current);var item=Item(n,itemUid);Free(n,itemUid);if(!context.StationValidated||!item.Contaminated||item.Template!=S1ItemTemplate.Food&&item.Template!=S1ItemTemplate.Water)throw new InvalidOperationException("Нужно подходящее место обработки загрязнённой пищи/воды");item.Contaminated=false;n.Skills.Reward(ref n.Skills.CraftingXp);return Done(n);}
    }
    public sealed partial class ExpeditionState
    {
        private void WriteMedicalMetadata(BinaryWriter w)
        {
            w.Write(Vitals.StabilizedFractures);w.Write(Vitals.OpenWounds);foreach(var f in Vitals.WoundExposureSeconds)w.Write(f);foreach(var c in Vitals.WoundExposureCount)w.Write(c);w.Write(Vitals.FoodExposureCount);w.Write(Vitals.Sleeping);Identity.Write(w);WriteRadioMetadata(w);
        }
        private void ReadMedicalMetadata(BinaryReader r)
        {
            Vitals.StabilizedFractures=r.ReadByte();Vitals.OpenWounds=r.ReadByte();for(int i=0;i<7;i++)Vitals.WoundExposureSeconds[i]=r.ReadSingle();for(int i=0;i<7;i++)Vitals.WoundExposureCount[i]=r.ReadInt32();Vitals.FoodExposureCount=r.ReadInt32();Vitals.Sleeping=ReadBool(r);Identity=S2Identity.Read(r);ReadRadioMetadata(r);
        }
    }
}
