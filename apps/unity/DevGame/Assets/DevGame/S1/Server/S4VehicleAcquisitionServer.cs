using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        const int S4FoundVehicleLimit=32;
        const double S4AcquisitionPreloadSeconds=60;
        readonly Dictionary<Guid,List<Guid>> s4VehicleAcquisitionPins=new Dictionary<Guid,List<Guid>>();
        sealed class S4PurchaseInputs
        {
            public S4VehicleSettings Settings;
            public S4VehicleModel Model;
            public S4VehiclePrefab Content;
            public S4VehicleStation Station;
            public S4VehicleInitialPart[] Parts;
            public S4VehicleOwnerKind OwnerKind;
            public Guid Owner;
            public S3SocietyGroup Group;
        }
        sealed class S4FoundBatch
        {
            public Guid Operation;
            public string Signature,Revision;
            public S4FoundVehicleDefinition[] Vehicles;
        }
        static bool IsS4VehicleAcquisitionCommit(string action)=>action=="vehicle-buy-confirm"||action=="admin-vehicle-content-activate";
        static void S4AcquisitionFields(JObject args,params string[] fields)
        {
            if(args==null||args.Count!=fields.Length||args.Properties().Any(p=>!fields.Contains(p.Name))||fields.Any(f=>args[f]==null))
                throw new InvalidOperationException("Недопустимые поля приобретения транспорта");
        }
        static string S4AcquisitionText(JObject args,string key)
        {
            if(args[key]?.Type!=JTokenType.String||string.IsNullOrWhiteSpace((string)args[key])||((string)args[key]).Length>128)
                throw new InvalidOperationException("Некорректное поле приобретения транспорта");
            return (string)args[key];
        }
        void RequireS4AcquisitionActor(Session actor,bool purchasing)
        {
            RequireS4VehiclePrivateActor(actor);
            if(!S4WorldEnabled||s4WorldCoordinator==Guid.Empty||s4WorldFailed||stopping||s4ZoneBridge==null)
                throw new InvalidOperationException("Мир ещё не готов к новому транспорту");
            if(S4CharacterSpace(actor.Character)!=S4InterestIndex.Surface||actor.Player.Avatar.VehicleSeated.Value)
                throw new InvalidOperationException("Выйдите из транспорта и помещения");
            if(purchasing&&actor.State.CombatUntilUnixSeconds>DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                throw new InvalidOperationException("Покупка транспорта недоступна в боевой период");
        }
        S3Work S4PurchasePreviewWork(Session actor,Guid operation)
        {
            RequireS4AcquisitionActor(actor,true);
            if(actor.Busy||actor.Freezing||actor.Pending!=null||actor.SurvivalJob!=null||actor.State.Craft!=null||HasQueuedCombat(actor))
                throw new InvalidOperationException("Сначала завершите текущее действие");
            var state=actor.State.Copy();var point=actor.Player.transform.position;state.X=point.x;state.Y=point.y;state.Z=point.z;
            return new S3Work{Actor=actor.Character,Operation=operation,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy(),
                Characters=new Dictionary<Guid,ExpeditionState>{{actor.Character,state}},Sessions=new List<Session>{actor}};
        }
        S4PurchaseInputs ReadS4Purchase(S3Work work,JObject args)
        {
            S4AcquisitionFields(args,"model","station","ownerKind");
            string modelId=S4AcquisitionText(args,"model"),stationId=S4AcquisitionText(args,"station"),owner=S4AcquisitionText(args,"ownerKind");
            var session=work.Sessions.Single(s=>s.Character==work.Actor);RequireS4AcquisitionActor(session,true);
            var settings=S4VehicleRequestSettings(work);var model=settings.Models.SingleOrDefault(m=>m.Id==modelId)
                ??throw new InvalidOperationException("Модель не предусмотрена этим сервером");
            var station=settings.Stations.SingleOrDefault(s=>s.Id==stationId&&s.Garage&&s.Categories.Contains(model.Category))
                ??throw new InvalidOperationException("Станция не продаёт эту категорию транспорта");
            var here=session.Player.transform.position;var point=new Vector3(station.Position.X,station.Position.Y,station.Position.Z);
            if((here-point).sqrMagnitude>settings.GarageMeters*settings.GarageMeters||!s4VehicleStreaming.IsCollisionReady(point,2))
                throw new InvalidOperationException("Подойдите к действующей станции транспорта");
            var content=s4VehicleContent.Resolve(model.Id);content.Validate(model);
            var result=new S4PurchaseInputs{Settings=settings,Model=model,Station=station,Content=content,Parts=content.ReadInitialParts(model)};
            var actor=work.Characters[work.Actor];
            if(owner=="Character")
            {
                if(actor.Money<model.PurchasePrice)throw new InvalidOperationException("Недостаточно денег в кошельке");
                result.OwnerKind=S4VehicleOwnerKind.Character;result.Owner=work.Actor;
            }
            else if(owner=="Group")
            {
                var group=S3SocietyRules.Membership(work.Realm.Society,work.Actor);
                if(group==null||!S3SocietyRules.HasPermission(group,work.Actor,S3SocietyPermission.TreasuryServices))
                    throw new InvalidOperationException("Нужно право оплаты услуг из казны текущего объединения");
                if(group.TreasuryBalance<model.PurchasePrice)throw new InvalidOperationException("Недостаточно денег в казне объединения");
                result.OwnerKind=S4VehicleOwnerKind.Group;result.Owner=group.Id;result.Group=group;
            }
            else throw new InvalidOperationException("Выберите личную собственность или текущее объединение");
            return result;
        }
        string S4PurchaseBinding(S3Work work,S4PurchaseInputs input)
        {
            var group=input.Group;var member=group?.Members.Single(m=>m.CharacterId==work.Actor);
            var rank=member==null?null:group.Ranks.SingleOrDefault(r=>r.Id==member.RankId);
            return S3Hash(S3Json(new{contract="S4_PURCHASE_1",world=worldId,actor=work.Actor,body=work.Characters[work.Actor].BodyId,
                epoch=s4VehicleEpoch,revision=work.Realm.Administration.Revision,input.OwnerKind,input.Owner,
                membership=member?.MembershipId??Guid.Empty,leader=group?.LeaderId??Guid.Empty,rank=rank?.Id??Guid.Empty,
                rights=(int)(rank?.Permissions??S3SocietyPermission.None),settings=input.Settings,parts=input.Parts,
                input.Content.EmptyChassisKg,IssueHalfExtents=new{x=input.Content.IssueHalfExtents.x,y=input.Content.IssueHalfExtents.y,z=input.Content.IssueHalfExtents.z},input.Content.IssueCenterY,input.Content.DraftMetres,
                manifest=S4Content.ManifestSha256}));
        }
        S4VehicleQuote PurchaseQuote(Session actor,JObject request)
        {
            RequireS4VehicleEnvelope(request);var args=S3Args(request);S4AcquisitionFields(args,"token");
            if(!Guid.TryParseExact(S4AcquisitionText(args,"token"),"N",out var token)||!s4VehicleQuotes.TryGetValue(token,out var quote)||!quote.Purchase)
                throw new InvalidOperationException("Смета покупки отсутствует. Получите новую");
            RequireS4AcquisitionActor(actor,true);RequireS4VehicleQuoteScope(quote,actor);return quote;
        }
        JObject ResolveS4VehiclePurchaseConfirmation(Session actor,JObject request,out S4VehicleQuote quote)
        {
            quote=PurchaseQuote(actor,request);var expanded=(JObject)request.DeepClone();
            expanded["action"]="vehicle-purchase";expanded["args"]=quote.Command.DeepClone();return expanded;
        }
        void AddS4PurchaseQuote(S4VehicleQuote quote)
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach(var key in s4VehicleQuotes.Where(p=>p.Value.Expires<=now).Select(p=>p.Key).ToArray())s4VehicleQuotes.Remove(key);
            var own=s4VehicleQuotes.Values.Where(q=>q.Actor==quote.Actor).OrderBy(q=>q.Expires).ToArray();
            for(int i=0;i<=own.Length-S4VehicleQuotesPerActor;i++)s4VehicleQuotes.Remove(own[i].Token);
            if(s4VehicleQuotes.Count>=S4VehicleQuoteLimit)throw new InvalidOperationException("Слишком много ожидающих смет. Повторите позже");
            s4VehicleQuotes.Add(quote.Token,quote);
        }
        void RunS4VehicleAcquisitionView(Session actor,Guid operation,JObject request)
        {
            RequireS4VehicleEnvelope(request);RequireS4AcquisitionActor(actor,false);var args=S3Args(request);
            if((string)request["action"]=="vehicle-buy-quote")
            {
                var work=S4PurchasePreviewWork(actor,operation);var input=ReadS4Purchase(work,args);
                var probe=new S4Vehicle{Id=S1InventoryCatalog.DeterministicId(operation,"purchase-preview"),ModelId=input.Model.Id};
                ReserveS4VehicleIssue(work,probe,input.Station.Id,false); // Только настоящая проверка, без reservation/spawn/оплаты.
                var quote=new S4VehicleQuote{Token=Guid.NewGuid(),Actor=actor.Character,Body=actor.State.BodyId,Epoch=s4VehicleEpoch,
                    Admission=S4VehicleAdmission(actor),Expires=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+S4VehicleQuoteSeconds,
                    Command=(JObject)args.DeepClone(),Binding=S4PurchaseBinding(work,input),Purchase=true};
                AddS4PurchaseQuote(quote);
                var detail=new JObject{["kind"]="purchase",["admission"]=quote.Admission,["body"]=quote.Body.ToString("D"),
                    ["token"]=quote.Token.ToString("N"),["expiresUnixSeconds"]=quote.Expires,["caption"]="Покупка: "+S4VehicleName(input.Model.Category),
                    ["costMoney"]=input.Model.PurchasePrice,["materials"]=new JArray(),["parts"]=S4PurchasePartsView(input),
                    ["consequence"]=input.OwnerKind==S4VehicleOwnerKind.Character?"Оплата из вашего кошелька. Личный транспорт с указанными узлами появится на свободном месте станции после сохранения.":
                        "Оплата из казны. Транспорт принадлежит объединению; электронные права назначает его руководитель. Машина появится после сохранения."};
                SendS3(actor,new JObject{["type"]="vehicle-buy-quote",["operation"]=operation.ToString("D"),["detail"]=detail});return;
            }
            S4AcquisitionFields(args);
            var offers=new JArray();var settings=s4VehicleSettings;var group=S3SocietyRules.Membership(s3Realm.Society,actor.Character);
            bool groupAllowed=group!=null&&S3SocietyRules.HasPermission(group,actor.Character,S3SocietyPermission.TreasuryServices);
            foreach(var station in settings.Stations.Where(s=>s.Garage).OrderBy(s=>s.Id,StringComparer.Ordinal))
            {
                var point=new Vector3(station.Position.X,station.Position.Y,station.Position.Z);
                if((actor.Player.transform.position-point).sqrMagnitude>settings.GarageMeters*settings.GarageMeters||!s4VehicleStreaming.IsCollisionReady(point,2))continue;
                foreach(var model in settings.Models.Where(m=>station.Categories.Contains(m.Category)&&s4VehicleContent.Vehicles.Any(v=>v.ModelId==m.Id)).OrderBy(m=>m.Id,StringComparer.Ordinal))
                {
                    var content=s4VehicleContent.Resolve(model.Id);content.Validate(model);content.ReadInitialParts(model);
                    offers.Add(new JObject{["model"]=model.Id,["station"]=station.Id,["stationName"]=StationName(station),["name"]=S4VehicleName(model.Category),["price"]=model.PurchasePrice,
                        ["personalAllowed"]=actor.State.Money>=model.PurchasePrice,["groupAllowed"]=groupAllowed&&group.TreasuryBalance>=model.PurchasePrice});
                }
            }
            var owned=new JArray();
            foreach(var vehicle in s3Realm.Vehicles.Vehicles.Where(v=>(S4VehicleRules.Rights(v,s3Realm.Society,actor.Character)&S4VehicleRight.Garage)!=0).OrderBy(v=>v.Id).Take(64))
            {
                bool accessible=false;try{RequireS4VehicleInspectionAccess(actor,vehicle.Id);accessible=true;}catch(InvalidOperationException){}
                owned.Add(new JObject{["vehicle"]=vehicle.Id.ToString("D"),["model"]=S4VehicleName(settings.Models.Single(m=>m.Id==vehicle.ModelId).Category),
                    ["location"]=vehicle.Location.ToString(),["accessible"]=accessible});
            }
            JObject found=null;
            if(S3Administration.Has(s3Realm.Administration,worldId,actor.Character,S3WorldPermission.Content)&&s4VehicleContent.FoundVehicles?.Length>0)
            {
                var batch=ReadS4FoundBatch();bool applied=s3Realm.Vehicles.Receipts.Any(r=>r.OperationId==batch.Operation);
                found=new JObject{["operation"]=batch.Operation.ToString("D"),["signature"]=batch.Signature,["contentRevision"]=batch.Revision,
                    ["revision"]=s3Realm.Administration.Revision,["count"]=batch.Vehicles.Length,["applied"]=applied};
            }
            SendS3(actor,new JObject{["type"]="vehicle-market",["operation"]=operation.ToString("D"),["detail"]=new JObject{
                ["contract"]="VAC1",["admission"]=S4VehicleAdmission(actor),["body"]=actor.State.BodyId.ToString("D"),["offers"]=offers,["owned"]=owned,["found"]=found}});
        }
        static JArray S4PurchasePartsView(S4PurchaseInputs input)
        {
            var rows=new JArray();
            foreach(var slot in input.Model.Slots)
            {
                var part=input.Parts.Single(p=>p.SlotId==slot.Id);
                rows.Add(new JObject{["name"]=S4VehicleSlotName(input.Model,slot),["health"]=part.Health,["maximum"]=part.Maximum,
                    ["dryGrams"]=part.DryGrams,["fillMl"]=part.FillMl,["capacityMl"]=part.CapacityMl});
            }
            return rows;
        }
        S4FoundBatch ReadS4FoundBatch()
        {
            if(!Guid.TryParse(s4VehicleContent.FoundWorld,out var world)||world!=worldId||
                !Guid.TryParse(s4VehicleContent.FoundOperation,out var operation)||operation==Guid.Empty||
                string.IsNullOrWhiteSpace(s4VehicleContent.FoundRevision)||s4VehicleContent.FoundRevision!=S4Content.Revision||
                s4VehicleContent.FoundVehicles==null||s4VehicleContent.FoundVehicles.Length<1||s4VehicleContent.FoundVehicles.Length>S4FoundVehicleLimit)
                throw new InvalidOperationException("S4_VEHICLE_EXPLICIT_CONTENT_OPERATION_REQUIRED");
            var prepared=new List<S4FoundVehicleDefinition>();var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var source in s4VehicleContent.FoundVehicles)
            {
                if(source==null||string.IsNullOrWhiteSpace(source.AuthoredId)||source.AuthoredId.Length>128||source.AuthoredId.Any(char.IsControl)||
                    !ids.Add(source.AuthoredId)||source.Pose==null||source.Parts==null)throw new InvalidDataException("S4_VEHICLE_FOUND_CONTENT_BINDING");
                var model=s4VehicleSettings.Models.SingleOrDefault(m=>m.Id==source.ModelId)??throw new InvalidDataException("S4_VEHICLE_FOUND_MODEL");
                var content=s4VehicleContent.Resolve(model.Id);content.Validate(model);
                prepared.Add(new S4FoundVehicleDefinition{AuthoredId=source.AuthoredId,ModelId=model.Id,Pose=source.Pose.Copy(),Parts=content.ReadInitialParts(model,source.Parts)});
            }
            var result=new S4FoundBatch{Operation=operation,Revision=s4VehicleContent.FoundRevision,Vehicles=prepared.OrderBy(v=>v.AuthoredId,StringComparer.Ordinal).ToArray()};
            result.Signature=S3Hash(S3Json(new{schema="S4_FOUND_VEHICLES_1",worldId,operation,result.Revision,manifest=S4Content.ManifestSha256,result.Vehicles}));return result;
        }
        void CheckS4FoundRequest(Session actor,Guid operation,JObject request,S4FoundBatch batch,S3AdministrationState administration)
        {
            RequireS4AcquisitionActor(actor,false);RequireS4VehicleEnvelope(request);var args=S3Args(request);
            S4AcquisitionFields(args,"signature","contentRevision","revision","reason");
            if(!S3Administration.Has(administration,worldId,actor.Character,S3WorldPermission.Content)||
                operation!=batch.Operation||S4AcquisitionText(args,"signature")!=batch.Signature||S4AcquisitionText(args,"contentRevision")!=batch.Revision||
                RequiredS4Long(args,"revision")!=administration.Revision||args["reason"]?.Type!=JTokenType.String||
                string.IsNullOrWhiteSpace((string)args["reason"])||((string)args["reason"]).Length>500)
                throw new InvalidOperationException("Нет актуального права, ревизии или подтверждённого набора транспорта");
        }
        // Preload до world gate/lane: холодные дальние authored poses не держат durable координатор.
        async Task RunS4VehicleAcquisitionRequest(Session actor,Guid operation,JObject request,S4VehicleRequestFence fence)
        {
            if(s4VehicleAcquisitionPins.ContainsKey(operation)){s3Queued--;return;}
            var leases=new List<Guid>();s4VehicleAcquisitionPins.Add(operation,leases);bool handedOff=false,receiptChecked=false;
            try
            {
                // Replay раньше mutable quote/content lookup. Старый результат доступен и после TTL/смены revision.
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                receiptChecked=true;
                if(prior==null)
                {
                    var points=new List<(Vector3 Point,float Radius)>();string action=(string)request["action"];
                    RequireS4VehicleRequestFence(actor,fence);
                    if(action=="vehicle-buy-confirm")
                    {
                        var quote=PurchaseQuote(actor,request);var input=ReadS4Purchase(S4PurchasePreviewWork(actor,operation),quote.Command);
                        points.Add((new Vector3(input.Station.Position.X,input.Station.Position.Y,input.Station.Position.Z),input.Content.IssueHalfExtents.magnitude+16));
                    }
                    else
                    {
                        var batch=ReadS4FoundBatch();CheckS4FoundRequest(actor,operation,request,batch,s3Realm.Administration);
                        foreach(var vehicle in batch.Vehicles)
                        {var p=vehicle.Pose;points.Add((new Vector3(p.X,p.Y,p.Z),s4VehicleContent.Resolve(vehicle.ModelId).IssueHalfExtents.magnitude+2));}
                    }
                    if(points.Count>S4FoundVehicleLimit)throw new InvalidOperationException("S4_VEHICLE_ACQUISITION_PIN_BUDGET");
                    foreach(var target in points)
                    {
                        if(!float.IsFinite(target.Radius)||target.Radius>128)throw new InvalidOperationException("S4_VEHICLE_ACQUISITION_FOOTPRINT");
                        var pin=Guid.NewGuid();leases.Add(pin);S4Content.Pin(pin,S4InterestIndex.Surface,target.Point,target.Radius);
                    }
                    double began=Time.realtimeSinceStartupAsDouble;
                    for(;;)
                    {
                        lifetime.Token.ThrowIfCancellationRequested();RequireS4VehicleRequestFence(actor,fence);
                        double elapsed=Time.realtimeSinceStartupAsDouble-began;
                        if(stopping||S4Content.Stopping||!string.IsNullOrEmpty(S4Content.Surface.Failure)||!double.IsFinite(elapsed)||elapsed<0||elapsed>S4AcquisitionPreloadSeconds)
                            throw new InvalidOperationException("Подготовка площадок не завершена. Обновите условия и повторите");
                        if(points.All(p=>S4Content.CollisionReady(S4InterestIndex.Surface,p.Point,p.Radius)))break;
                        await Task.Delay(25,lifetime.Token);
                    }
                }
                handedOff=true;await RunS4WorldEdit(actor,operation,request,fence); // Только этот путь владеет queued decrement после передачи.
            }
            catch(Exception error)
            {
                if(!handedOff)
                {
                    bool retry=!receiptChecked||UncertainStoreFailure(error)||error is OperationCanceledException;
                    SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),
                        ["error"]=retry?"Исход ещё не получен. Повторите с тем же идентификатором":error is InvalidOperationException?error.Message:"Подготовка транспорта прервана"},
                        retry?"RetrySameOperation":"Rejected"));
                }
                else{QuarantineS4VehicleAcquisition();Debug.LogError("S4_VEHICLE_ACQUISITION_DISPATCH_FAILED");}
            }
            finally
            {
                if(!s4WorldEditQuarantined)
                {UpdateS4PhysicsTargets();foreach(var pin in leases)S4Content.Release(pin);s4VehicleAcquisitionPins.Remove(operation);}
                if(!handedOff)s3Queued--;
            }
        }
        bool ApplyS4VehicleAcquisition(S3Work work,string action,JObject args)
        {
            if(action!="vehicle-purchase"&&action!="admin-vehicle-content-activate")return false;
            var session=work.Sessions.Single(s=>s.Character==work.Actor);RequireS4AcquisitionActor(session,action=="vehicle-purchase");
            var fleet=work.Realm.Vehicles;S4Plan(work);work.S4AcquisitionReservations=new List<GameObject>();
            if(action=="vehicle-purchase")
            {
                var quote=work.VehicleConfirmation;
                if(quote==null||!quote.Purchase)throw new InvalidOperationException("Покупку нужно отдельно подтвердить по смете");
                RequireS4VehicleQuoteScope(quote,session);var input=ReadS4Purchase(work,args);
                if(S4PurchaseBinding(work,input)!=quote.Binding||!JToken.DeepEquals(args,quote.Command))
                    throw new InvalidOperationException("Условия покупки изменились. Получите новую смету");
                string fingerprint=S3Hash("S4_PURCHASE_QUOTE_1:"+quote.Token.ToString("N"));
                if(fleet.Receipts.Any(r=>r.Fingerprint==fingerprint))throw new InvalidOperationException("Эта смета уже использована. Обновите транспорт");
                Guid id=S1InventoryCatalog.DeterministicId(worldId,"s4-purchase:"+work.Actor.ToString("N")+":"+work.Operation.ToString("N"));
                var vehicle=NewS4AcquiredVehicle(id,input.Model.Id,input.OwnerKind,input.Owner,null);
                int reservations=work.Reservations.Count;var place=ReserveS4VehicleIssue(work,vehicle,input.Station.Id,true);
                work.S4AcquisitionReservations.AddRange(work.Reservations.Skip(reservations));vehicle.Pose=place.Pose.Copy();vehicle.IssueReservationId=work.Operation;
                RegisterS4AcquiredVehicle(work,vehicle,input.Parts,"purchase",input.Settings);
                if(input.OwnerKind==S4VehicleOwnerKind.Character)work.Characters[work.Actor].Money=checked(work.Characters[work.Actor].Money-input.Model.PurchasePrice);
                else S3SocietyRules.SpendTreasury(work.Realm.Society,input.Owner,work.Actor,input.Model.PurchasePrice,work.Operation,work.Now,"vehicle-purchase",SocietySettings(work.Realm,work.Characters));
                fleet.Receipts.Add(new S4VehicleReceipt{OperationId=work.Operation,ActorId=work.Actor,VehicleId=id,Fingerprint=fingerprint,Charged=input.Model.PurchasePrice,Message="Покупка транспорта сохранена"});
                work.Message="Покупка сохранена. Транспорт выдан у станции";
                work.Detail["vehicleAcquisition"]=new JObject{["kind"]="purchase",["vehicle"]=id.ToString("D"),["ownerKind"]=input.OwnerKind.ToString(),
                    ["owner"]=input.Owner.ToString("D"),["charged"]=input.Model.PurchasePrice,["model"]=input.Model.Id};
            }
            else
            {
                var batch=ReadS4FoundBatch();CheckS4FoundRequest(session,work.Operation,work.Request,batch,work.Realm.Administration);
                if(fleet.Receipts.Any(r=>r.OperationId==batch.Operation))throw new InvalidOperationException("Набор транспорта уже активирован");
                var ids=new JArray();
                foreach(var definition in batch.Vehicles)
                {
                    Guid id=S1InventoryCatalog.DeterministicId(worldId,"s4-found:"+definition.AuthoredId);
                    if(fleet.Vehicles.Any(v=>v.Id==id))throw new InvalidOperationException("Найденный UID уже существует; требуется адресная миграция, повтор не создаётся");
                    var vehicle=NewS4AcquiredVehicle(id,definition.ModelId,S4VehicleOwnerKind.Common,Guid.Empty,definition.Pose.Copy());
                    ReserveS4FoundVehicle(work,vehicle);RegisterS4AcquiredVehicle(work,vehicle,definition.Parts,"found",S4VehicleRequestSettings(work));ids.Add(id.ToString("D"));
                }
                Guid first=Guid.Parse((string)ids[0]);fleet.Receipts.Add(new S4VehicleReceipt{OperationId=work.Operation,ActorId=work.Actor,VehicleId=first,
                    Fingerprint=batch.Signature,Message="Изготовленный набор найденного транспорта активирован"});
                RecordS4WorldEdit(work,args,"vehicle-content-activate",new JObject{["signature"]=batch.Signature,["contentRevision"]=batch.Revision,["vehicles"]=ids.DeepClone()});
                work.Message="Найденный транспорт сохранён и активирован";
                work.Detail["vehicleAcquisition"]=new JObject{["kind"]="found-content",["vehicles"]=ids,["signature"]=batch.Signature,["charged"]=0};
            }
            work.S4VehicleAcquisition=true;S4VehicleRules.Validate(fleet,S4VehicleRequestSettings(work));return true;
        }
        S4Vehicle NewS4AcquiredVehicle(Guid id,string model,S4VehicleOwnerKind kind,Guid owner,S4VehiclePose pose)
            =>new S4Vehicle{Id=id,ModelId=model,OwnerKind=kind,OwnerId=owner,Location=S4VehicleLocation.World,
                Lock=kind==S4VehicleOwnerKind.Common?S4VehicleLock.Open:S4VehicleLock.Locked,Pose=pose,LastPoseSimulationMilliseconds=S4VehicleNow};
        void RegisterS4AcquiredVehicle(S3Work work,S4Vehicle vehicle,S4VehicleInitialPart[] parts,string origin,S4VehicleSettings settings)
        {
            var model=settings.Models.Single(m=>m.Id==vehicle.ModelId);var nodes=new List<S4VehiclePart>();
            foreach(var slot in model.Slots)
            {
                var source=parts.Single(p=>p.SlotId==slot.Id);
                nodes.Add(new S4VehiclePart{Id=S1InventoryCatalog.DeterministicId(vehicle.Id,"part:"+slot.Id),HolderId=vehicle.Id,
                    ContentId=slot.Family,Family=slot.Family,Kind=slot.Kind,Location=S4VehiclePartLocation.Installed,SlotId=slot.Id,Origin=origin,
                    DryGrams=source.DryGrams,CapacityMl=source.CapacityMl,FillMl=source.FillMl,FluidFamily=source.FluidFamily,
                    FluidGramsPerLitre=source.FluidGramsPerLitre,Health=source.Health,Maximum=source.Maximum});
            }
            S4VehicleRules.RegisterWorldVehicle(work.Realm.Vehicles,vehicle,nodes,settings);S4Plan(work).VehicleIds.Add(vehicle.Id);
        }
        void ReserveS4FoundVehicle(S3Work work,S4Vehicle vehicle)
        {
            var content=s4VehicleContent.Resolve(vehicle.ModelId);var model=S4VehicleRequestSettings(work).Models.Single(m=>m.Id==vehicle.ModelId);
            var p=vehicle.Pose;var at=new Vector3(p.X,p.Y,p.Z);var rotation=Quaternion.Euler(p.Pitch,p.Yaw,p.Roll);
            if(!float.IsFinite(at.x)||!float.IsFinite(at.y)||!float.IsFinite(at.z)||!float.IsFinite(p.Pitch)||!float.IsFinite(p.Yaw)||!float.IsFinite(p.Roll)||
                !S4GeometryReady(at,content.IssueHalfExtents.magnitude+2))throw new InvalidOperationException("Измеренная площадка найденного транспорта не готова");
            var physics=S4PhysicsScene(S4InterestIndex.Surface);Physics.SyncTransforms();
            if(model.Category==S4VehicleCategory.Boat)
            {
                if(!s4VehicleContent.TrySampleWater(at,out var water)||!water.HasWater||Mathf.Abs(p.Y-(water.SurfaceY-content.DraftMetres))>.5f)
                    throw new InvalidOperationException("Измеренная поза лодки не соответствует воде и осадке");
            }
            else if(!physics.Raycast(at+Vector3.up*.5f,Vector3.down,out var support,1,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||
                support.normal.y<.9f||Mathf.Abs(support.point.y-p.Y)>.5f)
                throw new InvalidOperationException("Нет проверенной опоры под измеренной позой транспорта");
            var center=at+rotation*(Vector3.up*content.IssueCenterY);var overlaps=new Collider[1];
            if(physics.OverlapBox(center,content.IssueHalfExtents,overlaps,rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)>0)
                throw new InvalidOperationException("Измеренная площадка найденного транспорта занята");
            var reserve=new GameObject("Резерв изготовленного транспорта S4");S4Content.PhysicsSpaces.MoveTransient(reserve,S4InterestIndex.Surface);
            reserve.transform.SetPositionAndRotation(center,rotation);reserve.AddComponent<BoxCollider>().size=content.IssueHalfExtents*2;
            work.Reservations.Add(reserve);work.S4AcquisitionReservations.Add(reserve);Physics.SyncTransforms();
        }
        void ReleaseS4AcquisitionReservationsAfterAck(S3Work work)
        {
            if(!work.S4VehicleAcquisition||!work.S4MenuDurableAcknowledged)return;
            foreach(var reservation in work.S4AcquisitionReservations??new List<GameObject>())
            {
                if(reservation==null)continue;
                foreach(var collider in reservation.GetComponents<Collider>())collider.enabled=false;
                work.Reservations.Remove(reservation);Destroy(reservation);
            }
            // До materialization нет await: обычный collider reservation сменяется настоящим hull.
            Physics.SyncTransforms();
        }
        void QuarantineS4VehicleAcquisition()
        {
            s4WorldEditQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var session in sessions.Values){session.Authority?.Revoke();if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}
            game.Status="S4_VEHICLE_ACQUISITION_RECOVERY_REQUIRED";
            Debug.LogError("S4_VEHICLE_ACQUISITION_RECOVERY_REQUIRED: исход удержан; продолжение после восстановления сохранённого мира");
        }
    }
}
