using System;
using System.Collections.Generic;
using System.Linq;

namespace DevGame.S1
{
    public static partial class S4VehicleRules
    {
        public static void ValidateSettings(S4VehicleSettings settings)
        {
            if(settings==null||settings.ServerId==Guid.Empty||settings.PersonalGarageLimit<1||settings.GroupGarageLimit<1||settings.StorePrice<0||settings.IssuePrice<0||settings.EvacuationPrice<0||
                settings.HackMilliseconds<=0||settings.EvacuationMilliseconds<=0||settings.EmptyWreckMilliseconds<=0||settings.NodeWorkMilliseconds<=0||settings.EngineWorkMilliseconds<=0||settings.CombatSeconds<=0||
                !PositiveRange(settings.InteractionMeters,100)||!PositiveRange(settings.GarageMeters,1000)||!PositiveRange(settings.WorkshopMeters,100)||!Finite(settings.EnterSpeed)||settings.EnterSpeed<0||settings.EnterSpeed>10||!PositiveRange(settings.MinorRepairLimit,100)||
                !Enum.IsDefined(typeof(S1ItemTemplate),settings.HackTool)||!Enum.IsDefined(typeof(S1ItemTemplate),settings.RepairTool)||settings.MaximumCargoItems<1||settings.MaximumCargoItems>100000||settings.Models==null||settings.Models.Count==0||settings.Stations==null||settings.Recipes==null)
                Fail("SETTINGS","Повреждён транспортный профиль");
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var model in settings.Models)
            {
                if(model==null||!ContentId(model.Id)||!ids.Add(model.Id)||!Enum.IsDefined(typeof(S4VehicleCategory),model.Category)||model.Seats<1||model.Seats>64||model.CargoGrams<0||model.PurchasePrice<=0||model.Slots==null||model.Slots.Count==0||model.Slots.Count>32)Fail("MODEL","Повреждён профиль модели");
                var slots=new HashSet<string>(StringComparer.Ordinal);
                foreach(var slot in model.Slots)if(slot==null||!ContentId(slot.Id)||!ContentId(slot.Family)||!slots.Add(slot.Id)||!Enum.IsDefined(typeof(S4VehiclePartKind),slot.Kind))Fail("SLOT","Повтор/невалидный узел модели");
                if(model.Slots.Count(x=>x.Kind==S4VehiclePartKind.Body)!=1||!model.Slots.Any(x=>x.Id=="body"&&x.Kind==S4VehiclePartKind.Body))Fail("BODY","Нужен один несущий корпус body");
                if(model.Category==S4VehicleCategory.Bicycle&&model.Slots.Any(x=>x.Kind==S4VehiclePartKind.Engine||x.Kind==S4VehiclePartKind.Fuel||x.Kind==S4VehiclePartKind.Fluid||x.Kind==S4VehiclePartKind.Battery))Fail("BICYCLE","У велосипеда нет двигателя/топлива/аккумулятора");
                if(model.Category!=S4VehicleCategory.Bicycle&&new[]{S4VehiclePartKind.Engine,S4VehiclePartKind.Battery,S4VehiclePartKind.Fuel,S4VehiclePartKind.Fluid}.Any(k=>model.Slots.Count(x=>x.Kind==k)!=1))Fail("ENGINE","Нужен один комплект двигателя и расходников");
                if(model.Category==S4VehicleCategory.Boat&&model.Slots.Count(x=>x.Kind==S4VehiclePartKind.WaterPropulsor)!=1||model.Category!=S4VehicleCategory.Boat&&model.Slots.Any(x=>x.Kind==S4VehiclePartKind.WaterPropulsor)||
                    model.Category==S4VehicleCategory.Helicopter&&model.Slots.Count(x=>x.Kind==S4VehiclePartKind.Rotor)!=1||model.Category!=S4VehicleCategory.Helicopter&&model.Slots.Any(x=>x.Kind==S4VehiclePartKind.Rotor))Fail("PROPULSION","Неприменимый движитель");
                bool wheeled=model.Category!=S4VehicleCategory.Boat&&model.Category!=S4VehicleCategory.Helicopter;
                if(wheeled?!model.Slots.Any(x=>x.Kind==S4VehiclePartKind.Wheel):model.Slots.Any(x=>x.Kind==S4VehiclePartKind.Wheel))Fail("WHEELS","Неприменимые колёса");
            }
            ids.Clear();foreach(var station in settings.Stations)
            {
                if(station==null||!ContentId(station.Id)||!ids.Add(station.Id)||!station.Garage&&!station.Workshop||station.Categories==null||station.Categories.Count==0||station.Categories.Any(x=>!Enum.IsDefined(typeof(S4VehicleCategory),x))||station.Categories.Distinct().Count()!=station.Categories.Count)Fail("STATION","Повреждена физическая точка");Point(station.Position);
            }
            var kinds=new HashSet<S4VehiclePartKind>();foreach(var recipe in settings.Recipes)
                if(recipe==null||!Enum.IsDefined(typeof(S4VehiclePartKind),recipe.Kind)||!kinds.Add(recipe.Kind)||recipe.Metal<0||recipe.Cloth<0||recipe.Money<0||recipe.Metal>100000||recipe.Cloth>100000||recipe.Metal+recipe.Cloth==0)Fail("RECIPE","Повреждена таблица узлов");
            if(Enum.GetValues(typeof(S4VehiclePartKind)).Cast<S4VehiclePartKind>().Any(x=>!kinds.Contains(x)))Fail("RECIPE","Не задан рецепт узла");
        }
        public static void Validate(S4VehicleState state,S4VehicleSettings settings)
        {
            ValidateSettings(settings);
            if(state==null||state.Format!=1||state.ServerId!=settings.ServerId||state.RuntimeEpoch==Guid.Empty||state.LastSimulationMilliseconds<0||state.Vehicles==null||state.Parts==null||state.Parts.Any(x=>x==null)||state.RetiredPartIds==null||state.Work==null||state.Receipts==null)Fail("STATE","Повреждён транспортный агрегат");
            var allIds=new HashSet<Guid>();var occupants=new HashSet<Guid>();var reservations=new HashSet<Guid>();
            foreach(var id in state.RetiredPartIds)Unique(allIds,id);
            foreach(var vehicle in state.Vehicles)
            {
                if(vehicle==null||vehicle.Id==Guid.Empty||!allIds.Add(vehicle.Id)||!Enum.IsDefined(typeof(S4VehicleOwnerKind),vehicle.OwnerKind)||!Enum.IsDefined(typeof(S4VehicleLocation),vehicle.Location)||!Enum.IsDefined(typeof(S4VehicleLock),vehicle.Lock)||
                    (vehicle.OwnerKind==S4VehicleOwnerKind.Common?vehicle.OwnerId!=Guid.Empty:vehicle.OwnerId==Guid.Empty)||vehicle.OwnerId==vehicle.Id||vehicle.Seats==null||vehicle.Access==null||vehicle.Cargo==null||vehicle.Cargo.Count>100000||
                    !Finite(vehicle.LockHealth)||vehicle.LockHealth<0||vehicle.LockHealth>100||vehicle.LockRevision<0||vehicle.LastPoseSimulationMilliseconds<0||vehicle.LastCombatUnixSeconds<0||vehicle.LastCombatUnixSeconds>253402293719||vehicle.EvacuationRemainingMilliseconds<0||vehicle.EmptyWreckAgeMilliseconds<0||vehicle.EmptyWreckAgeMilliseconds>settings.EmptyWreckMilliseconds)Fail("STATE","Повреждена запись транспорта");
                var model=Model(settings,vehicle.ModelId);Point(vehicle.Pose);
                if(vehicle.Seats.Count!=model.Seats||vehicle.Seats.Any(x=>x==null||x.Index<0||x.Index>=model.Seats)||vehicle.Seats.Select(x=>x.Index).Distinct().Count()!=model.Seats)Fail("SEATS","Повреждены места");
                foreach(var seat in vehicle.Seats)
                {
                    if((seat.CharacterId==Guid.Empty)!=(seat.BodyId==Guid.Empty)||seat.CharacterId!=Guid.Empty&&!occupants.Add(seat.CharacterId))Fail("SEATS","Один персонаж занимает несколько мест/нет тела");
                    if(seat.CharacterId!=Guid.Empty&&(vehicle.Location!=S4VehicleLocation.World||vehicle.Wreck))Fail("SEATS","Пассажир вне действующего транспорта");
                }
                var subjects=new HashSet<string>(StringComparer.Ordinal);foreach(var grant in vehicle.Access)
                    if(grant==null||grant.SubjectId==Guid.Empty||(grant.Rights&~S4VehicleRight.All)!=0||grant.Rights==S4VehicleRight.None||!subjects.Add((grant.Rank?"r:":"c:")+grant.SubjectId.ToString("D"))||vehicle.OwnerKind==S4VehicleOwnerKind.Common||grant.Rank!=(vehicle.OwnerKind==S4VehicleOwnerKind.Group))Fail("ACCESS","Повреждены электронные права");
                bool depot=vehicle.Location==S4VehicleLocation.Garage||vehicle.Location==S4VehicleLocation.Workshop||vehicle.Location==S4VehicleLocation.Evacuating;
                if(depot)
                {
                    if(vehicle.OwnerKind==S4VehicleOwnerKind.Common)Fail("DEPOT","Общий транспорт не имеет гаража/эвакуации владельца");
                    var station=Station(settings,vehicle.StationId,vehicle.Location!=S4VehicleLocation.Garage);StationSupports(station,vehicle,settings);
                }
                else if(vehicle.StationId!="")Fail("DEPOT","У мировой машины осталась ссылка на хранение");
                if(vehicle.EngineOn&&(vehicle.Wreck||vehicle.Location!=S4VehicleLocation.World||model.Category==S4VehicleCategory.Bicycle))Fail("ENGINE","Недопустимое состояние двигателя");
                if(vehicle.Wreck&&vehicle.Location==S4VehicleLocation.Garage||!vehicle.Wreck&&(vehicle.Location==S4VehicleLocation.Evacuating||vehicle.Location==S4VehicleLocation.ClearedWreck)||
                    (vehicle.Location==S4VehicleLocation.Evacuating?vehicle.EvacuationRemainingMilliseconds<=0:vehicle.EvacuationRemainingMilliseconds!=0))Fail("WRECK","Повреждён переход остова");
                if(vehicle.Location==S4VehicleLocation.ClearedWreck&&(vehicle.Cargo.Count!=0||state.Parts.Any(x=>x.Location==S4VehiclePartLocation.Cargo&&x.HolderId==vehicle.Id)))Fail("WRECK","Нельзя очистить остов с грузом");
                if(vehicle.IssueReservationId!=Guid.Empty&&(vehicle.Location!=S4VehicleLocation.World||!reservations.Add(vehicle.IssueReservationId)))Fail("RESERVATION","Повтор/лишняя резервация места");
                ValidateCargo(vehicle,allIds);
            }
            var installed=new HashSet<string>(StringComparer.Ordinal);
            foreach(var part in state.Parts)
            {
                if(part==null||part.Id==Guid.Empty||!allIds.Add(part.Id)||part.HolderId==Guid.Empty||part.HolderId==part.Id||!ContentId(part.ContentId)||!ContentId(part.Family)||!ContentId(part.Origin)||!Enum.IsDefined(typeof(S4VehiclePartKind),part.Kind)||!Enum.IsDefined(typeof(S4VehiclePartLocation),part.Location)||
                    !Finite(part.Health)||!Finite(part.Maximum)||part.Health<0||part.Maximum<0||part.Maximum==0&&part.Kind!=S4VehiclePartKind.Body||part.Health>part.Maximum||part.Maximum>100||part.DryGrams<=0||part.FillMl<0||part.CapacityMl<0||part.FillMl>part.CapacityMl||part.FluidGramsPerLitre<=0||part.FluidGramsPerLitre>2000||part.SlotId==null||part.FluidFamily==null)Fail("PART_STATE","Повреждён сохраняемый узел");
                bool liquid=part.Kind==S4VehiclePartKind.Fuel||part.Kind==S4VehiclePartKind.Fluid;
                if(liquid?part.CapacityMl<=0||!ContentId(part.FluidFamily):part.CapacityMl!=0||part.FillMl!=0||part.FluidFamily!="")Fail("LIQUID","Неприменимый расходник");
                if(part.Location==S4VehiclePartLocation.Character||part.Location==S4VehiclePartLocation.Loot)
                {if(part.SlotId!=""||state.Vehicles.Any(x=>x.Id==part.HolderId)||(part.Location==S4VehiclePartLocation.Character?part.HolderBodyId==Guid.Empty:part.HolderBodyId!=Guid.Empty))Fail("PART_CUSTODY","Некорректный переносимый узел");}
                else
                {
                    if(part.HolderBodyId!=Guid.Empty)Fail("PART_CUSTODY","У установленного узла осталась ссылка на тело");
                    var vehicle=Vehicle(state,part.HolderId);var model=Model(settings,vehicle.ModelId);
                    if(part.Location==S4VehiclePartLocation.Installed)
                    {
                        var slot=model.Slots.SingleOrDefault(x=>x.Id==part.SlotId);if(slot==null||slot.Kind!=part.Kind||slot.Family!=part.Family||!installed.Add(vehicle.Id.ToString("D")+":"+slot.Id))Fail("PART_SLOT","Две детали в одном узле/несовместимая деталь");
                    }
                    else if(part.SlotId!="")Fail("PART_SLOT","У переносимой детали осталась ссылка на узел");
                }
                _=part.WeightGrams;
            }
            foreach(var vehicle in state.Vehicles)
            {
                var body=Installed(state,vehicle.Id,"body");if(body==null||vehicle.Wreck!=(body.Health<=0))Fail("BODY","Корпус и состояние остова расходятся");
                // Live уменьшение admission cap не повреждает сохранённый UID/груз.
                // PutCargo/PutPart проверяют новый предел; существующий перегруз можно разгрузить/выдать из гаража.
                if(CargoCount(state,vehicle)>100000)Fail("CAPACITY","Превышен структурный предел сохраняемого груза");
                if(vehicle.EngineOn&&!Operational(state,vehicle,Model(settings,vehicle.ModelId)))Fail("ENGINE","Двигатель работает без обязательного узла/топлива");
            }
            var jobs=new HashSet<Guid>();var workers=new HashSet<Guid>();var workedVehicles=new HashSet<Guid>();
            foreach(var work in state.Work)
            {
                if(work==null||work.Id==Guid.Empty||!jobs.Add(work.Id)||work.ActorId==Guid.Empty||!workers.Add(work.ActorId)||work.BodyId==Guid.Empty||work.RuntimeEpoch!=state.RuntimeEpoch||!workedVehicles.Add(work.VehicleId)||
                    !state.Vehicles.Any(x=>x.Id==work.VehicleId)||work.ToolId==Guid.Empty||!Enum.IsDefined(typeof(S4VehicleWorkKind),work.Kind)||!Enum.IsDefined(typeof(S4VehiclePayment),work.Payment)||work.StartedSimulationMilliseconds<0||work.DurationMilliseconds<=0||work.LockRevision<0||work.SlotId==null||work.StationId==null||work.RestoreSlots==null||work.RestoreSlots.Count>32||work.RestoreSlots.Any(x=>!ContentId(x))||work.RestoreSlots.Distinct(StringComparer.Ordinal).Count()!=work.RestoreSlots.Count)Fail("WORK_STATE","Повреждена работа");
            }
            var operations=new HashSet<Guid>();foreach(var receipt in state.Receipts)
                if(receipt==null||receipt.OperationId==Guid.Empty||!operations.Add(receipt.OperationId)||!state.Vehicles.Any(x=>x.Id==receipt.VehicleId)||receipt.Fingerprint==null||receipt.Fingerprint.Length!=64||receipt.Fingerprint.Any(c=>!(c>='0'&&c<='9')&&!(c>='a'&&c<='f'))||receipt.Charged<0||receipt.Message==null||receipt.Message.Length>1000)Fail("RECEIPT","Повреждена квитанция транспорта");
        }
        static void ValidateCargo(S4Vehicle vehicle,HashSet<Guid> ids)
        {
            if(vehicle.Cargo.Any(x=>x==null||x.Id==Guid.Empty||!ids.Add(x.Id)))Fail("UID","Повтор UID груза");
            var items=vehicle.Cargo.Select(x=>x.ToItem()).ToList();var visited=new HashSet<Guid>();
            foreach(var root in items.Where(x=>x.ParentId==Guid.Empty))
            {
                if(root.Slot!=S1ItemSlot.Storage)Fail("CARGO_SLOT","Корень груза должен находиться в хранении");
                var tree=S2Corpse.Tree(items,root.Id);var scratch=new ExpeditionState();scratch.ReplaceInventory(tree);scratch.ValidateLooseItems();
                foreach(var item in tree)if(!visited.Add(item.Id))Fail("CARGO_TREE","Деревья груза пересекаются");
            }
            if(visited.Count!=items.Count)Fail("CARGO_TREE","Потерян корень/цикл графа груза");_=ItemsGrams(items);
        }
        // Перед commit root ОБЯЗАТЕЛЬНО передаёт UID остальных durable контейнеров мира:
        // storage/auction/corpses/crafting/территориальные награды и предметы незагруженных персонажей.
        // null допустим только как локальная ранняя проверка, не как доказательство global custody.
        public static void ValidateCustody(S4VehicleState state,IDictionary<Guid,ExpeditionState> characters,IEnumerable<Guid> externalItemIds)
        {
            var ids=new HashSet<Guid>();
            foreach(var id in state.RetiredPartIds)Unique(ids,id);
            foreach(var vehicle in state.Vehicles){Unique(ids,vehicle.Id);foreach(var item in vehicle.Cargo)Unique(ids,item.Id);}
            foreach(var part in state.Parts)Unique(ids,part.Id);
            foreach(var pair in characters)
            {
                if(pair.Value==null||pair.Value.CharacterId!=pair.Key)Fail("CHARACTER","Неправильный namespace персонажа");
                if(state.Parts.Any(x=>x.Location==S4VehiclePartLocation.Character&&x.HolderId==pair.Key&&x.HolderBodyId!=pair.Value.BodyId))Fail("PART_CUSTODY","Узел остался у прежнего тела; death transfer не выполнен");
                foreach(var item in pair.Value.Items)Unique(ids,item.Id);
            }
            if(externalItemIds!=null)foreach(var id in externalItemIds)Unique(ids,id);
        }
        static void Unique(HashSet<Guid> ids,Guid id){if(id==Guid.Empty||!ids.Add(id))Fail("GLOBAL_UID","Повтор UID в мировом владении");}
        static bool ContentId(string id)=>!string.IsNullOrWhiteSpace(id)&&id.Length<=100;
        static bool PositiveRange(float value,float maximum)=>Finite(value)&&value>0&&value<=maximum;
    }
}
