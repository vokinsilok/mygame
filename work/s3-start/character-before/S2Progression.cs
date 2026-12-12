using System;
using System.IO;
using System.Linq;
namespace DevGame.S1
{
    public sealed partial class ExpeditionState
    {
        public int SurvivalQuest;
        public Guid MissionCraftedItem;
        void WriteProgress(BinaryWriter writer){writer.Write(SurvivalQuest);writer.Write(MissionCraftedItem.ToByteArray());}
        void ReadProgress(BinaryReader reader){SurvivalQuest=reader.ReadInt32();MissionCraftedItem=ReadId(reader);}
        void ValidateProgress(){if(SurvivalQuest<0||SurvivalQuest>4)throw new InvalidDataException("S2_QUEST_STATE");}
    }
    public static partial class S2Rules
    {
        public static ExpeditionState ProposeAcceptSurvivalQuest(ExpeditionState current,out string message)
        {
            var n=Edit(current);
            if(n.SurvivalQuest==0){n.SurvivalQuest=1;message="Санитарная сумка: изготовьте бинт из двух единиц ткани и принесите его оператору.";}
            else if(n.SurvivalQuest==2){n.SurvivalQuest=3;message="Запас мастерской: принесите две единицы металла с дороги.";}
            else throw new InvalidOperationException("Новое задание сейчас недоступно");return Done(n);
        }
        public static ExpeditionState ProposeCompleteSurvivalQuest(ExpeditionState current,Guid itemId,out string message)
        {
            var n=Edit(current);
            if(n.SurvivalQuest==1){
                var result=n.Items.FirstOrDefault(i=>i.Id==n.MissionCraftedItem&&i.Template==S1ItemTemplate.Bandage);
                if(result==null)throw new InvalidOperationException("Нужен изготовленный вами бинт по этому заданию");
                n.ConsumeS2(result.Id,1);n.SurvivalQuest=2;
            }else if(n.SurvivalQuest==3){
                var metal=n.Items.FirstOrDefault(i=>i.Id==itemId&&i.Template==S1ItemTemplate.Metal&&i.Quantity>=2);
                if(metal==null)throw new InvalidOperationException("Выберите стопку минимум из двух единиц металла");
                n.ConsumeS2(metal.Id,2);n.SurvivalQuest=4;
            }else throw new InvalidOperationException("Задание не готово к сдаче");
            n.Money=checked(n.Money+200);n.Skills.GeneralXp=checked(n.Skills.GeneralXp+100);message="Задание выполнено: +200 ₽, +100 опыта. Сохранено.";return Done(n);
        }
    }
}
