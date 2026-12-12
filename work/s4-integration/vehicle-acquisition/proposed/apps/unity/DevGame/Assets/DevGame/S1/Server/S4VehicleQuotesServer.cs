using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.S2.Communication;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4VehicleQuote
        {
            public Guid Token,Actor,Body,Epoch,Vehicle;
            public string Admission,Binding;
            public long Expires;
            public JObject Command;
            public bool Purchase;
        }
        sealed class S4VehiclePreview
        {
            public long CostMoney;
            public JArray Materials=new JArray();
            public string Caption,Consequence;
        }
        const int S4VehicleQuoteLimit=512,S4VehicleQuotesPerActor=4;
        const long S4VehicleQuoteSeconds=30;
        readonly Dictionary<Guid,S4VehicleQuote> s4VehicleQuotes=new Dictionary<Guid,S4VehicleQuote>();

        // В source03 одно поле авторских настроек. При слиянии LiveProfiles этот единственный
        // seam меняется на S4VehicleSettingsFor(work.Realm); snapshot сохраняется на весь work.
        S4VehicleSettings S4VehicleRequestSettings(S3Work work)
            =>work.VehicleRequestSettings??(work.VehicleRequestSettings=s4VehicleSettings);
        static bool S4VehicleRequiresQuote(S4VehicleCommand command)
        {
            switch(command.Action)
            {
                case S4VehicleAction.BeginHack:case S4VehicleAction.BeginRepair:case S4VehicleAction.BeginReplace:
                case S4VehicleAction.BeginRemove:case S4VehicleAction.BeginRestore:case S4VehicleAction.CompleteWork:
                case S4VehicleAction.TransferFluid:case S4VehicleAction.Store:case S4VehicleAction.Issue:case S4VehicleAction.Evacuate:return true;
                default:return false;
            }
        }
        static void ValidateS4VehicleCommandFields(JObject args,S4VehicleCommand command)
        {
            var allowed=new HashSet<string>(new[]{"command","vehicle"},StringComparer.Ordinal);
            switch(command.Action)
            {
                case S4VehicleAction.Enter:allowed.Add("seat");break;
                case S4VehicleAction.SetCharacterAccess:case S4VehicleAction.SetRankAccess:allowed.UnionWith(new[]{"subject","rights"});break;
                case S4VehicleAction.LoadCargo:case S4VehicleAction.TakeCargo:allowed.Add("item");break;
                case S4VehicleAction.LoadPart:case S4VehicleAction.TakePart:allowed.Add("part");break;
                case S4VehicleAction.TransferFluid:allowed.UnionWith(new[]{"part","slot","millilitres"});break;
                case S4VehicleAction.BeginHack:allowed.Add("item");break;
                case S4VehicleAction.BeginRepair:case S4VehicleAction.BeginRemove:allowed.UnionWith(new[]{"item","slot"});break;
                case S4VehicleAction.BeginReplace:allowed.UnionWith(new[]{"item","slot","part"});break;
                case S4VehicleAction.BeginRestore:allowed.UnionWith(new[]{"item","part","payment","restoreSlots"});break;
                case S4VehicleAction.CompleteWork:case S4VehicleAction.CancelWork:allowed.Add("work");break;
                case S4VehicleAction.Store:case S4VehicleAction.Issue:case S4VehicleAction.Evacuate:allowed.Add("station");break;
            }
            if(args.Properties().Any(p=>!allowed.Contains(p.Name)))throw new InvalidOperationException("Поле не относится к выбранному действию транспорта");
            foreach(var property in args.Properties())
            {
                var value=property.Value;
                if(property.Name=="restoreSlots")
                {if(!(value is JArray slots)||slots.Count>32||slots.Any(s=>s.Type!=JTokenType.String))throw new InvalidOperationException("Некорректный список узлов");}
                else if(property.Name=="seat"||property.Name=="rights"||property.Name=="millilitres")
                {if(value.Type!=JTokenType.Integer)throw new InvalidOperationException("Требуется целое значение транспорта");}
                else if(value.Type!=JTokenType.String)throw new InvalidOperationException("Некорректное поле команды транспорта");
            }
            if(args["command"]==null)throw new InvalidOperationException("Выберите действие транспорта");
            S4VehicleRules.Fingerprint(command); // Штатные validation/fingerprint не меняются.
        }
        string S4VehicleAdmission(Session session)
        {
            string scope=S2Communication.AdmissionScope((string)session.Ticket?["session_id"],(string)session.Ticket?["generation"]);
            if(string.IsNullOrEmpty(scope))throw new InvalidOperationException("Обновите вход в игровой мир");return scope;
        }
        void RequireS4VehiclePrivateActor(Session session)
        {
            if(s4VehicleBooting||!s4VehiclesActivated||s4VehicleSettings==null||s3Realm?.Vehicles?.RuntimeEpoch!=s4VehicleEpoch||
                session?.Player==null||!TryS4LiveIdentity(session.Player.OwnerClientId,out _,out var current)||!ReferenceEquals(current,session))
                throw new InvalidOperationException("Транспорт доступен только текущему готовому персонажу");
            S4VehicleAdmission(session);
        }
        static void RequireS4VehicleEnvelope(JObject request)
        {
            if(request.Properties().Any(p=>p.Name!="server"&&p.Name!="operation"&&p.Name!="action"&&p.Name!="args")||!(request["args"] is JObject))
                throw new InvalidOperationException("Недопустимое поле запроса транспорта");
        }
        void RunS4VehiclePrivateView(Session actor,Guid operation,JObject request)
        {
            RequireS4VehicleEnvelope(request);RequireS4VehiclePrivateActor(actor);var args=S3Args(request);string action=(string)request["action"];
            if(action=="vehicle-quote")
            {
                var command=ParseS4VehicleCommand(args);RequireS4VehicleInspectionAccess(actor,command.VehicleId);
                if(!S4VehicleRequiresQuote(command))throw new InvalidOperationException("Это действие не требует сметы");
                var work=CreateS4VehiclePreviewWork(actor,operation,command.VehicleId);
                var context=BuildS4VehicleContext(work,command,false,out _,out _);
                var preview=PreviewS4VehicleCommand(work,command,context);
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                foreach(var key in s4VehicleQuotes.Where(p=>p.Value.Expires<=now).Select(p=>p.Key).ToArray())s4VehicleQuotes.Remove(key);
                var own=s4VehicleQuotes.Values.Where(q=>q.Actor==actor.Character).OrderBy(q=>q.Expires).ToArray();
                for(int i=0;i<=own.Length-S4VehicleQuotesPerActor;i++)s4VehicleQuotes.Remove(own[i].Token);
                if(s4VehicleQuotes.Count>=S4VehicleQuoteLimit)throw new InvalidOperationException("Слишком много ожидающих смет. Повторите позже");
                var quote=new S4VehicleQuote{Token=Guid.NewGuid(),Actor=actor.Character,Body=actor.State.BodyId,Epoch=s4VehicleEpoch,Vehicle=command.VehicleId,
                    Admission=S4VehicleAdmission(actor),Expires=now+S4VehicleQuoteSeconds,Command=(JObject)args.DeepClone(),Binding=S4VehicleQuoteBinding(work,command,preview)};
                s4VehicleQuotes.Add(quote.Token,quote);
                var detail=new JObject{["vehicle"]=command.VehicleId.ToString("D"),["admission"]=quote.Admission,["body"]=quote.Body.ToString("D"),
                    ["token"]=quote.Token.ToString("N"),["expiresUnixSeconds"]=quote.Expires,["caption"]=preview.Caption,["consequence"]=preview.Consequence,
                    ["costMoney"]=preview.CostMoney,["materials"]=preview.Materials,["command"]=quote.Command.DeepClone()};
                SendS3(actor,new JObject{["type"]="vehicle-quote",["operation"]=operation.ToString("D"),["detail"]=detail});return;
            }
            if(args.Count!=1||args["vehicle"]?.Type!=JTokenType.String)throw new InvalidOperationException("Выберите одну машину");
            Guid id=S3Id(args,"vehicle");
            if(action=="vehicle-control-view")SendS3(actor,ProjectS4VehicleControl(actor,id,operation));
            else SendS3(actor,new JObject{["type"]="vehicle-inspection",["operation"]=operation.ToString("D"),["detail"]=ProjectS4VehicleInspection(actor,id)});
        }
        JObject ResolveS4VehicleConfirmation(Session actor,JObject request,out S4VehicleQuote quote)
        {
            RequireS4VehicleEnvelope(request);var args=S3Args(request);
            if(args.Count!=1||args["token"]?.Type!=JTokenType.String||!Guid.TryParseExact((string)args["token"],"N",out var token)||
                !s4VehicleQuotes.TryGetValue(token,out quote))throw new InvalidOperationException("Смета отсутствует. Получите новую");
            RequireS4VehiclePrivateActor(actor);RequireS4VehicleQuoteScope(quote,actor);
            var expanded=(JObject)request.DeepClone();expanded["action"]="vehicle";expanded["args"]=quote.Command.DeepClone();return expanded;
        }
        void RequireS4VehicleQuoteScope(S4VehicleQuote quote,Session actor)
        {
            if(quote.Expires<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()||quote.Actor!=actor.Character||quote.Body!=actor.State.BodyId||
                quote.Epoch!=s4VehicleEpoch||quote.Admission!=S4VehicleAdmission(actor))throw new InvalidOperationException("Смета устарела. Получите новую и подтвердите её");
        }
        void ValidateS4VehicleConfirmation(S3Work work,S4VehicleCommand command,S4VehicleContext context,Session actor)
        {
            var quote=work.VehicleConfirmation;RequireS4VehiclePrivateActor(actor);RequireS4VehicleQuoteScope(quote,actor);
            RequireS4VehicleInspectionAccess(actor,command.VehicleId);
            if(quote.Vehicle!=command.VehicleId||S4VehicleRules.Fingerprint(ParseS4VehicleCommand(quote.Command))!=S4VehicleRules.Fingerprint(command))
                throw new InvalidOperationException("Команда не соответствует подтверждаемой смете");
            // Этот staged clone и его настройки непосредственно следом получает настоящий ApplyIntent.
            var preview=PreviewS4VehicleCommand(work,command,context);
            if(quote.Binding!=S4VehicleQuoteBinding(work,command,preview))throw new InvalidOperationException("Условия, узлы или стоимость изменились. Получите новую смету");
        }
        string S4VehicleQuoteBinding(S3Work work,S4VehicleCommand command,S4VehiclePreview preview)
        {
            var fleet=work.Realm.Vehicles;var v=fleet.Vehicles.Single(x=>x.Id==command.VehicleId);
            var inputs=new JObject{["contract"]="VCS1",["world"]=worldId.ToString("D"),["actor"]=work.Actor.ToString("D"),
                ["body"]=work.Characters[work.Actor].BodyId.ToString("D"),["epoch"]=s4VehicleEpoch.ToString("D"),
                ["command"]=S4VehicleRules.Fingerprint(command),["settings"]=S3Hash(S3Json(S4VehicleRequestSettings(work))),
                ["ownerKind"]=v.OwnerKind.ToString(),["owner"]=v.OwnerId.ToString("D"),["model"]=v.ModelId,["location"]=v.Location.ToString(),
                ["station"]=v.StationId,["lock"]=v.Lock.ToString(),["lockRevision"]=v.LockRevision,["wreck"]=v.Wreck,
                ["access"]=JArray.FromObject(v.Access),["costMoney"]=preview.CostMoney,["materials"]=preview.Materials.DeepClone(),
                ["inventory"]=JArray.FromObject(work.Characters[work.Actor].Items.Where(i=>i.Id==command.ItemId||
                    i.Template==S1ItemTemplate.Metal||i.Template==S1ItemTemplate.Cloth||fleet.Work.Any(w=>w.Id==command.WorkId&&w.ToolId==i.Id)).OrderBy(i=>i.Id)),
                ["parts"]=JArray.FromObject(fleet.Parts.Where(p=>p.HolderId==v.Id||p.Location==S4VehiclePartLocation.Character&&p.HolderId==work.Actor&&p.HolderBodyId==work.Characters[work.Actor].BodyId).OrderBy(p=>p.Id)),
                ["work"]=JArray.FromObject(fleet.Work.Where(w=>w.ActorId==work.Actor&&w.BodyId==work.Characters[work.Actor].BodyId&&w.VehicleId==v.Id).OrderBy(w=>w.Id))};
            return S3Hash(inputs.ToString(Formatting.None));
        }
        S3Work CopyS4VehiclePreviewWork(S3Work original)
        {
            return new S3Work{Actor=original.Actor,Operation=original.Operation,Now=original.Now,Realm=original.Realm.Copy(),
                Characters=original.Characters.ToDictionary(p=>p.Key,p=>p.Value.Copy()),Sessions=new List<Session>(original.Sessions),VehicleRequestSettings=S4VehicleRequestSettings(original)};
        }
        S3Work CreateS4VehiclePreviewWork(Session actor,Guid operation,Guid vehicleId)
        {
            RequireS4VehiclePrivateActor(actor);
            if(actor.Busy||actor.Freezing||actor.Pending!=null||actor.SurvivalJob!=null||actor.State.Craft!=null||HasQueuedCombat(actor))
                throw new InvalidOperationException("Сначала завершите текущее действие");
            var work=new S3Work{Actor=actor.Character,Operation=operation,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy()};
            var vehicle=work.Realm.Vehicles.Vehicles.SingleOrDefault(v=>v.Id==vehicleId)??throw new InvalidOperationException("Транспорт недоступен");
            foreach(var id in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>s.CharacterId).Append(actor.Character).Distinct())
            {
                var session=sessions.Values.FirstOrDefault(s=>s.Character==id);
                if(session?.Player==null||!TryS4LiveIdentity(session.Player.OwnerClientId,out _,out var current)||!ReferenceEquals(current,session))
                    throw new InvalidOperationException("Состояние пассажира обновляется. Повторите позже");
                var state=session.State.Copy();var position=session.Player.transform.position;
                state.X=position.x;state.Y=position.y;state.Z=position.z; // Просмотр не вызывает Capture и не меняет Session.CapturedAt.
                work.Characters.Add(id,state);work.Sessions.Add(session);
            }
            var plan=S4Plan(work);
            if(vehicle.Location==S4VehicleLocation.World)
            {
                if(!s4LiveVehicles.TryGetValue(vehicleId,out var live)||live.Frozen||live.Latest==null||live.Latest.Observation.RuntimeEpoch!=s4VehicleEpoch||
                    S4VehicleNow-live.Latest.Observation.SimulationMilliseconds>1000)throw new InvalidOperationException("Дождитесь серверного состояния транспорта");
                var sample=live.Latest;plan.Samples.Add(vehicleId,sample);
                // Та же граница accounting, что StageS4VehicleBoundary, только в отбрасываемой копии.
                S4VehicleRules.CapturePhysics(work.Realm.Vehicles,sample.Observation);
                S4VehicleRules.CaptureOccupants(work.Realm.Vehicles,vehicleId,work.Characters,sample.Seats.ToDictionary(s=>s.CharacterId,s=>s.Pose));
                S4VehicleRules.ConsumeSupplies(work.Realm.Vehicles,vehicleId,checked((int)Math.Floor(live.FuelMl)),checked((int)Math.Floor(live.FluidMl)));
                S4VehicleRules.AdvanceSimulation(work.Realm.Vehicles,s4VehicleEpoch,sample.Observation.SimulationMilliseconds,S4VehicleRequestSettings(work));
                foreach(var interrupted in s4VehicleWork.Values.Where(w=>w.Vehicle==vehicleId&&w.Interrupted))S4VehicleRules.InterruptWork(work.Realm.Vehicles,interrupted.Actor);
            }
            return work;
        }
        S4VehiclePreview PreviewS4VehicleCommand(S3Work original,S4VehicleCommand command,S4VehicleContext sourceContext)
        {
            var work=CopyS4VehiclePreviewWork(original);var context=JsonConvert.DeserializeObject<S4VehicleContext>(JsonConvert.SerializeObject(sourceContext));
            var settings=S4VehicleRequestSettings(work);
            var actor=work.Characters[work.Actor];var before=actor.Items.ToDictionary(i=>i.Id,i=>i.Quantity);
            var result=new S4VehiclePreview{Caption=S4VehicleActionName(command.Action),Consequence=S4VehicleConsequence(command.Action)};
            if(work.Realm.Vehicles.Receipts.Any(r=>r.OperationId==work.Operation))throw new InvalidOperationException("Этот идентификатор операции уже использован");
            var receipt=S4VehicleRules.ApplyIntent(work.Realm.Vehicles,work.Realm.Society,work.Characters,work.Operation,command,context,settings,SocietySettings(work.Realm,work.Characters));
            result.CostMoney=receipt.Charged;
            var pending=work.Realm.Vehicles.Work.SingleOrDefault(w=>w.Id==receipt.WorkId&&w.Id==work.Operation);
            if(pending!=null)
            {
                var cost=S4VehicleRules.DescribeWorkCost(work.Realm.Vehicles,work.Realm.Society,actor,pending,context,settings);
                result.CostMoney=cost.Money;
                AddS4VehicleMaterial(result.Materials,S2Hud.Name(cost.Tool),1);
                AddS4VehicleMaterial(result.Materials,S2Hud.Name(S1ItemTemplate.Metal),cost.Metal);
                AddS4VehicleMaterial(result.Materials,S2Hud.Name(S1ItemTemplate.Cloth),cost.Cloth);
                if(cost.RetiredBodyId!=Guid.Empty)AddS4VehicleMaterial(result.Materials,"Исходный несущий корпус (вывод из обращения)",1);
                result.Consequence+=" При завершении: перечисленные деньги, материалы и один инструмент. Начало их не резервирует; итоговая смета подтверждается отдельно.";
            }
            else if(command.Action==S4VehicleAction.CompleteWork)
            {
                foreach(var group in original.Characters[work.Actor].Items.GroupBy(i=>i.Template))
                {
                    int consumed=group.Sum(i=>before[i.Id]-(actor.Items.SingleOrDefault(a=>a.Id==i.Id)?.Quantity??0));
                    AddS4VehicleMaterial(result.Materials,S2Hud.Name(group.Key),consumed);
                }
                var previous=original.Realm.Vehicles.Work.Single(w=>w.Id==command.WorkId&&w.ActorId==work.Actor);
                if(previous.Kind==S4VehicleWorkKind.Restore&&previous.PartId!=Guid.Empty)AddS4VehicleMaterial(result.Materials,"Исходный несущий корпус (вывод из обращения)",1);
            }
            else if(command.Action==S4VehicleAction.TransferFluid)
                AddS4VehicleMaterial(result.Materials,S4VehiclePartName(original.Realm.Vehicles.Parts.Single(p=>p.Id==command.PartId).Kind)+", мл",command.Millilitres);
            return result;
        }
        static void AddS4VehicleMaterial(JArray rows,string name,int quantity)
        {if(quantity>0)rows.Add(new JObject{["name"]=name,["quantity"]=quantity});}
        static string S4VehicleConsequence(S4VehicleAction action)
        {
            switch(action)
            {
                case S4VehicleAction.BeginHack:return "Непрерывный взлом. Успех не гарантирован; владелец сохраняется.";
                case S4VehicleAction.BeginRepair:return "Непрерывный ремонт выбранного узла с износом его максимальной прочности.";
                case S4VehicleAction.BeginReplace:return "Непрерывная замена. Снятая деталь перейдёт в груз этой машины.";
                case S4VehicleAction.BeginRemove:return "Непрерывное снятие. Узел перейдёт в груз, поездка может стать недоступна.";
                case S4VehicleAction.BeginRestore:return "Восстановление остова в мастерской; исходный корпус при замене выводится из обращения.";
                case S4VehicleAction.CompleteWork:return "Завершение текущей непрерывной работы с расходом указанных ресурсов и инструмента.";
                case S4VehicleAction.TransferFluid:return "Указанный объём перейдёт из выбранной переносимой ёмкости в установленный узел.";
                case S4VehicleAction.Store:return "Этот транспорт вместе с грузом и узлами перейдёт на хранение в выбранный гараж.";
                case S4VehicleAction.Issue:return "Этот транспорт выйдет из хранения на свободное место действующей станции.";
                case S4VehicleAction.Evacuate:return "Остов и оставшийся груз будут доставлены в мастерскую за серверное время эвакуации.";
                case S4VehicleAction.Exit:return "Выход в подтверждённую сервером свободную точку рядом с машиной.";
                default:return "Сервер повторно проверит текущее тело, доступ и состояние транспорта при выполнении.";
            }
        }
        static string S4VehicleActionName(S4VehicleAction action)
        {
            switch(action)
            {
                case S4VehicleAction.Enter:return "Занять место";case S4VehicleAction.Exit:return "Выйти";
                case S4VehicleAction.StartEngine:return "Запустить двигатель";case S4VehicleAction.StopEngine:return "Заглушить двигатель";
                case S4VehicleAction.Lock:return "Запереть";case S4VehicleAction.Unlock:return "Открыть замок";
                case S4VehicleAction.BeginHack:return "Начать взлом";case S4VehicleAction.BeginRepair:return "Начать ремонт";
                case S4VehicleAction.BeginReplace:return "Заменить узел";case S4VehicleAction.BeginRemove:return "Снять узел";
                case S4VehicleAction.BeginRestore:return "Восстановить остов";case S4VehicleAction.CompleteWork:return "Завершить работу";
                case S4VehicleAction.CancelWork:return "Отменить работу";case S4VehicleAction.LoadPart:return "Положить деталь в груз";
                case S4VehicleAction.TakePart:return "Забрать деталь";case S4VehicleAction.TransferFluid:return "Заполнить узел";
                case S4VehicleAction.Store:return "Сдать в гараж";case S4VehicleAction.Issue:return "Забрать из хранения";
                case S4VehicleAction.Evacuate:return "Эвакуировать остов";default:return "Изменить транспорт";
            }
        }
    }
}
