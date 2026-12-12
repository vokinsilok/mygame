using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DevGame.S1
{
    public static partial class S4VehicleRules
    {
        static void Store(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings,S3SocietySettings societySettings,Guid operation,S4VehicleReceipt result)
        {
            RequireOwnedGarage(vehicle,society,actor.CharacterId);RequireWorld(vehicle);Observe(vehicle,context);RequireStopped(vehicle,context);
            var station=Station(settings,command.StationId,false);NearStation(context,station,settings.GarageMeters);StationSupports(station,vehicle,settings);
            if(Distance(vehicle.Pose,station.Position)>settings.GarageMeters*settings.GarageMeters)Fail("DISTANCE","Машина вне радиуса гаража");
            if(vehicle.Wreck||Occupied(vehicle))Fail("GARAGE","В гараж сдаётся свободный исправный транспорт");
            if(InCombat(context.UnixSeconds,context.LastCombatUnixSeconds,settings)||InCombat(context.UnixSeconds,context.Vehicle.LastCombatUnixSeconds,settings)||InCombat(context.UnixSeconds,vehicle.LastCombatUnixSeconds,settings))Fail("COMBAT","Гаражная сдача запрещена в боевой период");
            int limit=vehicle.OwnerKind==S4VehicleOwnerKind.Character?settings.PersonalGarageLimit:settings.GroupGarageLimit;
            if(state.Vehicles.Count(x=>x.Id!=vehicle.Id&&x.OwnerKind==vehicle.OwnerKind&&x.OwnerId==vehicle.OwnerId&&x.Location==S4VehicleLocation.Garage)>=limit)Fail("GARAGE_LIMIT","Лимит гаража владельца");
            if(CargoGrams(state,vehicle)>Model(settings,vehicle.ModelId).CargoGrams)Fail("CARGO","Груз не соответствует паспорту");
            Pay(state,society,actor,vehicle,settings.StorePrice,operation,context.UnixSeconds,"vehicle-store",societySettings,result);
            vehicle.Location=S4VehicleLocation.Garage;vehicle.StationId=station.Id;vehicle.IssueReservationId=Guid.Empty;CancelVehicleWork(state,vehicle.Id);
            result.Message="Тот же UID транспорта вместе с грузом и узлами сохранён в гараже";
        }
        static void Issue(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings,S3SocietySettings societySettings,Guid operation,S4VehicleReceipt result)
        {
            RequireOwnedGarage(vehicle,society,actor.CharacterId);
            if(vehicle.Location!=S4VehicleLocation.Garage&&vehicle.Location!=S4VehicleLocation.Workshop||vehicle.Wreck||vehicle.EvacuationRemainingMilliseconds!=0||Occupied(vehicle))Fail("ISSUE","Выдача пока недоступна");
            if(command.StationId!=vehicle.StationId)Fail("STATION","Нужно забрать транспорт из точки хранения");
            var station=Station(settings,vehicle.StationId,vehicle.Location==S4VehicleLocation.Workshop);NearStation(context,station,settings.GarageMeters);StationSupports(station,vehicle,settings);
            var reservation=context.Reservation;
            if(reservation==null||reservation.ServerId!=state.ServerId||reservation.Id!=operation||reservation.VehicleId!=vehicle.Id||reservation.RuntimeEpoch!=context.RuntimeEpoch||reservation.StationId!=station.Id||reservation.SimulationMilliseconds!=context.SimulationMilliseconds||!reservation.GeometryClear||!reservation.EnvironmentAllowed||!reservation.NlrAllowed)
                Fail("RESERVATION","Не подтверждено свободное место под этот UID/OperationId");
            Point(reservation.Pose);if(Distance(reservation.Pose,station.Position)>settings.GarageMeters*settings.GarageMeters)Fail("RESERVATION","Место выдачи вне гаражной точки");
            if(state.Vehicles.Any(x=>x.Id!=vehicle.Id&&x.Location==S4VehicleLocation.World&&x.IssueReservationId==reservation.Id))Fail("RESERVATION","Место уже занято другой машиной");
            Pay(state,society,actor,vehicle,settings.IssuePrice,operation,context.UnixSeconds,"vehicle-issue",societySettings,result);
            vehicle.Location=S4VehicleLocation.World;vehicle.StationId="";vehicle.Pose=reservation.Pose.Copy();vehicle.LastPoseSimulationMilliseconds=context.SimulationMilliseconds;vehicle.IssueReservationId=reservation.Id;vehicle.EngineOn=false;CancelVehicleWork(state,vehicle.Id);
            result.Message="Транспорт с исходным UID выдан на зарезервированное место";
        }
        static void Evacuate(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,S4VehicleCommand command,S4VehicleContext context,S4VehicleSettings settings,S3SocietySettings societySettings,Guid operation,S4VehicleReceipt result)
        {
            RequireOwnedGarage(vehicle,society,actor.CharacterId);
            if(!vehicle.Wreck||vehicle.Location!=S4VehicleLocation.World&&vehicle.Location!=S4VehicleLocation.ClearedWreck||Occupied(vehicle))Fail("WRECK","Нужен собственный сохраняемый остов");
            var station=Station(settings,command.StationId,true);StationSupports(station,vehicle,settings);
            if(vehicle.Location==S4VehicleLocation.World){NearVehicle(vehicle,context,settings);RequireStopped(vehicle,context);}
            else NearStation(context,station,settings.GarageMeters);
            Pay(state,society,actor,vehicle,settings.EvacuationPrice,operation,context.UnixSeconds,"vehicle-evacuate",societySettings,result);
            vehicle.Location=S4VehicleLocation.Evacuating;vehicle.StationId=station.Id;vehicle.EngineOn=false;vehicle.EvacuationRemainingMilliseconds=settings.EvacuationMilliseconds;vehicle.IssueReservationId=Guid.Empty;CancelVehicleWork(state,vehicle.Id);
            result.Message="Существующий остов и остаток груза отправлены в мастерскую";
        }
        static void RequireOwnedGarage(S4Vehicle vehicle,S3SocietyState society,Guid actor)
        {if(vehicle.OwnerKind==S4VehicleOwnerKind.Common)Fail("OWNER","У общего транспорта нет гаража владельца");RequireRight(vehicle,society,actor,S4VehicleRight.Garage);}
        static bool InCombat(long now,long last,S4VehicleSettings settings)=>last>0&&now-last<settings.CombatSeconds;
        static void StationSupports(S4VehicleStation station,S4Vehicle vehicle,S4VehicleSettings settings)
        {if(!station.Categories.Contains(Model(settings,vehicle.ModelId).Category))Fail("STATION","Точка не обслуживает эту категорию транспорта");}
        static void Pay(S4VehicleState state,S3SocietyState society,ExpeditionState actor,S4Vehicle vehicle,int amount,Guid operation,long now,string reason,S3SocietySettings societySettings,S4VehicleReceipt result)
        {
            if(amount==0)return;
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Group)S3SocietyRules.SpendTreasury(society,vehicle.OwnerId,actor.CharacterId,amount,operation,now,reason,societySettings);
            else{if(actor.Money<amount)Fail("FUNDS","Недостаточно денег");actor.Money-=amount;}
            result.Charged=checked(result.Charged+amount);
        }

        // Только authoritative server: регистрация реального authored/content asset в клоне той же
        // мировой операции создания/покупки. Сам метод ничего не продаёт и не выдаёт клиенту права создания.
        public static void RegisterWorldVehicle(S4VehicleState state,S4Vehicle vehicle,IEnumerable<S4VehiclePart> parts,S4VehicleSettings settings)
        {
            Validate(state,settings);if(vehicle==null||vehicle.Id==Guid.Empty||state.Vehicles.Any(x=>x.Id==vehicle.Id)||parts==null)Fail("REGISTER","UID уже зарегистрирован или отсутствует snapshot");
            if(vehicle.Location!=S4VehicleLocation.World||vehicle.Wreck||vehicle.EngineOn||vehicle.Seats==null||vehicle.Seats.Count!=0||vehicle.Cargo==null||vehicle.Cargo.Count!=0||vehicle.Access==null||vehicle.Access.Count!=0)Fail("REGISTER","Нужен новый остановленный мировой asset без груза/занятых мест");
            var model=Model(settings,vehicle.ModelId);for(int i=0;i<model.Seats;i++)vehicle.Seats.Add(new S4VehicleSeat{Index=i});
            var nodes=parts.ToArray();if(nodes.Length!=model.Slots.Count||nodes.Any(x=>x==null||x.Location!=S4VehiclePartLocation.Installed||x.HolderId!=vehicle.Id||x.Health<=0))Fail("REGISTER","Нужен полный набор пригодных узлов модели");
            state.Vehicles.Add(vehicle);state.Parts.AddRange(nodes);Validate(state,settings);
        }

        // Вызывается сервером при восстановлении durable мира; epoch новый, simulation clock начинается
        // с 0. Эвакуация/возраст остова хранят ОСТАТОК, offline wall time к ним не прибавляется.
        public static void BeginRuntime(S4VehicleState state,Guid runtimeEpoch,S4VehicleSettings settings)
        {
            Validate(state,settings);if(runtimeEpoch==Guid.Empty||runtimeEpoch==state.RuntimeEpoch)Fail("EPOCH","Нужен новый запуск сервера");
            state.RuntimeEpoch=runtimeEpoch;state.LastSimulationMilliseconds=0;state.Work.Clear();
            foreach(var vehicle in state.Vehicles)
            {vehicle.EngineOn=false;vehicle.LastPoseSimulationMilliseconds=0;foreach(var seat in vehicle.Seats)seat.CharacterId=seat.BodyId=Guid.Empty;}
        }
        // Не отдельная физика. Это accounting уже прошедшего времени Unity server simulation.
        // Root вызывает на общем клоне у границы сохранения; никаких HTTP/DB-вызовов на кадр.
        public static void AdvanceSimulation(S4VehicleState state,Guid runtimeEpoch,long simulationMilliseconds,S4VehicleSettings settings)
        {
            Validate(state,settings);if(runtimeEpoch!=state.RuntimeEpoch||simulationMilliseconds<state.LastSimulationMilliseconds)Fail("CLOCK","Часы другого запуска/регрессия");
            long elapsed=simulationMilliseconds-state.LastSimulationMilliseconds;if(elapsed==0)return;
            foreach(var vehicle in state.Vehicles)
            {
                if(vehicle.Location==S4VehicleLocation.Evacuating)
                {vehicle.EvacuationRemainingMilliseconds=Math.Max(0,vehicle.EvacuationRemainingMilliseconds-elapsed);if(vehicle.EvacuationRemainingMilliseconds==0){vehicle.Location=S4VehicleLocation.Workshop;vehicle.Pose=Station(settings,vehicle.StationId,true).Position.Copy();}}
                bool empty=vehicle.Cargo.Count==0&&!state.Parts.Any(x=>x.HolderId==vehicle.Id&&(x.Location==S4VehiclePartLocation.Cargo||x.Location==S4VehiclePartLocation.Installed&&x.Kind!=S4VehiclePartKind.Body&&x.Health>0));
                if(vehicle.Wreck&&vehicle.Location==S4VehicleLocation.World&&empty)
                {
                    vehicle.EmptyWreckAgeMilliseconds+=Math.Min(elapsed,settings.EmptyWreckMilliseconds-vehicle.EmptyWreckAgeMilliseconds);
                    if(vehicle.OwnerKind==S4VehicleOwnerKind.Common&&vehicle.EmptyWreckAgeMilliseconds>=settings.EmptyWreckMilliseconds)
                    {
                        // Запись/UID не переиспользуется; удаляется только мировая геометрия общего пустого остова.
                        vehicle.Location=S4VehicleLocation.ClearedWreck;CancelVehicleWork(state,vehicle.Id);
                    }
                }
                else vehicle.EmptyWreckAgeMilliseconds=0;
            }
            state.LastSimulationMilliseconds=simulationMilliseconds;Validate(state,settings);
        }
        // Снимки из реального Rigidbody/серверной симуляции; не принимаются сетевым dispatcher.
        public static void CapturePhysics(S4VehicleState state,S4VehicleObservation observation)
        {
            if(observation==null||observation.ServerId!=state.ServerId||observation.RuntimeEpoch!=state.RuntimeEpoch||observation.SimulationMilliseconds<state.LastSimulationMilliseconds||!Finite(observation.SpeedMetersPerSecond)||observation.SpeedMetersPerSecond<0||observation.LastCombatUnixSeconds<0||observation.LastCombatUnixSeconds>253402293719)Fail("PHYSICS","Некорректный серверный снимок");
            Point(observation.Pose);var vehicle=Vehicle(state,observation.VehicleId);RequireWorld(vehicle);
            if(observation.SimulationMilliseconds<vehicle.LastPoseSimulationMilliseconds)Fail("PHYSICS","Устаревшая позиция машины");
            vehicle.Pose=observation.Pose.Copy();vehicle.LastPoseSimulationMilliseconds=observation.SimulationMilliseconds;
            vehicle.LastCombatUnixSeconds=Math.Max(vehicle.LastCombatUnixSeconds,observation.LastCombatUnixSeconds);
        }
        // До единого commit снимает настоящие world transforms Seat с Unity main thread.
        // Character/body берутся из заблокированного общего агрегата; позиции не вычисляются здесь.
        public static void CaptureOccupants(S4VehicleState state,Guid vehicleId,IDictionary<Guid,ExpeditionState> characters,IDictionary<Guid,S4VehiclePose> seatWorldPositions)
        {
            var vehicle=Vehicle(state,vehicleId);RequireWorld(vehicle);
            foreach(var seat in vehicle.Seats.Where(x=>x.CharacterId!=Guid.Empty))
            {
                var actor=Character(characters,seat.CharacterId);
                if(actor.BodyId!=seat.BodyId||seatWorldPositions==null||!seatWorldPositions.TryGetValue(seat.CharacterId,out var pose))Fail("SEAT_POSE","Не загружены текущее тело и настоящий Seat transform");
                var position=seatWorldPositions[seat.CharacterId];Point(position);actor.X=position.X;actor.Y=position.Y;actor.Z=position.Z;
            }
        }
        // Только события сервера: disconnect/death/teleport, без возможности удалённого изгнания
        // клиентским Lock. Caller сохраняет безопасную позицию/состояние тела в том же commit.
        public static void ReleaseOccupant(S4VehicleState state,Guid actor,Guid body)
        {
            foreach(var vehicle in state.Vehicles)
                foreach(var seat in vehicle.Seats.Where(x=>x.CharacterId==actor&&x.BodyId==body))
                {seat.CharacterId=seat.BodyId=Guid.Empty;if(seat.Index==0)vehicle.EngineOn=false;}
            InterruptWork(state,actor);
        }
        // UID деталей не копируются в S1InventoryItem. Corpse/loot entity хранит ссылку,
        // авторитетным владельцем физической детали остаётся этот реестр S4.
        public static void DropCarriedParts(S4VehicleState state,Guid actor,Guid body,Guid lootEntity)
        {
            if(actor==Guid.Empty||body==Guid.Empty||lootEntity==Guid.Empty)Fail("LOOT","Не задано тело/место добычи");
            foreach(var part in state.Parts.Where(x=>x.Location==S4VehiclePartLocation.Character&&x.HolderId==actor&&x.HolderBodyId==body))
            {part.Location=S4VehiclePartLocation.Loot;part.HolderId=lootEntity;part.HolderBodyId=Guid.Empty;}
        }
        // Root предварительно проверяет срок/владение/NLR/доступность настоящего loot entity.
        // trustedLootPose получается из entity, а не из команды клиента.
        public static void TakeLootPart(S4VehicleState state,Guid partId,Guid lootEntity,ExpeditionState receiver,S4VehiclePose trustedLootPose,S4VehicleContext context,S4VehicleSettings settings)
        {
            Validate(state,settings);CheckContext(state,context);if(receiver==null||receiver.CharacterId!=context.ActorId||receiver.BodyId!=context.BodyId||!context.Conscious||receiver.Vitals.Life!=S2LifeState.Conscious||receiver.Health<=0)Fail("LIFE","Нужно текущее сознательное тело");
            Point(trustedLootPose);if(Distance(context.ActorPose,trustedLootPose)>settings.InteractionMeters*settings.InteractionMeters)Fail("DISTANCE","Деталь слишком далеко");
            var part=Part(state,partId);if(part.Location!=S4VehiclePartLocation.Loot||part.HolderId!=lootEntity)Fail("LOOT","Деталь уже забрана");
            part.Location=S4VehiclePartLocation.Character;part.HolderId=receiver.CharacterId;part.HolderBodyId=receiver.BodyId;CarryAllowed(state,receiver);
        }
        public static void RequireGroupCanDissolve(S4VehicleState state,Guid group)
        {if(state.Vehicles.Any(x=>x.OwnerKind==S4VehicleOwnerKind.Group&&x.OwnerId==group))Fail("GROUP_ASSETS","Сначала требуется явно распорядиться транспортом объединения");}
        public static void ConsumeSupplies(S4VehicleState state,Guid vehicleId,int fuelMl,int fluidMl)
        {
            if(fuelMl<0||fluidMl<0)Fail("SUPPLIES","Отрицательный расход");var vehicle=Vehicle(state,vehicleId);RequireWorld(vehicle);
            foreach(var part in state.Parts.Where(x=>x.HolderId==vehicleId&&x.Location==S4VehiclePartLocation.Installed))
            {
                int amount=part.Kind==S4VehiclePartKind.Fuel?fuelMl:part.Kind==S4VehiclePartKind.Fluid?fluidMl:0;
                if(amount>0){part.FillMl=Math.Max(0,part.FillMl-amount);if(part.FillMl==0)vehicle.EngineOn=false;}
            }
        }

        // Один authoritative damage event; caller блокирует всех occupants и сохраняет их выход/позы
        // вместе с этим клоном. Возвращает прежних пассажиров при wreck для server-side reconciliation.
        public static List<Guid> ApplyDamage(S4VehicleState state,Guid operation,Guid vehicleId,IReadOnlyList<S4VehicleDamage> damage,
            IReadOnlyList<Guid> destroyedCargoRoots,S4VehicleObservation observation,S4VehicleSettings settings)
        {
            Validate(state,settings);if(operation==Guid.Empty||damage==null||destroyedCargoRoots==null||observation==null||observation.VehicleId!=vehicleId||damage.Any(x=>x==null||x.PartId==Guid.Empty||!Finite(x.Amount)||x.Amount<=0)||damage.Select(x=>x.PartId).Distinct().Count()!=damage.Count||destroyedCargoRoots.Distinct().Count()!=destroyedCargoRoots.Count)Fail("DAMAGE","Некорректное событие урона");
            Point(observation.Pose);
            string input="S4_DAMAGE_1:"+vehicleId.ToString("D")+":"+observation.RuntimeEpoch.ToString("D")+":"+observation.SimulationMilliseconds.ToString(CultureInfo.InvariantCulture)+":"+PoseKey(observation.Pose)+":"+
                string.Join(";",damage.OrderBy(x=>x.PartId).Select(x=>x.PartId.ToString("D")+"="+x.Amount.ToString("R",CultureInfo.InvariantCulture)))+":"+string.Join(";",destroyedCargoRoots.OrderBy(x=>x).Select(x=>x.ToString("D")));
            string fingerprint=Hash(input);var previous=state.Receipts.SingleOrDefault(x=>x.OperationId==operation);
            if(previous!=null){if(previous.ActorId!=Guid.Empty||previous.Fingerprint!=fingerprint)Fail("REPLAY","Иной damage event использует OperationId");return new List<Guid>();}
            AdvanceSimulation(state,observation.RuntimeEpoch,observation.SimulationMilliseconds,settings);
            CapturePhysics(state,observation);var vehicle=Vehicle(state,vehicleId);var displaced=new List<Guid>();
            foreach(var hit in damage)
            {var part=Part(state,hit.PartId);if(part.HolderId!=vehicleId||part.Location!=S4VehiclePartLocation.Installed)Fail("DAMAGE","Узел не установлен на этой машине");part.Health=Math.Max(0,part.Health-hit.Amount);}
            foreach(var root in destroyedCargoRoots)
            {
                var part=state.Parts.SingleOrDefault(x=>x.Id==root&&x.HolderId==vehicleId&&x.Location==S4VehiclePartLocation.Cargo);
                if(part!=null){state.Parts.Remove(part);state.RetiredPartIds.Add(part.Id);continue;}
                var ids=new HashSet<Guid>(S2Corpse.Tree(vehicle.Cargo.Select(x=>x.ToItem()).ToList(),root).Select(x=>x.Id));vehicle.Cargo.RemoveAll(x=>ids.Contains(x.Id));
            }
            var body=Installed(state,vehicleId,"body");if(body==null||body.Health<=0)
            {
                vehicle.Wreck=true;vehicle.EngineOn=false;vehicle.Lock=S4VehicleLock.Open;vehicle.LockRevision=checked(vehicle.LockRevision+1);vehicle.IssueReservationId=Guid.Empty;
                foreach(var seat in vehicle.Seats){if(seat.CharacterId!=Guid.Empty)displaced.Add(seat.CharacterId);seat.CharacterId=seat.BodyId=Guid.Empty;}
            }
            if(damage.Count>0)CancelVehicleWork(state,vehicleId);
            if(!Operational(state,vehicle,Model(settings,vehicle.ModelId)))vehicle.EngineOn=false;
            state.Receipts.Add(new S4VehicleReceipt{OperationId=operation,VehicleId=vehicleId,Fingerprint=fingerprint,Message="Серверный урон транспорта сохранён"});Validate(state,settings);return displaced;
        }
        // Контакт уже захвачен сервером; текущая physics boundary сохранена caller в том же clone.
        // Не проигрывать старую pose/time через ApplyDamage: другие контакты могли уже сдвинуть clock.
        public static List<Guid> ApplyCollisionDamage(S4VehicleState state,Guid operation,Guid vehicleId,Guid bodyPartId,
            float amount,string contactFingerprint,S4VehicleSettings settings)
        {
            Validate(state,settings);
            if(operation==Guid.Empty||bodyPartId==Guid.Empty||!Finite(amount)||amount<=0||amount>100||
                string.IsNullOrEmpty(contactFingerprint)||contactFingerprint.Length!=64)Fail("DAMAGE","Некорректный immutable контакт");
            string fingerprint=Hash("S4_COLLISION_DAMAGE_1:"+contactFingerprint+":"+vehicleId.ToString("D")+":"+bodyPartId.ToString("D")+":"+amount.ToString("R",CultureInfo.InvariantCulture));
            var previous=state.Receipts.SingleOrDefault(x=>x.OperationId==operation);
            if(previous!=null){if(previous.ActorId!=Guid.Empty||previous.Fingerprint!=fingerprint)Fail("REPLAY","Иной контакт использует OperationId");return new List<Guid>();}
            var vehicle=Vehicle(state,vehicleId);RequireWorld(vehicle);var body=Part(state,bodyPartId);
            if(body.HolderId!=vehicleId||body.Location!=S4VehiclePartLocation.Installed||body.Kind!=S4VehiclePartKind.Body)Fail("DAMAGE","Корпус контакта уже заменён");
            body.Health=Math.Max(0,body.Health-amount);var displaced=new List<Guid>();
            if(body.Health<=0&&!vehicle.Wreck)
            {
                vehicle.Wreck=true;vehicle.EngineOn=false;vehicle.Lock=S4VehicleLock.Open;vehicle.LockRevision=checked(vehicle.LockRevision+1);vehicle.IssueReservationId=Guid.Empty;
                foreach(var seat in vehicle.Seats){if(seat.CharacterId!=Guid.Empty)displaced.Add(seat.CharacterId);seat.CharacterId=seat.BodyId=Guid.Empty;}
            }
            CancelVehicleWork(state,vehicleId);if(!Operational(state,vehicle,Model(settings,vehicle.ModelId)))vehicle.EngineOn=false;
            state.Receipts.Add(new S4VehicleReceipt{OperationId=operation,VehicleId=vehicleId,Fingerprint=fingerprint,Message="Столкновение транспорта сохранено"});
            Validate(state,settings);return displaced;
        }
        public static List<Guid> ApplyBallisticDamage(S4VehicleState state,Guid operation,Guid vehicleId,Guid partId,float amount,
            string contactFingerprint,long combatUnix,S4VehicleSettings settings)
        {
            Validate(state,settings);
            if(operation==Guid.Empty||partId==Guid.Empty||!Finite(amount)||amount<=0||amount>100||combatUnix<=0||combatUnix>253402293719||
                string.IsNullOrEmpty(contactFingerprint)||contactFingerprint.Length!=64)Fail("DAMAGE","Некорректное попадание");
            string fingerprint=Hash("S4_BALLISTIC_DAMAGE_1:"+contactFingerprint+":"+vehicleId.ToString("D")+":"+partId.ToString("D")+":"+amount.ToString("R",CultureInfo.InvariantCulture)+":"+combatUnix.ToString(CultureInfo.InvariantCulture));
            var previous=state.Receipts.SingleOrDefault(x=>x.OperationId==operation);
            if(previous!=null){if(previous.ActorId!=Guid.Empty||previous.Fingerprint!=fingerprint)Fail("REPLAY","Другой hit использует OperationId");return new List<Guid>();}
            var vehicle=Vehicle(state,vehicleId);RequireWorld(vehicle);var part=Part(state,partId);
            if(part.HolderId!=vehicleId||part.Location!=S4VehiclePartLocation.Installed)Fail("DAMAGE","Узел попадания уже заменён/снят");
            part.Health=Math.Max(0,part.Health-amount);vehicle.LastCombatUnixSeconds=Math.Max(vehicle.LastCombatUnixSeconds,combatUnix);
            var displaced=new List<Guid>();
            if(part.Kind==S4VehiclePartKind.Body&&part.Health<=0&&!vehicle.Wreck)
            {
                vehicle.Wreck=true;vehicle.EngineOn=false;vehicle.Lock=S4VehicleLock.Open;vehicle.LockRevision=checked(vehicle.LockRevision+1);vehicle.IssueReservationId=Guid.Empty;
                foreach(var seat in vehicle.Seats){if(seat.CharacterId!=Guid.Empty)displaced.Add(seat.CharacterId);seat.CharacterId=seat.BodyId=Guid.Empty;}
            }
            CancelVehicleWork(state,vehicleId);if(!Operational(state,vehicle,Model(settings,vehicle.ModelId)))vehicle.EngineOn=false;
            state.Receipts.Add(new S4VehicleReceipt{OperationId=operation,VehicleId=vehicleId,Fingerprint=fingerprint,Message="Попадание по узлу транспорта сохранено"});
            Validate(state,settings);return displaced;
        }
        static string PoseKey(S4VehiclePose pose)=>string.Join(",",new[]{pose.X,pose.Y,pose.Z,pose.Yaw,pose.Pitch,pose.Roll}.Select(x=>x.ToString("R",CultureInfo.InvariantCulture)));
        static string Hash(string input){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(input))).Replace("-","").ToLowerInvariant();}
    }
}
