using System;
using System.Linq;
namespace DevGame.S1
{
    // Один исходный S2 каталог; торговый запас проверяет dedicated в общей транзакции.
    public static class S2SupplyCatalog
    {
        public static int Price(S1ItemTemplate type)
        {
            switch(type){case S1ItemTemplate.ArmorVest:return 250;case S1ItemTemplate.Helmet:return 120;case S1ItemTemplate.Food:return 12;case S1ItemTemplate.Water:return 10;case S1ItemTemplate.Bandage:return 8;case S1ItemTemplate.Medkit:return 30;case S1ItemTemplate.RepairKit:return 25;case S1ItemTemplate.ArtifactCase:return 40;case S1ItemTemplate.Radio:return 120;default:return S2MedicalCatalog.Price(type);}
        }
    }
    public static partial class S2Rules
    {
        public static ExpeditionState ProposeSupplyPurchase(ExpeditionState current,S1ItemTemplate type,Guid resultId)
        {
            if(type==S1ItemTemplate.ArmorVest||type==S1ItemTemplate.Helmet)return ProposeArmorPurchase(current,type,resultId);
            if(type==S1ItemTemplate.Radio)return ProposeRadioPurchase(current,resultId);
            if(type!=S1ItemTemplate.Food&&type!=S1ItemTemplate.Water&&type!=S1ItemTemplate.Bandage&&type!=S1ItemTemplate.Medkit&&type!=S1ItemTemplate.RepairKit&&type!=S1ItemTemplate.ArtifactCase)return ProposeMedicalPurchase(current,type,resultId);
            var n=Edit(current);n.RequireAdditionAllowed();int price=S2SupplyCatalog.Price(type);
            if(n.Money<price)throw new InvalidOperationException("Недостаточно денег");
            if(type==S1ItemTemplate.ArtifactCase&&n.Items.Any(i=>i.Template==type))throw new InvalidOperationException("Футляр уже есть");
            n.AddS2(type,resultId,1,"ordinary");
            var item=n.Items.Single(i=>i.Id==resultId);if(type==S1ItemTemplate.Water)item.WaterMl=1000;
            if(type==S1ItemTemplate.ArtifactCase)item.Slot=S1ItemSlot.CaseMount;
            n.RequireAdditionAllowed();n.Money-=price;return Done(n);
        }
    }
}
