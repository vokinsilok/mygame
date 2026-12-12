using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    // Описание уже проверенной работы; резервы, квитанции и custody не меняются.
    public sealed class S4VehicleWorkCost
    {
        public long Money;
        public int Metal,Cloth;
        public Guid ToolId,RetiredBodyId;
        public S1ItemTemplate Tool;
    }
    public static partial class S4VehicleRules
    {
        // Та же функция цены вызывается CompleteWork; у сметы нет отдельного тарифа.
        static long WorkPrice(S4Vehicle vehicle,S4VehicleWork work,long recipeMoney,S4VehicleSettings settings)
        {
            if(work.Kind!=S4VehicleWorkKind.Restore)return recipeMoney;
            if(work.Payment==S4VehiclePayment.Materials)return 0;
            return checked(recipeMoney-settings.Recipes.Single(x=>x.Kind==S4VehiclePartKind.Body).Money+(Model(settings,vehicle.ModelId).PurchasePrice+1L)/2);
        }
        public static S4VehicleWorkCost DescribeWorkCost(S4VehicleState state,S3SocietyState society,
            ExpeditionState actor,S4VehicleWork work,S4VehicleContext context,S4VehicleSettings settings)
        {
            var vehicle=Vehicle(state,work.VehicleId);ValidateWork(state,society,actor,vehicle,work,context,settings);
            var result=new S4VehicleWorkCost{ToolId=work.ToolId,Tool=work.Kind==S4VehicleWorkKind.Hack?settings.HackTool:settings.RepairTool};
            if(work.Kind==S4VehicleWorkKind.Repair||work.Kind==S4VehicleWorkKind.Restore)
            {
                var parts=work.Kind==S4VehicleWorkKind.Restore?RestoreParts(state,vehicle,work,settings):new List<S4VehiclePart>{Installed(state,vehicle.Id,work.SlotId)};
                var resources=Resources(parts,RepairSkill(actor),settings);result.Money=WorkPrice(vehicle,work,resources.Money,settings);
                if(work.Kind!=S4VehicleWorkKind.Restore||work.Payment!=S4VehiclePayment.Money){result.Metal=resources.Metal;result.Cloth=resources.Cloth;RequireMaterials(actor,resources,context);}
                if(result.Money>actor.Money)Fail("FUNDS","Недостаточно денег на восстановление узлов");
                if(work.Kind==S4VehicleWorkKind.Restore&&work.PartId!=Guid.Empty)result.RetiredBodyId=Installed(state,vehicle.Id,"body").Id;
            }
            return result;
        }
    }
}
