using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.S1
{
    // Методы изменяют только переданные копии общего мира/персонажей/общества.
    // Любое исключение требует отбросить ВСЕ копии. Публикация и геометрия — только после durable commit.
    public static partial class S4VehicleRules
    {
        public static S4VehicleState Create(Guid serverId,Guid runtimeEpoch)
        {
            if(serverId==Guid.Empty||runtimeEpoch==Guid.Empty)Fail("WORLD","Не задан мир/запуск");
            return new S4VehicleState{ServerId=serverId,RuntimeEpoch=runtimeEpoch};
        }
        public static string Fingerprint(S4VehicleCommand command)
        {
            CheckCommand(command);
            using(var stream=new MemoryStream())
            {
                using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
                {
                    writer.Write("S4_VEHICLE_INTENT_1");writer.Write((int)command.Action);
                    foreach(var id in new[]{command.VehicleId,command.ItemId,command.PartId,command.WorkId,command.SubjectId})writer.Write(id.ToByteArray());
                    writer.Write(command.SlotId);writer.Write(command.StationId);writer.Write(command.SeatIndex);writer.Write(command.Millilitres);writer.Write((int)command.Rights);writer.Write((int)command.Payment);
                    writer.Write(command.RestoreSlots.Count);foreach(var slot in command.RestoreSlots)writer.Write(slot);writer.Flush();
                }
                using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream.ToArray())).Replace("-","").ToLowerInvariant();
            }
        }
        public static S4VehicleReceipt ApplyIntent(S4VehicleState state,S3SocietyState society,
            IDictionary<Guid,ExpeditionState> characters,Guid operation,S4VehicleCommand command,
            S4VehicleContext context,S4VehicleSettings settings,S3SocietySettings societySettings)
        {
            Validate(state,settings);CheckContext(state,context);CheckCommand(command);
            if(operation==Guid.Empty||characters==null||society==null||society.ServerId!=state.ServerId||societySettings==null||societySettings.ServerId!=state.ServerId)
                Fail("CONTEXT","Не загружен единый мировой агрегат");
            string fingerprint=Fingerprint(command);
            var previous=state.Receipts.SingleOrDefault(x=>x.OperationId==operation);
            if(previous!=null)
            {
                if(previous.ActorId!=context.ActorId||previous.Fingerprint!=fingerprint)Fail("REPLAY","OperationId принадлежит другому намерению");
                return CopyReceipt(previous);
            }
            // Сначала учитывается предыдущее время, затем создаются новые таймеры/остовы.
            AdvanceSimulation(state,context.RuntimeEpoch,context.SimulationMilliseconds,settings);
            var actor=Character(characters,context.ActorId);
            if(actor.BodyId!=context.BodyId||!context.Conscious||actor.Health<=0||actor.Vitals.Life!=S2LifeState.Conscious)Fail("LIFE","Требуется текущее сознательное тело");
            var vehicle=Vehicle(state,command.VehicleId);
            var result=new S4VehicleReceipt{OperationId=operation,ActorId=context.ActorId,VehicleId=vehicle.Id,Fingerprint=fingerprint};
            switch(command.Action)
            {
                case S4VehicleAction.Enter:Enter(state,society,actor,vehicle,command,context,settings);break;
                case S4VehicleAction.Exit:Exit(actor,vehicle,context,settings);break;
                case S4VehicleAction.StartEngine:
                    RequireDriver(vehicle,context);RequireUse(vehicle,society,context.ActorId,S4VehicleRight.Drive);RequireWorld(vehicle);Observe(vehicle,context);RequireOperational(state,vehicle,settings);
                    if(Model(settings,vehicle.ModelId).Category==S4VehicleCategory.Bicycle)Fail("ENGINE","У велосипеда нет двигателя");vehicle.EngineOn=true;break;
                case S4VehicleAction.StopEngine:RequireDriver(vehicle,context);RequireWorld(vehicle);Observe(vehicle,context);vehicle.EngineOn=false;break;
                case S4VehicleAction.Lock:case S4VehicleAction.Unlock:
                    RequireRight(vehicle,society,context.ActorId,S4VehicleRight.ManageAccess);NearVehicle(vehicle,context,settings);RequireStopped(vehicle,context);
                    if(vehicle.Wreck||Occupied(vehicle))Fail("OCCUPIED","Замок меняется у свободной исправной машины");
                    vehicle.Lock=command.Action==S4VehicleAction.Lock?S4VehicleLock.Locked:S4VehicleLock.Open;vehicle.LockRevision=checked(vehicle.LockRevision+1);CancelVehicleWork(state,vehicle.Id);break;
                case S4VehicleAction.SetCharacterAccess:case S4VehicleAction.SetRankAccess:SetAccess(vehicle,society,command,context.ActorId);break;
                case S4VehicleAction.LoadCargo:case S4VehicleAction.TakeCargo:
                    CargoAccess(vehicle,society,context,settings);TransferCargo(state,characters,actor,vehicle,command.ItemId,command.Action==S4VehicleAction.LoadCargo,context,settings);break;
                case S4VehicleAction.LoadPart:case S4VehicleAction.TakePart:
                    CargoAccess(vehicle,society,context,settings);TransferPart(state,actor,vehicle,command.PartId,command.Action==S4VehicleAction.LoadPart,settings);break;
                case S4VehicleAction.TransferFluid:Fill(state,society,actor,vehicle,command,context,settings);break;
                case S4VehicleAction.BeginHack:case S4VehicleAction.BeginRepair:case S4VehicleAction.BeginReplace:
                case S4VehicleAction.BeginRemove:case S4VehicleAction.BeginRestore:
                    BeginWork(state,society,actor,vehicle,operation,command,context,settings,result);break;
                case S4VehicleAction.CompleteWork:CompleteWork(state,society,actor,vehicle,command,context,settings,result);break;
                case S4VehicleAction.CancelWork:
                    var work=state.Work.SingleOrDefault(x=>x.Id==command.WorkId&&x.ActorId==context.ActorId&&x.VehicleId==vehicle.Id);
                    if(work==null)Fail("WORK","Работа не найдена");state.Work.Remove(work);result.WorkId=work.Id;break;
                case S4VehicleAction.Store:Store(state,society,actor,vehicle,command,context,settings,societySettings,operation,result);break;
                case S4VehicleAction.Issue:Issue(state,society,actor,vehicle,command,context,settings,societySettings,operation,result);break;
                case S4VehicleAction.Evacuate:Evacuate(state,society,actor,vehicle,command,context,settings,societySettings,operation,result);break;
                default:Fail("ACTION","Неизвестное намерение");break;
            }
            if(result.RepairCompleted)S3SocietyRules.AwardExperience(society,actor.CharacterId,5,operation,context.UnixSeconds,societySettings);
            actor.Validate();Validate(state,settings);ValidateCustody(state,characters,null);
            result.Message=string.IsNullOrEmpty(result.Message)?"Изменение транспорта сохранено":result.Message;
            state.Receipts.Add(CopyReceipt(result));return result;
        }
        public static S4VehicleRight Rights(S4Vehicle vehicle,S3SocietyState society,Guid actor)
        {
            if(actor==Guid.Empty)return S4VehicleRight.None;
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Character&&vehicle.OwnerId==actor)return S4VehicleRight.All;
            S4VehicleRight result=S4VehicleRight.None;
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Group)
            {
                var group=society.Groups.SingleOrDefault(x=>x.Id==vehicle.OwnerId&&!x.Dissolved);
                var member=group?.Members.SingleOrDefault(x=>x.CharacterId==actor);
                if(member!=null)
                {
                    if(group.LeaderId==actor)return S4VehicleRight.All;
                    foreach(var grant in vehicle.Access.Where(x=>x.Rank&&x.SubjectId==member.RankId))result|=grant.Rights;
                }
            }
            foreach(var grant in vehicle.Access.Where(x=>!x.Rank&&x.SubjectId==actor))result|=grant.Rights;
            return result;
        }
        static void RequireRight(S4Vehicle vehicle,S3SocietyState society,Guid actor,S4VehicleRight right)
        {if((Rights(vehicle,society,actor)&right)!=right)Fail("ACCESS","Нет текущего электронного права");}
        static void RequireUse(S4Vehicle vehicle,S3SocietyState society,Guid actor,S4VehicleRight right)
        {
            if((Rights(vehicle,society,actor)&right)==right)return;
            if(vehicle.Wreck||vehicle.Lock!=S4VehicleLock.Locked)return;
            Fail("LOCK","Машина заперта");
        }
        static void SetAccess(S4Vehicle vehicle,S3SocietyState society,S4VehicleCommand command,Guid actor)
        {
            RequireRight(vehicle,society,actor,S4VehicleRight.ManageAccess);
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Common||command.SubjectId==Guid.Empty)Fail("ACCESS","Не указан владелец/адресат");
            if((command.Rights&~Rights(vehicle,society,actor))!=0)Fail("ACCESS","Нельзя выдать отсутствующее право");
            bool rank=command.Action==S4VehicleAction.SetRankAccess;
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Group&&!rank)Fail("RANK","Для группового транспорта доступ выдаётся текущим рангам");
            if(rank)
            {
                var group=society.Groups.SingleOrDefault(x=>x.Id==vehicle.OwnerId&&!x.Dissolved);
                if(vehicle.OwnerKind!=S4VehicleOwnerKind.Group||group==null||!group.Ranks.Any(x=>x.Id==command.SubjectId)||!S3SocietyRules.HasPermission(group,actor,S3SocietyPermission.Ranks))
                    Fail("RANK","Нужны существующий ранг владельца и право управления рангами");
            }
            vehicle.Access.RemoveAll(x=>x.Rank==rank&&x.SubjectId==command.SubjectId);
            if(command.Rights!=S4VehicleRight.None)vehicle.Access.Add(new S4VehicleGrant{SubjectId=command.SubjectId,Rank=rank,Rights=command.Rights});
        }
        static void Enter(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings)
        {
            NearVehicle(vehicle,context,settings);if(vehicle.Wreck||Math.Abs(context.Vehicle.SpeedMetersPerSecond)>settings.EnterSpeed)Fail("MOVING","Посадка недоступна");
            if(state.Vehicles.Any(x=>x.Seats.Any(s=>s.CharacterId==actor.CharacterId)))Fail("SEAT","Персонаж уже занимает место");
            var seat=vehicle.Seats.SingleOrDefault(x=>x.Index==command.SeatIndex);if(seat==null||seat.CharacterId!=Guid.Empty)Fail("SEAT","Нет свободного места");
            RequireUse(vehicle,society,context.ActorId,seat.Index==0?S4VehicleRight.Drive:S4VehicleRight.Passenger);
            if(state.Work.Any(x=>x.ActorId==actor.CharacterId))Fail("WORK","Сначала прекратите работу");seat.CharacterId=actor.CharacterId;seat.BodyId=actor.BodyId;
        }
        static void Exit(ExpeditionState actor,S4Vehicle vehicle,S4VehicleContext context,S4VehicleSettings settings)
        {
            RequireWorld(vehicle);Observe(vehicle,context);var seat=vehicle.Seats.SingleOrDefault(x=>x.CharacterId==actor.CharacterId&&x.BodyId==actor.BodyId);
            if(seat==null||!context.ExitSpaceApproved||context.ExitPose==null||Math.Abs(context.Vehicle.SpeedMetersPerSecond)>settings.EnterSpeed)Fail("EXIT","Сервер не подтвердил безопасный выход");
            Point(context.ExitPose);if(Distance(context.ExitPose,context.Vehicle.Pose)>settings.InteractionMeters*settings.InteractionMeters*4)Fail("EXIT","Точка выхода слишком далеко");
            actor.X=context.ExitPose.X;actor.Y=context.ExitPose.Y;actor.Z=context.ExitPose.Z;seat.CharacterId=seat.BodyId=Guid.Empty;if(seat.Index==0)vehicle.EngineOn=false;
        }
        static void RequireDriver(S4Vehicle vehicle,S4VehicleContext context)
        {if(!vehicle.Seats.Any(x=>x.Index==0&&x.CharacterId==context.ActorId&&x.BodyId==context.BodyId))Fail("DRIVER","Нужно занять водительское место");}
        public static bool CanDrive(S4VehicleState state,S3SocietyState society,Guid vehicleId,Guid actor,Guid bodyId,S4VehicleSettings settings)
        {
            var vehicle=Vehicle(state,vehicleId);if(vehicle.Location!=S4VehicleLocation.World||vehicle.Wreck||!vehicle.Seats.Any(x=>x.Index==0&&x.CharacterId==actor&&x.BodyId==bodyId))return false;
            var model=Model(settings,vehicle.ModelId);
            return (vehicle.Lock!=S4VehicleLock.Locked||(Rights(vehicle,society,actor)&S4VehicleRight.Drive)!=0)&&
                (model.Category==S4VehicleCategory.Bicycle||vehicle.EngineOn)&&Operational(state,vehicle,model);
        }
        static bool Operational(S4VehicleState state,S4Vehicle vehicle,S4VehicleModel model)
        {
            if(vehicle.Wreck)return false;
            foreach(var slot in model.Slots)
            {
                var part=Installed(state,vehicle.Id,slot.Id);
                if(part==null||part.Health<=0||(slot.Kind==S4VehiclePartKind.Fuel||slot.Kind==S4VehiclePartKind.Fluid)&&part.FillMl==0)return false;
            }
            return true;
        }
        static void RequireOperational(S4VehicleState state,S4Vehicle vehicle,S4VehicleSettings settings)
        {if(!Operational(state,vehicle,Model(settings,vehicle.ModelId)))Fail("NODES","Отсутствует/разрушен обязательный узел или расходник");}
        static void CargoAccess(S4Vehicle vehicle,S3SocietyState society,S4VehicleContext context,S4VehicleSettings settings)
        {
            RequireUse(vehicle,society,context.ActorId,S4VehicleRight.Cargo);
            if(vehicle.Location==S4VehicleLocation.Workshop)
            {RequireRight(vehicle,society,context.ActorId,S4VehicleRight.Cargo);NearStation(context,Station(settings,vehicle.StationId,true),settings.GarageMeters);}
            else{NearVehicle(vehicle,context,settings);RequireStopped(vehicle,context);}
        }
        public static int CargoGrams(S4VehicleState state,S4Vehicle vehicle)
        {return checked(ItemsGrams(vehicle.Cargo.Select(x=>x.ToItem()))+state.Parts.Where(x=>x.Location==S4VehiclePartLocation.Cargo&&x.HolderId==vehicle.Id).Sum(x=>x.WeightGrams));}
        public static int AdditionalCarriedGrams(S4VehicleState state,Guid actor)
        {return state.Parts.Where(x=>x.Location==S4VehiclePartLocation.Character&&x.HolderId==actor).Sum(x=>x.WeightGrams);}
        static void CarryAllowed(S4VehicleState state,ExpeditionState actor)
        {if((long)actor.WeightGrams+AdditionalCarriedGrams(state,actor.CharacterId)>actor.CarryLimitGrams)Fail("WEIGHT","Превышен переносимый вес");}
        static int ItemsGrams(IEnumerable<S1InventoryItem> items)
        {return items.Sum(x=>checked(x.Template==S1ItemTemplate.Water?100*x.Quantity+x.WaterMl:S1InventoryCatalog.UnitGrams(x.Template)*x.Quantity));}
        static void TransferCargo(S4VehicleState state,IDictionary<Guid,ExpeditionState> characters,ExpeditionState actor,S4Vehicle vehicle,Guid itemId,bool load,S4VehicleContext context,S4VehicleSettings settings)
        {
            List<S1InventoryItem> tree;
            if(load)
            {
                tree=S2Corpse.Tree(actor.Items,itemId);var ids=new HashSet<Guid>(tree.Select(x=>x.Id));
                if(state.Vehicles.Any(x=>x.Cargo.Any(i=>ids.Contains(i.Id)))||state.Parts.Any(x=>ids.Contains(x.Id)))Fail("UID","Предмет уже находится в транспорте");
                if(tree.Any(x=>Reserved(actor,x.Id,context)))Fail("RESOURCES","Предмет закреплён за другим действием");
                if(CargoCount(state,vehicle)>settings.MaximumCargoItems-tree.Count||(long)CargoGrams(state,vehicle)+ItemsGrams(tree)>Model(settings,vehicle.ModelId).CargoGrams)Fail("CAPACITY","Не хватает места в грузе");
                actor.RemoveTree(ids);foreach(var item in tree){var stored=S3StorageItem.From(item);if(stored.Id==itemId){stored.ParentId=Guid.Empty;stored.Slot=S1ItemSlot.Storage;}vehicle.Cargo.Add(stored);}
            }
            else
            {
                tree=S2Corpse.Tree(vehicle.Cargo.Select(x=>x.ToItem()).ToList(),itemId);var ids=new HashSet<Guid>(tree.Select(x=>x.Id));
                if(characters.Values.Any(x=>x.Items.Any(i=>ids.Contains(i.Id))))Fail("UID","Предмет уже находится у персонажа");
                actor.ReceiveTree(tree,itemId);CarryAllowed(state,actor);vehicle.Cargo.RemoveAll(x=>ids.Contains(x.Id));
            }
            vehicle.EmptyWreckAgeMilliseconds=0;
        }
        static void TransferPart(S4VehicleState state,ExpeditionState actor,S4Vehicle vehicle,Guid partId,bool load,S4VehicleSettings settings)
        {
            var part=Part(state,partId);
            if(load)
            {
                if(part.Location!=S4VehiclePartLocation.Character||part.HolderId!=actor.CharacterId||part.HolderBodyId!=actor.BodyId)Fail("PART","Деталь не у текущего тела персонажа");
                if(CargoCount(state,vehicle)>=settings.MaximumCargoItems||(long)CargoGrams(state,vehicle)+part.WeightGrams>Model(settings,vehicle.ModelId).CargoGrams)Fail("CAPACITY","Не хватает места для детали");
                part.Location=S4VehiclePartLocation.Cargo;part.HolderId=vehicle.Id;part.HolderBodyId=Guid.Empty;
            }
            else
            {
                if(part.Location!=S4VehiclePartLocation.Cargo||part.HolderId!=vehicle.Id)Fail("PART","Деталь не в грузе");
                part.Location=S4VehiclePartLocation.Character;part.HolderId=actor.CharacterId;part.HolderBodyId=actor.BodyId;CarryAllowed(state,actor);
            }
            vehicle.EmptyWreckAgeMilliseconds=0;
        }
        static void Fill(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings)
        {
            ServiceAccess(vehicle,society,context,settings);var target=Installed(state,vehicle.Id,command.SlotId);var source=Part(state,command.PartId);
            if(target==null||(target.Kind!=S4VehiclePartKind.Fuel&&target.Kind!=S4VehiclePartKind.Fluid)||source.Kind!=target.Kind||source.FluidFamily!=target.FluidFamily||source.Id==target.Id||target.Health<=0||source.Health<=0||
                !AvailablePart(source,actor.CharacterId,actor.BodyId,vehicle.Id)||command.Millilitres<=0||source.FillMl<command.Millilitres||target.CapacityMl-target.FillMl<command.Millilitres)
                Fail("FLUID","Нет совместимого расходника или места");
            target.FillMl=checked(target.FillMl+command.Millilitres);source.FillMl-=command.Millilitres;
        }
        static bool AvailablePart(S4VehiclePart part,Guid actor,Guid body,Guid vehicle)
        {return part.Location==S4VehiclePartLocation.Character&&part.HolderId==actor&&part.HolderBodyId==body||part.Location==S4VehiclePartLocation.Cargo&&part.HolderId==vehicle;}

        static void CheckCommand(S4VehicleCommand command)
        {
            if(command==null||!Enum.IsDefined(typeof(S4VehicleAction),command.Action)||!Enum.IsDefined(typeof(S4VehiclePayment),command.Payment)||command.VehicleId==Guid.Empty||command.SlotId==null||command.SlotId.Length>100||command.StationId==null||command.StationId.Length>100||command.RestoreSlots==null||command.RestoreSlots.Count>32||command.RestoreSlots.Any(x=>string.IsNullOrWhiteSpace(x)||x.Length>100)||command.RestoreSlots.Distinct(StringComparer.Ordinal).Count()!=command.RestoreSlots.Count||(command.Rights&~S4VehicleRight.All)!=0)Fail("COMMAND","Некорректное намерение");
        }
        static void CheckContext(S4VehicleState state,S4VehicleContext context)
        {
            if(context==null||context.ServerId!=state.ServerId||context.ActorId==Guid.Empty||context.BodyId==Guid.Empty||context.RuntimeEpoch!=state.RuntimeEpoch||context.UnixSeconds<=0||context.UnixSeconds>253402293719||context.SimulationMilliseconds<state.LastSimulationMilliseconds||context.LastCombatUnixSeconds<0||context.LastCombatUnixSeconds>context.UnixSeconds||context.ReservedItemIds==null)Fail("CONTEXT","Устаревший доверенный контекст");
            Point(context.ActorPose);
        }
        static void Observe(S4Vehicle vehicle,S4VehicleContext context)
        {
            var observation=context.Vehicle;
            if(observation==null||observation.ServerId!=context.ServerId||observation.VehicleId!=vehicle.Id||observation.RuntimeEpoch!=context.RuntimeEpoch||observation.SimulationMilliseconds!=context.SimulationMilliseconds||!Finite(observation.SpeedMetersPerSecond)||observation.SpeedMetersPerSecond<0||observation.LastCombatUnixSeconds<0||observation.LastCombatUnixSeconds>context.UnixSeconds)Fail("OBSERVATION","Нет свежего снимка серверной симуляции");
            if(observation.SimulationMilliseconds<vehicle.LastPoseSimulationMilliseconds)Fail("OBSERVATION","Позиция машины старше уже принятой");
            Point(observation.Pose);vehicle.Pose=observation.Pose.Copy();vehicle.LastPoseSimulationMilliseconds=observation.SimulationMilliseconds;
        }
        static void RequireWorld(S4Vehicle vehicle)
        {if(vehicle.Location!=S4VehicleLocation.World)Fail("LOCATION","Машина отсутствует в мире");}
        static void NearVehicle(S4Vehicle vehicle,S4VehicleContext context,S4VehicleSettings settings)
        {RequireWorld(vehicle);Observe(vehicle,context);if(Distance(context.ActorPose,vehicle.Pose)>settings.InteractionMeters*settings.InteractionMeters)Fail("DISTANCE","Нужно находиться у машины");}
        static void RequireStopped(S4Vehicle vehicle,S4VehicleContext context)
        {Observe(vehicle,context);if(context.Vehicle.SpeedMetersPerSecond!=0||vehicle.EngineOn)Fail("STOP","Нужны скорость 0 и выключенный двигатель");}
        static void NearStation(S4VehicleContext context,S4VehicleStation station,float meters)
        {if(Distance(context.ActorPose,station.Position)>meters*meters)Fail("DISTANCE","Нужно находиться у физической точки");}
        static S4VehicleStation Station(S4VehicleSettings settings,string id,bool workshop)
        {var station=settings.Stations.SingleOrDefault(x=>x.Id==id&&(workshop?x.Workshop:x.Garage));if(station==null)Fail("STATION","Не найдена действующая точка");return station;}
        static bool Occupied(S4Vehicle vehicle)=>vehicle.Seats.Any(x=>x.CharacterId!=Guid.Empty);
        static S4Vehicle Vehicle(S4VehicleState state,Guid id)
        {var vehicle=state.Vehicles.SingleOrDefault(x=>x.Id==id);if(vehicle==null)Fail("VEHICLE","Транспорт не найден");return vehicle;}
        static S4VehiclePart Part(S4VehicleState state,Guid id)
        {var part=state.Parts.SingleOrDefault(x=>x.Id==id);if(part==null)Fail("PART","Деталь не найдена");return part;}
        static S4VehiclePart Installed(S4VehicleState state,Guid vehicle,string slot)
        {return state.Parts.SingleOrDefault(x=>x.Location==S4VehiclePartLocation.Installed&&x.HolderId==vehicle&&x.SlotId==slot);}
        static S4VehicleModel Model(S4VehicleSettings settings,string id)
        {var model=settings.Models.SingleOrDefault(x=>x.Id==id);if(model==null)Fail("MODEL","Модель транспорта отключена/неизвестна");return model;}
        static ExpeditionState Character(IDictionary<Guid,ExpeditionState> characters,Guid actor)
        {if(!characters.TryGetValue(actor,out var character)||character==null||character.CharacterId!=actor)Fail("CHARACTER","Не загружен персонаж");return characters[actor];}
        static S4VehicleReceipt CopyReceipt(S4VehicleReceipt r)=>new S4VehicleReceipt{OperationId=r.OperationId,ActorId=r.ActorId,VehicleId=r.VehicleId,WorkId=r.WorkId,Fingerprint=r.Fingerprint,Message=r.Message,Charged=r.Charged,Success=r.Success,RepairCompleted=r.RepairCompleted};
        static int CargoCount(S4VehicleState state,S4Vehicle vehicle)=>checked(vehicle.Cargo.Count+state.Parts.Count(x=>x.Location==S4VehiclePartLocation.Cargo&&x.HolderId==vehicle.Id));
        static double Distance(S4VehiclePose a,S4VehiclePose b)
        {double x=(double)a.X-b.X,y=(double)a.Y-b.Y,z=(double)a.Z-b.Z;return x*x+y*y+z*z;}
        // Только преобразование настоящего server physics snapshot. Это не endpoint клиентской pose.
        public static S4VehiclePose PoseFromPhysics(float x,float y,float z,float yaw,float pitch=0,float roll=0)
        {
            if(!Finite(yaw)||!Finite(pitch)||!Finite(roll))Fail("POSE","Нечисловая ориентация");
            float heading=yaw%360;if(heading<0)heading+=360;if(heading>=360)heading=0;
            var pose=new S4VehiclePose{X=x,Y=y,Z=z,Yaw=heading,Pitch=SignedDegrees(pitch),Roll=SignedDegrees(roll)};Point(pose);return pose;
        }
        static float SignedDegrees(float degrees)
        {float angle=degrees%360;if(angle>=180)angle-=360;if(angle< -180)angle+=360;return angle;}
        static void Point(S4VehiclePose pose)
        {if(pose==null)Fail("POSE","Не задана серверная позиция");ExpeditionState.Point(pose.X,pose.Y,pose.Z);if(!Finite(pose.Yaw)||!Finite(pose.Pitch)||!Finite(pose.Roll)||pose.Yaw<0||pose.Yaw>=360||pose.Pitch< -180||pose.Pitch>=180||pose.Roll< -180||pose.Roll>=180)Fail("POSE","Нужны нормализованные углы в градусах");}
        static bool Finite(float number)=>!float.IsNaN(number)&&!float.IsInfinity(number);
        static void Fail(string code,string message)=>throw new InvalidOperationException("S4_VEHICLE_"+code+": "+message);
    }
}
