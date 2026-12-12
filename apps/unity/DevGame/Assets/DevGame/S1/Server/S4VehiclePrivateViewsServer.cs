using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S4VehicleViewActions=128,S4VehicleViewRows=64,S4VehicleViewFleet=12;
        sealed class S4VehicleRequestFence
        {
            public Session Session;
            public Guid Body,Epoch;
            public string Admission;
            public ulong Avatar;
        }
        static bool IsS4VehicleRequestAction(string action)=>action=="vehicle"||action=="admin-vehicle-content-activate"||(action??"").StartsWith("vehicle-",StringComparison.Ordinal);
        S4VehicleRequestFence CaptureS4VehicleRequestFence(Session actor,JObject request)
        {
            string action=(string)request["action"]??"";
            if(!IsS4VehicleRequestAction(action))return null;
            RequireS4VehiclePrivateActor(actor);
            return new S4VehicleRequestFence{Session=actor,Body=actor.State.BodyId,Epoch=s4VehicleEpoch,
                Admission=S4VehicleAdmission(actor),Avatar=actor.Player.Avatar.NetworkObjectId};
        }
        void RequireS4VehicleRequestFence(Session actor,S4VehicleRequestFence fence)
        {
            RequireS4VehiclePrivateActor(actor);
            if(fence==null||!ReferenceEquals(fence.Session,actor)||fence.Body!=actor.State.BodyId||fence.Epoch!=s4VehicleEpoch||
                fence.Admission!=S4VehicleAdmission(actor)||fence.Avatar!=actor.Player.Avatar.NetworkObjectId)
                throw new InvalidOperationException("Состояние персонажа изменилось после отправки. Выберите действие заново");
        }
        JObject ProjectS4VehicleControl(Session actor,Guid id,Guid operation)
        {
            RequireS4VehiclePrivateActor(actor);
            if(!TryS4LiveIdentity(actor.Player.OwnerClientId,out var identity,out var current)||!ReferenceEquals(current,actor)||
                !s4LiveVehicles.TryGetValue(id,out var live)||live.Frozen||live.ProjectionPending||live.Network==null||!live.Network.IsSpawned||live.Network.OwnerClientId!=NetworkManager.ServerClientId||
                !live.Network.IsNetworkVisibleTo(actor.Player.OwnerClientId)||live.Motor==null||live.Motor.VehicleId!=id)
                throw new InvalidOperationException("Водительское управление ещё не подтверждено сервером");
            var vehicle=s3Realm.Vehicles.Vehicles.SingleOrDefault(v=>v.Id==id);
            if(vehicle==null||vehicle.Location!=S4VehicleLocation.World||!vehicle.Seats.Any(s=>s.Index==0&&s.CharacterId==actor.Character&&s.BodyId==actor.State.BodyId)||
                !actor.Player.Avatar.ServerHasVehicleSeat(live.Network.NetworkObjectId,0)||
                !S4VehicleRules.CanDrive(s3Realm.Vehicles,s3Realm.Society,id,actor.Character,actor.State.BodyId,s4VehicleSettings)||
                !live.Motor.TryReadCurrentControl(s4VehicleEpoch,identity,out var generation,out var sequence))
                throw new InvalidOperationException("Требуется подтверждённое водительское место и действующий допуск");
            var model=s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId);
            float deadman=live.Motor.ControlDeadmanSeconds,interval=live.Motor.ControlInputIntervalSeconds;
            if(live.Motor.ControlCategory!=model.Category||!float.IsFinite(deadman)||deadman<=.1f||deadman>2||!float.IsFinite(interval)||interval<=0||interval>.05f)
                throw new InvalidOperationException("Профиль управления не совместим с VCS1");
            return new JObject{["type"]="vehicle-control",["contract"]="VCS1",["operation"]=operation.ToString("D"),["vehicle"]=id.ToString("D"),
                ["epoch"]=s4VehicleEpoch.ToString("D"),["generation"]=generation.ToString("D"),["sequence"]=sequence,
                ["admission"]=S4VehicleAdmission(actor),["body"]=actor.State.BodyId.ToString("D"),["avatar"]=actor.Player.Avatar.NetworkObjectId,
                ["category"]=model.Category.ToString(),["deadmanSeconds"]=deadman,["inputIntervalSeconds"]=interval};
        }
        bool S4VehicleStationAvailable(Session actor,S4Vehicle vehicle,S4VehicleStation station)
        {
            if(station==null||s4VehicleStreaming==null||!station.Categories.Contains(s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId).Category))return false;
            var point=new Vector3(station.Position.X,station.Position.Y,station.Position.Z);
            return (actor.Player.transform.position-point).sqrMagnitude<=s4VehicleSettings.GarageMeters*s4VehicleSettings.GarageMeters&&
                s4VehicleStreaming.IsCollisionReady(point,2);
        }
        void RequireS4VehicleInspectionAccess(Session actor,Guid id)
        {
            RequireS4VehiclePrivateActor(actor);
            var vehicle=s3Realm.Vehicles.Vehicles.SingleOrDefault(v=>v.Id==id)??throw new InvalidOperationException("Транспорт недоступен");
            if(vehicle.Location!=S4VehicleLocation.World)
            {
                var rights=S4VehicleRules.Rights(vehicle,s3Realm.Society,actor.Character);
                if(vehicle.OwnerKind==S4VehicleOwnerKind.Common||(rights&S4VehicleRight.Garage)==0||
                    !s4VehicleSettings.Stations.Any(s=>S4VehicleStationAvailable(actor,vehicle,s)&&
                        (vehicle.Location==S4VehicleLocation.ClearedWreck?s.Workshop:s.Id==vehicle.StationId&&(vehicle.Location==S4VehicleLocation.Garage?s.Garage:s.Workshop))))
                    throw new InvalidOperationException("Сохранённый транспорт доступен правообладателю у его действующей станции");
                return;
            }
            if(!s4LiveVehicles.TryGetValue(id,out var live)||live.Object==null||live.Network==null||!live.Network.IsSpawned||
                live.Network.OwnerClientId!=NetworkManager.ServerClientId||!live.Network.IsNetworkVisibleTo(actor.Player.OwnerClientId))
                throw new InvalidOperationException("Транспорт сейчас не виден в этом мире");
            var seat=vehicle.Seats.FirstOrDefault(s=>s.CharacterId==actor.Character&&s.BodyId==actor.State.BodyId);
            if(seat!=null&&actor.Player.Avatar.ServerHasVehicleSeat(live.Network.NetworkObjectId,seat.Index))return;
            var eye=actor.Player.Avatar.ServerEyePosition;var foot=actor.Player.transform.position;
            Collider closest=null;Vector3 point=default;float distance=float.PositiveInfinity;
            foreach(var collider in live.Object.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger)continue;
                var candidate=collider.ClosestPoint(eye);float d=(candidate-eye).sqrMagnitude;
                if(d<distance){distance=d;point=candidate;closest=collider;}
            }
            if(closest==null||(closest.ClosestPoint(foot)-foot).sqrMagnitude>s4VehicleSettings.InteractionMeters*s4VehicleSettings.InteractionMeters)
                throw new InvalidOperationException("Подойдите к транспорту");
            Vector3 direction=point-eye;float length=direction.magnitude;
            if(length>.001f)
            {
                var hits=Physics.RaycastAll(eye,direction/length,length+.05f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                var first=hits.Where(h=>!h.collider.transform.IsChildOf(actor.Player.transform)).OrderBy(h=>h.distance).FirstOrDefault();
                if(first.collider==null||first.collider.GetComponentInParent<S4VehicleReplica>()!=live.Replica)
                    throw new InvalidOperationException("Между персонажем и транспортом препятствие");
            }
        }
        JObject ProjectS4VehicleInspection(Session actor,Guid id)
        {
            RequireS4VehicleInspectionAccess(actor,id);var fleet=s3Realm.Vehicles;var vehicle=fleet.Vehicles.Single(v=>v.Id==id);
            var model=s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId);var rights=S4VehicleRules.Rights(vehicle,s3Realm.Society,actor.Character);
            bool canInspect=vehicle.Lock!=S4VehicleLock.Locked||rights!=S4VehicleRight.None;
            bool cargoAllowed=vehicle.Lock!=S4VehicleLock.Locked||(rights&S4VehicleRight.Cargo)!=0;
            var drive=new JArray();var nodes=new JArray();var workRows=new JArray();var garage=new JArray();var actions=new JArray();
            var detail=new JObject{["contract"]="VCS1",["vehicle"]=id.ToString("D"),["admission"]=S4VehicleAdmission(actor),["body"]=actor.State.BodyId.ToString("D"),
                ["name"]=S4VehicleName(model.Category),["category"]=model.Category.ToString(),["message"]="Сведения действуют для текущего тела; условия проверяются повторно при действии.",
                ["drive"]=drive,["nodes"]=nodes,["work"]=workRows,["garage"]=garage,["actions"]=actions};
            AddS4VehicleRow(drive,"Состояние",S4VehicleLocationName(vehicle.Location)+(vehicle.Wreck?"; остов":"; транспорт")+"; "+(vehicle.EngineOn?"двигатель работает":"двигатель выключен"));
            AddS4VehicleRow(drive,"Замок",vehicle.Lock==S4VehicleLock.Locked?"Заперт":vehicle.Lock==S4VehicleLock.Breached?"Вскрыт; владелец сохранён":"Открыт");
            AddS4VehicleRow(drive,"Ваш доступ",S4VehicleRightsName(rights));
            AddS4VehicleRow(drive,"Места",vehicle.Seats.Count(s=>s.CharacterId!=Guid.Empty)+" занято из "+model.Seats);
            if(s4LiveVehicles.TryGetValue(id,out var rig)&&rig.Body!=null)
                AddS4VehicleRow(drive,"Фактическая масса",Kg(rig.Body.mass)+" кг; серверная масса шасси, узлов, груза и людей");
            if(canInspect)AddS4VehicleRow(nodes,"Груз",Grams(S4VehicleRules.CargoGrams(fleet,vehicle))+" / "+Grams(model.CargoGrams)+" кг; лимит предметов "+s4VehicleSettings.MaximumCargoItems);
            S3Work previewWork=null;string unavailable="";
            try{previewWork=CreateS4VehiclePreviewWork(actor,Guid.NewGuid(),id);}catch(InvalidOperationException e){unavailable=HumanS4VehicleReason(e.Message);}
            Action<JObject,string,string> add=(args,page,caption)=>AddS4VehicleViewAction(actor,previewWork,actions,args,page,caption,unavailable);
            var ownSeat=vehicle.Seats.FirstOrDefault(s=>s.CharacterId==actor.Character&&s.BodyId==actor.State.BodyId);
            if(ownSeat!=null)
            {
                add(S4VehicleArgs(S4VehicleAction.Exit,id),"drive","Выйти из транспорта");
                if(ownSeat.Index==0&&model.Category!=S4VehicleCategory.Bicycle)
                    add(S4VehicleArgs(vehicle.EngineOn?S4VehicleAction.StopEngine:S4VehicleAction.StartEngine,id),"drive",vehicle.EngineOn?"Заглушить двигатель":"Запустить двигатель");
            }
            else if(vehicle.Location==S4VehicleLocation.World)foreach(var seat in vehicle.Seats.Take(64))
            {var args=S4VehicleArgs(S4VehicleAction.Enter,id);args["seat"]=seat.Index;add(args,"drive",seat.Index==0?"Место водителя":"Место пассажира "+seat.Index);}
            if((rights&S4VehicleRight.ManageAccess)!=0)add(S4VehicleArgs(vehicle.Lock==S4VehicleLock.Locked?S4VehicleAction.Unlock:S4VehicleAction.Lock,id),"drive",vehicle.Lock==S4VehicleLock.Locked?"Открыть замок":"Запереть транспорт");
            var tools=actor.State.Items.Where(i=>(i.Template==s4VehicleSettings.HackTool||i.Template==s4VehicleSettings.RepairTool)&&
                i.ParentId==Guid.Empty&&i.Slot==S1ItemSlot.Storage&&i.Quantity>0&&i.H>0&&
                !actor.State.Items.Any(c=>c.ParentId==i.Id)).OrderBy(i=>i.Id).ToArray();
            var hackTools=tools.Where(i=>i.Template==s4VehicleSettings.HackTool).Take(2).ToArray();
            if(vehicle.Lock==S4VehicleLock.Locked)
            {
                foreach(var tool in hackTools){var args=S4VehicleArgs(S4VehicleAction.BeginHack,id);args["item"]=tool.Id.ToString("D");add(args,"work","Взломать: "+S2Hud.Name(tool.Template)+" ("+tool.H.ToString("0.#",CultureInfo.InvariantCulture)+"/"+tool.M.ToString("0.#",CultureInfo.InvariantCulture)+")");}
                if(hackTools.Length==0)AddS4DisabledVehicleAction(actions,S4VehicleArgs(S4VehicleAction.BeginHack,id),"work","Начать взлом","Нет свободного исправного инструмента для взлома");
            }
            AddS4VehicleRow(workRows,"Навык ремонта",S2Skills.Level(actor.State.Skills.RepairXp)+"; сервер проверяет порог конкретного узла и условия поля или мастерской");
            var repairTools=tools.Where(i=>i.Template==s4VehicleSettings.RepairTool).Take(2).ToArray();
            var availableParts=fleet.Parts.Where(p=>p.Location==S4VehiclePartLocation.Character&&p.HolderId==actor.Character&&p.HolderBodyId==actor.State.BodyId||
                cargoAllowed&&p.Location==S4VehiclePartLocation.Cargo&&p.HolderId==id).OrderBy(p=>p.Id).ToArray();
            if(canInspect)
            {
                foreach(var slot in model.Slots)
                {
                    var part=fleet.Parts.SingleOrDefault(p=>p.HolderId==id&&p.Location==S4VehiclePartLocation.Installed&&p.SlotId==slot.Id);
                    var compatible=availableParts.Where(p=>p.Kind==slot.Kind&&p.Family==slot.Family&&p.Health>0).ToArray();
                    var replacement=compatible.Take(2).ToArray();
                    string slotName=S4VehicleSlotName(model,slot);
                    AddS4VehicleRow(nodes,slotName,part==null?"Узел отсутствует; доступных замен: "+compatible.Length:
                        PartDescription(part)+"; доступных замен: "+compatible.Length);
                    if(part!=null&&part.Health<part.Maximum)
                        foreach(var tool in repairTools){var args=WorkArgs(S4VehicleAction.BeginRepair,id,slot.Id,tool.Id);add(args,"nodes","Ремонт: "+slotName+" · "+S2Hud.Name(tool.Template));}
                    if(slot.Kind!=S4VehiclePartKind.Body)
                    {
                        foreach(var tool in repairTools)
                        {
                            if(part!=null)add(WorkArgs(S4VehicleAction.BeginRemove,id,slot.Id,tool.Id),"nodes","Снять: "+slotName);
                            foreach(var next in replacement){var args=WorkArgs(S4VehicleAction.BeginReplace,id,slot.Id,tool.Id);args["part"]=next.Id.ToString("D");add(args,"nodes","Заменить: "+slotName+" · "+Grams(next.WeightGrams)+" кг, "+next.Health.ToString("0.#",CultureInfo.InvariantCulture)+"/"+next.Maximum.ToString("0.#",CultureInfo.InvariantCulture));}
                        }
                    }
                    if(part!=null&&(part.Kind==S4VehiclePartKind.Fuel||part.Kind==S4VehiclePartKind.Fluid))
                        foreach(var source in availableParts.Where(p=>p.Kind==part.Kind&&p.FluidFamily==part.FluidFamily&&p.Id!=part.Id&&p.Health>0&&p.FillMl>0).Take(2))
                        {int ml=Math.Min(source.FillMl,part.CapacityMl-part.FillMl);if(ml<=0)continue;var args=S4VehicleArgs(S4VehicleAction.TransferFluid,id);args["part"]=source.Id.ToString("D");args["slot"]=slot.Id;args["millilitres"]=ml;add(args,"nodes","Заполнить: "+slotName+" · "+ml+" мл");}
                }
                if(repairTools.Length==0)AddS4VehicleRow(workRows,"Ремонт","Нет свободного исправного инструмента: "+S2Hud.Name(s4VehicleSettings.RepairTool));
                foreach(var part in availableParts.Take(32))
                {
                    bool held=part.Location==S4VehiclePartLocation.Character;
                    AddS4VehicleRow(nodes,S4VehiclePartName(part.Kind)+(held?" · у текущего персонажа":" · в грузе"),PartDescription(part));
                    var args=S4VehicleArgs(held?S4VehicleAction.LoadPart:S4VehicleAction.TakePart,id);args["part"]=part.Id.ToString("D");
                    add(args,"nodes",(held?"Положить в груз: ":"Забрать: ")+S4VehiclePartName(part.Kind)+" · "+Grams(part.WeightGrams)+" кг");
                }
                if(availableParts.Length>32)AddS4VehicleRow(nodes,"Продолжение","Показаны первые 32 доступные детали; после перемещения обновите сведения.");
                if(vehicle.Wreck)
                {
                    var restoreSlots=model.Slots.Where(s=>s.Kind!=S4VehiclePartKind.Body).Where(s=>fleet.Parts.Any(p=>p.Location==S4VehiclePartLocation.Installed&&p.HolderId==id&&p.SlotId==s.Id&&p.Health<p.Maximum&&p.Maximum>=20)).Select(s=>s.Id).ToArray();
                    foreach(var tool in repairTools)
                        foreach(S4VehiclePayment payment in Enum.GetValues(typeof(S4VehiclePayment)))
                        {
                            var args=S4VehicleArgs(S4VehicleAction.BeginRestore,id);args["item"]=tool.Id.ToString("D");args["payment"]=payment.ToString();args["restoreSlots"]=new JArray();
                            add(args,"work","Восстановить корпус · "+PaymentName(payment));
                            if(restoreSlots.Length>0){var all=(JObject)args.DeepClone();all["restoreSlots"]=new JArray(restoreSlots);add(all,"work","Корпус и повреждённые узлы · "+PaymentName(payment));}
                            foreach(var body in availableParts.Where(p=>p.Kind==S4VehiclePartKind.Body&&p.Family==model.Slots.Single(s=>s.Id=="body").Family&&p.Health>0).Take(1))
                            {var next=(JObject)args.DeepClone();next["part"]=body.Id.ToString("D");add(next,"work","Восстановить сменным корпусом · "+PaymentName(payment));}
                        }
                }
            }
            if(!canInspect)
                foreach(var part in availableParts.Where(p=>p.Location==S4VehiclePartLocation.Character).Take(32))
                {
                    AddS4VehicleRow(nodes,S4VehiclePartName(part.Kind)+" · у текущего персонажа",PartDescription(part));
                    var args=S4VehicleArgs(S4VehicleAction.LoadPart,id);args["part"]=part.Id.ToString("D");
                    add(args,"nodes","Положить в груз: "+S4VehiclePartName(part.Kind)+" · "+Grams(part.WeightGrams)+" кг");
                }
            foreach(var job in fleet.Work.Where(w=>w.ActorId==actor.Character&&w.BodyId==actor.State.BodyId&&w.VehicleId==id).Take(8))
            {
                bool live=s4VehicleWork.TryGetValue(job.Id,out var continuity)&&!continuity.Interrupted&&continuity.Body==actor.State.BodyId&&
                    S4VehicleNow-continuity.LastSample<=250&&TryS4LiveIdentity(actor.Player.OwnerClientId,out var worker,out _)&&
                    continuity.Session==worker.SessionId&&continuity.Peer==worker.SenderClientId;
                long remain=Math.Max(0,job.DurationMilliseconds-Math.Max(0,S4VehicleNow-job.StartedSimulationMilliseconds));
                AddS4VehicleRow(workRows,WorkName(job.Kind),(live?"Непрерывность подтверждена":"Работа прервана или ожидает серверной сверки")+"; осталось "+Math.Ceiling(remain/1000d).ToString("0",CultureInfo.InvariantCulture)+" с; движение, урон или потеря инструмента прерывают работу");
                var complete=S4VehicleArgs(S4VehicleAction.CompleteWork,id);complete["work"]=job.Id.ToString("D");add(complete,"work","Завершить: "+WorkName(job.Kind));
                var cancel=S4VehicleArgs(S4VehicleAction.CancelWork,id);cancel["work"]=job.Id.ToString("D");add(cancel,"work","Отменить: "+WorkName(job.Kind));
            }
            ProjectS4VehicleGarage(actor,vehicle,garage,actions);
            if(actions.Count>=S4VehicleViewActions||actions.OfType<JObject>().Count(r=>(string)r["page"]=="nodes")>=48)detail["message"]="Достигнут предел вариантов действий. После изменения состояния обновите сведения.";
            return detail;
        }
        void ProjectS4VehicleGarage(Session actor,S4Vehicle selected,JArray rows,JArray actions)
        {
            var fleet=s3Realm.Vehicles;var candidates=fleet.Vehicles.Where(v=>v.Id==selected.Id||S4VehicleGarageListed(actor,v))
                .OrderBy(v=>v.Id==selected.Id?0:1).ThenBy(v=>v.Id).Take(S4VehicleViewFleet).ToArray();
            foreach(var vehicle in candidates)
            {
                if(vehicle.OwnerKind==S4VehicleOwnerKind.Common||(S4VehicleRules.Rights(vehicle,s3Realm.Society,actor.Character)&S4VehicleRight.Garage)==0)continue;
                var category=s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId).Category;
                int count=fleet.Vehicles.Count(v=>v.OwnerKind==vehicle.OwnerKind&&v.OwnerId==vehicle.OwnerId&&v.Location==S4VehicleLocation.Garage);
                int limit=vehicle.OwnerKind==S4VehicleOwnerKind.Character?s4VehicleSettings.PersonalGarageLimit:s4VehicleSettings.GroupGarageLimit;
                AddS4VehicleRow(rows,S4VehicleName(category),S4VehicleLocationName(vehicle.Location)+"; гараж владельца "+count+"/"+limit+"; сдача "+s4VehicleSettings.StorePrice+" ₽; выдача "+s4VehicleSettings.IssuePrice+" ₽; эвакуация "+s4VehicleSettings.EvacuationPrice+" ₽"+(vehicle.OwnerKind==S4VehicleOwnerKind.Group?"; оплачивает казна с текущими правами":"; оплачивает персонаж"));
                S3Work work=null;string unavailable="";
                try{RequireS4VehicleInspectionAccess(actor,vehicle.Id);work=CreateS4VehiclePreviewWork(actor,Guid.NewGuid(),vehicle.Id);}catch(InvalidOperationException e){unavailable=HumanS4VehicleReason(e.Message);}
                if(vehicle.Location==S4VehicleLocation.Evacuating)
                    AddS4VehicleRow(rows,"Доставка в мастерскую","Осталось "+Math.Ceiling(vehicle.EvacuationRemainingMilliseconds/1000d).ToString("0",CultureInfo.InvariantCulture)+" с серверного времени; выдача требует законченного восстановления");
                foreach(var station in s4VehicleSettings.Stations.Where(s=>S4VehicleStationAvailable(actor,vehicle,s)||
                    vehicle.Id==selected.Id&&vehicle.Location==S4VehicleLocation.World&&vehicle.Wreck&&s.Workshop&&s.Categories.Contains(category)).OrderBy(s=>s.Id).Take(4))
                {
                    string stationName=StationName(station);
                    bool near=S4VehicleStationAvailable(actor,vehicle,station);
                    AddS4VehicleRow(rows,stationName,(near?"Действующая точка рядом с персонажем":"Авторская мастерская доставки остова")+"; радиус гаража "+s4VehicleSettings.GarageMeters.ToString("0.#",CultureInfo.InvariantCulture)+" м, мастерской "+s4VehicleSettings.WorkshopMeters.ToString("0.#",CultureInfo.InvariantCulture)+" м");
                    if(vehicle.Location==S4VehicleLocation.World&&station.Garage&&near)
                    {var args=S4VehicleArgs(S4VehicleAction.Store,vehicle.Id);args["station"]=station.Id;AddS4VehicleViewAction(actor,work,actions,args,"garage","Сдать: "+S4VehicleName(category)+" · "+stationName,unavailable);}
                    if((vehicle.Location==S4VehicleLocation.Garage||vehicle.Location==S4VehicleLocation.Workshop)&&vehicle.StationId==station.Id&&near)
                    {var args=S4VehicleArgs(S4VehicleAction.Issue,vehicle.Id);args["station"]=station.Id;AddS4VehicleViewAction(actor,work,actions,args,"garage","Забрать: "+S4VehicleName(category)+" · "+stationName,unavailable);}
                    if((vehicle.Location==S4VehicleLocation.World||vehicle.Location==S4VehicleLocation.ClearedWreck&&near)&&vehicle.Wreck&&station.Workshop)
                    {var args=S4VehicleArgs(S4VehicleAction.Evacuate,vehicle.Id);args["station"]=station.Id;AddS4VehicleViewAction(actor,work,actions,args,"garage","Эвакуировать: "+S4VehicleName(category)+" · "+stationName,unavailable);}
                }
            }
            if(candidates.Length==S4VehicleViewFleet)AddS4VehicleRow(rows,"Предел просмотра","До 12 доступных машин у действующих станций; чужие машины и удалённое хранилище не перечисляются.");
            if(rows.Count==0)AddS4VehicleRow(rows,"Гараж","Нужно право гаража своего владельца и действующая подходящая станция рядом с персонажем.");
        }
        bool S4VehicleGarageListed(Session actor,S4Vehicle vehicle)
        {
            if(vehicle.OwnerKind==S4VehicleOwnerKind.Common||(S4VehicleRules.Rights(vehicle,s3Realm.Society,actor.Character)&S4VehicleRight.Garage)==0)return false;
            foreach(var station in s4VehicleSettings.Stations)
            {
                if(!S4VehicleStationAvailable(actor,vehicle,station))continue;
                if(vehicle.Location==S4VehicleLocation.World)
                {
                    if(!s4LiveVehicles.TryGetValue(vehicle.Id,out var live)||live.Object==null||live.Network==null||!live.Network.IsSpawned||!live.Network.IsNetworkVisibleTo(actor.Player.OwnerClientId))continue;
                    var point=new Vector3(station.Position.X,station.Position.Y,station.Position.Z);
                    if((live.Object.transform.position-point).sqrMagnitude<=s4VehicleSettings.GarageMeters*s4VehicleSettings.GarageMeters)return true;
                }
                else if(vehicle.Location==S4VehicleLocation.ClearedWreck?station.Workshop:station.Id==vehicle.StationId)return true;
            }
            return false;
        }
        static bool S4VehicleActionRoom(JArray rows,string page)
        {
            int cap=page=="drive"?32:page=="nodes"?48:24;
            return rows.Count<S4VehicleViewActions&&rows.OfType<JObject>().Count(r=>(string)r["page"]==page)<cap;
        }
        void AddS4VehicleViewAction(Session actor,S3Work work,JArray rows,JObject args,string page,string caption,string unavailable)
        {
            if(!S4VehicleActionRoom(rows,page))return;
            var command=ParseS4VehicleCommand(args);S4VehiclePreview preview=null;string reason=unavailable;bool enabled=false;
            if(work!=null)
            {
                try
                {
                    if(command.Action==S4VehicleAction.Exit)
                    {
                        var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==command.VehicleId);
                        if(vehicle.Location!=S4VehicleLocation.World||!vehicle.Seats.Any(s=>s.CharacterId==actor.Character&&s.BodyId==actor.State.BodyId)||
                            !work.S4Vehicles.Samples.TryGetValue(vehicle.Id,out var sample)||sample.Observation.SpeedMetersPerSecond>s4VehicleSettings.EnterSpeed)
                            throw new InvalidOperationException("Выход доступен из текущего места после остановки");
                        // Строка задаёт намерение; настоящая команда проверяет и резервирует безопасный выход.
                        preview=new S4VehiclePreview{Caption=caption,Consequence=S4VehicleConsequence(command.Action)};
                    }
                    else{var context=BuildS4VehicleContext(work,command,false,out _,out _);preview=PreviewS4VehicleCommand(work,command,context);}
                    enabled=true;reason="";
                }
                catch(InvalidOperationException e){reason=HumanS4VehicleReason(e.Message);}
            }
            rows.Add(new JObject{["page"]=page,["caption"]=caption,["command"]=command.Action.ToString(),["args"]=args.DeepClone(),["enabled"]=enabled,
                ["reason"]=reason??"Состояние транспорта обновляется",["consequence"]=preview?.Consequence??S4VehicleConsequence(command.Action),
                ["costMoney"]=preview?.CostMoney??0,["requiresQuote"]=S4VehicleRequiresQuote(command)});
        }
        static void AddS4DisabledVehicleAction(JArray rows,JObject args,string page,string caption,string reason)
        {
            if(!S4VehicleActionRoom(rows,page))return;var command=ParseS4VehicleCommand(args);
            rows.Add(new JObject{["page"]=page,["caption"]=caption,["command"]=command.Action.ToString(),["args"]=args,["enabled"]=false,["reason"]=reason,
                ["consequence"]=S4VehicleConsequence(command.Action),["costMoney"]=0,["requiresQuote"]=S4VehicleRequiresQuote(command)});
        }
        static JObject S4VehicleArgs(S4VehicleAction action,Guid id)=>new JObject{["command"]=action.ToString(),["vehicle"]=id.ToString("D")};
        static JObject WorkArgs(S4VehicleAction action,Guid id,string slot,Guid tool)
        {var args=S4VehicleArgs(action,id);args["slot"]=slot;args["item"]=tool.ToString("D");return args;}
        static void AddS4VehicleRow(JArray rows,string name,string description)
        {if(rows.Count<S4VehicleViewRows)rows.Add(new JObject{["name"]=name,["description"]=description});}
        static string Grams(long grams)=>(grams/1000d).ToString("0.###",CultureInfo.InvariantCulture);
        static string Kg(float kg)=>kg.ToString("0.###",CultureInfo.InvariantCulture);
        static string S4VehicleSlotName(S4VehicleModel model,S4VehicleSlot slot)
        {var peers=model.Slots.Where(s=>s.Kind==slot.Kind).ToArray();return S4VehiclePartName(slot.Kind)+(peers.Length>1?" "+(Array.IndexOf(peers,slot)+1):"");}
        static string PartDescription(S4VehiclePart p)=>"Прочность "+p.Health.ToString("0.#",CultureInfo.InvariantCulture)+"/"+p.Maximum.ToString("0.#",CultureInfo.InvariantCulture)+"; масса "+Grams(p.WeightGrams)+" кг"+(p.CapacityMl>0?"; заполнение "+p.FillMl+"/"+p.CapacityMl+" мл":"");
        static string S4VehicleName(S4VehicleCategory category)
        {
            switch(category){case S4VehicleCategory.Car:return "Легковой автомобиль";case S4VehicleCategory.OffRoad:return "Внедорожник";
                case S4VehicleCategory.Truck:return "Грузовик";case S4VehicleCategory.Bus:return "Автобус";case S4VehicleCategory.Motorcycle:return "Мотоцикл";
                case S4VehicleCategory.Quad:return "Квадроцикл";case S4VehicleCategory.Bicycle:return "Велосипед";case S4VehicleCategory.Boat:return "Лодка";
                case S4VehicleCategory.Helicopter:return "Вертолёт";default:throw new InvalidOperationException("Неизвестная категория транспорта");}
        }
        static string S4VehiclePartName(S4VehiclePartKind kind)
        {
            switch(kind){case S4VehiclePartKind.Body:return "Несущий корпус";case S4VehiclePartKind.Wheel:return "Колесо";case S4VehiclePartKind.Battery:return "Аккумулятор";
                case S4VehiclePartKind.Engine:return "Двигатель";case S4VehiclePartKind.Fuel:return "Топливная ёмкость";case S4VehiclePartKind.Fluid:return "Техническая жидкость";
                case S4VehiclePartKind.WaterPropulsor:return "Водный движитель";case S4VehiclePartKind.Rotor:return "Несущий винт";default:throw new InvalidOperationException("Неизвестный узел");}
        }
        static string S4VehicleLocationName(S4VehicleLocation location)
        {switch(location){case S4VehicleLocation.World:return "В мире";case S4VehicleLocation.Garage:return "В гараже";case S4VehicleLocation.Evacuating:return "Эвакуируется";case S4VehicleLocation.Workshop:return "В мастерской";default:return "Сохраняемый остов";}}
        static string StationName(S4VehicleStation s)=>(s.Garage&&s.Workshop?"Гараж и мастерская":s.Workshop?"Мастерская":"Гараж")+" у "+s.Position.X.ToString("0",CultureInfo.InvariantCulture)+", "+s.Position.Z.ToString("0",CultureInfo.InvariantCulture)+" м";
        static string PaymentName(S4VehiclePayment payment)=>payment==S4VehiclePayment.Materials?"свои материалы":payment==S4VehiclePayment.Money?"деньги":"материалы и деньги";
        static string WorkName(S4VehicleWorkKind kind)
        {switch(kind){case S4VehicleWorkKind.Hack:return "Взлом";case S4VehicleWorkKind.Repair:return "Ремонт";case S4VehicleWorkKind.Replace:return "Замена узла";case S4VehicleWorkKind.Remove:return "Снятие узла";default:return "Восстановление остова";}}
        static string S4VehicleRightsName(S4VehicleRight rights)
        {
            var names=new List<string>();if((rights&S4VehicleRight.Drive)!=0)names.Add("вождение");if((rights&S4VehicleRight.Passenger)!=0)names.Add("пассажир");
            if((rights&S4VehicleRight.Cargo)!=0)names.Add("груз");if((rights&S4VehicleRight.Service)!=0)names.Add("обслуживание");if((rights&S4VehicleRight.Garage)!=0)names.Add("гараж");
            if((rights&S4VehicleRight.ManageAccess)!=0)names.Add("управление доступом");return names.Count>0?string.Join(", ",names):"Электронных прав нет; открытый транспорт допускается только действующими правилами мира";
        }
        static string HumanS4VehicleReason(string reason)
        {
            if(!reason.StartsWith("S4_",StringComparison.Ordinal))return reason;
            int explanation=reason.IndexOf(": ",StringComparison.Ordinal);
            if(explanation>=0)return reason.Substring(explanation+2);
            if(reason.Contains("WORK_INTERRUPTED"))return "Сервер не подтвердил непрерывность работы";
            if(reason.Contains("ISSUE_SPACE"))return "У станции нет свободного места для выдачи";
            if(reason.Contains("NOT_AUTHORED")||reason.Contains("PREFAB"))return "Для транспорта ещё не подготовлены модель или действующая станция";
            if(reason.Contains("PHYSICS")||reason.Contains("RUNTIME"))return "Дождитесь актуального серверного состояния транспорта";
            if(reason.Contains("ADMISSION"))return "Обновите вход текущего персонажа";
            return "Текущие условия транспорта не позволяют действие; обновите сведения";
        }
    }
}
