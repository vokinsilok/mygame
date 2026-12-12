using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public static partial class S4VehicleRules
    {
        static void ServiceAccess(S4Vehicle vehicle,S3SocietyState society,S4VehicleContext context,S4VehicleSettings settings)
        {
            RequireUse(vehicle,society,context.ActorId,S4VehicleRight.Service);
            if(vehicle.Location==S4VehicleLocation.Workshop)
            {RequireRight(vehicle,society,context.ActorId,S4VehicleRight.Service);NearStation(context,Station(settings,vehicle.StationId,true),settings.WorkshopMeters);}
            else{NearVehicle(vehicle,context,settings);RequireStopped(vehicle,context);}
            if(Occupied(vehicle))Fail("OCCUPIED","Обслуживание требует свободного транспорта");
        }
        static void BeginWork(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,Guid operation,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings,S4VehicleReceipt result)
        {
            if(state.Work.Any(x=>x.ActorId==actor.CharacterId||x.VehicleId==vehicle.Id)||state.Vehicles.Any(x=>x.Seats.Any(s=>s.CharacterId==actor.CharacterId)))Fail("WORK","Участник или машина уже заняты");
            var work=new S4VehicleWork{Id=operation,ActorId=actor.CharacterId,BodyId=actor.BodyId,VehicleId=vehicle.Id,RuntimeEpoch=state.RuntimeEpoch,StartedSimulationMilliseconds=context.SimulationMilliseconds,
                PartId=command.PartId,ToolId=command.ItemId,SlotId=command.SlotId,StationId=vehicle.StationId,LockRevision=vehicle.LockRevision,Payment=command.Payment,RestoreSlots=new List<string>(command.RestoreSlots)};
            switch(command.Action)
            {
                case S4VehicleAction.BeginHack:work.Kind=S4VehicleWorkKind.Hack;work.DurationMilliseconds=settings.HackMilliseconds;break;
                case S4VehicleAction.BeginRepair:work.Kind=S4VehicleWorkKind.Repair;break;
                case S4VehicleAction.BeginReplace:work.Kind=S4VehicleWorkKind.Replace;break;
                case S4VehicleAction.BeginRemove:work.Kind=S4VehicleWorkKind.Remove;break;
                case S4VehicleAction.BeginRestore:work.Kind=S4VehicleWorkKind.Restore;break;
                default:Fail("WORK","Неизвестная работа");break;
            }
            if(work.Kind!=S4VehicleWorkKind.Hack&&work.Kind!=S4VehicleWorkKind.Restore)
            {
                var slot=Model(settings,vehicle.ModelId).Slots.SingleOrDefault(x=>x.Id==work.SlotId);if(slot==null||slot.Kind==S4VehiclePartKind.Body&&work.Kind!=S4VehicleWorkKind.Repair)Fail("SLOT","Нельзя снять/заменить несущий корпус");
                work.TargetPartId=Installed(state,vehicle.Id,work.SlotId)?.Id??Guid.Empty;
                work.DurationMilliseconds=WorkDuration(slot.Kind,RepairSkill(actor),settings);
            }
            if(work.Kind==S4VehicleWorkKind.Restore)
            {
                // Корпус восстанавливается всегда; выбранные узлы восстанавливаются по отдельной таблице.
                if(work.RestoreSlots.Contains("body"))Fail("RESTORE","Корпус уже включён в восстановление");
                work.TargetPartId=Installed(state,vehicle.Id,"body")?.Id??Guid.Empty;
                work.DurationMilliseconds=RestoreParts(state,vehicle,work,settings).Max(x=>WorkDuration(x.Kind,RepairSkill(actor),settings));
            }
            ValidateWork(state,society,actor,vehicle,work,context,settings);
            state.Work.Add(work);result.WorkId=work.Id;result.Message="Работа начата; инструменты и ресурсы расходуются только при завершении";
        }
        static void ValidateWork(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleWork work,S4VehicleContext context,S4VehicleSettings settings)
        {
            if(work.ActorId!=actor.CharacterId||work.BodyId!=actor.BodyId||work.RuntimeEpoch!=context.RuntimeEpoch||work.VehicleId!=vehicle.Id)Fail("WORK","Работа принадлежит другому телу/запуску");
            if(work.Kind==S4VehicleWorkKind.Hack)
            {
                NearVehicle(vehicle,context,settings);RequireStopped(vehicle,context);
                if(vehicle.Wreck||vehicle.Lock!=S4VehicleLock.Locked||vehicle.LockRevision!=work.LockRevision||Occupied(vehicle))Fail("HACK","Взлом недоступен или замок изменён");
                Tool(actor,work.ToolId,settings.HackTool,context);if(!Finite(context.ToolQuality)||context.ToolQuality<=0||context.ToolQuality>2)Fail("TOOL","Некорректное состояние инструмента");return;
            }
            ServiceAccess(vehicle,society,context,settings);if(!context.Technician)Fail("TECHNICIAN","Нужен техник");
            Tool(actor,work.ToolId,settings.RepairTool,context);
            bool workshop=vehicle.Location==S4VehicleLocation.Workshop;
            if(work.Kind==S4VehicleWorkKind.Restore)
            {
                if(!workshop||!vehicle.Wreck||vehicle.EvacuationRemainingMilliseconds!=0||work.StationId!=vehicle.StationId)Fail("WORKSHOP","Восстановление требует доставленного остова в мастерской");
                if(Installed(state,vehicle.Id,"body")?.Id!=work.TargetPartId||RepairSkill(actor)<40)Fail("SKILL","Нужен исходный корпус и навык восстановления 40");
                if(work.PartId!=Guid.Empty)
                {
                    var bodyReplacement=Part(state,work.PartId);var bodySlot=Model(settings,vehicle.ModelId).Slots.Single(x=>x.Id=="body");
                    if(!AvailablePart(bodyReplacement,actor.CharacterId,actor.BodyId,vehicle.Id)||bodyReplacement.Kind!=S4VehiclePartKind.Body||bodyReplacement.Family!=bodySlot.Family||bodyReplacement.Health<=0)Fail("BODY","Нужен совместимый сменный корпус");
                    // Старый hull расходуется явно рецептом и попадает в UID tombstone ledger;
                    // восстановление никогда не требует складывать кузов в маленький багажник.
                }
                var parts=RestoreParts(state,vehicle,work,settings);foreach(var part in parts.Where(x=>x.Kind!=S4VehiclePartKind.Body))RequireRepairSkill(actor,part,true);
                if(work.Payment!=S4VehiclePayment.Money)RequireMaterials(actor,Resources(parts,RepairSkill(actor),settings),context);return;
            }
            if(vehicle.Wreck&&work.Kind==S4VehicleWorkKind.Repair)Fail("WRECK","Остов сначала эвакуируется и восстанавливается");
            var slot=Model(settings,vehicle.ModelId).Slots.SingleOrDefault(x=>x.Id==work.SlotId);if(slot==null)Fail("SLOT","Узел неприменим");
            var target=Installed(state,vehicle.Id,work.SlotId);
            if((target?.Id??Guid.Empty)!=work.TargetPartId)Fail("PART_CHANGED","Узел изменён после начала работы");
            if(work.Kind==S4VehicleWorkKind.Repair)
            {
                if(target==null||target.Health>=target.Maximum||target.Maximum<20)Fail("REPAIR","Нет ремонтируемого узла");RequireRepairSkill(actor,target,workshop);
                if(!workshop&&(target.Kind==S4VehiclePartKind.Engine||target.Health<=0))Fail("WORKSHOP","Двигатель/разрушенный узел требуют мастерской");
                RequireMaterials(actor,Resources(new[]{target},RepairSkill(actor),settings),context);return;
            }
            if(!workshop&&slot.Kind!=S4VehiclePartKind.Wheel&&slot.Kind!=S4VehiclePartKind.Battery)Fail("WORKSHOP","Поле допускает замену/снятие колеса или аккумулятора");
            if(slot.Kind==S4VehiclePartKind.Engine&&RepairSkill(actor)<60||workshop&&slot.Kind!=S4VehiclePartKind.Engine&&RepairSkill(actor)<10)Fail("SKILL","Недостаточный навык ремонта");
            if(work.Kind==S4VehicleWorkKind.Remove)
            {
                if(target==null)Fail("PART","Узел уже отсутствует");
                if(CargoCount(state,vehicle)>=settings.MaximumCargoItems||(long)CargoGrams(state,vehicle)+target.WeightGrams>Model(settings,vehicle.ModelId).CargoGrams)Fail("CAPACITY","Нет места для снятого узла");return;
            }
            var replacement=Part(state,work.PartId);
            if(!AvailablePart(replacement,actor.CharacterId,actor.BodyId,vehicle.Id)||replacement.Health<=0||replacement.Kind!=slot.Kind||replacement.Family!=slot.Family)Fail("PART","Нет подходящей исправной сменной детали");
            long after=CargoGrams(state,vehicle)+(target?.WeightGrams??0)-(replacement.Location==S4VehiclePartLocation.Cargo?replacement.WeightGrams:0);
            int afterCount=CargoCount(state,vehicle)+(target==null?0:1)-(replacement.Location==S4VehiclePartLocation.Cargo?1:0);
            if(afterCount>settings.MaximumCargoItems||after>Model(settings,vehicle.ModelId).CargoGrams)Fail("CAPACITY","Не помещается снятый узел");
        }
        static void CompleteWork(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings,S4VehicleReceipt result)
        {
            var work=state.Work.SingleOrDefault(x=>x.Id==command.WorkId&&x.ActorId==actor.CharacterId&&x.VehicleId==vehicle.Id);
            if(work==null)Fail("WORK","Работа отсутствует или отменена");
            if(context.ActiveWorkId!=work.Id||context.ContinuousWorkSinceSimulationMilliseconds<0||context.ContinuousWorkSinceSimulationMilliseconds>work.StartedSimulationMilliseconds||context.SimulationMilliseconds<work.StartedSimulationMilliseconds||context.SimulationMilliseconds-work.StartedSimulationMilliseconds<work.DurationMilliseconds)
                Fail("CONTINUITY","Сервер не подтвердил непрерывное действие нужной длительности");
            ValidateWork(state,society,actor,vehicle,work,context,settings);result.WorkId=work.Id;
            if(work.Kind==S4VehicleWorkKind.Hack)
            {
                if(double.IsNaN(context.HackRoll)||double.IsInfinity(context.HackRoll)||context.HackRoll<0||context.HackRoll>=1)Fail("RANDOM","Не задан серверный исход");
                ConsumeExact(actor,work.ToolId,1,context);
                double chance=Math.Max(.05,Math.Min(.95,.5*(2-vehicle.LockHealth/100)*context.ToolQuality));
                result.Success=context.HackRoll<chance;if(result.Success){vehicle.Lock=S4VehicleLock.Breached;vehicle.LockRevision=checked(vehicle.LockRevision+1);}
                result.Message=result.Success?"Замок вскрыт; зарегистрированный владелец сохранён":"Попытка завершена неудачно; инструмент израсходован";
            }
            else
            {
                if(work.Kind==S4VehicleWorkKind.Repair||work.Kind==S4VehicleWorkKind.Restore)
                {
                    var parts=work.Kind==S4VehicleWorkKind.Restore?RestoreParts(state,vehicle,work,settings):new List<S4VehiclePart>{Installed(state,vehicle.Id,work.SlotId)};
                    var resources=Resources(parts,RepairSkill(actor),settings);
                    bool restore=work.Kind==S4VehicleWorkKind.Restore;
                    long price=restore&&work.Payment==S4VehiclePayment.Materials?0:resources.Money;
                    if(restore&&work.Payment!=S4VehiclePayment.Materials)price=checked(resources.Money-settings.Recipes.Single(x=>x.Kind==S4VehiclePartKind.Body).Money+(Model(settings,vehicle.ModelId).PurchasePrice+1L)/2);
                    // Ремонт оплачивает исполнитель; групповая казна используется только гаражом/эвакуацией.
                    if(price>actor.Money)Fail("FUNDS","Недостаточно денег на восстановление узлов");
                    if(!restore||work.Payment!=S4VehiclePayment.Money)ConsumeResources(actor,resources,context);
                    actor.Money=checked(actor.Money-(int)price);result.Charged=price;
                    if(work.Kind==S4VehicleWorkKind.Restore&&work.PartId!=Guid.Empty)
                    {
                        var old=Installed(state,vehicle.Id,"body");state.Parts.Remove(old);state.RetiredPartIds.Add(old.Id);
                        var replacement=Part(state,work.PartId);replacement.Location=S4VehiclePartLocation.Installed;replacement.HolderId=vehicle.Id;replacement.HolderBodyId=Guid.Empty;replacement.SlotId="body";
                    }
                    foreach(var part in parts)
                    {
                        if(restore&&part.Kind==S4VehiclePartKind.Body){part.Maximum=100;part.Health=100;}
                        else Repair(part,RepairSkill(actor),vehicle.Location==S4VehicleLocation.Workshop,settings);
                    }
                    if(work.Kind==S4VehicleWorkKind.Restore)vehicle.Wreck=false;
                }
                else
                {
                    var old=Installed(state,vehicle.Id,work.SlotId);
                    if(old!=null){old.Location=S4VehiclePartLocation.Cargo;old.SlotId="";}
                    if(work.Kind==S4VehicleWorkKind.Replace)
                    {var replacement=Part(state,work.PartId);replacement.Location=S4VehiclePartLocation.Installed;replacement.HolderId=vehicle.Id;replacement.HolderBodyId=Guid.Empty;replacement.SlotId=work.SlotId;}
                }
                ConsumeExact(actor,work.ToolId,1,context);actor.Skills.Reward(ref actor.Skills.RepairXp);vehicle.EngineOn=false;result.RepairCompleted=true;
            }
            state.Work.Remove(work);
        }
        static List<S4VehiclePart> RestoreParts(S4VehicleState state,S4Vehicle vehicle,S4VehicleWork work,S4VehicleSettings settings)
        {
            var result=new List<S4VehiclePart>();var slots=new List<string>{"body"};slots.AddRange(work.RestoreSlots);
            foreach(var id in slots)
            {
                if(!Model(settings,vehicle.ModelId).Slots.Any(x=>x.Id==id))Fail("SLOT","Выбран неприменимый узел");
                var part=id=="body"&&work.PartId!=Guid.Empty?Part(state,work.PartId):Installed(state,vehicle.Id,id);if(part==null||id!="body"&&part.Maximum<20)Fail("PART","Для отсутствующего/непригодного узла сначала нужна сменная деталь");
                if(id!="body"&&part.Health>=part.Maximum)Fail("REPAIR","Выбран уже исправный узел");result.Add(part);
            }
            return result;
        }
        sealed class MaterialCost {public int Metal,Cloth;public long Money;}
        static MaterialCost Resources(IEnumerable<S4VehiclePart> parts,int skill,S4VehicleSettings settings)
        {
            var result=new MaterialCost();foreach(var part in parts)
            {
                var recipe=settings.Recipes.Single(x=>x.Kind==part.Kind);result.Metal=checked(result.Metal+MaterialCount(recipe.Metal,skill));
                result.Cloth=checked(result.Cloth+MaterialCount(recipe.Cloth,skill));result.Money=checked(result.Money+recipe.Money);
            }
            return result;
        }
        static int MaterialCount(int amount,int skill)=>amount==0?0:Math.Max(1,(int)Math.Ceiling(amount*(1-.2*skill/100d)));
        static int RepairSkill(ExpeditionState actor)=>S2Skills.Level(actor.Skills.RepairXp);
        static long WorkDuration(S4VehiclePartKind kind,int skill,S4VehicleSettings settings)
        {return (long)Math.Ceiling((kind==S4VehiclePartKind.Engine?settings.EngineWorkMilliseconds:settings.NodeWorkMilliseconds)*(1-.3*skill/100d));}
        static void RequireRepairSkill(ExpeditionState actor,S4VehiclePart part,bool workshop)
        {
            int minimum=part.Kind==S4VehiclePartKind.Engine?60:workshop?(part.Health<=0?40:10):0;
            if(RepairSkill(actor)<minimum)Fail("SKILL","Недостаточный навык для узла");
        }
        static void Repair(S4VehiclePart part,int skill,bool workshop,S4VehicleSettings settings)
        {
            double amount=(part.Maximum-part.Health)*(workshop ? .7+.3*skill/100d : .6);
            if(!workshop)amount=Math.Min(amount,settings.MinorRepairLimit);
            double loss=amount*.1*(1-.5*skill/100d);part.Maximum=(float)(part.Maximum-loss);part.Health=(float)Math.Min(part.Maximum,part.Health+amount);
        }
        static S1InventoryItem Tool(ExpeditionState actor,Guid id,S1ItemTemplate template,S4VehicleContext context)
        {
            var tool=actor.Items.SingleOrDefault(x=>x.Id==id&&x.Template==template&&x.Quantity>0&&x.ParentId==Guid.Empty&&x.Slot==S1ItemSlot.Storage&&x.H>0);
            if(tool==null||Reserved(actor,id,context)||actor.Items.Any(x=>x.ParentId==id))Fail("TOOL","Нет свободного исправного инструмента");return tool;
        }
        static bool Reserved(ExpeditionState actor,Guid id,S4VehicleContext context)
        {return actor.Craft?.IngredientId==id||context.ReservedItemIds.Contains(id);}
        static IEnumerable<S1InventoryItem> Materials(ExpeditionState actor,S1ItemTemplate type,S4VehicleContext context)
        {return actor.Items.Where(x=>x.Template==type&&x.ParentId==Guid.Empty&&x.Slot==S1ItemSlot.Storage&&x.Quantity>0&&!Reserved(actor,x.Id,context)&&!actor.Items.Any(i=>i.ParentId==x.Id)).OrderBy(x=>x.Id);}
        static void RequireMaterials(ExpeditionState actor,MaterialCost cost,S4VehicleContext context)
        {if(Materials(actor,S1ItemTemplate.Metal,context).Sum(x=>x.Quantity)<cost.Metal||Materials(actor,S1ItemTemplate.Cloth,context).Sum(x=>x.Quantity)<cost.Cloth)Fail("RESOURCES","Не хватает свободных материалов");}
        static void ConsumeResources(ExpeditionState actor,MaterialCost cost,S4VehicleContext context)
        {RequireMaterials(actor,cost,context);ConsumeMaterial(actor,S1ItemTemplate.Metal,cost.Metal,context);ConsumeMaterial(actor,S1ItemTemplate.Cloth,cost.Cloth,context);}
        static void ConsumeMaterial(ExpeditionState actor,S1ItemTemplate type,int amount,S4VehicleContext context)
        {foreach(var item in Materials(actor,type,context).ToArray()){int take=Math.Min(amount,item.Quantity);ConsumeExact(actor,item.Id,take,context);amount-=take;if(amount==0)return;}if(amount!=0)Fail("RESOURCES","Материалы изменились");}
        static void ConsumeExact(ExpeditionState actor,Guid id,int amount,S4VehicleContext context)
        {
            var item=actor.Items.Single(x=>x.Id==id);if(amount<0||item.Quantity<amount||Reserved(actor,id,context))Fail("RESOURCES","Ресурс уже занят/израсходован");
            item.Quantity-=amount;if(item.Quantity==0)actor.RemoveTree(new HashSet<Guid>{id});
        }
        static void CancelVehicleWork(S4VehicleState state,Guid vehicle)=>state.Work.RemoveAll(x=>x.VehicleId==vehicle);
        // Вызывает только сервер при разрыве hold, disconnect, смене тела, damage или исчезновении инструмента.
        public static void InterruptWork(S4VehicleState state,Guid actor)
        {state.Work.RemoveAll(x=>x.ActorId==actor);}
    }
}
